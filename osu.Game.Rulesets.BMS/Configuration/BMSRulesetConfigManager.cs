// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using osu.Game.Configuration;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Configuration;

namespace osu.Game.Rulesets.BMS.Configuration
{
    public class BMSRulesetConfigManager : RulesetConfigManager<BMSRulesetSetting>
    {
        public BMSRulesetConfigManager(SettingsStore? settings, RulesetInfo ruleset, int? variant = null)
            : base(settings, ruleset, variant)
        {
            BmsPlayModeState.Attach(this);
            BmsJudgementOverrideState.Attach(this);
            BmsGaugeSelectionState.Attach(this);
            BmsJudgeWindowRateState.Attach(this);
            BmsLongNoteModeState.Attach(this);
            BmsTimingProfileState.Attach(this);
        }

        protected override void InitialiseDefaults()
        {
            base.InitialiseDefaults();

            SetDefault(BMSRulesetSetting.BmsRootPath, string.Empty);
            SetDefault(BMSRulesetSetting.BmsLibraryPaths, "[]");
            SetDefault(BMSRulesetSetting.ScrollSpeed, 25.0, 1.0, 40.0, 1.0);
            SetDefault(BMSRulesetSetting.AutoPreloadKeySounds, true);
            SetDefault(BMSRulesetSetting.KeySoundVolume, 1.0, 0.0, 1.0, 0.01);
            SetDefault(BMSRulesetSetting.DpStageSpacing, 0.0, 0.0, 200.0, 1.0);
            SetDefault(BMSRulesetSetting.GameplayRoute, BMSGameplayRoute.ManiaCompatibility);
            SetDefault(BMSRulesetSetting.ActiveLibrarySource, BmsLibrarySource.Local);
            SetDefault(BMSRulesetSetting.BackbeatLibraryEnabled, false);
            SetDefault(BMSRulesetSetting.BackbeatStoreDirectory, string.Empty);
            SetDefault(BMSRulesetSetting.SongSelectModeFilter, string.Empty);
            SetDefault(BMSRulesetSetting.BmsPlayMode, BmsPlayMode.LR2);
            SetDefault(BMSRulesetSetting.BmsJudgementOverride, BmsJudgementOverride.ChartRank);
            SetDefault(BMSRulesetSetting.BmsGaugeSelection, BmsGaugeSelection.Normal);
            SetDefault(BMSRulesetSetting.BmsJudgeWindowRatePGreat, 100, 0, 400);
            SetDefault(BMSRulesetSetting.BmsJudgeWindowRateGreat, 100, 0, 400);
            SetDefault(BMSRulesetSetting.BmsJudgeWindowRateGood, 100, 0, 400);
            SetDefault(BMSRulesetSetting.BmsLongNoteMode, BmsLongNoteMode.LongNote);
            SetDefault(BMSRulesetSetting.BmsTimingProfile, BmsTimingProfile.Arcade60Hz);
        }

        public static IReadOnlyList<string> ParseLibraryPaths(string? rawPaths, string? legacyRootPath = null)
        {
            List<string> paths = new List<string>();

            if (!string.IsNullOrWhiteSpace(rawPaths))
            {
                string trimmed = rawPaths.Trim();

                try
                {
                    if (trimmed.StartsWith('['))
                    {
                        List<string>? deserialised = JsonSerializer.Deserialize<List<string>>(trimmed);

                        if (deserialised != null)
                            paths.AddRange(deserialised);
                    }
                    else
                    {
                        paths.Add(trimmed);
                    }
                }
                catch (JsonException)
                {
                    paths.Add(trimmed);
                }
            }

            if (paths.Count == 0 && !string.IsNullOrWhiteSpace(legacyRootPath))
                paths.Add(legacyRootPath);

            return normalisePaths(paths);
        }

        public static string SerialiseLibraryPaths(IEnumerable<string> paths) => JsonSerializer.Serialize(normalisePaths(paths));

        public IReadOnlyList<string> GetLibraryPaths()
            => ParseLibraryPaths(Get<string>(BMSRulesetSetting.BmsLibraryPaths), Get<string>(BMSRulesetSetting.BmsRootPath));

        public void PersistLibraryPaths(IReadOnlyList<string> paths)
        {
            IReadOnlyList<string> normalised = ParseLibraryPaths(SerialiseLibraryPaths(paths));
            SetValue(BMSRulesetSetting.BmsLibraryPaths, SerialiseLibraryPaths(normalised));
            SetValue(BMSRulesetSetting.BmsRootPath, normalised.Count > 0 ? normalised[0] : string.Empty);
        }

        /// <summary>
        /// Prefer persisted settings; if they were lost (unbound settings bindable), recover from the index file.
        /// </summary>
        public void ApplyResolvedLibraryPaths(BMSBeatmapManager beatmapManager)
        {
            IReadOnlyList<string> configured = GetLibraryPaths();

            if (configured.Count > 0)
            {
                beatmapManager.SetRootPaths(configured);
                return;
            }

            IReadOnlyList<string> indexed = beatmapManager.GetIndexedRootPaths();
            beatmapManager.SetRootPaths(indexed);

            if (indexed.Count > 0)
                PersistLibraryPaths(indexed);
        }

        private static List<string> normalisePaths(IEnumerable<string> paths)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> result = new List<string>();

            foreach (string path in paths)
            {
                string trimmed = path.Trim();

                if (string.IsNullOrEmpty(trimmed) || !seen.Add(trimmed))
                    continue;

                result.Add(trimmed);
            }

            return result;
        }
    }

    public enum BMSRulesetSetting
    {
        BmsRootPath,
        BmsLibraryPaths,
        ScrollSpeed,
        AutoPreloadKeySounds,
        KeySoundVolume,
        DpStageSpacing,
        GameplayRoute,
        ActiveLibrarySource,
        BackbeatLibraryEnabled,
        BackbeatStoreDirectory,
        SongSelectModeFilter,
        BmsPlayMode,
        BmsJudgementOverride,

        /// <summary>Selected LR2 gauge, stored independently from chart judgement rank.</summary>
        BmsGaugeSelection,
        BmsJudgeWindowRatePGreat,
        BmsJudgeWindowRateGreat,
        BmsJudgeWindowRateGood,
        BmsLongNoteMode,
        BmsTimingProfile,
    }
}
