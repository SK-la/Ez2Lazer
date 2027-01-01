// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Skills;
using osu.Game.Online.API;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Beatmaps
{
    public class BeatmapUpdater : IBeatmapUpdater
    {
        private readonly IWorkingBeatmapCache workingBeatmapCache;

        private readonly BeatmapManager? beatmapManager;

        private readonly BeatmapDifficultyCache difficultyCache;

        private readonly EzAnalysisCache ezAnalysisCache;

        private readonly EzChartSkillStore chartSkillStore;

        private readonly BeatmapUpdaterMetadataLookup metadataLookup;

        private const int update_queue_request_concurrency = 4;

        private readonly ThreadedTaskScheduler updateScheduler = new ThreadedTaskScheduler(update_queue_request_concurrency, nameof(BeatmapUpdaterMetadataLookup));
        private readonly ThreadedTaskScheduler realtimeAnalysisScheduler = new ThreadedTaskScheduler(1, $"{nameof(BeatmapUpdater)}RealtimeAnalysis");

        private readonly Lock realtimeAnalysisLock = new Lock();

        private readonly Dictionary<Guid, RealtimeAnalysisBackfillRequest> realtimeAnalysisRequests = new Dictionary<Guid, RealtimeAnalysisBackfillRequest>();

        public BeatmapUpdater(IWorkingBeatmapCache workingBeatmapCache,
                              BeatmapDifficultyCache difficultyCache,
                              EzAnalysisCache ezAnalysisCache,
                              EzChartSkillStore chartSkillStore,
                              IAPIProvider api,
                              LocalCachedBeatmapMetadataSource localMetadataCache)
        {
            this.workingBeatmapCache = workingBeatmapCache;
            beatmapManager = workingBeatmapCache as BeatmapManager;
            this.difficultyCache = difficultyCache;
            this.ezAnalysisCache = ezAnalysisCache;
            this.chartSkillStore = chartSkillStore;

            metadataLookup = new BeatmapUpdaterMetadataLookup(api, localMetadataCache);
        }

        public void Queue(Live<BeatmapSetInfo> beatmapSet, MetadataLookupScope lookupScope = MetadataLookupScope.LocalCacheFirst)
        {
            Logger.Log($"Queueing change for local beatmap {beatmapSet}");
            Task.Factory.StartNew(() =>
            {
                beatmapSet.PerformRead(b => ProcessForRuntimeUpdate(b, lookupScope));
                QueueRealtimeAnalysisBackfill(beatmapSet);
            }, CancellationToken.None, TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously, updateScheduler);
        }

        public void Process(BeatmapSetInfo beatmapSet, MetadataLookupScope lookupScope = MetadataLookupScope.LocalCacheFirst)
            => process(beatmapSet, lookupScope, updateBaselineRatings: true);

        public void ProcessForRuntimeUpdate(BeatmapSetInfo beatmapSet, MetadataLookupScope lookupScope = MetadataLookupScope.LocalCacheFirst)
            => process(beatmapSet, lookupScope, updateBaselineRatings: false);

        private void process(BeatmapSetInfo beatmapSet, MetadataLookupScope lookupScope, bool updateBaselineRatings)
        {
            beatmapSet.Realm!.Write(_ =>
            {
                // Before we use below, we want to invalidate.
                workingBeatmapCache.Invalidate(beatmapSet);

                if (lookupScope != MetadataLookupScope.None)
                    metadataLookup.Update(beatmapSet, lookupScope == MetadataLookupScope.OnlineFirst);

                foreach (BeatmapInfo beatmap in beatmapSet.Beatmaps)
                {
                    var working = workingBeatmapCache.GetWorkingBeatmap(beatmap);

                    difficultyCache.Invalidate(beatmap, working.BeatmapInfo);
                    ezAnalysisCache.Invalidate(beatmap, working.BeatmapInfo);

                    beatmap.UpdateStatisticsFromBeatmap(working.Beatmap);

                    var tagSummary = EzBeatmapTagParser.Parse(working);
                    beatmap.HasVideo = tagSummary.HasVideo;
                    beatmap.HasStoryboard = tagSummary.HasStoryboard;

                    if (updateBaselineRatings)
                    {
                        var ruleset = working.BeatmapInfo.Ruleset.CreateInstance();
                        var calculator = ruleset.CreateDifficultyCalculator(working);

                        EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.Official, calculator.Calculate().StarRating);
                        updateSunnyStarRating(beatmap);
                        updatePerformancePoints(beatmap, working);
                    }
                }

                // And invalidate again afterwards as re-fetching the most up-to-date database metadata will be required.
                workingBeatmapCache.Invalidate(beatmapSet);
            });
        }

        public void QueueRealtimeAnalysisBackfill(Live<BeatmapSetInfo> beatmapSet)
        {
            bool schedule;

            lock (realtimeAnalysisLock)
            {
                if (realtimeAnalysisRequests.TryGetValue(beatmapSet.ID, out var request))
                {
                    request.BeatmapSet = beatmapSet;
                    request.RunAgain = true;
                    schedule = false;
                }
                else
                {
                    realtimeAnalysisRequests.Add(beatmapSet.ID, new RealtimeAnalysisBackfillRequest(beatmapSet));
                    schedule = true;
                }
            }

            if (schedule)
            {
                Task.Factory.StartNew(
                    () => runRealtimeAnalysisBackfill(beatmapSet.ID),
                    CancellationToken.None,
                    TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously,
                    realtimeAnalysisScheduler);
            }
        }

        private void runRealtimeAnalysisBackfill(Guid beatmapSetId)
        {
            Live<BeatmapSetInfo> beatmapSet;

            lock (realtimeAnalysisLock)
            {
                if (!realtimeAnalysisRequests.TryGetValue(beatmapSetId, out var request))
                    return;

                beatmapSet = request.BeatmapSet;
                request.RunAgain = false;
            }

            try
            {
                processRealtimeAnalysisBackfill(beatmapSet);
            }
            catch (ObjectDisposedException)
            {
                // A newer live snapshot may have joined this request while the disposed one was being processed.
            }
            catch (Exception e)
            {
                Logger.Error(e, $"[BeatmapUpdater] Realtime Ez analysis backfill failed for set {beatmapSetId}.");
            }

            bool runAgain;

            lock (realtimeAnalysisLock)
            {
                if (realtimeAnalysisRequests.TryGetValue(beatmapSetId, out var request) && request.RunAgain)
                {
                    request.RunAgain = false;
                    runAgain = true;
                }
                else
                {
                    realtimeAnalysisRequests.Remove(beatmapSetId);
                    runAgain = false;
                }
            }

            if (runAgain)
            {
                Task.Factory.StartNew(
                    () => runRealtimeAnalysisBackfill(beatmapSetId),
                    CancellationToken.None,
                    TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously,
                    realtimeAnalysisScheduler);
            }
        }

        private void processRealtimeAnalysisBackfill(Live<BeatmapSetInfo> beatmapSet)
        {
            BeatmapInfo[] snapshots = beatmapSet.PerformRead(set => set.Beatmaps.Select(static beatmap => beatmap.Detach()).ToArray());
            var updates = new List<EzChartSkillStore.RealtimeAnalysisInput>(snapshots.Length);
            List<EzChartSkillStore.RealtimeAnalysisFailureInput>? failures = null;

            foreach (var beatmap in snapshots)
            {
                if (string.IsNullOrEmpty(beatmap.Hash))
                    continue;

                try
                {
                    var working = workingBeatmapCache.GetWorkingBeatmap(beatmap);
                    var lookup = new EzAnalysisLookupCache(beatmap, beatmap.Ruleset, mods: null);
                    var analysis = EzAnalysisComputation.Compute(working, lookup);

                    updates.Add(new EzChartSkillStore.RealtimeAnalysisInput(
                        beatmap.ID,
                        beatmap.Hash,
                        beatmap.Ruleset.ShortName,
                        beatmap.Ruleset.OnlineID,
                        analysis));
                }
                catch (ObjectDisposedException)
                {
                    // A newer live snapshot may have joined this request while the disposed one was being processed.
                }
                catch (Exception e)
                {
                    Logger.Error(e, $"[BeatmapUpdater] Full Ez analysis bundle failed for {beatmap}; pending Official pairs and applicable Sunny SR are settled at zero until manual rebuild.");
                    failures ??= new List<EzChartSkillStore.RealtimeAnalysisFailureInput>();
                    failures.Add(new EzChartSkillStore.RealtimeAnalysisFailureInput(
                        beatmap.ID,
                        beatmap.Hash,
                        beatmap.Ruleset.ShortName,
                        beatmap.Ruleset.OnlineID));
                }
            }

            var applied = failures == null
                ? chartSkillStore.ApplyRealtimeAnalysisBatch(updates)
                : chartSkillStore.ApplyRealtimeAnalysisBatch(updates, failures);

            if (applied.RatingChangedBeatmapIds.Count > 0)
            {
                var changedBeatmapIds = applied.RatingChangedBeatmapIds.ToHashSet();

                foreach (var beatmap in snapshots)
                {
                    if (changedBeatmapIds.Contains(beatmap.ID))
                        workingBeatmapCache.Invalidate(beatmap);
                }
            }

            ezAnalysisCache.InvalidatePersistedAnalysisBatch(applied.AnalysisResults);
        }

        private sealed class RealtimeAnalysisBackfillRequest
        {
            public Live<BeatmapSetInfo> BeatmapSet { get; set; }

            public bool RunAgain { get; set; }

            public RealtimeAnalysisBackfillRequest(Live<BeatmapSetInfo> beatmapSet)
            {
                BeatmapSet = beatmapSet;
            }
        }

        public void ProcessObjectCounts(BeatmapInfo beatmapInfo, MetadataLookupScope lookupScope = MetadataLookupScope.LocalCacheFirst)
        {
            beatmapInfo.Realm!.Write(_ =>
            {
                // Before we use below, we want to invalidate.
                workingBeatmapCache.Invalidate(beatmapInfo);

                var working = workingBeatmapCache.GetWorkingBeatmap(beatmapInfo);
                var beatmap = working.Beatmap;

                beatmapInfo.EndTimeObjectCount = beatmap.HitObjects.Count(h => h is IHasDuration);
                beatmapInfo.TotalObjectCount = beatmap.HitObjects.Count;

                // And invalidate again afterwards as re-fetching the most up-to-date database metadata will be required.
                workingBeatmapCache.Invalidate(beatmapInfo);
            });
        }

        private void updateSunnyStarRating(BeatmapInfo beatmap)
        {
            if (beatmapManager == null)
                return;

            EzRatingWriter.WriteSR(beatmap, EzAnalysisSystem.SSR, EzAnalysisComputation.ComputeBaselineSunnySRForRealm(beatmapManager, beatmap));
        }

        private void updatePerformancePoints(BeatmapInfo beatmap, WorkingBeatmap working)
        {
            if (beatmapManager == null)
                return;

            var lookup = new EzAnalysisLookupCache(beatmap, beatmap.Ruleset, mods: null);

            double points = EzAnalysisComputation.TryComputePerformancePoints(beatmapManager, lookup, CancellationToken.None, out double performancePoints)
                ? performancePoints
                : -1;

            EzRatingWriter.WritePP(beatmap, EzAnalysisSystem.Official, points);
        }

        #region Implementation of IDisposable

        public void Dispose()
        {
            if (metadataLookup.IsNotNull())
                metadataLookup.Dispose();

            if (updateScheduler.IsNotNull())
                updateScheduler.Dispose();

            if (realtimeAnalysisScheduler.IsNotNull())
                realtimeAnalysisScheduler.Dispose();
        }

        #endregion
    }
}
