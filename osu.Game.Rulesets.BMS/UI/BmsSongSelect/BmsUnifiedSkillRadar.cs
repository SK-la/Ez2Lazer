// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Analysis;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Mania.Beatmaps;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Builds the unified Sunny skill radar for a local BMS chart file, reusing the same
    /// mania column conversion path as offline analytics.
    /// </summary>
    public static class BmsUnifiedSkillRadar
    {
        public static EzColumnSkillRadar.Result? TryFromChartPath(string? chartPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(chartPath) || !File.Exists(chartPath))
                return null;

            if (BmsChartFileParser.TryParse(chartPath, cancellationToken) is not BMSBeatmap bmsBeatmap)
                return null;

            ManiaBeatmap maniaBeatmap = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(bmsBeatmap);
            cancellationToken.ThrowIfCancellationRequested();

            return EzColumnSkillRadar.TryFromPlayable(maniaBeatmap, cancellationToken);
        }
    }
}
