// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect.Filtering
{
    public sealed class BmsFolderDefinition
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("sql")]
        public string? Sql { get; set; }

        [JsonPropertyName("folder")]
        public List<BmsFolderDefinition>? Folder { get; set; }

        [JsonPropertyName("showall")]
        public bool ShowAll { get; set; }
    }

    public sealed class BmsRandomDefinition
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("filter")]
        public Dictionary<string, JsonElement>? Filter { get; set; }
    }

    public static class BmsFolderConfigLoader
    {
        public static IReadOnlyList<BmsFolderDefinition> LoadFolderDefinitions()
        {
            string json = readEmbedded("osu.Game.Rulesets.BMS.Resources.BmsSongSelect.folder.default.json");
            return JsonSerializer.Deserialize<List<BmsFolderDefinition>>(json) ?? new List<BmsFolderDefinition>();
        }

        public static IReadOnlyList<BmsRandomDefinition> LoadRandomDefinitions()
        {
            string json = readEmbedded("osu.Game.Rulesets.BMS.Resources.BmsSongSelect.random.default.json");
            return JsonSerializer.Deserialize<List<BmsRandomDefinition>>(json) ?? new List<BmsRandomDefinition>();
        }

        public static IReadOnlyList<BmsBar> BuildRootCommandBars(BmsBarContext context)
        {
            return BuildBars(LoadFolderDefinitions(), context);
        }

        public static IReadOnlyList<BmsBar> BuildBars(IReadOnlyList<BmsFolderDefinition> definitions, BmsBarContext context)
        {
            var bars = new List<BmsBar>();

            foreach (var def in definitions)
            {
                if (def.Folder != null && def.Folder.Count > 0)
                    bars.Add(new BmsContainerBar(def.Name, def.Folder));
                else if (!string.IsNullOrWhiteSpace(def.Sql))
                    bars.Add(new BmsCommandBar(def.Name, def.Sql, def.ShowAll));
            }

            return bars;
        }

        private static string readEmbedded(string resourceName)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(resourceName)
                               ?? throw new InvalidOperationException($"Missing embedded resource: {resourceName}");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
