// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Database;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Online;
using osu.Game.Online.Placeholders;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.Ranking;
using Realms;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsHitEventsBackfill : OsuTestScene
    {
        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached(typeof(IBindable<ScoreBasedUserStatisticsUpdate>))]
        private readonly Bindable<ScoreBasedUserStatisticsUpdate?> statisticsUpdate = new Bindable<ScoreBasedUserStatisticsUpdate?>();

        [Cached(typeof(IBindable<PerformanceBreakdown?>))]
        private readonly Bindable<PerformanceBreakdown?> breakdown = new Bindable<PerformanceBreakdown?>();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Cached]
        private readonly EzResultsScoreDataCache scoreDataCache = new EzResultsScoreDataCache();

        private CountingBackfillLoader loader = null!;
        private ScoreInfoPanel panel = null!;
        private EzResultsHealthGraph healthGraph = null!;
        private ScoreInfo currentScore = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            Dependencies.Cache(Realm);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            realm.Run(r =>
            {
                var beatmapInfo = r.All<BeatmapInfo>()
                                   .Filter($"{nameof(BeatmapInfo.Ruleset)}.{nameof(RulesetInfo.OnlineID)} = $0 AND {nameof(BeatmapInfo.StatusInt)} = 1", 0)
                                   .FirstOrDefault();

                if (beatmapInfo != null)
                    Beatmap.Value = beatmaps.GetWorkingBeatmap(beatmapInfo);
            });
        }

        [Test]
        public void TestStoredScoreBackfillPopulatesPageTwoAndHud()
        {
            AddStep("attach counting loader", () =>
            {
                loader = new CountingBackfillLoader();
                scoreDataCache.Attach(loader);
            });
            AddStep("set stored score without replay data", () =>
            {
                currentScore = TestResources.CreateTestScoreInfo(new OsuRuleset().RulesetInfo);
                currentScore.BeatmapInfo = Beatmap.Value.BeatmapInfo;
                currentScore.Ruleset = new OsuRuleset().RulesetInfo;
                currentScore.HitEvents.Clear();
                currentScore.HealthGraph.Clear();
                score.Value = currentScore;
            });
            AddStep("create page two and hud consumers", () => Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Children = new Drawable[]
                {
                    healthGraph = new EzResultsHealthGraph
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                    },
                    panel = new ScoreInfoPanel(),
                },
            });

            AddUntilStep("score hit events backfilled", () => currentScore.HitEvents.Count > 0);
            AddUntilStep("score health graph simulated", () => currentScore.HealthGraph.Count > 0);
            AddUntilStep("hud health curve loaded", () => healthGraph.ChildrenOfType<EzResultsHealthGraph.HealthCurve>().Any());
            AddUntilStep("timing statistics visible", () => panel.ChildrenOfType<TimingStatisticsPanel>().Any(p => p.Alpha > 0));
            AddUntilStep("health graph panel loaded", () => panel.ChildrenOfType<HealthGraphPanel>().Any());
            AddAssert("no replay placeholder", () => !panel.ChildrenOfType<MessagePlaceholder>().Any());
            AddAssert("backfill ran once", () => loader.HitEventGenerations == 1);
        }

        private class CountingBackfillLoader : EzResultsScoreDataLoader
        {
            public int HitEventGenerations;

            public CountingBackfillLoader()
                : base(null, null, null, true)
            {
            }

            internal override Task<IBeatmap?> LoadPlayableBeatmapAsync(ScoreInfo score, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<IBeatmap?>(new Beatmap());
            }

            internal override Task<List<HitEvent>?> GenerateHitEventsAsync(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref HitEventGenerations);
                cancellationToken.ThrowIfCancellationRequested();

                var hitEvents = TestSceneStatisticsPanel.CreatePositionDistributedHitEvents();
                var controlPoints = new ControlPointInfo();
                var difficulty = new BeatmapDifficulty();

                foreach (var hitEvent in hitEvents)
                    hitEvent.HitObject.ApplyDefaults(controlPoints, difficulty, cancellationToken);

                return Task.FromResult<List<HitEvent>?>(hitEvents);
            }
        }
    }
}
