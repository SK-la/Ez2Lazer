import argparse
import hashlib
import json
import ntpath
import os
import platform
import re
import shutil
import stat
import subprocess
import sys
import tempfile
import zipfile
from datetime import datetime

VELOPACK_TOOL_VERSION = '1.2.161'
VELOPACK_PACK_ID = 'ez2lazer'
VELOPACK_GITHUB_REPO_URL = 'https://github.com/SK-la/Ez2Lazer'
MACOS_BUNDLE_ID = 'com.sk-la.ez2lazer'
# Shared app bundles need read/execute access for all users, but only owners may write.
MACOS_EXECUTABLE_MODE = stat.S_IRWXU | stat.S_IRGRP | stat.S_IXGRP | stat.S_IROTH | stat.S_IXOTH


def format_date_tag(dt: datetime | None = None) -> str:
    """Return a default date-based tag in the numeric dotted form used by this project.

    Format: YYYY.MDD.0 where M is month (no leading zero) and DD is day (two digits, zero-padded).
    Example: 2026.518.0 for 2026 May 18.
    """
    dt = dt or datetime.utcnow()
    return f'{dt.year}.{dt.month}{dt.day:02d}.0'


def resolve_arch(arch: str | None = None) -> str:
    if arch in ('x64', 'arm64'):
        return arch
    machine = platform.machine().lower()
    return 'arm64' if 'arm' in machine or 'aarch' in machine else 'x64'


def run_publish(
        project_csproj: str,
        working_dir: str,
        config: str,
        out_dir: str,
        os_id: str | None = None,
        arch: str | None = None,
        msbuild_properties: dict | None = None,
) -> int:
    # Map simple os identifier to RID when possible (pass via -r)
    def _rid_for(os_id1: str) -> str | None:
        if not os_id1:
            return None
        low = str(os_id1).lower()
        resolved_arch = resolve_arch(arch)
        if low in ('osx', 'macos', 'darwin'):
            return f'osx-{resolved_arch}'
        if low in ('linux',):
            return f'linux-{resolved_arch}'
        if low in ('win', 'windows'):
            return f'win-{resolved_arch}'
        # allow full RID passthrough
        return os_id1

    rid = _rid_for(os_id)
    cmd = ["dotnet", "publish", project_csproj, "-c", config, "-o", out_dir, "--self-contained", "false"]
    if rid:
        cmd.extend(["-r", rid])
    if msbuild_properties:
        for key, value in msbuild_properties.items():
            # Quote values so dotted release tags (e.g. 2026.5.18) are not split by MSBuild.
            cmd.append(f'-p:{key}="{value}"')
    print("Running:", " ".join(cmd))
    # Capture output for diagnostics in CI, but only print on failure to avoid excessive logs
    res = subprocess.run(cmd, cwd=working_dir, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if res.returncode != 0:
        try:
            out = res.stdout.decode('utf-8', errors='replace')
            err = res.stderr.decode('utf-8', errors='replace')
            print('dotnet publish failed (stdout):')
            print(out)
            print('dotnet publish failed (stderr):')
            print(err)
        except Exception:
            print('dotnet publish failed but output decoding failed')
    else:
        print('dotnet publish succeeded')
    return res.returncode


def run_cleanup(script_path: str, target_dir: str, platform: str = None, arch: str | None = None) -> int:
    # If an external script is provided and exists, run it. Otherwise use internal cleaner.
    if script_path and os.path.exists(script_path):
        print(f"Running external cleanup script: {script_path}")
        res = subprocess.run(["python", script_path, target_dir])
        return res.returncode
    else:
        print("External cleanup script not found, using internal cleanup logic")
        return clean_publish_folder(target_dir, platform, arch)


def clean_publish_folder(release_dir=None, platform=None, arch: str | None = None):
    from pathlib import Path

    if release_dir is None:
        release_dir = Path(__file__).parent / "Release"
    else:
        release_dir = Path(release_dir)

    if not release_dir.exists():
        print(f"Release folder does not exist: {release_dir}")
        return 0

    print(f"Starting cleanup of folder: {release_dir}")

    deleted_files = 0
    deleted_folders = 0

    # 1. 删除 .pdb 文件
    for pdb_file in release_dir.rglob("*.pdb"):
        try:
            pdb_file.unlink()
            print(f"Deleted PDB file: {pdb_file.name}")
            deleted_files += 1
        except Exception as e:
            print(f"Failed to delete {pdb_file}: {e}")

    # 2. 删除调试和诊断相关的XML文件（而不是所有XML文件）
    debug_xml_patterns = [
        "*Microsoft*.xml", "*System*.xml", "*osu*.xml", "*Veldrid*.xml", "*MongoDB*.xml", "*Newtonsoft*.xml",
        "*TagLib*.xml", "*HtmlAgilityPack*.xml", "*DiscordRPC*.xml", "*FFmpeg*.xml", "*Sentry*.xml", "*Realm*.xml",
        "*NuGet*.xml"
    ]
    for pattern in debug_xml_patterns:
        for xml_file in release_dir.rglob(pattern):
            try:
                xml_file.unlink()
                print(f"Deleted documentation file: {xml_file.name}")
                deleted_files += 1
            except Exception as e:
                print(f"Failed to delete {xml_file}: {e}")

    # 清理 runtime 文件夹
    runtime_dir = release_dir / "runtimes"
    if runtime_dir.exists():
        print(f"Processing runtime folder: {runtime_dir}")
        # choose keep list based on platform if provided
        resolved_arch = resolve_arch(arch)
        if platform == 'windows':
            keep_runtimes = {f'win-{resolved_arch}', 'win-x86'}
        elif platform == 'linux':
            keep_runtimes = {f'linux-{resolved_arch}'}
        elif platform == 'macos':
            keep_runtimes = {f'osx-{resolved_arch}'}
        else:
            keep_runtimes = {f'win-{resolved_arch}', 'win-x86'}

        for runtime_folder in runtime_dir.iterdir():
            if runtime_folder.is_dir():
                runtime_name = runtime_folder.name
                if runtime_name not in keep_runtimes:
                    try:
                        shutil.rmtree(runtime_folder)
                        print(f"Deleted runtime folder: {runtime_name}")
                        deleted_folders += 1
                    except Exception as e:
                        print(f"Failed to delete runtime folder {runtime_name}: {e}")
                else:
                    print(f"Keeping runtime folder: {runtime_name}")

    print(f"\nCleanup complete!")
    print(f"Deleted files: {deleted_files}")
    print(f"Deleted folders: {deleted_folders}")
    return 0


def _compute_sha256(path: str) -> str:
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(8192), b''):
            h.update(chunk)
    return h.hexdigest()


def _snapshot_files_by_pattern(root_dir: str, patterns: tuple[str, ...]) -> dict[str, tuple[int, str]]:
    """Return a snapshot map: basename -> (size, sha256) for matched files."""
    import glob

    snapshot: dict[str, tuple[int, str]] = {}
    for pattern in patterns:
        for src in glob.glob(os.path.join(root_dir, '**', pattern), recursive=True):
            if not os.path.isfile(src):
                continue
            name = os.path.basename(src)
            try:
                snapshot[name] = (os.path.getsize(src), _compute_sha256(src))
            except Exception:
                # Best-effort snapshot; skip unreadable files.
                continue
    return snapshot


def zip_folder(src_dir: str, zip_path: str, executable_paths: set[str] | None = None):
    """Create a deterministic zip of src_dir at zip_path.

    Determinism achieved by:
    - adding files in sorted order
    - setting a fixed timestamp on all ZipInfo entries
    - using ZIP_DEFLATED consistently
    """
    if os.path.exists(zip_path):
        os.remove(zip_path)

    FIXED_DATETIME = (1980, 1, 1, 0, 0, 0)  # year >= 1980 required by zip spec
    executable_paths = {path.replace('\\', '/') for path in (executable_paths or set())}

    def _iter_files(root_dir):
        for root, dirs, files in os.walk(root_dir):
            dirs.sort()
            files.sort()
            for f in files:
                full_path = os.path.join(root, f)
                rel = os.path.relpath(full_path, root_dir)
                # normalize to forward slashes inside zip
                arc_name = rel.replace(os.path.sep, '/')
                yield full_path, arc_name

    compression = zipfile.ZIP_DEFLATED
    with zipfile.ZipFile(zip_path, 'w', compression=compression) as zf:
        for full, arcname in _iter_files(src_dir):
            zi = zipfile.ZipInfo(arcname)
            zi.date_time = FIXED_DATETIME
            mode = os.stat(full).st_mode & 0o777
            if mode == 0:
                mode = 0o644
            if arcname in executable_paths:
                mode = MACOS_EXECUTABLE_MODE
            if executable_paths:
                zi.create_system = 3
                zi.external_attr = (stat.S_IFREG | mode) << 16
            else:
                zi.external_attr = mode << 16
            with open(full, 'rb') as fh:
                data = fh.read()
            zf.writestr(zi, data, compress_type=compression)

    # print diagnostics: size and sha256
    try:
        size = os.path.getsize(zip_path)
        sha256 = _compute_sha256(zip_path)
        print(f"Created zip: {zip_path}")
        print(f"ZIP size: {size} bytes")
        print(f"ZIP SHA256: {sha256}")
    except Exception as e:
        print(f"Created zip but failed to compute diagnostics: {e}")


def _dir_has_files(path: str) -> bool:
    for _, _, files in os.walk(path):
        if files:
            return True
    return False


def _find_best_publish_candidate(search_root: str):
    # Look for likely publish outputs under bin/Release
    candidates = []
    for root, dirs, files in os.walk(search_root):
        # speed: only consider paths containing bin and Release
        lower = root.lower()
        if 'bin' in lower and 'release' in lower and files:
            candidates.append(root)
    if not candidates:
        return None

    def _size(p):
        total = 0
        for rt, ds, fs in os.walk(p):
            for f in fs:
                try:
                    total += os.path.getsize(os.path.join(rt, f))
                except Exception:
                    pass
        return total

    candidates.sort(key=_size, reverse=True)
    return candidates[0]


def _is_safe_bundle_name(name: str) -> bool:
    if not name or name in {'.', '..'}:
        return False
    allowed = set('abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-!')
    return all(ch in allowed for ch in name)


def _resolve_path_within(root_dir: str, relative_path: str) -> str:
    if not isinstance(relative_path, str):
        raise TypeError(f'Expected a relative path inside {root_dir}: {relative_path}')

    normalized_path = relative_path.replace('\\', '/')
    if os.path.isabs(normalized_path) or ntpath.isabs(normalized_path) or ntpath.splitdrive(normalized_path)[0]:
        raise ValueError(f'Expected a relative path inside {root_dir}: {relative_path}')

    root = os.path.realpath(root_dir)
    resolved_path = os.path.realpath(os.path.join(root, normalized_path.replace('/', os.path.sep)))
    try:
        common_path = os.path.commonpath((root, resolved_path))
    except ValueError as e:
        raise ValueError(f'Path is outside {root_dir}: {relative_path}') from e

    if os.path.normcase(common_path) != os.path.normcase(root):
        raise ValueError(f'Path is outside {root_dir}: {relative_path}')

    return resolved_path


def _resolve_artifacts_directory(output_root: str) -> str:
    root = os.path.realpath(output_root)
    artifacts_path = os.path.join(root, 'artifacts')
    if os.path.islink(artifacts_path):
        raise ValueError(f'Artifacts directory must not be a symlink: {artifacts_path}')
    return _resolve_path_within(root, 'artifacts')


def _remove_readonly(func, path, exc_info):
    if os.name != 'nt':
        raise exc_info[1]

    os.chmod(path, stat.S_IWRITE | stat.S_IREAD)
    func(path)


def _resolve_macos_launch_executable(app_resources: str, project_path: str) -> str | None:
    published_files = sorted(os.listdir(app_resources))
    entrypoint_bases: set[str] = set()

    for suffix in ('.runtimeconfig.json', '.deps.json'):
        for name in published_files:
            if not name.endswith(suffix):
                continue
            base = name[:-len(suffix)]
            low = base.lower()
            if low.startswith(('microsoft.', 'system.')):
                continue
            if _is_safe_bundle_name(base):
                entrypoint_bases.add(base)

    candidate_bases: list[str] = []
    project_base = os.path.splitext(os.path.basename(project_path))[0]
    if project_base and _is_safe_bundle_name(project_base):
        candidate_bases.append(project_base)

    for base in sorted(entrypoint_bases):
        if base != project_base:
            candidate_bases.append(base)

    for base in candidate_bases:
        full_path = os.path.join(app_resources, base)
        if os.path.isfile(full_path):
            return base

    return None


def _resolve_macos_runtime_major(app_resources: str, executable_name: str | None) -> int | None:
    if not executable_name or not _is_safe_bundle_name(executable_name):
        return None

    try:
        runtime_config = _resolve_path_within(app_resources, f'{executable_name}.runtimeconfig.json')
    except ValueError:
        return None
    try:
        with open(runtime_config, encoding='utf-8') as f:
            config = json.load(f)
    except (OSError, ValueError):
        return None

    if not isinstance(config, dict):
        return None
    runtime_options = config.get('runtimeOptions', {})
    if not isinstance(runtime_options, dict):
        return None

    frameworks = runtime_options.get('frameworks', [])
    framework = runtime_options.get('framework')
    if isinstance(framework, dict):
        frameworks = [framework, *frameworks]
    if not isinstance(frameworks, list):
        return None

    for framework in frameworks:
        if isinstance(framework, dict) and framework.get('name') == 'Microsoft.NETCore.App':
            version = framework.get('version')
            if not isinstance(version, str):
                continue
            major = version.split('.', 1)[0]
            if major.isdigit():
                return int(major)

    return None


def _build_macos_launcher_script(executable_name: str | None, runtime_major: int | None) -> str:
    lines = [
        '#!/bin/sh',
        'SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"',
        'CONTENTS_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"',
        'LOG_DIR="${HOME}/Library/Logs/Ez2Lazer"',
        'mkdir -p "${LOG_DIR}"',
    ]

    if runtime_major is not None:
        lines.extend([
            f'for RUNTIME_DIR in "${{HOME}}"/.dotnet/shared/Microsoft.NETCore.App/{runtime_major}.*; do',
            '  if [ -d "${RUNTIME_DIR}" ]; then',
            '    export DOTNET_ROOT="${HOME}/.dotnet"',
            '    break',
            '  fi',
            'done',
        ])

    if executable_name:
        lines.extend([
            f'TARGET="${{CONTENTS_DIR}}/Resources/{executable_name}"',
            'if [ ! -x "${TARGET}" ]; then',
            '  echo "Launcher target is not executable: ${TARGET}" >> "${LOG_DIR}/launcher.log"',
            '  exit 126',
            'fi',
            'exec "${TARGET}" "$@" >> "${LOG_DIR}/launcher.log" 2>&1',
        ])
    else:
        lines.extend([
            'echo "No safe executable launch target found in ${CONTENTS_DIR}/Resources" >> "${LOG_DIR}/launcher.log"',
            'exit 127',
        ])

    return '\n'.join(lines) + '\n'


def _create_macos_dmg(app_bundle: str, dmg_path: str, volume_name: str) -> None:
    if not _is_safe_bundle_name(volume_name) or volume_name.startswith('-'):
        raise ValueError(f'Invalid disk image volume name: {volume_name}')

    app_bundle = os.path.abspath(app_bundle)
    dmg_path = os.path.abspath(dmg_path)
    with tempfile.TemporaryDirectory(prefix='ez2lazer-dmg-') as staging_dir:
        staged_bundle = os.path.join(staging_dir, os.path.basename(app_bundle))
        shutil.copytree(app_bundle, staged_bundle, symlinks=True)
        os.symlink('/Applications', os.path.join(staging_dir, 'Applications'))

        result = subprocess.run(
            [
                'hdiutil', 'create',
                '-volname', volume_name,
                '-srcfolder', staging_dir,
                '-ov', '-format', 'UDZO',
                dmg_path,
            ],
            capture_output=True,
            check=False,
            text=True,
        )
        if result.returncode != 0:
            raise RuntimeError(f'hdiutil create failed: {result.stderr.strip()}')
        if result.stdout.strip():
            print(result.stdout.strip())


def velopack_framework_for(runtime: str) -> str | None:
    """Velopack bootstrap frameworks for framework-dependent publishes (Windows only)."""
    mapping = {
        'win-x64': 'net11.0-x64-desktop',
        'win-arm64': 'net11.0-arm64-desktop',
    }
    return mapping.get(runtime)


def velopack_channel_for(target_platform: str, arch_name: str) -> str:
    if target_platform == 'windows':
        return 'win'
    if target_platform == 'linux':
        return 'linux'
    return f'osx-{arch_name}'


def resolve_main_exe(release_dir: str, target_platform: str) -> str:
    if target_platform == 'windows':
        return 'Ez2osu!.exe'

    for candidate in ('Ez2osu!', 'osu.Desktop'):
        path = os.path.join(release_dir, candidate)
        if os.path.isfile(path):
            return candidate

    return 'Ez2osu!'


def velopack_pack(
        release_dir: str,
        pack_version: str,
        target_platform: str,
        arch_name: str,
        artifacts_dir: str,
        workdir: str,
        project_csproj: str,
) -> int:
    if not os.path.isdir(release_dir):
        print(f'Velopack: release directory missing ({release_dir}), skipping')
        return 1

    runtime_by_platform = {
        'windows': f'win-{arch_name}',
        'linux': f'linux-{arch_name}',
        'macos': f'osx-{arch_name}',
    }
    runtime = runtime_by_platform.get(target_platform)
    if runtime is None:
        print(f'Velopack: unsupported platform {target_platform}')
        return 1

    main_exe = resolve_main_exe(release_dir, target_platform)
    channel = velopack_channel_for(target_platform, arch_name)
    vpk_tool_dir = os.path.join(workdir, '.vpk-tools')
    os.makedirs(vpk_tool_dir, exist_ok=True)
    vpk_exe = os.path.join(vpk_tool_dir, 'vpk.exe' if os.name == 'nt' else 'vpk')

    install_cmd = [
        'dotnet', 'tool', 'install', 'vpk',
        f'--version', VELOPACK_TOOL_VERSION,
        '--tool-path', vpk_tool_dir,
    ]
    print('Running:', ' '.join(install_cmd))
    subprocess.run(install_cmd, check=False)

    if not os.path.isfile(vpk_exe):
        print(f'Velopack: vpk CLI not found at {vpk_exe}')
        return 1

    vpk_out = os.path.join(artifacts_dir, f'velopack_{target_platform}_{arch_name}')
    os.makedirs(vpk_out, exist_ok=True)

    download_cmd = [
        vpk_exe, 'download', 'github',
        '--repoUrl', VELOPACK_GITHUB_REPO_URL,
        '--outputDir', vpk_out,
        '--channel', channel,
    ]
    github_token = os.environ.get('GITHUB_TOKEN')
    if github_token:
        download_cmd.extend(['--token', github_token])
    else:
        print(
            'Velopack: GITHUB_TOKEN is not set; previous release download may be rate-limited and delta generation may be skipped')

    print('Running:', ' '.join(download_cmd))
    download_res = subprocess.run(download_cmd, cwd=workdir)
    if download_res.returncode != 0:
        print('Velopack: download previous release failed (continuing for first release)')

    icon_path = os.path.join(os.path.dirname(project_csproj), 'lazer.ico')
    pack_cmd = [
        vpk_exe, 'pack',
        '--packId', VELOPACK_PACK_ID,
        '--packVersion', pack_version,
        '--packDir', release_dir,
        '--mainExe', main_exe,
        '--packTitle', 'Ez2Lazer',
        '--outputDir', vpk_out,
        '--runtime', runtime,
        '--channel', channel,
    ]
    # Windows: skip redundant Portable.zip (manual zip already provided).
    if target_platform == 'windows':
        pack_cmd.append('--noPortable')
        splash_image = os.path.join(
            os.path.dirname(os.path.dirname(os.path.abspath(project_csproj))),
            'assets', 'installer', 'ez2lazer-installer-splash.png',
        )
        if not os.path.isfile(splash_image):
            print(f'Velopack: installer splash image missing ({splash_image})')
            return 1
        pack_cmd.extend(['--splashImage', splash_image])
        pack_cmd.extend(['--splashProgressColor', '#FF4FA3'])
    # Linux: must produce AppImage (portable); --noPortable breaks vpk pack.
    # macOS: skip unsigned .pkg installer (often fails on CI); portable + nupkg is enough.
    elif target_platform == 'macos':
        pack_cmd.extend(['--noInst', '--bundleId', MACOS_BUNDLE_ID])

    bootstrap_framework = velopack_framework_for(runtime)
    if bootstrap_framework:
        pack_cmd.extend(['--framework', bootstrap_framework])
    if target_platform == 'windows' and os.path.isfile(icon_path):
        pack_cmd.extend(['--icon', icon_path])

    output_patterns = ('*.nupkg', 'RELEASES', 'releases*.json', 'assets*.json', '*-Setup.exe', '*.AppImage')
    before_pack_snapshot = _snapshot_files_by_pattern(vpk_out, output_patterns)

    print('Running:', ' '.join(pack_cmd))
    pack_res = subprocess.run(pack_cmd, cwd=workdir, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if pack_res.returncode != 0:
        try:
            print('Velopack pack failed (stdout):')
            print(pack_res.stdout.decode('utf-8', errors='replace'))
            print('Velopack pack failed (stderr):')
            print(pack_res.stderr.decode('utf-8', errors='replace'))
        except Exception:
            pass
        print('Velopack: pack failed with code', pack_res.returncode)
        return pack_res.returncode

    # Flatten only files generated/updated by this pack invocation.
    # This prevents previously downloaded release assets from polluting a new GitHub release.
    import glob
    copied_full = []
    copied_delta = []
    copied_manifest = []
    for pattern in output_patterns:
        for src in glob.glob(os.path.join(vpk_out, '**', pattern), recursive=True):
            if not os.path.isfile(src):
                continue

            name = os.path.basename(src)
            try:
                current_signature = (os.path.getsize(src), _compute_sha256(src))
            except Exception:
                print('Velopack: skipped unreadable file', src)
                continue

            # Keep only files that are new or changed after packing.
            if before_pack_snapshot.get(name) == current_signature:
                continue

            dest = os.path.join(artifacts_dir, os.path.basename(src))
            shutil.copy2(src, dest)
            print('Velopack: copied', dest)
            lower = os.path.basename(dest).lower()
            if lower.endswith('.nupkg'):
                if '-delta.' in lower or '-delta-' in lower:
                    copied_delta.append(dest)
                elif '-full.' in lower or '-full-' in lower:
                    copied_full.append(dest)
            elif lower == 'releases' or lower.endswith('.json'):
                copied_manifest.append(dest)

    print(
        f'Velopack: copied {len(copied_full)} full package(s), {len(copied_delta)} delta package(s), {len(copied_manifest)} manifest file(s)')
    if copied_full and not copied_delta:
        print(
            'Velopack: warning: no delta package generated. This is expected for a first release, or when previous assets cannot be downloaded for the same pack id/channel/runtime.')

    print('Velopack: pack succeeded')
    return 0


def main():
    parser = argparse.ArgumentParser(description="Publish and package Ez2Lazer builds.")
    # Prefer the GITHUB_WORKSPACE env when present (CI), otherwise use the script directory
    script_dir = os.path.dirname(os.path.abspath(__file__))
    gh_workspace = os.environ.get('GITHUB_WORKSPACE', script_dir)
    parser.add_argument('--project', default=os.path.join(gh_workspace, 'osu.Desktop', 'osu.Desktop.csproj'))
    parser.add_argument('--workdir', default=gh_workspace)
    parser.add_argument('--cleanup-release', default=None)
    parser.add_argument('--cleanup-debug', default=None)
    parser.add_argument('--outroot', default=gh_workspace)
    # Note: no local-only root option to keep publish.py CI-friendly
    parser.add_argument('--zip-only', action='store_true',
                        help='Only create zip files locally and do not attempt any remote operations')
    parser.add_argument('--no-zip', action='store_true', help='Do not create zip files')
    parser.add_argument('--release-only', action='store_true', default=True,
                        help='Only publish the release package and skip debug output')
    parser.add_argument('--appimage', action='store_true', help='Build AppImage for linux from release output')
    parser.add_argument('--os', default=None, help='OS identifier forwarded to dotnet publish')
    parser.add_argument('--platform', default=None, help='Platform to include in package name')
    parser.add_argument('--tag', default=None,
                        help='Release tag for asset names and versioning (for example: YYYY.MDD.0)')
    parser.add_argument('--arch', default=None, choices=['x64', 'arm64'],
                        help='Target CPU architecture for publish and Velopack')
    parser.add_argument('--official-build', action='store_true',
                        help='Mark build as official Ez2Lazer release (enables versioning + Velopack)')
    parser.add_argument('--release-version', default=None,
                        help='MSBuild ReleaseVersion (numeric dotted version only, for example: YYYY.MDD.0); defaults to --tag')
    parser.add_argument('--pack-version', default=None, help='Velopack pack version; defaults to {tag}-ez2lazer')
    parser.add_argument('--no-velopack', action='store_true', help='Skip Velopack packaging even for official builds')
    parser.add_argument('--ready-to-run', dest='ready_to_run', action='store_true', default=None,
                        help='Force ReadyToRun on (only valid for windows/x64)')
    parser.add_argument('--no-ready-to-run', dest='ready_to_run', action='store_false', default=None,
                        help='Force ReadyToRun off')
    parser.add_argument('--deps-path', default=None, help='Path to folder containing dependency DLLs to include')
    parser.add_argument('--deps-pattern', default='*.dll', help='Glob pattern for dependency files to copy')
    parser.add_argument('--deps-source', choices=['local', 'github', 'none'], default='local',
                        help='Where to get dependency DLLs')
    parser.add_argument('--deps-github-repo', default='SK-la/ez2lazer-framework',
                        help='GitHub repo (owner/repo) to clone when --deps-source=github')
    parser.add_argument('--deps-github-branch', default='master',
                        help='Branch or ref to checkout when cloning deps github repo')
    parser.add_argument('--deps-github-project', default='osu.Framework/osu.Framework.csproj',
                        help='Path to csproj inside cloned deps repo to build')
    parser.add_argument('--resources-github-repo', default='SK-la/ez2lazer-resources',
                        help='GitHub repo for resources to clone')
    parser.add_argument('--resources-github-path', default='osu.Game.Resources/Resources',
                        help='Path inside resources repo to copy')
    parser.add_argument('--resources-path', default=None, help='Local path to resources to include in package')
    args = parser.parse_args()

    # Interactive prompt when script run with no arguments (help is handled by argparse)
    if len(sys.argv) == 1:
        print("No arguments provided. Enter target platform (windows/linux/macos).")
        print("Press Enter to use this host platform. This will perform a Release-only build.")
        try:
            user_in = input("Platform: ").strip()
        except EOFError:
            user_in = ''
        if user_in:
            args.platform = user_in
        else:
            args.platform = None
        # interactive invocation should default to release-only
        args.release_only = True

    def _parse_owner_repo_from_url(url: str) -> tuple[str, str] | None:
        # expect forms like https://github.com/owner/repo or git@github.com:owner/repo.git
        try:
            if url.startswith('https://') or url.startswith('http://'):
                parts = url.rstrip('/').split('/')
                owner = parts[-2]
                repo = parts[-1]
                if repo.endswith('.git'):
                    repo = repo[:-4]
                return owner, repo
            if url.startswith('git@'):
                # git@github.com:owner/repo.git
                path = url.split(':', 1)[1]
                owner, repo = path.split('/')
                if repo.endswith('.git'):
                    repo = repo[:-4]
                return owner, repo
        except Exception:
            pass
        return None

    def _github_tag_exists(owner: str, repo: str, tag: str) -> bool:
        # Query GitHub Releases API for an exact tag. Requires GITHUB_TOKEN for higher rate limits
        import urllib.request
        api = f'https://api.github.com/repos/{owner}/{repo}/releases/tags/{tag}'
        req = urllib.request.Request(api, headers={
            'Accept': 'application/vnd.github.v3+json'
        })
        token = os.environ.get('GITHUB_TOKEN')
        if token:
            req.add_header('Authorization', f'token {token}')
        try:
            with urllib.request.urlopen(req, timeout=10) as resp:
                # 200 means tag exists as a release
                return resp.getcode() == 200
        except urllib.error.HTTPError as er:
            if er.code == 404:
                return False
            # on other errors, conservatively assume not found so we can continue with local checks
            return False
        except Exception:
            return False

    # def _git_tag_exists_local(tag: str) -> bool:
    #     try:
    #         res = subprocess.run(['git', 'tag', '--list', tag], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, check=False)
    #         out = res.stdout.decode('utf-8', errors='replace').strip()
    #         return out == tag
    #     except Exception:
    #         return False

    def resolve_tag(proposed: str | None) -> str:
        # If user provided a tag, use it verbatim.
        if proposed:
            return proposed

        # Start with date based tag
        now = datetime.utcnow()
        year = now.year
        month = now.month
        day = now.day
        patch = 0
        base_inner = f"{year}.{month}{day:02d}"

        # determine owner/repo for remote checks
        owner_repo = None
        # prefer GITHUB_REPOSITORY env if present
        gh_repo_env = os.environ.get('GITHUB_REPOSITORY')
        if gh_repo_env and '/' in gh_repo_env:
            owner_repo = tuple(gh_repo_env.split('/', 1))
        else:
            owner_repo = _parse_owner_repo_from_url(VELOPACK_GITHUB_REPO_URL)

        while True:
            candidate1 = f"{base_inner}.{patch}"
            exists = False
            # 1) check GitHub releases when we know owner/repo and token may be available
            if owner_repo:
                try:
                    exists = _github_tag_exists(owner_repo[0], owner_repo[1], candidate1)
                except Exception:
                    exists = False
            # # 2) fallback to local git tags
            # if not exists:
            #     try:
            #         exists = _git_tag_exists_local(candidate)
            #     except Exception:
            #         exists = False

            if not exists:
                print(f"No --tag provided; selected tag {candidate1}")
                return candidate1

            # tag exists, increment patch and try again
            patch += 1

    # Resolve tag before using it in artifact names.
    args.tag = resolve_tag(args.tag)
    if not re.fullmatch(r'\d+\.\d+\.\d+', args.tag or ''):
        print(f"Invalid tag '{args.tag}'. Tags must be a 3-part numeric version like '2026.522.0'.")
        print("If you need a different pack version, pass --pack-version explicitly (e.g. '2026.522.0-ez2lazer').")
        sys.exit(2)

    tag_suffix = f"_{args.tag}"
    arch_name = resolve_arch(args.arch)

    msbuild_properties = None
    if args.official_build:
        release_version = args.release_version or args.tag
        # Require strict 3-part numeric version for ReleaseVersion (e.g. 2026.522.0)
        if not re.fullmatch(r'\d+\.\d+\.\d+', release_version):
            print(f"Invalid release version '{release_version}'.")
            print(
                'For --official-build, --release-version (or --tag when --release-version is omitted) must be a 3-part numeric version, e.g. 2026.518.0')
            sys.exit(2)

        msbuild_properties = {
            'OfficialEz2Build': 'true',
            'ReleaseVersion': release_version,
        }
        print(f'Official build: ReleaseVersion={release_version}')
        print(f'  AssemblyVersion will be: {release_version}')
        print(f'  InformationalVersion will be: {release_version}-ez2lazer')

    pack_version = args.pack_version or f'{args.tag}-ez2lazer'

    # Velopack expects a 3-part SemVer core (major.minor.patch) with optional prerelease.
    def _is_semver3_with_prerelease(v: str) -> bool:
        return re.fullmatch(r"\d+\.\d+\.\d+(?:-[0-9A-Za-z-.]+)?", v) is not None

    if not _is_semver3_with_prerelease(pack_version):
        print(
            f"--packVersion contains an invalid package version '{pack_version}', it must be a 3-part SemVer2 compliant version string (e.g. 2026.522.0-ez2lazer).")
        sys.exit(2)

    # determine host platform canonical name
    host_raw = platform.system().lower()
    if host_raw.startswith('win'):
        host_platform = 'windows'
    elif host_raw.startswith('darwin'):
        host_platform = 'macos'
    else:
        host_platform = 'linux' if 'linux' in host_raw else host_raw

    # infer platform: priority CLI --platform, --os, then script filename, otherwise host
    explicit = False
    if args.platform:
        target_platform = args.platform
        explicit = True
    elif args.os:
        target_platform = args.os
        explicit = True
    else:
        # When invoked with command-line arguments, ignore filename shortcut
        # (wrapper behavior). Only apply filename-based default when no args.
        if len(sys.argv) > 1:
            target_platform = host_platform
        else:
            name = os.path.basename(__file__).lower()
            if 'linux' in name:
                target_platform = 'linux'
            elif 'mac' in name or 'osx' in name or 'darwin' in name:
                target_platform = 'macos'
            elif 'win' in name:
                target_platform = 'windows'
            else:
                target_platform = host_platform

    if not re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9._!-]*', target_platform):
        print(f"Invalid platform '{target_platform}'. Platform names must be a safe path component.")
        sys.exit(2)

    # If platform was inferred from filename and doesn't match host, skip to avoid accidental runs
    if not explicit and target_platform != host_platform:
        print(
            f"Inferred platform '{target_platform}' from filename but current host is '{host_platform}'; skipping publish to avoid accidental cross-platform build.")
        sys.exit(0)

    # ReadyToRun 只在 Windows x64 生效（osu.Desktop.csproj 里按 win RID 前缀默认打开）。
    # macOS / Linux / arm64 一律显式关闭：crossgen2 的 runtime pack 与 Velopack 差分体积都还没验证过。
    if args.ready_to_run is None:
        ready_to_run = target_platform == 'windows' and arch_name == 'x64'
    else:
        ready_to_run = args.ready_to_run

    if ready_to_run and not (target_platform == 'windows' and arch_name == 'x64'):
        print(
            f'WARNING: ReadyToRun requested for {target_platform}/{arch_name}; only windows/x64 is validated. Disabling.')
        ready_to_run = False

    msbuild_properties = msbuild_properties or {}
    msbuild_properties['PublishReadyToRun'] = 'true' if ready_to_run else 'false'
    print(f'PublishReadyToRun={ready_to_run} (platform={target_platform} arch={arch_name})')

    # fixed folder names
    # Place all outputs under <outroot>/artifacts for a unified layout across platforms
    base_out = os.path.realpath(args.outroot)
    artifacts_dir = _resolve_artifacts_directory(base_out)
    try:
        os.makedirs(artifacts_dir, exist_ok=True)
    except PermissionError:
        fallback = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'artifacts')
        print(f"Permission denied creating {artifacts_dir}, falling back to {fallback}")
        artifacts_dir = _resolve_artifacts_directory(os.path.dirname(os.path.abspath(__file__)))
        os.makedirs(artifacts_dir, exist_ok=True)

    # Use the target platform (not host) for artifact folder and asset naming
    release_dir = os.path.join(artifacts_dir, f'Ez2Lazer_release_{target_platform}_{arch_name}')
    debug_dir = os.path.join(artifacts_dir, f'Ez2Lazer_debug_{target_platform}_{arch_name}')

    # remove existing folders to ensure deterministic output
    for d in (release_dir, debug_dir):
        if os.path.exists(d):
            print(f"Removing existing directory: {d}")
            shutil.rmtree(d)

    # publish
    print('Publishing Release...')
    rc = run_publish(args.project, args.workdir, 'Release', release_dir, target_platform, arch=arch_name,
                     msbuild_properties=msbuild_properties)
    if rc != 0:
        print('Release publish failed with code', rc)
    else:
        print('Release publish succeeded')
        # optional cleanup (pass target platform so we don't remove required runtimes)
        run_cleanup(args.cleanup_release, release_dir, target_platform, arch_name)
        # cleanup done; removed verbose release_dir listing to reduce log noise

    if not args.release_only:
        print('Publishing Debug...')
        rc2 = run_publish(args.project, args.workdir, 'Debug', debug_dir, target_platform)
        if rc2 != 0:
            print('Debug publish failed with code', rc2)
        else:
            print('Debug publish succeeded')
            run_cleanup(args.cleanup_debug, debug_dir, target_platform, arch_name)

    # Use asset names that match workflow-normalized names when tag present
    release_zip = os.path.join(artifacts_dir, f"Ez2Lazer_release_{target_platform}_{arch_name}{tag_suffix}.zip")
    release_dmg = os.path.join(artifacts_dir, f"Ez2Lazer_release_{target_platform}_{arch_name}{tag_suffix}.dmg")
    debug_zip = os.path.join(artifacts_dir, f"Ez2Lazer_debug_{target_platform}_{arch_name}{tag_suffix}.zip")

    if not args.no_zip:
        if os.path.exists(release_dir):
            # handle deps source
            temp_dirs = []
            try:
                if args.deps_source == 'local':
                    deps_src_path = args.deps_path
                elif args.deps_source == 'github':
                    # clone deps repo and build; try to auto-detect csproj if path not exact
                    import tempfile
                    deps_owner, deps_repo = args.deps_github_repo.split('/')
                    tmp = tempfile.mkdtemp(prefix='deps-')
                    temp_dirs.append(tmp)
                    print(f"Cloning {args.deps_github_repo}@{args.deps_github_branch} into {tmp}")
                    res = subprocess.run(["git", "clone", "--depth", "1", "--branch", args.deps_github_branch,
                                          f"https://github.com/{args.deps_github_repo}.git", tmp])
                    if res.returncode != 0:
                        raise RuntimeError('git clone failed')

                    # Candidate project path if provided
                    candidate = os.path.join(tmp, *args.deps_github_project.split('/'))
                    proj_to_build = None
                    if os.path.exists(candidate):
                        proj_to_build = candidate
                    else:
                        # search for csproj files and prefer ones with osu.Framework in name or path
                        csproj_matches = []
                        for root, dirs, files in os.walk(tmp):
                            for f in files:
                                if f.endswith('.csproj'):
                                    csproj_matches.append(os.path.join(root, f))
                        if csproj_matches:
                            preferred = None
                            for p in csproj_matches:
                                if 'osu.Framework' in os.path.basename(p) or 'osu.Framework' in p:
                                    preferred = p
                                    break
                            proj_to_build = preferred or csproj_matches[0]

                    if proj_to_build:
                        print('Building dependency project', proj_to_build)
                        bres = subprocess.run(["dotnet", "build", proj_to_build, "-c", "Release", "-f", "net11.0"])
                        if bres.returncode != 0:
                            raise RuntimeError('dotnet build of deps failed')
                        deps_src_path = os.path.join(os.path.dirname(proj_to_build), 'bin', 'Release', 'net11.0')
                        if not os.path.exists(deps_src_path):
                            # sometimes the project is in a subfolder; search upwards
                            parent = os.path.dirname(proj_to_build)
                            found = False
                            for _ in range(4):
                                candidate_bin = os.path.join(parent, 'bin', 'Release', 'net11.0')
                                if os.path.exists(candidate_bin):
                                    deps_src_path = candidate_bin
                                    found = True
                                    break
                                parent = os.path.dirname(parent)
                            if not found:
                                print('Warning: could not find built outputs in expected locations')
                    else:
                        print('Project path not found in cloned repo, attempting to find bin folder...')
                        deps_src_path = os.path.join(tmp, 'bin', 'Release', 'net11.0')
                else:
                    deps_src_path = None

                # If resources repo requested when using github, try clone and copy resources
                if args.deps_source == 'github' and args.resources_github_repo:
                    import tempfile
                    tmpres = tempfile.mkdtemp(prefix='res-')
                    temp_dirs.append(tmpres)
                    print(f"Cloning resources {args.resources_github_repo}@{args.deps_github_branch} into {tmpres}")
                    subprocess.run(["git", "clone", "--depth", "1", "--branch", args.deps_github_branch,
                                    f"https://github.com/{args.resources_github_repo}.git", tmpres])
                    srcres = _resolve_path_within(tmpres, args.resources_github_path)
                    if os.path.exists(srcres):
                        destres = os.path.join(release_dir, 'Resources')
                        shutil.rmtree(destres, ignore_errors=True)
                        shutil.copytree(srcres, destres)
                        print(f"Copied resources to {destres}")

                # copy dependency DLLs from deps_src_path if available
                if deps_src_path and os.path.exists(deps_src_path):
                    import glob
                    print(f"Copying dependency files from {deps_src_path} to release folder")
                    for f in glob.glob(os.path.join(deps_src_path, args.deps_pattern)):
                        try:
                            shutil.copy(f, release_dir)
                            print('Copied', f)
                        except Exception as e:
                            print('Copy failed', f, e)
                # copy resources from explicit resources path if provided
                if args.resources_path and os.path.exists(args.resources_path):
                    srcres = args.resources_path
                    destres = os.path.join(release_dir, 'Resources')
                    try:
                        shutil.rmtree(destres, ignore_errors=True)
                        shutil.copytree(srcres, destres)
                        print(f"Copied resources to {destres}")
                    except Exception as e:
                        print('Resource copy failed', e)
                else:
                    print('No dependency source path available, skipping deps copy')
            finally:
                # cleanup temp dirs
                for d in temp_dirs:
                    try:
                        shutil.rmtree(d)
                    except Exception:
                        pass
            # For macOS, create a minimal .app bundle containing the published files,
            # then zip the .app so Releases contain a mac-friendly bundle.
            macos_bundle_created = False
            if str(target_platform).lower().startswith('mac') or 'osx' in str(target_platform).lower():
                try:
                    print('Building .app bundle from release output')
                    app_name = 'Ez2Lazer'
                    app_root = os.path.join(artifacts_dir, f'{app_name}')
                    artifacts_root = os.path.realpath(artifacts_dir)
                    unresolved_bundle = os.path.join(app_root, f'{app_name}.app')
                    if os.path.islink(app_root) or os.path.islink(unresolved_bundle):
                        raise RuntimeError(f'App bundle path must not be a symlink: {unresolved_bundle}')

                    app_bundle = os.path.realpath(unresolved_bundle)
                    try:
                        bundle_common_path = os.path.commonpath((artifacts_root, app_bundle))
                    except ValueError as e:
                        raise RuntimeError(f'App bundle path is outside artifacts directory: {app_bundle}') from e
                    if (
                            os.path.normcase(bundle_common_path) != os.path.normcase(artifacts_root)
                            or os.path.normcase(app_bundle) == os.path.normcase(artifacts_root)
                    ):
                        raise RuntimeError(f'App bundle path is outside artifacts directory: {app_bundle}')

                    # Clean existing
                    if os.path.exists(app_bundle):
                        shutil.rmtree(app_bundle, onerror=_remove_readonly)
                    contents = os.path.join(app_bundle, 'Contents')
                    macos_dir = os.path.join(contents, 'MacOS')
                    resources_dir = os.path.join(contents, 'Resources')
                    os.makedirs(macos_dir, exist_ok=True)
                    os.makedirs(resources_dir, exist_ok=True)

                    # copy published files into Resources
                    for item in os.listdir(release_dir):
                        s = os.path.join(release_dir, item)
                        d = os.path.join(resources_dir, item)
                        if os.path.isdir(s):
                            shutil.copytree(s, d, dirs_exist_ok=True)
                        else:
                            shutil.copy2(s, d)

                    launch_executable = _resolve_macos_launch_executable(resources_dir, args.project)
                    runtime_major = _resolve_macos_runtime_major(resources_dir, launch_executable)

                    launcher_exec = os.path.realpath(os.path.join(macos_dir, app_name))
                    try:
                        launcher_common_path = os.path.commonpath((app_bundle, launcher_exec))
                    except ValueError as e:
                        raise RuntimeError(f'Launcher path is outside app bundle: {launcher_exec}') from e
                    if os.path.normcase(launcher_common_path) != os.path.normcase(app_bundle):
                        raise RuntimeError(f'Launcher path is outside app bundle: {launcher_exec}')

                    with open(launcher_exec, 'w', encoding='utf-8') as f:
                        f.write(_build_macos_launcher_script(launch_executable, runtime_major))

                    os.chmod(launcher_exec, MACOS_EXECUTABLE_MODE)
                    bundle_executable_name = app_name

                    # minimal Info.plist
                    info_path = os.path.join(contents, 'Info.plist')
                    plist = f"""<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>CFBundleDevelopmentRegion</key>
	<string>English</string>
	<key>CFBundleExecutable</key>
	<string>Ez2Lazer</string>
	<key>CFBundleName</key>
	<string>Ez2osu!</string>
	<key>CFBundleGetInfoString</key>
	<string>ez2osu</string>
	<key>CFBundleIconFile</key>
	<string>osu!</string>
	<key>CFBundleIconName</key>
	<string>osu!</string>
	<key>CFBundleIdentifier</key>
	<string>com.skla.ez2osu</string>
	<key>CFBundleInfoDictionaryVersion</key>
	<string>0.0</string>
	<key>CFBundlePackageType</key>
	<string>APPL</string>
	<key>CFBundleShortVersionString</key>
	<string>lazer</string>
	<key>CFBundleSignature</key>
	<string>????</string>
	<key>CFBundleVersion</key>
	<string>0.0</string>
	<key>NSHighResolutionCapable</key>
	<true/>
	<key>LSHasLocalizedDisplayName</key>
	<true/>
	<key>LSMinimumSystemVersion</key>
	<string>10.7.0</string>
	<key>NSPrincipalClass</key>
	<string>CStubApplication</string>
	<key>CFBundleURLTypes</key>
	<array>
		<dict>
			<key>CFBundleURLName</key>
			<string>Supported protocols</string>
			<key>CFBundleURLSchemes</key>
			<array>
				<string>osu</string>
			</array>
		</dict>
	</array>
	<key>CFBundleDocumentTypes</key>
	<array>
		<dict>
			<key>CFBundleTypeName</key>
			<string>osu! beatmap archive</string>
			<key>LSHandlerRank</key>
			<string>Default</string>
			<key>CFBundleTypeExtensions</key>
			<array>
				<string>osz</string>
				<string>olz</string>
			</array>
			<key>CFBundleTypeMIMETypes</key>
			<array>
				<string>application/x-osu-beatmap-archive</string>
			</array>
			<key>LSTypeIsPackage</key>
			<false/>
		</dict>
		<dict>
			<key>CFBundleTypeName</key>
			<string>osu! skin archive</string>
			<key>LSHandlerRank</key>
			<string>Default</string>
			<key>CFBundleTypeExtensions</key>
			<array>
				<string>osk</string>
			</array>
			<key>CFBundleTypeMIMETypes</key>
			<array>
				<string>application/x-osu-skin-archive</string>
			</array>
			<key>LSTypeIsPackage</key>
			<false/>
		</dict>
		<dict>
			<key>CFBundleTypeName</key>
			<string>osu! replay</string>
			<key>LSHandlerRank</key>
			<string>Default</string>
			<key>CFBundleTypeExtensions</key>
			<array>
				<string>osr</string>
			</array>
			<key>CFBundleTypeMIMETypes</key>
			<array>
				<string>application/x-osu-replay</string>
			</array>
			<key>LSTypeIsPackage</key>
			<false/>
		</dict>
	</array>
</dict>
</plist>"""
                    with open(info_path, 'w', encoding='utf-8') as f:
                        f.write(plist)

                    # zip the .app bundle
                    print('Zipping .app ->', release_zip)
                    executable_paths = {f'{app_name}.app/Contents/MacOS/{app_name}'}
                    if launch_executable:
                        if (
                                launch_executable in {'.', '..'}
                                or not re.fullmatch(r'[A-Za-z0-9._!-]+', launch_executable)
                        ):
                            raise RuntimeError(f'Unsafe macOS apphost name: {launch_executable}')
                        executable_paths.add(f'{app_name}.app/Contents/Resources/{launch_executable}')
                    zip_folder(app_root, release_zip, executable_paths)
                    macos_bundle_created = True
                except Exception as e:
                    print('Failed to package macOS .app bundle:', e)
                    print('Falling back to zipping release folder')
                    # If release_dir missing or empty, try to find publish outputs elsewhere and copy them
                    if not os.path.exists(release_dir) or not _dir_has_files(release_dir):
                        print('Release folder missing or empty, attempting to find publish outputs...')
                        candidate = _find_best_publish_candidate(args.workdir)
                        if candidate:
                            try:
                                print('Found candidate publish output:', candidate)
                                shutil.copytree(candidate, release_dir, dirs_exist_ok=True)
                                print('Copied publish output to', release_dir)
                            except Exception as e:
                                print('Failed to copy candidate publish output:', e)
                        else:
                            print('No publish candidate found; skipping zip')

                    if os.path.exists(release_dir) and _dir_has_files(release_dir):
                        print('Zipping release ->', release_zip)
                        zip_folder(release_dir, release_zip)
                    else:
                        print('Release folder still missing or empty after fallback; skipping zip')

                if macos_bundle_created and sys.platform == 'darwin':
                    print('Building macOS disk image ->', release_dmg)
                    _create_macos_dmg(app_bundle, release_dmg, app_name)
                elif macos_bundle_created:
                    print('Skipping macOS disk image creation: hdiutil requires a macOS host')
            else:
                print('Zipping release ->', release_zip)
                zip_folder(release_dir, release_zip)
            # Optionally build AppImage (Linux)
            if args.appimage and (
                    str(target_platform).lower().startswith('linux') or 'linux' in str(target_platform).lower()):
                try:
                    print('Building AppImage from', release_dir)
                    appdir = os.path.join(base_out, 'AppDir')
                    shutil.rmtree(appdir, ignore_errors=True)
                    os.makedirs(os.path.join(appdir, 'usr', 'bin'), exist_ok=True)
                    os.makedirs(os.path.join(appdir, 'usr', 'share', 'applications'), exist_ok=True)
                    os.makedirs(os.path.join(appdir, 'usr', 'share', 'icons', 'hicolor', '256x256', 'apps'),
                                exist_ok=True)

                    # copy published files into AppDir/usr/bin
                    for item in os.listdir(release_dir):
                        s = os.path.join(release_dir, item)
                        d = os.path.join(appdir, 'usr', 'bin', item)
                        if os.path.isdir(s):
                            shutil.copytree(s, d, dirs_exist_ok=True)
                        else:
                            shutil.copy2(s, d)

                    # AppRun
                    linux_main_exe = resolve_main_exe(release_dir, 'linux')
                    apprun_path = os.path.join(appdir, 'AppRun')
                    with open(apprun_path, 'w', encoding='utf-8') as f:
                        f.write('#!/bin/sh\n')
                        f.write('HERE="$(dirname "$(readlink -f "$0")")"\n')
                        f.write(f'exec "$HERE"/usr/bin/{linux_main_exe} "$@"\n')
                    try:
                        os.chmod(apprun_path, 0o755)
                    except Exception:
                        pass

                    # desktop file
                    desktop_path = os.path.join(appdir, 'usr', 'share', 'applications', 'ez2lazer.desktop')
                    with open(desktop_path, 'w', encoding='utf-8') as f:
                        f.write('[Desktop Entry]\n')
                        f.write('Type=Application\n')
                        f.write('Name=Ez2Lazer\n')
                        f.write(f'Exec={linux_main_exe} %u\n')
                        f.write('Icon=ez2lazer\n')
                        f.write('Categories=Game;\n')
                        f.write('Terminal=false\n')

                    # copy icon if available
                    icon_src = None
                    if args.resources_path and os.path.exists(
                            os.path.join(args.resources_path, 'Icons', 'ez2lazer-256.png')):
                        icon_src = os.path.join(args.resources_path, 'Icons', 'ez2lazer-256.png')
                    else:
                        candidate = os.path.join(os.path.dirname(__file__), 'resources', 'Icons', 'ez2lazer-256.png')
                        if os.path.exists(candidate):
                            icon_src = candidate
                    if icon_src:
                        shutil.copy2(icon_src,
                                     os.path.join(appdir, 'usr', 'share', 'icons', 'hicolor', '256x256', 'apps',
                                                  'ez2lazer.png'))

                    # download appimagetool
                    import urllib.request
                    tool = os.path.join(base_out, 'appimagetool-x86_64.AppImage')
                    uri = 'https://github.com/AppImage/AppImageKit/releases/download/continuous/appimagetool-x86_64.AppImage'
                    try:
                        print('Downloading appimagetool...')
                        urllib.request.urlretrieve(uri, tool)
                    except Exception:
                        print('urllib failed, trying curl...')
                        rc = subprocess.run(['curl', '-L', uri, '-o', tool])
                        if rc.returncode != 0:
                            print('Failed to download appimagetool')
                            raise
                    try:
                        os.chmod(tool, 0o755)
                    except Exception:
                        pass

                    # run appimagetool
                    # Run appimagetool and capture output for diagnostics
                    appimage_env = os.environ.copy()
                    appimage_env.setdefault('ARCH', 'aarch64' if arch_name == 'arm64' else 'x86_64')
                    appimage_env.setdefault('APPIMAGE_EXTRACT_AND_RUN', '1')
                    rc_tool = subprocess.run([tool, appdir], cwd=base_out, stdout=subprocess.PIPE,
                                             stderr=subprocess.PIPE, env=appimage_env)
                    if rc_tool.returncode != 0:
                        try:
                            out = rc_tool.stdout.decode('utf-8', errors='replace')
                            err = rc_tool.stderr.decode('utf-8', errors='replace')
                            print('appimagetool failed (stdout):')
                            print(out)
                            print('appimagetool failed (stderr):')
                            print(err)
                        except Exception:
                            print('appimagetool failed but output decoding failed')
                        print('appimagetool failed', rc_tool.returncode)
                    else:
                        # find generated AppImage
                        import glob
                        matches = glob.glob(os.path.join(base_out, '*.AppImage'))
                        # Exclude the downloaded appimagetool itself from results
                        try:
                            tool_name = os.path.basename(tool)
                            matches = [m for m in matches if os.path.basename(m) != tool_name]
                        except Exception:
                            pass
                        if matches:
                            matches.sort(key=os.path.getmtime, reverse=True)
                            gen = matches[0]
                            artifacts_dir = os.path.join(base_out, 'artifacts')
                            os.makedirs(artifacts_dir, exist_ok=True)
                            dest = os.path.join(artifacts_dir, f'Ez2Lazer_release_linux_{arch_name}.AppImage')
                            shutil.copy2(gen, dest)
                            print('Created AppImage at', dest)
                        else:
                            print('No AppImage generated (only appimagetool found or generation failed)')
                        # cleanup downloaded tool so CI doesn't mistake it for the generated AppImage
                        try:
                            if os.path.exists(tool):
                                os.remove(tool)
                        except Exception:
                            pass
                except Exception as e:
                    print('AppImage build failed:', e)
        else:
            print('Release folder missing, skipping zip')

        if not args.release_only and os.path.exists(debug_dir):
            # for debug, repeat similar deps copy if deps_source is local
            if args.deps_source == 'local' and args.deps_path and os.path.exists(args.deps_path):
                import glob
                print(f"Copying dependency files from {args.deps_path} to debug folder")
                for f in glob.glob(os.path.join(args.deps_path, args.deps_pattern)):
                    try:
                        shutil.copy(f, debug_dir)
                        print('Copied', f)
                    except Exception as e:
                        print('Copy failed', f, e)
            print('Zipping debug ->', debug_zip)
            zip_folder(debug_dir, debug_zip)
        else:
            print('Debug folder missing, skipping zip')

    if args.official_build and not args.no_velopack and os.path.exists(release_dir):
        velopack_rc = velopack_pack(
            release_dir,
            pack_version,
            target_platform,
            arch_name,
            artifacts_dir,
            args.workdir,
            args.project,
        )
        if velopack_rc != 0:
            print('Velopack packaging failed')
            sys.exit(velopack_rc)

    print('Done.')


if __name__ == '__main__':
    main()
