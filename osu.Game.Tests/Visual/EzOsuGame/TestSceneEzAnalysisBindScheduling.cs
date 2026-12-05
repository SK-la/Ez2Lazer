// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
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
    /// 面板绑定的已存切片必须离开调用线程，并遵守同一次选歌 debounce。取消发生在延迟内时不得回填。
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
        });

        [Test]
        public void TestStoredSliceArrivesAfterDebounceOffTheCallingStack()
        {
            BeatmapInfo beatmap = null!;

            AddStep("bind stored mania slice", () =>
            {
                beatmap = prepareChart();
                store.Store(beatmap, createSlice(3, 19));

                bound = cache.GetBindableAnalysis(beatmap, CancellationToken.None, SongSelectScreen.DIFFICULTY_CALCULATION_DEBOUNCE);
                immediateMax = bound.Value.MaxKps;
            });

            AddAssert("calling stack did not apply the slice", () => immediateMax == 0);
            AddUntilStep("stored kps and column counts applied", () => bound.Value.MaxKps == 19 && columnCount(bound.Value, 4) == 10);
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
    }
}
