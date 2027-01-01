#!/usr/bin/env python3
import html
import json
import os
import re
import subprocess
import sys
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urlsplit

ROOT = Path(__file__).resolve().parents[1]
WORK = Path(os.environ.get("RUNNER_TEMP", "/tmp")) / "resharper-ci"
REPORTS = WORK / "reports"
STATE = WORK / "changes.json"
DESKTOP = "osu.Desktop.slnf"


def escape(value, prop=False):
    text = str(value).replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")
    if prop:
        text = text.replace(":", "%3A").replace(",", "%2C")
    return text


def annotate(level, message, file=None, line=None, column=None):
    props = []
    if file:
        props.append("file=" + escape(file, True))
        props.append("line=" + str(max(1, line or 1)))
        if column:
            props.append("col=" + str(max(1, column)))
    prefix = (" " + ",".join(props)) if props else ""
    print(f"::{level}{prefix}::{escape(message)}", flush=True)


def summary(text):
    path = os.environ.get("GITHUB_STEP_SUMMARY")
    if path:
        with open(path, "a", encoding="utf-8") as stream:
            stream.write(text + "\n")


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT).decode("utf-8", "surrogateescape")


def run(args):
    print("+ " + " ".join(args), flush=True)
    subprocess.run(args, cwd=ROOT, check=True)


def changed_files():
    manual = os.environ.get("INPUT_FILES", "").strip()
    if os.environ.get("GITHUB_EVENT_NAME") == "workflow_dispatch" and manual:
        files = []
        for line in manual.splitlines():
            name = line.strip().replace("\\", "/")
            if not name:
                continue
            path = (ROOT / name).resolve()
            if PurePosixPath(name).is_absolute() or not path.is_relative_to(ROOT.resolve()):
                raise ValueError(f"File must be inside the repository: {name}")
            relative = path.relative_to(ROOT.resolve()).as_posix()
            if not relative.endswith(".cs") or not path.is_file():
                raise ValueError(f"Not an existing C# file: {name}")
            files.append(relative)
        return sorted(set(files))

    if os.environ.get("GITHUB_EVENT_NAME") == "pull_request":
        ref = os.environ["BASE_SHA"]
    else:
        branch = os.environ.get("INPUT_BASE", "").strip() or os.environ["DEFAULT_BRANCH"]
        ref = f"refs/remotes/origin/{branch}"
    base = git("rev-parse", "--verify", "--end-of-options", ref + "^{commit}").strip()

    output = git("diff", "--name-only", "--diff-filter=ACMR", "-z", f"{base}...HEAD", "--")
    return sorted({name for name in output.split("\0") if name.endswith(".cs") and (ROOT / name).is_file()})


def group_files(files):
    desktop = json.loads((ROOT / DESKTOP).read_text(encoding="utf-8-sig"))["solution"]["projects"]
    desktop_projects = {p.replace("\\", "/") for p in desktop}
    projects = git("ls-files", "-z", "--", "*.csproj").split("\0")
    projects = sorted((p for p in projects if p), key=lambda p: len(PurePosixPath(p).parts), reverse=True)
    groups = {}
    skipped = []

    for name in files:
        if any(c in name for c in ";*?"):
            raise ValueError(f"File name cannot be expressed as an exact InspectCode filter: {name}")
        project = next((p for p in projects if name.startswith(PurePosixPath(p).parent.as_posix() + "/")), None)
        if project in desktop_projects:
            target = DESKTOP
        elif project:
            content = (ROOT / project).read_text(encoding="utf-8-sig")
            frameworks = re.findall(r"<TargetFrameworks?(?:\s[^>]*)?>([^<]+)</TargetFrameworks?>", content)
            values = [v.strip() for group in frameworks for v in group.split(";") if v.strip()]
            if values and all(re.search(r"-(android|ios)(\d|$)", v) for v in values):
                skipped.append(name)
                continue
            target = project
            if name.startswith("Templates/"):
                parent = PurePosixPath(name).parent
                while parent.as_posix() not in (".", "Templates"):
                    solutions = sorted((ROOT / parent).glob("*.sln"))
                    if len(solutions) == 1:
                        target = solutions[0].relative_to(ROOT).as_posix()
                        break
                    parent = parent.parent
        else:
            skipped.append(name)
            continue
        groups.setdefault(target, []).append(name)
    return groups, skipped


def changes():
    WORK.mkdir(parents=True, exist_ok=True)
    REPORTS.mkdir(parents=True, exist_ok=True)
    groups, skipped = group_files(changed_files())
    STATE.write_text(json.dumps(groups, indent=2), encoding="utf-8")

    count = sum(len(files) for files in groups.values())
    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as stream:
            stream.write(f"inspect={'true' if count else 'false'}\n")

    for target, files in groups.items():
        print(f"{target}: {len(files)} changed C# file(s)")
        for name in files:
            print("  " + name)
    if skipped:
        for name in skipped:
            annotate("warning", "C# file is outside the projects supported by this Linux inspection job; it was not inspected.", name)
        summary("### C# files not inspected\n\n" + "\n".join(f"- {html.escape(name)}" for name in skipped))
    if not count:
        message = "No supported changed C# files to inspect."
        print(message)
        summary("## ReSharper inspection\n\n" + message)


def load_groups():
    return json.loads(STATE.read_text(encoding="utf-8"))


def build():
    targets = [DESKTOP]
    targets.extend(target for target in load_groups() if target != DESKTOP)
    for target in targets:
        run(["dotnet", "restore", target])
        run(["dotnet", "build", target, "-c", "Debug", "--no-restore", "-warnaserror", "--verbosity", "minimal"])


def batches(files, limit=30000):
    batch = []
    size = 0
    for name in files:
        length = len(name.encode("utf-8")) + 1
        if batch and size + length > limit:
            yield batch
            batch, size = [], 0
        batch.append(name)
        size += length
    if batch:
        yield batch


def absolute_uri(uri, base):
    if uri.startswith("file://"):
        return unquote(urlsplit(uri).path)
    decoded = unquote(uri)
    if decoded.startswith("/"):
        return decoded
    return os.path.join(base, decoded)


def normalize(run_data, location):
    physical = location.get("physicalLocation", {})
    artifact = physical.get("artifactLocation", {})
    artifacts = run_data.get("artifacts", [])
    if "uri" not in artifact and "index" in artifact:
        index = artifact["index"]
        if 0 <= index < len(artifacts):
            artifact = artifacts[index].get("location", {})
    uri = artifact.get("uri")
    if not uri:
        return None

    bases = run_data.get("originalUriBaseIds", {})

    def base_path(key, seen):
        if not key or key not in bases or key in seen:
            return str(ROOT)
        base = bases[key]
        parent = base_path(base.get("uriBaseId"), seen | {key})
        return absolute_uri(base.get("uri", ""), parent)

    path = Path(os.path.normpath(absolute_uri(uri, base_path(artifact.get("uriBaseId"), set()))))
    return path.relative_to(ROOT).as_posix() if path.is_relative_to(ROOT) else None


def parse_report(path, allowed):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    runs = data.get("runs")
    if not isinstance(runs, list) or not runs:
        raise ValueError(f"Invalid InspectCode SARIF report: {path.name}")
    findings = []
    for run_data in runs:
        for invocation in run_data.get("invocations", []):
            if invocation.get("executionSuccessful") is False:
                raise ValueError(f"InspectCode reported an unsuccessful analysis: {path.name}")
        results = run_data.get("results")
        if not isinstance(results, list):
            raise ValueError(f"InspectCode SARIF report has no results list: {path.name}")

        driver = run_data.get("tool", {}).get("driver", {})
        rules = driver.get("rules", [])
        for result in results:
            locations = result.get("locations", [])
            if not locations:
                continue
            name = normalize(run_data, locations[0])
            if name not in allowed:
                continue
            rule = result.get("ruleId", "Unknown")
            index = result.get("ruleIndex")
            rule_data = rules[index] if isinstance(index, int) and 0 <= index < len(rules) else next(
                (r for r in rules if r.get("id") == rule), {}
            )
            level = (result.get("level") or rule_data.get("defaultConfiguration", {}).get("level") or "warning").lower()
            if level not in ("error", "warning"):
                if level in ("note", "none", "info", "hint", "suggestion"):
                    continue
                level = "warning"
            region = locations[0].get("physicalLocation", {}).get("region", {})
            message = result.get("message", {}).get("text", "")
            findings.append((name, region.get("startLine", 1), region.get("startColumn", 1), level, rule, message))
    return findings


def md(value):
    return html.escape(str(value)).replace("|", "&#124;").replace("\r", " ").replace("\n", " ")


def inspect():
    groups = load_groups()
    findings = set()
    failures = []
    report_index = 0
    jb = os.environ.get("JB", "jb")

    for target, files in groups.items():
        target_dir = (ROOT / target).parent
        for batch in batches(files):
            report = REPORTS / f"report-{report_index}.sarif.json"
            report_index += 1
            report.unlink(missing_ok=True)
            includes = [Path(os.path.relpath(ROOT / name, target_dir)).as_posix() for name in batch]
            cache = os.environ.get("RESHARPER_CACHE", str(WORK / "cache"))
            command = [
                jb, "inspectcode", target,
                "--no-build",
                "--include=" + ";".join(includes),
                "--severity=WARNING",
                "--format=Sarif",
                "--output=" + str(report),
                "--caches-home=" + cache,
                "--no-updates",
                "--verbosity=WARN",
            ]
            print(f"Inspecting {len(batch)} C# file(s) in {target}", flush=True)
            try:
                result = subprocess.run(command, cwd=ROOT)
                if result.returncode != 0:
                    failures.append(f"InspectCode exited with code {result.returncode} for {target}.")
                if not report.is_file():
                    raise ValueError(f"InspectCode did not produce a report for {target}.")
                findings.update(parse_report(report, set(batch)))
            except (OSError, ValueError, KeyError, TypeError) as error:
                failures.append(str(error))

    ordered = sorted(findings, key=lambda f: (f[3] != "error", f[0], f[1], f[2], f[4]))
    counts = {"error": 0, "warning": 0}
    for name, line, column, level, rule, message in ordered:
        counts[level] += 1
        text = f"[{rule}] {message}"
        if counts[level] <= 10:
            annotate(level, text, name, line, column)
        else:
            print(f"{name.replace(chr(10), ' ')}:{line}:{column}: {level}: {text.replace(chr(10), ' ')}")

    for failure in failures:
        annotate("error", failure)

    count = sum(len(files) for files in groups.values())
    lines = [
        "## ReSharper inspection", "",
        f"Inspected **{count}** changed C# file(s): **{counts['error']}** error(s), **{counts['warning']}** warning(s).", "",
    ]
    if ordered:
        lines += ["| Severity | File | Line | Rule | Message |", "| --- | --- | ---: | --- | --- |"]
        for name, line, column, level, rule, message in ordered[:200]:
            lines.append(f"| {level} | {md(name)} | {line} | {md(rule)} | {md(message)} |")
        if len(ordered) > 200:
            lines += ["", f"{len(ordered) - 200} additional issue(s) are available in the uploaded reports."]
    for failure in failures:
        lines += ["", "**Analysis failure:** " + md(failure)]
    summary("\n".join(lines))
    print(f"ReSharper: {counts['error']} error(s), {counts['warning']} warning(s).", flush=True)
    return 1 if counts["error"] or failures else 0


def main():
    try:
        action = sys.argv[1]
        if action == "changes":
            changes()
        elif action == "build":
            build()
        elif action == "inspect":
            return inspect()
        else:
            raise ValueError(f"Unknown action: {action}")
    except Exception as error:
        annotate("error", str(error))
        summary("## ReSharper inspection failed\n\n" + md(error))
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
