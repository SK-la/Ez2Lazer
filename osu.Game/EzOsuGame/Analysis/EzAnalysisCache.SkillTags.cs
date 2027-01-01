// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.Rulesets.Mods;

namespace osu.Game.EzOsuGame.Analysis
{
    public partial class EzAnalysisCache
    {
        [Resolved]
        private EzConfigStore ezConfigStore { get; set; } = null!;

        internal Task<EzSkillTag[]> GetSkillTagsAsync(BeatmapInfo beatmap, IReadOnlyList<Mod> mods, CancellationToken cancellationToken = default)
        {
            var detached = beatmap.Detach();
            int rulesetOnlineId = detached.Ruleset.OnlineID;
            EzAnalysisSystem readoutSystem = EzRulesetReadout.Selected(detached.Ruleset)?.SkillAxisSystem ?? EzAnalysisSystem.None;
            EzAnalysisSystem skillAxisSystem = skillTagRadarMode.SkillAxisSystemForSkillTag(rulesetOnlineId, readoutSystem);

            if (skillAxisSystem == EzAnalysisSystem.None || string.IsNullOrEmpty(detached.Hash))
                return Task.FromResult(Array.Empty<EzSkillTag>());

            EzAnalysisResult? liveAnalysis = hasHighDifferenceConversionMods(mods) ? TryGet(detached, mods) : null;
            return resolveSkillTagsAsync(detached, skillAxisSystem, rulesetOnlineId, liveAnalysis, cancellationToken);
        }

        private async Task<EzSkillTag[]> resolveSkillTagsAsync(
            BeatmapInfo beatmap,
            EzAnalysisSystem skillAxisSystem,
            int rulesetOnlineId,
            EzAnalysisResult? liveAnalysis,
            CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                bool useLnSkillAxes = shouldUseLnSkillAxesForTags(beatmap, skillAxisSystem, rulesetOnlineId, out double holdRatio, out int keyCount);

                if (liveAnalysis is { } live)
                    return getTagsFromAnalysis(skillAxisSystem, rulesetOnlineId, live, useLnSkillAxes, holdRatio, keyCount);

                return useLnSkillAxes
                    ? await getStoredLnSkillTagsAsync(beatmap.Hash, rulesetOnlineId, holdRatio, keyCount, cancellationToken).ConfigureAwait(false)
                    : await getStoredSkillTagsAsync(beatmap.Hash, skillAxisSystem, rulesetOnlineId, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return [];
            }
        }

        private bool hasHighDifferenceConversionMods(IReadOnlyList<Mod>? activeMods)
            => activeMods is { Count: > 0 }
               && ezConfigStore.ModImpactUnit.GetRelevantMods(activeMods, LeaderboardModFilter.Conversion).Length > 0;

        private bool shouldUseLnSkillAxesForTags(BeatmapInfo beatmap, EzAnalysisSystem system, int rulesetOnlineId, out double holdRatio, out int keyCount)
        {
            holdRatio = 0;
            keyCount = 0;

            if (rulesetOnlineId != EzLocalProfileConstants.MANIA_RULESET_ID || system != EzAnalysisSystem.Mina)
                return false;

            EzPersistedChartDan? persistedChartDan = null;

            if ((int)Math.Round(beatmap.Difficulty.CircleSize) <= 0)
                TryGetPersistedChartDan(beatmap, out persistedChartDan);

            return EzLnSkillRadar.ShouldUseLnAxes(beatmap, persistedChartDan, out holdRatio, out keyCount);
        }

        private async Task<EzSkillTag[]> getStoredLnSkillTagsAsync(
            string beatmapHash,
            int rulesetOnlineId,
            double holdRatio,
            int keyCount,
            CancellationToken cancellationToken)
        {
            string[] axisIds = EzManiaLNAxisExtensions.All.Select(static axis => axis.ToId()).ToArray();
            var values = await GetBeatmapSkillAxesForTagAsync(beatmapHash, EzAnalysisSystem.CSI, rulesetOnlineId, axisIds, cancellationToken).ConfigureAwait(false);
            return EzSkillTagUtil.FromLnAxes(values, holdRatio, keyCount).ToArray();
        }

        private async Task<EzSkillTag[]> getStoredSkillTagsAsync(
            string beatmapHash,
            EzAnalysisSystem system,
            int rulesetOnlineId,
            CancellationToken cancellationToken)
        {
            var axisIds = EzSkillTagUtil.AxisIds(system, rulesetOnlineId);
            var values = await GetBeatmapSkillAxesForTagAsync(beatmapHash, system, rulesetOnlineId, axisIds, cancellationToken).ConfigureAwait(false);
            return EzSkillTagUtil.FromAxes(system, rulesetOnlineId, values).ToArray();
        }

        private static EzSkillTag[] getTagsFromAnalysis(
            EzAnalysisSystem system,
            int rulesetOnlineId,
            in EzAnalysisResult analysis,
            bool useLnSkillAxes,
            double holdRatio,
            int keyCount)
            => useLnSkillAxes
                ? EzSkillTagUtil.FromLnAxes(analysis.AxesOf(EzAnalysisSystem.CSI), holdRatio, keyCount).ToArray()
                : EzSkillTagUtil.FromAnalysis(system, rulesetOnlineId, analysis).ToArray();
    }
}
