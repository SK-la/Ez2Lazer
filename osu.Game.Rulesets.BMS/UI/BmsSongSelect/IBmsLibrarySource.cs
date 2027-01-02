// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using osu.Framework.Extensions;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Single active chart library source bound to <see cref="BmsBarContext"/> at load time.
    /// Every browsing, searching, difficulty-table, random, and playback lookup stays strictly within this source.
    /// </summary>
    public interface IBmsLibrarySource
    {
        BmsLibrarySource Kind { get; }

        bool IsAvailable { get; }

        string? UnavailableReason { get; }

        IReadOnlyList<BmsBar> BuildRootSourceBars(BmsBarContext context);

        BmsBarPage Search(BmsBarContext context, string query, BmsBarPageCursor? after, int limit);

        BmsChartSummary? GetRandomSearch(BmsBarContext context, string query, IReadOnlyDictionary<string, JsonElement>? filter);

        BmsBarPage ExecuteCommand(BmsBarContext context, string sql, bool showInvisible, BmsBarPageCursor? after, int limit);

        int CountCommandMatches(BmsBarContext context, string sql, bool showInvisible);

        BmsChartSummary? GetRandomCommand(BmsBarContext context, string sql, bool showInvisible, IReadOnlyDictionary<string, JsonElement>? filter);

        bool TryResolveDifficultyTableEntry(BmsTableEntry entry, out BmsSongBar? songBar);

        bool HasChartForTableEntry(BmsTableEntry entry, out BmsChartSummary? summary);

        BmsChartSummary? GetRandomChart(BmsBarContext context);

        bool TryResolvePlayback(
            BmsSongBar song,
            RealmAccess? realm,
            RulesetInfo bmsRulesetInfo,
            out BeatmapInfo? beatmapInfo,
            out string chartPath,
            out BMSChartCache? chartCache,
            out IBmsChartResourceProvider? resourceProvider);
    }

    /// <summary>
    /// Actionable root bar displayed when the selected source is unavailable so the user can explicitly
    /// switch back to another source without any silent fallback.
    /// </summary>
    public sealed class BmsSwitchLibrarySourceBar : BmsSelectableBar
    {
        public BmsLibrarySource TargetSource { get; }

        public BmsSwitchLibrarySourceBar(BmsLibrarySource targetSource, string? subtitle = null)
        {
            TargetSource = targetSource;
            Title = $"切换到 {targetSource.GetDescription()} 曲库";
            Subtitle = subtitle ?? $"Switch to {targetSource.GetDescription()} library";
        }

        public override string Title { get; }

        public override string Subtitle { get; }
    }
}
