// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using JetBrains.Annotations;
using osu.Framework.Logging;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables
{
    /// <summary>
    /// Reads beatoraja-compatible difficulty table caches (.bmt gzip JSON / plain JSON).
    /// </summary>
    public static class BmsDifficultyTableParser
    {
        private static readonly JsonSerializerOptions json_options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        private static readonly JsonSerializerOptions indented_json_options = new JsonSerializerOptions
        {
            WriteIndented = true,
        };

        private static readonly Regex name_then_content = new Regex(
            """<meta\s+[^>]*name\s*=\s*["']bmstable["'][^>]*content\s*=\s*["']([^"']+)["'][^>]*/?>""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex content_then_name = new Regex(
            """<meta\s+[^>]*content\s*=\s*["']([^"']+)["'][^>]*name\s*=\s*["']bmstable["'][^>]*/?>""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static BmsDifficultyTable? TryLoadFile(string path)
        {
            try
            {
                using var stream = openReadStream(path);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                string json = reader.ReadToEnd();
                return ParseTableDataJson(json, path);
            }
            catch (Exception ex)
            {
                Logger.Log($"[BMS] Failed to load difficulty table '{path}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
                return null;
            }
        }

        public static bool LooksLikeHtml(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                    continue;

                return c == '<';
            }

            return false;
        }

        /// <summary>
        /// beatoraja / BMS table pages advertise the JSON header via
        /// <c>&lt;meta name="bmstable" content="header.json"&gt;</c>.
        /// </summary>
        public static bool TryGetBmstableHeaderUrl(string html, string pageUrl, out string headerUrl)
        {
            headerUrl = string.Empty;

            if (string.IsNullOrWhiteSpace(html) || string.IsNullOrWhiteSpace(pageUrl))
                return false;

            var match = name_then_content.Match(html);
            if (!match.Success)
                match = content_then_name.Match(html);

            if (!match.Success)
                return false;

            string content = match.Groups[1].Value.Trim();
            if (string.IsNullOrEmpty(content))
                return false;

            if (Uri.TryCreate(content, UriKind.Absolute, out var absolute))
            {
                headerUrl = absolute.ToString();
                return true;
            }

            if (Uri.TryCreate(pageUrl, UriKind.Absolute, out var page)
                && Uri.TryCreate(page, content, out var resolved))
            {
                headerUrl = resolved.ToString();
                return true;
            }

            return false;
        }

        public static BmsDifficultyTable? ParseTableDataJson(string json, string sourcePath = "")
        {
            var raw = JsonSerializer.Deserialize<TableDataDto>(json, json_options);

            if (raw == null || string.IsNullOrWhiteSpace(raw.Name))
                return null;

            var levels = new List<BmsTableLevel>();

            if (raw.Folder is { Count: > 0 })
            {
                foreach (var folder in raw.Folder)
                {
                    if (folder == null || string.IsNullOrWhiteSpace(folder.Name))
                        continue;

                    var songs = folder.Song ?? (IReadOnlyList<TableSongDto?>)Array.Empty<TableSongDto?>();
                    var entries = songs
                                  .Where(s => s != null)
                                  .Select(s => new BmsTableEntry
                                  {
                                      Md5 = (s!.Md5 ?? string.Empty).Trim().ToLowerInvariant(),
                                      Sha256 = (s.Sha256 ?? string.Empty).Trim().ToLowerInvariant(),
                                      Title = s.Title ?? string.Empty,
                                      Artist = s.Artist ?? string.Empty,
                                      Level = folder.Name,
                                      Url = s.Url ?? string.Empty,
                                      AppendUrl = s.AppendUrl ?? string.Empty,
                                  })
                                  .Where(e => !string.IsNullOrEmpty(e.PreferredHash))
                                  .ToList();

                    if (entries.Count == 0)
                        continue;

                    levels.Add(new BmsTableLevel { Name = folder.Name, Entries = entries });
                }
            }

            if (levels.Count == 0)
                return null;

            return new BmsDifficultyTable
            {
                Name = raw.Name.Trim(),
                Url = raw.Url ?? string.Empty,
                Tag = raw.Tag ?? string.Empty,
                SourcePath = sourcePath,
                Levels = levels,
            };
        }

        /// <summary>
        /// Builds a TableData-compatible JSON from a remote difficulty-table header + body.
        /// </summary>
        public static string BuildTableDataJson(string name, string url, string tag, IReadOnlyList<DifficultyTableElementDto> elements, IReadOnlyList<string> levelOrder)
        {
            var folders = new List<object>();

            foreach (string level in levelOrder)
            {
                var songs = elements
                            .Where(e => string.Equals(e.Level, level, StringComparison.Ordinal))
                            .Select(e => new
                            {
                                md5 = (e.Md5 ?? string.Empty).ToLowerInvariant(),
                                sha256 = (e.Sha256 ?? string.Empty).ToLowerInvariant(),
                                title = e.Title ?? string.Empty,
                                artist = e.Artist ?? string.Empty,
                                url = e.Url ?? string.Empty,
                                appendurl = e.AppendUrl ?? string.Empty,
                            })
                            .Where(s => !string.IsNullOrEmpty(s.md5) || !string.IsNullOrEmpty(s.sha256))
                            .ToList();

                if (songs.Count == 0)
                    continue;

                folders.Add(new
                {
                    name = string.IsNullOrEmpty(tag) ? level : tag + level,
                    song = songs,
                });
            }

            var payload = new
            {
                name,
                url,
                tag,
                folder = folders,
            };

            return JsonSerializer.Serialize(payload, indented_json_options);
        }

        public static void WriteBmt(string path, string tableDataJson)
        {
            string? dir = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            using var file = File.Create(path);
            using var gzip = new GZipStream(file, CompressionLevel.Optimal);
            using var writer = new StreamWriter(gzip, Encoding.UTF8);
            writer.Write(tableDataJson);
        }

        private static Stream openReadStream(string path)
        {
            var file = File.OpenRead(path);

            if (path.EndsWith(BmsFileExtensions.BMT, StringComparison.OrdinalIgnoreCase))
                return new GZipStream(file, CompressionMode.Decompress);

            return file;
        }

        private sealed class TableDataDto
        {
            public string? Name { get; set; }
            public string? Url { get; set; }
            public string? Tag { get; set; }
            public List<TableFolderDto?>? Folder { get; set; }
        }

        [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
        private sealed class TableFolderDto
        {
            public string? Name { get; set; }

            [JsonPropertyName("song")]
            public List<TableSongDto?>? Song { get; set; }

            // beatoraja Json sometimes uses "songs"
            [JsonPropertyName("songs")]
            public List<TableSongDto?>? Songs
            {
                set
                {
                    if (value != null)
                        Song = value;
                }
            }
        }

        [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
        private sealed class TableSongDto
        {
            public string? Md5 { get; set; }
            public string? Sha256 { get; set; }
            public string? Title { get; set; }
            public string? Artist { get; set; }
            public string? Url { get; set; }

            [JsonPropertyName("appendurl")]
            public string? AppendUrl { get; set; }
        }
    }

    public sealed class DifficultyTableHeaderDto
    {
        public string? Name { get; set; }
        public string? Symbol { get; set; }
        public string? DataUrl { get; set; }

        [JsonPropertyName("data_url")]
        public string? DataUrlSnake { get; set; }

        [JsonConverter(typeof(StringOrNumberListJsonConverter))]
        public List<string>? LevelOrder { get; set; }

        [JsonPropertyName("level_order")]
        [JsonConverter(typeof(StringOrNumberListJsonConverter))]
        public List<string>? LevelOrderSnake { get; set; }

        public string ResolveDataUrl() => DataUrl ?? DataUrlSnake ?? string.Empty;

        public IReadOnlyList<string> ResolveLevelOrder()
            => LevelOrder ?? LevelOrderSnake ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    public sealed class StringOrNumberListJsonConverter : JsonConverter<List<string>>
    {
        public override List<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
                return null;

            if (reader.TokenType != JsonTokenType.StartArray)
                throw new JsonException("Expected an array of strings or numbers.");

            var values = new List<string>();

            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.String:
                        values.Add(reader.GetString() ?? string.Empty);
                        break;

                    case JsonTokenType.Number:
                        using (JsonDocument number = JsonDocument.ParseValue(ref reader))
                            values.Add(number.RootElement.GetRawText());
                        break;

                    case JsonTokenType.Null:
                        values.Add(string.Empty);
                        break;

                    default:
                        throw new JsonException("Expected level order values to be strings or numbers.");
                }
            }

            if (reader.TokenType != JsonTokenType.EndArray)
                throw new JsonException("Unexpected end of level order array.");

            return values;
        }

        public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();

            foreach (string item in value)
                writer.WriteStringValue(item);

            writer.WriteEndArray();
        }
    }

    public sealed class DifficultyTableElementDto
    {
        public string? Md5 { get; set; }
        public string? Sha256 { get; set; }
        public string? Title { get; set; }
        public string? Artist { get; set; }
        public string? Level { get; set; }
        public string? Url { get; set; }

        [JsonPropertyName("appendurl")]
        public string? AppendUrl { get; set; }
    }
}
