// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Audio
{
    public enum BackbeatStorePathSource
    {
        Manual,
        Automatic,
    }

    public sealed record BackbeatStoreLocation(string ConfigPath, string StoreDirectory, string DatabasePath, BackbeatStorePathSource Source);

    public static class BackbeatStorePathResolver
    {
        public static BackbeatStoreLocation? Resolve(string? manualDirectory = null, string? applicationDataDirectory = null)
        {
            if (!string.IsNullOrWhiteSpace(manualDirectory))
            {
                string directory = Path.GetFullPath(manualDirectory.Trim());

                if (Path.GetFileName(directory).Equals("backbeat.db", StringComparison.OrdinalIgnoreCase))
                {
                    if (!File.Exists(directory))
                        return null;

                    string selectedStoreDirectory = Path.GetDirectoryName(directory)!;
                    return new BackbeatStoreLocation(Path.Combine(selectedStoreDirectory, "backbeat.toml"), selectedStoreDirectory, directory, BackbeatStorePathSource.Manual);
                }

                bool selectedConfigFile = Path.GetFileName(directory).Equals("backbeat.toml", StringComparison.OrdinalIgnoreCase);
                string configPath = selectedConfigFile ? directory : Path.Combine(directory, "backbeat.toml");
                bool hasConfig = File.Exists(configPath);
                string? configured = hasConfig ? tryReadStorePath(configPath) : null;
                string storeDirectory = configured == null
                    ? selectedConfigFile || hasConfig ? Path.GetDirectoryName(configPath)! : directory
                    : Path.IsPathRooted(configured)
                        ? Path.GetFullPath(configured)
                        : resolveRelative(Path.GetDirectoryName(configPath)!, configured);
                string databasePath = Path.Combine(storeDirectory, "backbeat.db");

                if (!File.Exists(databasePath))
                    return null;

                return new BackbeatStoreLocation(configPath, storeDirectory, databasePath, BackbeatStorePathSource.Manual);
            }

            string appData = applicationDataDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(appData))
                return null;

            string automaticConfig = Path.Combine(appData, "backbeat", "backbeat.toml");
            if (!File.Exists(automaticConfig))
                return null;

            string? automaticStore = tryReadStorePath(automaticConfig);
            if (string.IsNullOrWhiteSpace(automaticStore))
                return null;

            string resolvedStore = Path.IsPathRooted(automaticStore)
                ? Path.GetFullPath(automaticStore)
                : resolveRelative(Path.GetDirectoryName(automaticConfig)!, automaticStore);
            string resolvedDatabase = Path.Combine(resolvedStore, "backbeat.db");

            if (!File.Exists(resolvedDatabase))
                return null;

            return new BackbeatStoreLocation(automaticConfig, resolvedStore, resolvedDatabase, BackbeatStorePathSource.Automatic);
        }

        private static string? tryReadStorePath(string configPath)
        {
            bool inStoreSection = false;

            foreach (string rawLine in File.ReadLines(configPath))
            {
                string line = stripComment(rawLine).Trim();
                if (line.Length == 0)
                    continue;

                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    inStoreSection = string.Equals(line, "[store]", StringComparison.Ordinal);
                    continue;
                }

                if (!inStoreSection)
                    continue;

                const string assignment = "path";
                if (!line.StartsWith(assignment, StringComparison.Ordinal))
                    continue;

                int equals = line.IndexOf('=');
                if (equals < 0)
                    continue;

                string value = line[(equals + 1)..].Trim();
                if (value.Length < 2)
                    continue;

                char quote = value[0];
                if ((quote == '\'' || quote == '"') && value[^1] == quote)
                    return quote == '"' ? value[1..^1].Replace("\\\\", "\\", StringComparison.Ordinal) : value[1..^1];
            }

            return null;
        }

        private static string resolveRelative(string baseDirectory, string path)
            => Path.GetFullPath(Path.Combine(baseDirectory, path));

        private static string stripComment(string line)
        {
            bool singleQuoted = false;
            bool doubleQuoted = false;
            bool escaped = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];

                if (escaped)
                {
                    escaped = false;
                    continue;
                }

                if (c == '\\' && doubleQuoted)
                {
                    escaped = true;
                    continue;
                }

                if (c == '\'' && !doubleQuoted)
                    singleQuoted = !singleQuoted;
                else if (c == '"' && !singleQuoted)
                    doubleQuoted = !doubleQuoted;
                else if (c == '#' && !singleQuoted && !doubleQuoted)
                    return line[..i];
            }

            return line;
        }
    }
}
