// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Text;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.IO;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.Edit
{
    public static class EzSkinJsonStorage
    {
        public static string? TryReadJson(SkinManager skinManager, SkinInfo skin, int? keyCount = null)
        {
            string? baseJson = tryReadRootJson(skinManager, skin);

            if (!keyCount.HasValue)
                return baseJson;

            string? overlayJson = tryReadKeyCountJson(skinManager, skin, keyCount.Value);

            if (overlayJson == null)
                return baseJson;

            return EzSkinJsonDocument.Merge(EzSkinJsonDocument.Parse(baseJson), EzSkinJsonDocument.Parse(overlayJson)).Serialize();
        }

        private static string? tryReadRootJson(SkinManager skinManager, SkinInfo skin)
        {
            if (tryGetOnDiskSkinDirectory(skin, out string directory))
            {
                string path = Path.Combine(directory, EzSkinJsonDocument.FILENAME);
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }

            return tryReadManagedSkinFile(skinManager, skin, EzSkinJsonDocument.FILENAME);
        }

        private static string? tryReadKeyCountJson(SkinManager skinManager, SkinInfo skin, int keyCount)
        {
            string filename = $"{keyCount}k/{EzSkinJsonDocument.FILENAME}";

            if (tryGetOnDiskSkinDirectory(skin, out string directory))
            {
                string path = Path.Combine(directory, filename.Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }

            return tryReadManagedSkinFile(skinManager, skin, filename);
        }

        private static string? tryReadManagedSkinFile(SkinManager skinManager, SkinInfo skin, string filename)
        {
            var existingFile = skin.GetFile(filename);

            if (existingFile == null)
                return null;

            var skinFiles = ((IStorageResourceProvider)skinManager).Files;

            using (var stream = skinFiles.GetStream(existingFile.File.GetStoragePath()))
            {
                if (stream == null)
                    return null;

                using (var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true))
                    return reader.ReadToEnd();
            }
        }

        private static bool tryGetOnDiskSkinDirectory(SkinInfo skin, out string directory)
        {
            if (EzLegacySkinFolders.TryGetDirectory(skin, out directory))
                return true;

            if (ScriptedSkinSupport.IsScriptedSkin(skin))
            {
                string scriptBasePath = Path.GetFullPath(EzModifyPath.RESOURCES_PATH);
                string? scriptDirectory = ScriptedSkinSupport.GetScriptDirectory(skin, scriptBasePath);

                if (scriptDirectory != null)
                {
                    directory = scriptDirectory;
                    return true;
                }
            }

            directory = string.Empty;
            return false;
        }

        public static string ExportToStorage(Storage exportStorage, Ez2ConfigManager config, string skinName)
        {
            string filename = $"{sanitizeFileName(skinName)}-EzSkin.json";
            var document = EzSkinJsonBridge.Capture(config);

            using (var stream = exportStorage.CreateFileSafely(filename))
            using (var writer = new StreamWriter(stream, Encoding.UTF8))
                writer.Write(document.Serialize());

            return exportStorage.GetFullPath(filename);
        }

        public static void WriteJson(string directory, string json) =>
            File.WriteAllText(Path.Combine(directory, EzSkinJsonDocument.FILENAME), json, Encoding.UTF8);

        public static void DeleteJson(string directory)
        {
            string path = Path.Combine(directory, EzSkinJsonDocument.FILENAME);

            if (File.Exists(path))
                File.Delete(path);
        }

        public static string? BackupJson(string directory, string savedJson)
        {
            if (string.IsNullOrWhiteSpace(savedJson))
                return null;

            string backupFilename = FormattableString.Invariant($"Backup/{EzSkinJsonDocument.FILENAME}.{DateTime.Now:yyyyMMdd_HHmmss}");
            string path = Path.Combine(directory, backupFilename.Replace('/', Path.DirectorySeparatorChar));
            string? parent = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            File.WriteAllText(path, savedJson, Encoding.UTF8);
            return backupFilename;
        }

        private static string sanitizeFileName(string skinName)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                skinName = skinName.Replace(c, '_');

            return string.IsNullOrWhiteSpace(skinName) ? "skin" : skinName;
        }
    }
}
