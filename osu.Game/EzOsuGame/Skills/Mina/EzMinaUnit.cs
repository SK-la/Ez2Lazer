// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Skills.Mina
{
    /// <summary>
    /// Runs the Mina system for one chart: gate, convert, call the Mina engine, hand the vector to the store.
    /// </summary>
    /// <remarks>
    /// Write path: rates through <see cref="EzAnalysisComputation.ComputeMinaAxes"/>, the same entry the live pass
    /// uses, then stores. Live reads still go through the analysis cache.
    /// </remarks>
    public sealed class EzMinaUnit
    {
        // Baseline PP binds judgements in place; keep this instance separate from the shared cache and SSR maintenance.
        private const int binding_scope = 3001;

        private readonly BeatmapManager beatmapManager;
        private readonly EzChartSkillStore skillStore;

        public EzMinaUnit(BeatmapManager beatmapManager, EzChartSkillStore skillStore)
        {
            this.beatmapManager = beatmapManager;
            this.skillStore = skillStore;
        }

        /// <summary>Revision the stored Mina rows are stamped with.</summary>
        public int Revision => EzMinaEngine.VERSION;

        public IReadOnlyDictionary<string, double>? ComputeAndStore(BeatmapInfo beatmapInfo)
        {
            var section = TryCompute(beatmapInfo);

            if (section == null)
                return null;

            switch (section)
            {
                case EzMinaMaintenanceSection.Vector(var vector, _, _):
                    skillStore.ApplyMinaSection(beatmapInfo.Hash, beatmapInfo.ID, section);
                    return toDictionary(vector);

                case EzMinaMaintenanceSection.Unrateable:
                    skillStore.ApplyMinaSection(beatmapInfo.Hash, beatmapInfo.ID, section);
                    return null;

                case EzMinaMaintenanceSection.Skipped:
                case EzMinaMaintenanceSection.TransientFailure:
                default:
                    return null;
            }
        }

        /// <summary>CPU-only half of Mina maintenance for parallel passes.</summary>
        public EzMinaMaintenanceSection? TryCompute(BeatmapInfo beatmapInfo)
        {
            ArgumentNullException.ThrowIfNull(beatmapInfo);

            if (beatmapInfo.Ruleset.OnlineID != 3)
                return new EzMinaMaintenanceSection.Skipped();

            if (!beatmapInfo.Ruleset.Available)
                beatmapInfo.Ruleset.Available = true;

            var storedMina = tryGetCurrentMinaAxes(beatmapInfo);

            if (storedMina is { HasRating: true } cached)
            {
                double? storedStar = cached.Vector.Overall > 0 ? EzMinaStarRatingScale.ToStarRating(cached.Vector.Overall) : null;

                if (beatmapInfo.EzRatingData.MinaPP >= 0)
                    return new EzMinaMaintenanceSection.Vector(cached.Vector, storedStar, beatmapInfo.EzRatingData.MinaPP);

                try
                {
                    var working = beatmapManager.GetWorkingBeatmap(beatmapInfo);

                    if (!working.BeatmapInfo.Ruleset.Available)
                        working.BeatmapInfo.Ruleset.Available = true;

                    IBeatmap ratingPlayable = EzPlayableBeatmapCache.GetBound(working, working.BeatmapInfo.Ruleset, null, binding_scope, static _ => { });
                    double pp = storedStar is double cachedStar
                        ? EzAnalysisComputation.ComputeBaselinePerformancePointsForRating(beatmapManager, beatmapInfo, cachedStar, ratingPlayable)
                        : 0;

                    return new EzMinaMaintenanceSection.Vector(cached.Vector, storedStar, double.IsFinite(pp) && pp >= 0 ? pp : 0);
                }
                catch (Exception e) when (e is not ObjectDisposedException)
                {
                    Logger.Log($"[EzSkills] Mina rating repair cannot load {beatmapInfo} ({e.Message}); settling missing PP.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                    return new EzMinaMaintenanceSection.Vector(cached.Vector, storedStar, 0);
                }
            }

            IBeatmap playable;

            try
            {
                var working = beatmapManager.GetWorkingBeatmap(beatmapInfo);

                if (!working.BeatmapInfo.Ruleset.Available)
                    working.BeatmapInfo.Ruleset.Available = true;

                playable = EzPlayableBeatmapCache.GetBound(working, working.BeatmapInfo.Ruleset, null, binding_scope, static _ => { });
            }
            catch (Exception e) when (e is not ObjectDisposedException)
            {
                Logger.Log($"[EzSkills] Mina cannot load {beatmapInfo} ({e.Message}); settling as unrateable.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return new EzMinaMaintenanceSection.Unrateable();
            }

            int keyCount = EzHoldMetrics.ResolveKeyCount(playable);

            if (!EzMinaEngine.IsSupportedKeyCount(keyCount))
            {
                Logger.Log($"[EzSkills] Mina unsupported keymode {keyCount} for {beatmapInfo}; settling as unrateable.", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return new EzMinaMaintenanceSection.Unrateable();
            }

            var mina = EzAnalysisComputation.ComputeMinaAxes(beatmapInfo.Ruleset.OnlineID, playable, 1);

            if (mina is not { } result)
            {
                Logger.Log($"[EzSkills] Mina compute failed for {beatmapInfo} (keys={keyCount})", Ez2ConfigManager.LOGGER_NAME, LogLevel.Error);
                return new EzMinaMaintenanceSection.TransientFailure();
            }

            if (result.Unrateable || !result.HasRating)
            {
                Logger.Log($"[EzSkills] Mina zero vector for {beatmapInfo} (keys={keyCount})", Ez2ConfigManager.LOGGER_NAME, LogLevel.Debug);
                return new EzMinaMaintenanceSection.Unrateable();
            }

            double? star = result.StarRating is double packStar && double.IsFinite(packStar) && packStar > 0
                ? packStar
                : result.Vector.Overall > 0
                    ? EzMinaStarRatingScale.ToStarRating(result.Vector.Overall)
                    : null;

            double? performancePoints = result.PerformancePoints is double packPp && double.IsFinite(packPp) && packPp >= 0
                ? packPp
                : null;

            if (performancePoints == null && star is double minaStar)
            {
                double computed = EzAnalysisComputation.ComputeBaselinePerformancePointsForRating(beatmapManager, beatmapInfo, minaStar, playable);

                if (double.IsFinite(computed) && computed >= 0)
                    performancePoints = computed;
            }

            return new EzMinaMaintenanceSection.Vector(result.Vector, star, star.HasValue ? performancePoints ?? 0 : null);
        }

        private EzAnalysisComputation.MinaResult? tryGetCurrentMinaAxes(BeatmapInfo beatmapInfo)
        {
            if (string.IsNullOrEmpty(beatmapInfo.Hash))
                return null;

            var rows = skillStore.GetBeatmapSkillsForHashes(
                new[] { beatmapInfo.Hash },
                EzAnalysisSystem.Mina,
                beatmapInfo.Ruleset.OnlineID,
                EzMinaEngine.VERSION);

            if (!rows.TryGetValue(beatmapInfo.Hash, out var values))
                return null;

            var vector = new EzMinaSkillAxisData(
                read(EzMinaSkillAxis.Overall),
                read(EzMinaSkillAxis.Stream),
                read(EzMinaSkillAxis.Jumpstream),
                read(EzMinaSkillAxis.Handstream),
                read(EzMinaSkillAxis.Stamina),
                read(EzMinaSkillAxis.JackSpeed),
                read(EzMinaSkillAxis.Chordjack),
                read(EzMinaSkillAxis.Technical));

            foreach (EzMinaSkillAxis axis in EzMinaSkillAxisExtensions.All)
            {
                if (!double.IsFinite(vector.Get(axis)))
                    return null;
            }

            return new EzAnalysisComputation.MinaResult(values, vector);

            double read(EzMinaSkillAxis axis)
                => values.TryGetValue(axis.ToMetaId(), out double value) && double.IsFinite(value) ? value : double.NaN;
        }

        private static Dictionary<string, double> toDictionary(EzMinaSkillAxisData vector)
        {
            var result = new Dictionary<string, double>(StringComparer.Ordinal);

            foreach (var (axis, value) in vector.Enumerate())
                result[axis.ToMetaId()] = value;

            return result;
        }

        public static IReadOnlyDictionary<string, double> ToSkillDictionary(EzMinaSkillAxisData vector) => toDictionary(vector);

        /// <summary>
        /// Requires every axis the Mina engine declares. Adding an axis cannot leave this check silently accepting
        /// a partial row set.
        /// </summary>
        public static bool IsCurrentMinaCache(IReadOnlyDictionary<string, double> existing)
        {
            if (existing.Count == 0)
                return false;

            foreach (var axis in EzMinaSkillAxisExtensions.All)
            {
                if (!existing.ContainsKey(axis.ToMetaId()))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Complete Mina or a settled miss — BDSP should not reprocess. A settled miss is never a valid read
        /// cache (<see cref="IsCurrentMinaCache"/> stays false).
        /// </summary>
        public static bool IsSettledMinaCache(EzSkillRowState state, IReadOnlyDictionary<string, double> existing) => state == EzSkillRowState.Unrateable || IsCurrentMinaCache(existing);
    }
}
