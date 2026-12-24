// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using osu.Framework.Extensions;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Localization;
using osu.Game.IO;
using osu.Game.IO.Archives;
using osu.Game.Skinning;
using osu.Game.Utils;

namespace osu.Game.EzOsuGame
{
    /// <summary>
    /// 外部传统皮肤的目录约定：<c>EzResources/LegacySkin/&lt;文件夹&gt;</c>。
    /// 文件夹名存在 <see cref="SkinInfo.Hash"/>，稳定 ID 存在 <c>skininfo.json</c>。上游没有对应存储，所以只放在这里。
    /// </summary>
    public static class EzLegacySkinFolders
    {
        private const string meta_filename = "skininfo.json";
        private const string identity_index_filename = ".skin-id-index.json";
        private const string identity_index_temporary_extension = ".tmp";

        private const string migration_marker = ".migrated";
        private const int max_folder_name_length = 120;
        private static readonly Lock scan_lock = new Lock();
        private static readonly StringComparer folder_name_comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        public static readonly Encoding UTF8_NO_BOM = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static string StripUtf8Bom(string text) =>
            text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;

        private static readonly string legacy_instantiation = typeof(LegacySkin).GetInvariantInstantiationInfo();

        public static string? RootDirectory { get; private set; }

        public static bool IsMigrationFinished
        {
            get
            {
                try
                {
                    return RootDirectory != null && File.Exists(Path.Combine(RootDirectory, migration_marker));
                }
                catch (Exception e)
                {
                    Logger.Error(e, "无法确认传统皮肤是否已经迁移。");
                    return false;
                }
            }
        }

        public static void BindRoot(Storage storage)
        {
            try
            {
                RootDirectory = storage.GetFullPath(EzModifyPath.LEGACY_SKIN_PATH);
                Directory.CreateDirectory(RootDirectory);
            }
            catch (Exception e)
            {
                Logger.Error(e, $"无法创建 {EzModifyPath.LEGACY_SKIN_PATH}。");
            }
        }

        public static bool TryGetDirectory(SkinInfo skin, out string directory)
        {
            directory = string.Empty;

            try
            {
                if (RootDirectory == null || string.IsNullOrEmpty(skin.Hash))
                    return false;

                string candidate = Path.Combine(RootDirectory, skin.Hash);

                if (!Directory.Exists(candidate))
                    return false;

                directory = candidate;
                return true;
            }
            catch (Exception e)
            {
                Logger.Error(e, "读取传统皮肤目录失败。");
                return false;
            }
        }

        internal static string GetDisplayName(SkinInfo skin)
        {
            if (!TryGetDirectory(skin, out string directory))
                return skin.ToString();

            return $"{Path.GetFileName(directory)} / {skin}";
        }

        public static bool AnyFolders()
        {
            try
            {
                if (RootDirectory == null || !Directory.Exists(RootDirectory))
                    return false;

                return Directory.EnumerateDirectories(RootDirectory).Any();
            }
            catch (Exception e)
            {
                Logger.Error(e, "无法枚举传统皮肤目录。");
                return false;
            }
        }

        public static List<SkinInfo> Scan() => Scan(RootDirectory);

        internal static List<SkinInfo> Scan(string? rootDirectory)
        {
            lock (scan_lock)
            {
                var skins = new List<SkinInfo>();

                if (rootDirectory == null)
                    return skins;

                IEnumerable<string> directories;

                try
                {
                    if (!Directory.Exists(rootDirectory))
                        return skins;

                    directories = Directory.EnumerateDirectories(rootDirectory)
                                           .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                                           .ThenBy(d => Path.GetFileName(d), StringComparer.Ordinal)
                                           .ToArray();
                }
                catch (Exception e)
                {
                    Logger.Error(e, "无法枚举传统皮肤目录。");
                    return skins;
                }

                var folders = new List<(string Directory, string Name, Guid? MetadataId, SkinInfo Skin)>();

                foreach (string directory in directories)
                {
                    string folderName = Path.GetFileName(directory);

                    if (string.IsNullOrEmpty(folderName) || folderName[0] == '.' || folderName.EndsWith(".deleting", StringComparison.OrdinalIgnoreCase))
                        continue;

                    try
                    {
                        FolderMeta? metadata = readMeta(directory);
                        folders.Add((directory, folderName, metadata?.ID is Guid id && id != Guid.Empty ? id : null, createInfo(folderName, directory, metadata)));
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e, $"跳过无法读取的传统皮肤文件夹「{folderName}」。");
                    }
                }

                Dictionary<string, Guid> existingIndex = readIdentityIndex(rootDirectory);
                var nextIndex = new Dictionary<string, Guid>(folder_name_comparer);
                var usedIds = new HashSet<Guid>();

                foreach (var folder in folders)
                {
                    if (!existingIndex.TryGetValue(folder.Name, out Guid registeredId)
                        || registeredId == Guid.Empty
                        || folder.MetadataId.HasValue && folder.MetadataId.Value != registeredId
                        || !usedIds.Add(registeredId))
                        continue;

                    setFolderId(folder.Directory, folder.Skin, registeredId);
                    nextIndex[folder.Name] = registeredId;
                }

                foreach (var duplicateGroup in folders.Where(f => !nextIndex.ContainsKey(f.Name)).GroupBy(f => f.Skin.ID))
                {
                    var candidates = duplicateGroup.OrderBy(f => f.Skin.ID == idForFolder(f.Name) ? 0 : 1)
                                                   .ThenBy(f => getDirectoryCreationTimeUtc(f.Directory))
                                                   .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                                                   .ThenBy(f => f.Name, StringComparer.Ordinal)
                                                   .ToArray();

                    bool canKeepExistingId = !usedIds.Contains(duplicateGroup.Key);

                    foreach (var folder in candidates)
                    {
                        Guid id = canKeepExistingId ? duplicateGroup.Key : createUniqueId(usedIds);
                        canKeepExistingId = false;
                        usedIds.Add(id);
                        setFolderId(folder.Directory, folder.Skin, id);
                        nextIndex[folder.Name] = id;
                    }
                }

                writeIdentityIndex(rootDirectory, nextIndex);
                skins.AddRange(folders.Select(f => f.Skin));

                return skins;
            }
        }

        public static IEnumerable<string> ImageFileNames(string directory)
        {
            var names = new List<string>();

            try
            {
                foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                {
                    string relative = Path.GetRelativePath(directory, path).Replace('\\', '/');

                    if (SupportedExtensions.IMAGE_EXTENSIONS.Contains(Path.GetExtension(relative).ToLowerInvariant()))
                        names.Add(relative);
                }
            }
            catch (Exception e)
            {
                Logger.Error(e, $"无法列出传统皮肤图片：{directory}");
            }

            return names;
        }

        private static readonly string[] hashable_file_extensions = { ".ini", ".json" };

        public static string? ComputeContentHash(string directory)
        {
            var hashable = new MemoryStream();

            foreach (string relative in Directory.EnumerateFiles(directory, "*.*", SearchOption.AllDirectories)
                                                 .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
                                                 .Where(f => !string.Equals(f, meta_filename, StringComparison.OrdinalIgnoreCase))
                                                 .Where(f => hashable_file_extensions.Any(ext => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                                                 .Order(StringComparer.Ordinal))
            {
                using var stream = File.OpenRead(Path.Combine(directory, relative));
                stream.CopyTo(hashable);
            }

            if (hashable.Length > 0)
                return hashable.ComputeSHA2Hash();

            return null;
        }

        public static bool TryFindDuplicateImport(string? contentHash, string importFastHash, string newDirectory, out SkinInfo existing)
        {
            existing = null!;

            if (RootDirectory == null)
                return false;

            foreach (SkinInfo skin in Scan())
            {
                if (!TryGetDirectory(skin, out string directory) || string.Equals(directory, newDirectory, StringComparison.OrdinalIgnoreCase))
                    continue;

                FolderMeta? meta = readMeta(directory);

                bool hashMatches;

                if (!string.IsNullOrEmpty(contentHash))
                {
                    hashMatches = string.Equals(meta?.ContentHash, contentHash, StringComparison.Ordinal)
                                  || string.Equals(ComputeContentHash(directory), contentHash, StringComparison.Ordinal);
                }
                else
                    hashMatches = string.Equals(meta?.ImportFastHash, importFastHash, StringComparison.Ordinal);

                if (!hashMatches)
                    continue;

                if (!dataFilesMatch(directory, newDirectory))
                    continue;

                existing = createInfo(skin.Hash, directory);
                return true;
            }

            return false;
        }

        public static bool TryDeleteFolder(SkinInfo skin)
        {
            if (!TryGetDirectory(skin, out string directory))
                return false;

            try
            {
                Directory.Delete(directory, true);
                return true;
            }
            catch (Exception e)
            {
                Logger.Error(e, $"无法删除重复的传统皮肤导入目录「{skin.Hash}」。");
                return false;
            }
        }

        public static void PersistImportMetadata(string directory, SkinInfo skin, string? contentHash, string importFastHash)
        {
            FolderMeta meta = readMeta(directory) ?? new FolderMeta { ID = skin.ID };
            meta.ID = skin.ID;
            meta.Name = skin.Name;
            meta.Creator = skin.Creator;
            meta.ContentHash = contentHash ?? string.Empty;
            meta.ImportFastHash = importFastHash;
            meta.InstantiationInfo = string.IsNullOrEmpty(skin.InstantiationInfo) ? ReadInstantiationInfo(directory) : skin.InstantiationInfo;
            writeMeta(directory, meta);
        }

        public static string ReadInstantiationInfo(string directory)
        {
            string path = Path.Combine(directory, meta_filename);

            if (!File.Exists(path))
                return legacy_instantiation;

            try
            {
                string json = File.ReadAllText(path);

                var deserialisedSkin = JsonConvert.DeserializeObject<SkinInfo>(json);

                if (!string.IsNullOrEmpty(deserialisedSkin?.InstantiationInfo))
                    return deserialisedSkin.InstantiationInfo;

                var meta = JsonConvert.DeserializeObject<FolderMeta>(json);

                if (!string.IsNullOrEmpty(meta?.InstantiationInfo))
                    return meta.InstantiationInfo;
            }
            catch (Exception e)
            {
                Logger.Log($"无法从 {path} 读取 InstantiationInfo：{e.Message}", LoggingTarget.Database, LogLevel.Error);
            }

            return legacy_instantiation;
        }

        public static void CopyToExternalEditMount(string sourceDirectory, string mountedPath)
        {
            Directory.CreateDirectory(mountedPath);

            foreach (string file in Directory.EnumerateFiles(sourceDirectory, "*.*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');

                if (string.Equals(relative, meta_filename, StringComparison.OrdinalIgnoreCase))
                    continue;

                string destination = Path.Combine(mountedPath, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }
        }

        public static void SyncFromExternalEditMount(string mountedPath, string destinationDirectory)
        {
            Directory.CreateDirectory(destinationDirectory);

            var mountedFiles = Directory.EnumerateFiles(mountedPath, "*", SearchOption.AllDirectories)
                                        .Select(file => Path.GetRelativePath(mountedPath, file).Replace('\\', '/'))
                                        .Where(relative => !string.Equals(relative, meta_filename, StringComparison.OrdinalIgnoreCase))
                                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (string file in Directory.EnumerateFiles(destinationDirectory, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(destinationDirectory, file).Replace('\\', '/');

                if (!string.Equals(relative, meta_filename, StringComparison.OrdinalIgnoreCase) && !mountedFiles.Contains(relative))
                    File.Delete(file);
            }

            foreach (string file in Directory.EnumerateFiles(mountedPath, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(mountedPath, file).Replace('\\', '/');

                if (string.Equals(relative, meta_filename, StringComparison.OrdinalIgnoreCase))
                    continue;

                string destination = Path.Combine(destinationDirectory, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }

            (string iniName, string iniCreator) = readIni(destinationDirectory);
            FolderMeta? meta = readMeta(destinationDirectory);

            if (meta == null)
                return;

            if (!string.IsNullOrEmpty(iniName))
                meta.Name = iniName;

            if (!string.IsNullOrEmpty(iniCreator))
                meta.Creator = iniCreator;

            writeMeta(destinationDirectory, meta);
        }

        public static bool TryFindById(Guid id, out SkinInfo skinInfo)
        {
            skinInfo = null!;

            string? directory = findDirectoryById(id);

            if (directory == null)
                return false;

            string folderName = Path.GetFileName(directory);

            if (string.IsNullOrEmpty(folderName))
                return false;

            skinInfo = createInfo(folderName, directory);
            return true;
        }

        public static SkinInfo ImportArchive(Storage storage, ArchiveReader archive, IEnumerable<(string original, string shortened)> files)
        {
            BindRoot(storage);

            if (RootDirectory == null)
                throw new IOException($"无法创建 {EzModifyPath.LEGACY_SKIN_PATH}。");

            string folderName = nextFolderName(GetSafeFolderName(Path.GetFileNameWithoutExtension(archive.Name ?? "skin")));
            string directory = Path.Combine(RootDirectory, folderName);
            Directory.CreateDirectory(directory);

            try
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var renames = new List<(string from, string to)>();

                foreach ((string original, string shortened) in files)
                {
                    if (FilesystemSanityCheckHelpers.IncursPathTraversalRisk(shortened))
                        throw new InvalidOperationException($@"Filename ""{original}"" is not allowed.");

                    tryWriteRelativeFile(directory, folderName, shortened, used, renames, destination =>
                    {
                        using Stream input = archive.GetStream(original);
                        using FileStream output = File.Create(destination);
                        input.CopyTo(output);
                    });
                }

                rewriteRenamedReferences(directory, renames);
            }
            catch
            {
                Directory.Delete(directory, true);
                throw;
            }

            if (!File.Exists(Path.Combine(directory, meta_filename)))
                writeMeta(directory, new FolderMeta { ID = Guid.NewGuid() });

            return createInfo(folderName, directory);
        }

        public static bool Save(Skin skin, string directory)
        {
            bool changed = false;
            SkinInfo info = skin.SkinInfo.Value;
            FolderMeta meta = readMeta(directory) ?? new FolderMeta { ID = info.ID };
            meta.ID = info.ID == Guid.Empty ? meta.ID : info.ID;
            meta.Name = info.Name;
            meta.Creator = info.Creator;
            meta.InstantiationInfo = string.IsNullOrEmpty(info.InstantiationInfo) ? meta.InstantiationInfo : info.InstantiationInfo;
            changed |= writeMeta(directory, meta);

            foreach (var layout in skin.LayoutInfos)
                changed |= writeIfDifferent(Path.Combine(directory, $"{layout.Key}.json"), JsonConvert.SerializeObject(layout.Value, Formatting.Indented));

            return changed;
        }

        public static void WriteSkinIni(Skin skin, string directory)
        {
            string path = Path.Combine(directory, "skin.ini");

            using var stream = new MemoryStream();
            using (var writer = new StreamWriter(stream, UTF8_NO_BOM, 1024, leaveOpen: true))
                new LegacySkinEncoder(skin).Encode(writer);

            writeIfDifferent(path, UTF8_NO_BOM.GetString(stream.ToArray()));
        }

        public static string? Rename(SkinInfo info, string newName, IStorageResourceProvider resources)
        {
            if (!TryGetDirectory(info, out string directory))
                return null;

            string updatedName = string.IsNullOrWhiteSpace(newName) ? info.Name : newName.Trim();
            var skin = new LegacySkin(info, resources, new StorageBackedResourceStore(new NativeStorage(directory)));

            try
            {
                skin.Configuration.SkinInfo.Name = updatedName;
                skin.Configuration.SkinInfo.Creator = info.Creator;
                WriteSkinIni(skin, directory);
            }
            finally
            {
                skin.Dispose();
            }

            FolderMeta meta = readMeta(directory) ?? new FolderMeta { ID = info.ID };
            meta.ID = info.ID;
            meta.Name = updatedName;
            meta.Creator = info.Creator;
            meta.InstantiationInfo = string.IsNullOrEmpty(info.InstantiationInfo) ? meta.InstantiationInfo : info.InstantiationInfo;
            writeMeta(directory, meta);

            string renamed = nextFolderName(GetSafeFolderName(updatedName), info.Hash);

            if (!string.Equals(renamed, info.Hash, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Directory.Move(directory, Path.Combine(RootDirectory!, renamed));
                }
                catch (Exception e)
                {
                    Logger.Error(e, $"无法重命名传统皮肤文件夹「{info.Hash}」。");
                    return info.Hash;
                }
            }

            return renamed;
        }

        public static void Delete(SkinInfo info)
        {
            try
            {
                if (!TryGetDirectory(info, out string directory))
                    return;

                string temporary = directory + ".deleting";

                if (Directory.Exists(temporary))
                    Directory.Delete(temporary, true);

                Directory.Move(directory, temporary);
                Directory.Delete(temporary, true);
            }
            catch (Exception e)
            {
                Logger.Error(e, $"无法删除传统皮肤「{info.Name}」。");
            }
        }

        /// <summary>
        /// 复制传统皮肤到目录。<paramref name="report"/> 在调用线程上回调，参数是已处理数、总数、当前名称。
        /// 返回 false 表示被取消或有失败，下次启动会重试。
        /// </summary>
        public static bool Migrate(RealmAccess realm, Storage storage, Action<int, int, string>? report = null, Func<bool>? cancelled = null)
        {
            try
            {
                BindRoot(storage);

                if (RootDirectory == null)
                    return false;

                if (IsMigrationFinished)
                    return true;

                string filesRoot = storage.GetFullPath("files");
                List<MigrationSource> sources = realm.Run(collectSources);
                var succeeded = new List<Guid>();
                int failed = 0;
                bool stopped = false;

                for (int i = 0; i < sources.Count; i++)
                {
                    if (cancelled?.Invoke() == true)
                    {
                        stopped = true;
                        break;
                    }

                    MigrationSource source = sources[i];
                    report?.Invoke(i, sources.Count, source.Name);

                    try
                    {
                        migrateOne(source, filesRoot);
                        succeeded.Add(source.ID);
                    }
                    catch (Exception e)
                    {
                        failed++;
                        Logger.Error(e, $"未能把传统皮肤「{source.Name}」迁到 {EzModifyPath.LEGACY_SKIN_PATH}。");
                    }
                }

                report?.Invoke(sources.Count, sources.Count, string.Empty);
                markMigrated(realm, succeeded, writeMarker: !stopped && failed == 0);
                return !stopped && failed == 0;
            }
            catch (Exception e)
            {
                Logger.Error(e, "传统皮肤迁移中断。下次启动会重试。");
                return false;
            }
        }

        private static void markMigrated(RealmAccess realm, List<Guid> succeeded, bool writeMarker)
        {
            if (succeeded.Count > 0)
            {
                realm.Write(r =>
                {
                    foreach (Guid id in succeeded)
                    {
                        SkinInfo? row = r.Find<SkinInfo>(id);

                        row?.DeletePending = true;
                    }
                });
            }

            if (!writeMarker || RootDirectory == null)
                return;

            File.WriteAllText(Path.Combine(RootDirectory, migration_marker), "1");
        }

        private static List<MigrationSource> collectSources(Realms.Realm realm)
        {
            var sources = new List<MigrationSource>();

            foreach (SkinInfo skin in realm.All<SkinInfo>().Where(s => !s.Protected && !s.DeletePending))
            {
                if (!isMigratable(skin))
                    continue;

                try
                {
                    var files = new List<(string Filename, string StoragePath)>();

                    foreach (var file in skin.Files)
                    {
                        if (string.IsNullOrEmpty(file.Filename))
                            continue;

                        files.Add((file.Filename, file.File.GetStoragePath()));
                    }

                    sources.Add(new MigrationSource(skin.ID, skin.Name, skin.Creator, files));
                }
                catch (Exception e)
                {
                    Logger.Error(e, $"跳过无法读取的传统皮肤「{skin.Name}」。");
                }
            }

            return sources;
        }

        private static void migrateOne(MigrationSource source, string filesRoot)
        {
            if (findDirectoryById(source.ID) != null)
                return;

            string folderName = nextFolderName(GetSafeFolderName(string.IsNullOrWhiteSpace(source.Name) ? "skin" : source.Name));
            string directory = Path.Combine(RootDirectory!, folderName);
            Directory.CreateDirectory(directory);

            try
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var renames = new List<(string from, string to)>();

                foreach ((string filename, string storagePath) in source.Files)
                {
                    if (FilesystemSanityCheckHelpers.IncursPathTraversalRisk(filename))
                        throw new InvalidOperationException($@"Filename ""{filename}"" is not allowed.");

                    string sourcePath = Path.Combine(filesRoot, storagePath);
                    tryWriteRelativeFile(directory, folderName, filename, used, renames, destination => File.Copy(sourcePath, destination, true));
                }

                rewriteRenamedReferences(directory, renames);

                writeMeta(directory, new FolderMeta
                {
                    ID = source.ID,
                    Name = source.Name,
                    Creator = source.Creator,
                });
            }
            catch
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);

                throw;
            }
        }

        private static bool isMigratable(SkinInfo skin) =>
            string.IsNullOrEmpty(skin.InstantiationInfo) || skin.InstantiationInfo == legacy_instantiation;

        private static void promoteLayoutLayersIfPresent(string directory)
        {
            string nested = Path.Combine(directory, "layout-layers");

            if (!Directory.Exists(nested))
                return;

            try
            {
                foreach (string source in Directory.EnumerateFiles(nested, "*.json"))
                {
                    string fileName = Path.GetFileName(source);
                    string destination = Path.Combine(directory, fileName);

                    if (File.Exists(destination))
                        continue;

                    File.Move(source, destination);
                }
            }
            catch (Exception e)
            {
                Logger.Error(e, $"无法把 layout-layers 中的布局 JSON 提升到皮肤根目录：{directory}");
            }
        }

        private static SkinInfo createInfo(string folderName, string directory)
            => createInfo(folderName, directory, readMeta(directory));

        private static SkinInfo createInfo(string folderName, string directory, FolderMeta? meta)
        {
            promoteLayoutLayersIfPresent(directory);

            (string iniName, string iniCreator) = readIni(directory);

            return new SkinInfo
            {
                ID = meta?.ID is Guid id && id != Guid.Empty ? id : idForFolder(folderName),
                Name = firstNonEmpty(iniName, meta?.Name, folderName),
                Creator = firstNonEmpty(iniCreator, meta?.Creator),
                Hash = folderName,
                Protected = false,
                InstantiationInfo = ReadInstantiationInfo(directory),
            };
        }

        private static (string name, string creator) readIni(string directory)
        {
            string path = Path.Combine(directory, "skin.ini");

            if (!File.Exists(path))
                return (string.Empty, string.Empty);

            try
            {
                using var stream = File.OpenRead(path);
                var configuration = new LegacySkinDecoder().Decode(new LineBufferedReader(stream));
                return (configuration.SkinInfo.Name, configuration.SkinInfo.Creator);
            }
            catch (Exception e)
            {
                Logger.Log($"无法读取 {path}：{e.Message}", LoggingTarget.Database, LogLevel.Error);
                return (string.Empty, string.Empty);
            }
        }

        private static string? findDirectoryById(Guid id)
        {
            if (RootDirectory == null || !Directory.Exists(RootDirectory))
                return null;

            foreach (string directory in Directory.EnumerateDirectories(RootDirectory))
            {
                if (readMeta(directory)?.ID == id)
                    return directory;
            }

            return null;
        }

        private static string nextFolderName(string desired, string? keep = null)
        {
            if (isFree(desired, keep))
                return desired;

            for (int i = 2;; i++)
            {
                string candidate = $"{desired} ({i})";

                if (isFree(candidate, keep))
                    return candidate;
            }
        }

        private static bool isFree(string folderName, string? keep) =>
            string.Equals(folderName, keep, StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(Path.Combine(RootDirectory!, folderName));

        private static readonly HashSet<string> reserved_names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        private const string invalid_file_name_chars = "<>:\"/\\|?*";

        private static void tryWriteRelativeFile(string directory, string skinName, string relativeName, HashSet<string> used, List<(string from, string to)> renames, Action<string> write)
        {
            string normalized = normalizeRelative(relativeName);

            if (string.Equals(normalized, "skin.ini", StringComparison.OrdinalIgnoreCase))
                normalized = "skin.ini";

            string writable = writableRelative(normalized);
            string destination = Path.Combine(directory, writable.Replace('/', Path.DirectorySeparatorChar));

            if (!used.Add(destination))
            {
                string? folder = Path.GetDirectoryName(destination);
                string stem = Path.GetFileNameWithoutExtension(destination);
                string ext = Path.GetExtension(destination);
                string relativeDir = writable.Contains('/') ? writable[..writable.LastIndexOf('/')] : string.Empty;

                for (int i = 2;; i++)
                {
                    string file = $"{stem}_{i}{ext}";
                    destination = string.IsNullOrEmpty(folder) ? file : Path.Combine(folder, file);

                    if (!used.Add(destination))
                        continue;

                    writable = string.IsNullOrEmpty(relativeDir) ? file : relativeDir + "/" + file;
                    break;
                }
            }

            try
            {
                string? parent = Path.GetDirectoryName(destination);

                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);

                write(destination);

                if (!string.Equals(normalized, writable, StringComparison.Ordinal))
                {
                    Logger.Log($"传统皮肤「{skinName}」的「{normalized}」已改名为「{writable}」。", LoggingTarget.Database, LogLevel.Important);
                    rememberRename(renames, normalized, writable);
                }
            }
            catch (Exception e)
            {
                Logger.Log($"传统皮肤「{skinName}」的「{normalized}」写入失败：{e.Message}", LoggingTarget.Database, LogLevel.Error);
            }
        }

        private static string normalizeRelative(string relativeName)
        {
            var parts = new List<string>();

            foreach (string segment in relativeName.Split('/', '\\'))
            {
                if (segment.Length > 0)
                    parts.Add(segment);
            }

            return parts.Count == 0 ? "skin" : string.Join("/", parts);
        }

        private static string writableRelative(string normalized)
        {
            var parts = new List<string>();

            foreach (string segment in normalized.Split('/'))
                parts.Add(sanitizeSegment(segment));

            return string.Join("/", parts);
        }

        private static readonly string[] reference_extensions = { ".ini", ".json", ".txt", ".cfg" };

        private static void rememberRename(List<(string from, string to)> renames, string from, string to)
        {
            renames.Add((from, to));

            string[] fromParts = from.Split('/');
            string[] toParts = to.Split('/');
            int count = Math.Min(fromParts.Length, toParts.Length);

            for (int i = 0; i < count; i++)
            {
                if (string.Equals(fromParts[i], toParts[i], StringComparison.Ordinal))
                    continue;

                string prefixFrom = string.Join("/", fromParts.Take(i + 1));
                string prefixTo = string.Join("/", toParts.Take(i + 1));

                if (!renames.Exists(rename => rename.from == prefixFrom))
                    renames.Add((prefixFrom, prefixTo));

                break;
            }
        }

        // ASCII 路径按字节替换，避免把 Shift-JIS 的 skin.ini 整文件重编码。
        private static void rewriteRenamedReferences(string directory, List<(string from, string to)> renames)
        {
            renames.RemoveAll(rename => !isAscii(rename.from) || !isAscii(rename.to));

            if (renames.Count == 0)
                return;

            renames.Sort((a, b) => b.from.Length.CompareTo(a.from.Length));

            try
            {
                foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                {
                    if (!reference_extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                        continue;

                    byte[] data;

                    try
                    {
                        data = File.ReadAllBytes(path);
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"无法读取 {path} 以更新文件名：{e.Message}", LoggingTarget.Database, LogLevel.Error);
                        continue;
                    }

                    byte[] updated = data;

                    foreach ((string from, string to) in renames)
                    {
                        updated = replaceAscii(updated, from, to);
                        updated = replaceAscii(updated, from.Replace('/', '\\'), to.Replace('/', '\\'));
                    }

                    if (updated == data)
                        continue;

                    try
                    {
                        File.WriteAllBytes(path, updated);
                    }
                    catch (Exception e)
                    {
                        Logger.Log($"无法写回 {path}：{e.Message}", LoggingTarget.Database, LogLevel.Error);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Log($"更新皮肤内文件名引用失败：{e.Message}", LoggingTarget.Database, LogLevel.Error);
            }
        }

        private static bool isAscii(string value)
        {
            foreach (char c in value)
            {
                if (c > 127)
                    return false;
            }

            return true;
        }

        private static byte[] replaceAscii(byte[] data, string from, string to)
        {
            if (string.IsNullOrEmpty(from) || string.Equals(from, to, StringComparison.Ordinal))
                return data;

            byte[] fromBytes = Encoding.ASCII.GetBytes(from);
            byte[] toBytes = Encoding.ASCII.GetBytes(to);

            if (fromBytes.Length == 0 || fromBytes.Length > data.Length)
                return data;

            bool found = false;

            for (int i = 0; i <= data.Length - fromBytes.Length; i++)
            {
                if (!matchesAt(data, i, fromBytes))
                    continue;

                found = true;
                break;
            }

            if (!found)
                return data;

            var output = new List<byte>(data.Length);

            for (int i = 0; i < data.Length;)
            {
                if (i <= data.Length - fromBytes.Length && matchesAt(data, i, fromBytes))
                {
                    output.AddRange(toBytes);
                    i += fromBytes.Length;
                }
                else
                {
                    output.Add(data[i]);
                    i++;
                }
            }

            return output.ToArray();
        }

        private static bool matchesAt(byte[] data, int index, byte[] needle)
        {
            for (int i = 0; i < needle.Length; i++)
            {
                if (data[index + i] != needle[i])
                    return false;
            }

            return true;
        }

        private static string sanitizeSegment(string segment)
        {
            string name = sanitize(segment);
            string stem = Path.GetFileNameWithoutExtension(name);

            if (reserved_names.Contains(stem))
                name = "_" + name;

            return name;
        }

        private static string sanitize(string name)
        {
            name = new string(name.Select(c => c < 32 || invalid_file_name_chars.Contains(c) ? '_' : c).ToArray());

            name = name.Trim().TrimEnd('.');
            return string.IsNullOrWhiteSpace(name) ? "skin" : name;
        }

        internal static string GetSafeFolderName(string name)
        {
            string sanitized = sanitize(name);

            if (sanitized.Length <= max_folder_name_length)
                return sanitized;

            string truncated = sanitized[..max_folder_name_length];

            if (char.IsHighSurrogate(truncated[^1]))
                truncated = truncated[..^1];

            truncated = truncated.TrimEnd(' ', '.');
            return string.IsNullOrWhiteSpace(truncated) ? "skin" : truncated;
        }

        private static Guid idForFolder(string folderName)
        {
            byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes("legacyfolder:" + folderName));
            return new Guid(hash.AsSpan(0, 16));
        }

        private static Guid createUniqueId(HashSet<Guid> usedIds)
        {
            Guid id;

            do
            {
                id = Guid.NewGuid();
            } while (usedIds.Contains(id));

            return id;
        }

        private static DateTime getDirectoryCreationTimeUtc(string directory)
        {
            try
            {
                return Directory.GetCreationTimeUtc(directory);
            }
            catch
            {
                return DateTime.MaxValue;
            }
        }

        private static string firstNonEmpty(params string?[] values)
        {
            foreach (string? value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return string.Empty;
        }

        private static FolderMeta? readMeta(string directory)
        {
            string path = Path.Combine(directory, meta_filename);

            if (!File.Exists(path))
                return null;

            try
            {
                return JsonConvert.DeserializeObject<FolderMeta>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Logger.Log($"无法读取 {path}：{e.Message}", LoggingTarget.Database, LogLevel.Error);
                return null;
            }
        }

        private static void setFolderId(string directory, SkinInfo skin, Guid id)
        {
            skin.ID = id;

            FolderMeta meta = readMeta(directory) ?? new FolderMeta
            {
                Name = skin.Name,
                Creator = skin.Creator,
                InstantiationInfo = skin.InstantiationInfo,
            };

            if (meta.ID == id)
                return;

            meta.ID = id;
            writeMeta(directory, meta);
        }

        private static Dictionary<string, Guid> readIdentityIndex(string rootDirectory)
        {
            string path = Path.Combine(rootDirectory, identity_index_filename);

            if (!File.Exists(path))
                return new Dictionary<string, Guid>(folder_name_comparer);

            try
            {
                Dictionary<string, Guid>? loaded = JsonConvert.DeserializeObject<Dictionary<string, Guid>>(File.ReadAllText(path));
                var index = new Dictionary<string, Guid>(folder_name_comparer);

                if (loaded != null)
                {
                    foreach (var entry in loaded)
                        index[entry.Key] = entry.Value;
                }

                return index;
            }
            catch (Exception e)
            {
                Logger.Error(e, string.Format(EzSkinStrings.LEGACY_SKIN_INDEX_READ_FAILED.ToString(), path));
                return new Dictionary<string, Guid>(folder_name_comparer);
            }
        }

        private static void writeIdentityIndex(string rootDirectory, Dictionary<string, Guid> index)
        {
            string path = Path.Combine(rootDirectory, identity_index_filename);
            string temporary = path + identity_index_temporary_extension;
            string contents = JsonConvert.SerializeObject(index.OrderBy(entry => entry.Key, StringComparer.Ordinal).ToDictionary(entry => entry.Key, entry => entry.Value), Formatting.Indented);

            try
            {
                if (File.Exists(path) && File.ReadAllText(path) == contents)
                    return;

                File.WriteAllText(temporary, contents, UTF8_NO_BOM);
                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception e)
            {
                Logger.Error(e, string.Format(EzSkinStrings.LEGACY_SKIN_INDEX_WRITE_FAILED.ToString(), path));

                try
                {
                    if (File.Exists(temporary))
                        File.Delete(temporary);
                }
                catch (Exception cleanupException)
                {
                    Logger.Error(cleanupException, string.Format(EzSkinStrings.LEGACY_SKIN_INDEX_TEMPORARY_CLEANUP_FAILED.ToString(), temporary));
                }
            }
        }

        private static bool writeMeta(string directory, FolderMeta meta) =>
            writeIfDifferent(Path.Combine(directory, meta_filename), JsonConvert.SerializeObject(meta, Formatting.Indented));

        private static bool writeIfDifferent(string path, string contents)
        {
            try
            {
                if (File.Exists(path) && File.ReadAllText(path) == contents)
                    return false;

                File.WriteAllText(path, contents, UTF8_NO_BOM);
                return true;
            }
            catch (Exception e)
            {
                Logger.Error(e, $"无法写入 {path}。");
                return false;
            }
        }

        private static bool dataFilesMatch(string directoryA, string directoryB)
        {
            var filesA = listDataFiles(directoryA);
            var filesB = listDataFiles(directoryB);

            if (!filesA.SequenceEqual(filesB, StringComparer.OrdinalIgnoreCase))
                return false;

            foreach (string relative in filesA)
            {
                string pathA = Path.Combine(directoryA, relative);
                string pathB = Path.Combine(directoryB, relative);

                if (new global::System.IO.FileInfo(pathA).Length != new global::System.IO.FileInfo(pathB).Length)
                    return false;

                if (!File.ReadAllBytes(pathA).AsSpan().SequenceEqual(File.ReadAllBytes(pathB)))
                    return false;
            }

            return true;
        }

        private static IEnumerable<string> listDataFiles(string directory)
        {
            return Directory.EnumerateFiles(directory, "*.*", SearchOption.AllDirectories)
                            .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
                            .Where(f => !string.Equals(f, meta_filename, StringComparison.OrdinalIgnoreCase))
                            .Order(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class FolderMeta
        {
            public Guid ID { get; set; }

            public string Name { get; set; } = string.Empty;

            public string Creator { get; set; } = string.Empty;

            public string InstantiationInfo { get; set; } = string.Empty;

            public string ContentHash { get; set; } = string.Empty;

            public string ImportFastHash { get; set; } = string.Empty;
        }

        private sealed class MigrationSource
        {
            public MigrationSource(Guid id, string name, string creator, List<(string Filename, string StoragePath)> files)
            {
                ID = id;
                Name = name;
                Creator = creator;
                Files = files;
            }

            public Guid ID { get; }

            public string Name { get; }

            public string Creator { get; }

            public List<(string Filename, string StoragePath)> Files { get; }
        }
    }
}
