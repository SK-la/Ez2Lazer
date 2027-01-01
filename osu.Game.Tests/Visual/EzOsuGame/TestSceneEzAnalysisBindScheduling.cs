// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
using SongSelectScreen = osu.Game.Screens.Select.SongSelect;

namespace osu.Game.Tests.Visual.EzOsuGame
{
    /// <summary>
    /// 已存切片离开调用线程并立即回填。live pass 仍遵守 debounce。延迟内取消不得回填。
    /// </summary>
    [TestFixture]
    public partial class TestSceneEzAnalysisBindScheduling : OsuTestScene
    {
        [Resolved]
        private EzAnalysisCache cache { get; set; } = null!;

        [Resolved]
        private EzAnalysisPersistentStore store { get; set; } = null!;

        [Resolved]
        private EzAnalysisLiveCache live { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager config { get; set; } = null!;

        private bool previousRec;
        private bool previousSqlite;
        private double immediateMax;
        private IBindable<EzAnalysisResult> bound = null!;
        private ProbeCache? probe;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            previousRec = config.Get<bool>(Ez2Setting.EzAnalysisRecEnabled);
            previousSqlite = config.Get<bool>(Ez2Setting.EzAnalysisSqliteEnabled);

            // One ruleset change for the whole fixture. Doing it per bind schedules a zero-delay refresh.
            Ruleset.Value = new ManiaRuleset().RulesetInfo;
        }

        [TearDown]
        public void TearDown() => Schedule(() =>
        {
            config.SetValue(Ez2Setting.EzAnalysisRecEnabled, previousRec);
            config.SetValue(Ez2Setting.EzAnalysisSqliteEnabled, previousSqlite);
            SelectedMods.SetDefault();
            probe?.Expire();
            probe = null;
        });

        [Test]
        public void TestStoredSliceDoesNotWaitForDebounce()
        {
            const int delay = 2_000;
            long startedAt = 0;
            long arrivedAt = -1;

            AddStep("bind stored mania slice", () =>
            {
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 19));

                startedAt = Stopwatch.GetTimestamp();
                arrivedAt = -1;
                bound = cache.GetBindableAnalysis(beatmap, CancellationToken.None, delay);
                immediateMax = bound.Value.MaxKps;
                bound.BindValueChanged(change =>
                {
                    if (change.NewValue.MaxKps == 19 && columnCount(change.NewValue, 4) == 10 && arrivedAt < 0)
                        arrivedAt = Stopwatch.GetTimestamp();
                });
            });

            AddAssert("calling stack did not apply the slice", () => immediateMax == 0);
            AddUntilStep("stored kps and column counts applied", () => arrivedAt >= 0);
            AddAssert("stored slice did not wait out the debounce", () => elapsedMs(startedAt, arrivedAt) < 500);
        }

        [Test]
        public void TestCancellationDuringDebouncePublishesNothing()
        {
            var cts = new CancellationTokenSource();
            bool waited = false;

            AddStep("cancel during debounce", () =>
            {
                waited = false;
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 23));

                cts = new CancellationTokenSource();
                bound = cache.GetBindableAnalysis(beatmap, cts.Token, SongSelectScreen.DIFFICULTY_CALCULATION_DEBOUNCE);
                immediateMax = bound.Value.MaxKps;
                cts.Cancel();

                Scheduler.AddDelayed(() => waited = true, SongSelectScreen.DIFFICULTY_CALCULATION_DEBOUNCE + 250);
            });

            AddAssert("calling stack did not apply the slice", () => immediateMax == 0);
            AddUntilStep("debounce window elapsed", () => waited);
            AddAssert("cancelled request published nothing", () => bound.Value.MaxKps == 0);
        }

        [Test]
        public void TestSessionHitDoesNotWaitForDebounce()
        {
            double startedAt = 0;
            double arrivedAt = -1;

            AddStep("bind session hit with a long debounce", () =>
            {
                var beatmap = prepareChart();
                var rulesetId = beatmap.Ruleset.OnlineID;
                var cached = createSlice(4, 77);

                live.Set(
                    new EzAnalysisLiveCache.AnalysisKey(beatmap.Hash, rulesetId, EzAnalysisLookupCache.ComputeModsSignature(SelectedMods.Value)),
                    cached);

                startedAt = Time.Current;
                arrivedAt = -1;

                bound = cache.GetBindableAnalysis(beatmap, CancellationToken.None, 2_000);
                immediateMax = bound.Value.MaxKps;
                bound.BindValueChanged(change =>
                {
                    if (change.NewValue.MaxKps == 77)
                        arrivedAt = Time.Current;
                });
            });

            AddAssert("calling stack did not apply the session hit", () => immediateMax == 0);
            AddUntilStep("session hit published", () => arrivedAt >= 0);
            AddAssert("session hit did not wait out the debounce", () => arrivedAt - startedAt < 500);
        }

        [Test]
        public void TestModdedRequestDoesNotPublishStoredSlice()
        {
            bool waited = false;

            AddStep("bind stored slice under a mod", () =>
            {
                waited = false;
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 31));
                SelectedMods.Value = new Mod[] { new ManiaModDoubleTime() };

                bound = cache.GetBindableAnalysis(beatmap, CancellationToken.None, SongSelectScreen.DIFFICULTY_CALCULATION_DEBOUNCE);
                immediateMax = bound.Value.MaxKps;

                Scheduler.AddDelayed(() => waited = true, SongSelectScreen.DIFFICULTY_CALCULATION_DEBOUNCE + 250);
            });

            AddAssert("calling stack did not apply the slice", () => immediateMax == 0);
            AddUntilStep("debounce window elapsed", () => waited);
            AddAssert("modded request did not publish the stored slice", () => bound.Value.MaxKps == 0);
        }

        [Test]
        public void TestLivePassStillDebouncesWhileStoredSliceDoesNot()
        {
            const int delay = 500;
            long startedAt = 0;
            long sliceAt = -1;
            long liveAt = -1;

            AddStep("load probe", () =>
            {
                probe?.Expire();
                probe = new ProbeCache();
                LoadComponentAsync(probe, Add);
            });

            AddUntilStep("probe loaded", () => probe!.IsLoaded);

            AddStep("bind stored slice with a debounced live pass", () =>
            {
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 19));

                startedAt = Stopwatch.GetTimestamp();
                sliceAt = -1;
                liveAt = -1;
                probe!.LivePassStartedTimestamp = -1;

                bound = probe.GetBindableAnalysis(beatmap, CancellationToken.None, delay);
                immediateMax = bound.Value.MaxKps;
                bound.BindValueChanged(change =>
                {
                    if (change.NewValue.MaxKps == 19 && sliceAt < 0)
                        sliceAt = Stopwatch.GetTimestamp();

                    if (change.NewValue.MaxKps == 99 && liveAt < 0)
                        liveAt = Stopwatch.GetTimestamp();
                });
            });

            AddAssert("calling stack did not apply the slice", () => immediateMax == 0);
            AddUntilStep("stored slice published", () => sliceAt >= 0);
            AddAssert("stored slice did not wait out the debounce", () => elapsedMs(startedAt, sliceAt) < 250);
            AddUntilStep("live pass published", () => liveAt >= 0);
            AddAssert("live pass waited out the debounce", () => elapsedMs(startedAt, probe!.LivePassStartedTimestamp) >= 400);
            AddAssert("stored slice arrived before the live pass", () => sliceAt < liveAt);
        }

        [Test]
        public void TestCancellationDropsPreviewWhileLivePassIsPending()
        {
            var cts = new CancellationTokenSource();
            bool waited = false;

            AddStep("load probe", () =>
            {
                probe?.Expire();
                probe = new ProbeCache();
                LoadComponentAsync(probe, Add, cts.Token);
            });

            AddUntilStep("probe loaded", () => probe!.IsLoaded);

            AddStep("cancel before either result is published", () =>
            {
                waited = false;
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 23));

                cts = new CancellationTokenSource();
                bound = probe!.GetBindableAnalysis(beatmap, cts.Token, SongSelectScreen.DIFFICULTY_CALCULATION_DEBOUNCE);
                immediateMax = bound.Value.MaxKps;
                cts.Cancel();

                Scheduler.AddDelayed(() => waited = true, SongSelectScreen.DIFFICULTY_CALCULATION_DEBOUNCE + 250);
            });

            AddAssert("calling stack did not apply the slice", () => immediateMax == 0);
            AddUntilStep("debounce window elapsed", () => waited);
            AddAssert("cancelled request published nothing", () => bound.Value.MaxKps == 0);
            AddAssert("cancelled request did not start the live pass", () => probe!.LivePassStartedTimestamp < 0);
        }

        [Test]
        public void TestStoredSliceRemainsWhenLivePassReturnsNothing()
        {
            const int delay = 200;
            long arrivedAt = -1;

            AddStep("load probe that yields no live pass", () =>
            {
                probe?.Expire();
                probe = new ProbeCache(returnLiveResult: false);
                LoadComponentAsync(probe, Add);
            });

            AddUntilStep("probe loaded", () => probe!.IsLoaded);

            AddStep("bind stored slice", () =>
            {
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 19));

                arrivedAt = -1;
                bound = probe!.GetBindableAnalysis(beatmap, CancellationToken.None, delay);
                immediateMax = bound.Value.MaxKps;
                bound.BindValueChanged(change =>
                {
                    if (change.NewValue.MaxKps == 19 && columnCount(change.NewValue, 4) == 10 && arrivedAt < 0)
                        arrivedAt = Stopwatch.GetTimestamp();
                });
            });

            AddAssert("calling stack did not apply the slice", () => immediateMax == 0);
            AddUntilStep("stored slice published", () => arrivedAt >= 0);
            AddUntilStep("empty live pass has finished", () => probe!.LivePassStartedTimestamp >= 0);
            AddAssert("empty live pass left the stored slice in place", () => bound.Value.MaxKps == 19 && columnCount(bound.Value, 4) == 10);
        }

        [Test]
        public void TestModChangeDropsNoModSliceWhenLivePassReturnsNothing()
        {
            AddStep("load probe that yields no live pass", () =>
            {
                probe?.Expire();
                probe = new ProbeCache(returnLiveResult: false);
                LoadComponentAsync(probe, Add);
            });

            AddUntilStep("probe loaded", () => probe!.IsLoaded);

            AddStep("bind stored NoMod slice", () =>
            {
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 19));
                bound = probe!.GetBindableAnalysis(beatmap, CancellationToken.None, 2_000);
            });

            AddUntilStep("stored slice published", () => bound.Value.MaxKps == 19);

            AddStep("enable a mod", () => SelectedMods.Value = new Mod[] { new ManiaModDoubleTime() });

            AddUntilStep("NoMod slice dropped", () => bound.Value.MaxKps == 0);
            AddAssert("modded request did not keep the NoMod column counts", () => columnCount(bound.Value, 4) < 0);
        }

        [Test]
        public void TestModChangeDropsFinishedNoModLiveResult()
        {
            AddStep("load probe that only answers NoMod live passes", () =>
            {
                probe?.Expire();
                // 有 Mod 时 live 返回 null，避免同帧又写回非空，掩盖「定稿 NoMod 被清掉」。
                probe = new ProbeCache(returnLiveResult: true, liveOnlyWithoutMods: true);
                LoadComponentAsync(probe, Add);
            });

            AddUntilStep("probe loaded", () => probe!.IsLoaded);

            AddStep("bind until live NoMod result is final", () =>
            {
                var beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 19));
                bound = probe!.GetBindableAnalysis(beatmap, CancellationToken.None, 100);
            });

            AddUntilStep("live NoMod result published", () => bound.Value.MaxKps == 99);

            AddStep("enable a mod", () => SelectedMods.Value = new Mod[] { new ManiaModDoubleTime() });

            AddUntilStep("finished NoMod result dropped", () => bound.Value.MaxKps == 0);
            AddAssert("modded request did not keep the NoMod column counts", () => columnCount(bound.Value, 4) < 0);
        }

        private static double elapsedMs(long startedTimestamp, long endedTimestamp)
            => (endedTimestamp - startedTimestamp) * 1000d / Stopwatch.Frequency;

        private BeatmapInfo prepareChart()
        {
            SelectedMods.SetDefault();
            config.SetValue(Ez2Setting.EzAnalysisSqliteEnabled, true);
            config.SetValue(Ez2Setting.EzAnalysisRecEnabled, false);

            var ruleset = Ruleset.Value;

            return new BeatmapInfo
            {
                ID = Guid.NewGuid(),
                Hash = Guid.NewGuid().ToString(),
                MD5Hash = Guid.NewGuid().ToString(),
                Ruleset = ruleset,
                DifficultyName = "analysis-schedule",
            };
        }

        private static EzAnalysisResult createSlice(double averageKps, double maxKps)
            => new EzAnalysisResult(
                new KpsSummary(averageKps, maxKps, new List<double> { averageKps, maxKps }),
                new EzManiaSummary(new Dictionary<int, int> { [4] = 10 }, null));

        private static int columnCount(EzAnalysisResult result, int column)
            => result.ManiaSummary?.ColumnCounts.TryGetValue(column, out int count) == true ? count : -1;

        private partial class ProbeCache : EzAnalysisCache
        {
            private readonly EzAnalysisResult? liveResult;
            private readonly bool liveOnlyWithoutMods;

            public long LivePassStartedTimestamp = -1;

            public ProbeCache(bool returnLiveResult = true, bool liveOnlyWithoutMods = false)
                : base(new EzAnalysisLiveCache())
            {
                liveResult = returnLiveResult ? createSlice(1, 99) : null;
                this.liveOnlyWithoutMods = liveOnlyWithoutMods;
            }

            protected override bool UseLivePass => true;

            protected override Task<EzAnalysisResult?> ComputeValueAsync(EzAnalysisLookupCache lookup, CancellationToken cancellationToken = default)
            {
                LivePassStartedTimestamp = Stopwatch.GetTimestamp();
                cancellationToken.ThrowIfCancellationRequested();

                if (liveOnlyWithoutMods && lookup.OrderedMods.Length > 0)
                    return Task.FromResult<EzAnalysisResult?>(null);

                return Task.FromResult(liveResult);
            }
        }
    }
}
