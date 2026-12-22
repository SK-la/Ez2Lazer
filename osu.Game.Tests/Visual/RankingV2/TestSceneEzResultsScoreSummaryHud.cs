// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.EzOsuGame.Extensions;
using osu.Game.Overlays;
using osu.Game.Replays;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Online;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Extended;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    [NonParallelizable]
    public partial class TestSceneEzResultsScoreSummaryHud : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached(typeof(IBindable<ScoreBasedUserStatisticsUpdate>))]
        private readonly Bindable<ScoreBasedUserStatisticsUpdate?> statisticsUpdate = new Bindable<ScoreBasedUserStatisticsUpdate?>();

        [Cached(typeof(IBindable<PerformanceBreakdown?>))]
        private readonly Bindable<PerformanceBreakdown?> breakdown = new Bindable<PerformanceBreakdown?>();

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Cached]
        private readonly EzResultsEnvironmentAnalysis environmentAnalysis = new EzResultsEnvironmentAnalysis();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        private FakeReplaySession replaySession = null!;
        private ScoreInfo currentScore = null!;
        private ManiaBeatmap playableBeatmap = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            replaySession = new FakeReplaySession();
            playableBeatmap = createManiaBeatmap();
            environmentAnalysis.BeatmapLoader = (_, _) => Task.FromResult<IBeatmap?>(playableBeatmap);
            environmentAnalysis.ScoreResolver = info => new Score { ScoreInfo = info, Replay = new Replay() };
            environmentAnalysis.OffsetDebounceMilliseconds = 0;
            environmentAnalysis.Attach(ezConfig, null, null, replaySession, Scheduler);
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset environment", () =>
            {
                resetEnvironment();
                environmentAnalysis.OffsetDebounceMilliseconds = 0;
                previewState.IsLayoutEditorPreview = false;
            });
        }

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("reset environment", resetEnvironment);
        }

        [Test]
        public void TestHypotheticalJudgeModeUpdatesScoreSummaryHud()
            => assertEnvironmentChangeUpdatesHud("switch judge mode", () => ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC));

        [Test]
        public void TestHypotheticalHealthModeUpdatesScoreSummaryHud()
            => assertEnvironmentChangeUpdatesHud("switch health mode", () => ezConfig.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.IIDX_HD));

        [Test]
        public void TestHypotheticalOffsetPlusUpdatesScoreSummaryHud()
            => assertEnvironmentChangeUpdatesHud("change offset plus", () =>
            {
                ezConfig.SetValue(Ez2Setting.OffsetPlusMania, 21.0);
                environmentAnalysis.NotifyScoreDataChanged();
            });

        [Test]
        public void TestScoreSummaryHudFallsBackDuringLayoutEditorPreview()
        {
            EzResultsRankHud rank = null!;
            ArgonScoreStatisticsGrid grid = null!;
            ArgonTotalScorePanel total = null!;
            ScoreInfoPanel panel = null!;

            AddStep("enable preview and stored score", () =>
            {
                previewState.IsLayoutEditorPreview = true;
                currentScore = createManiaScore();
                score.Value = currentScore;
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("show score summary hud", () => Child = createHud(out rank, out grid, out total, out panel));
            AddUntilStep("stored values remain visible", () => storedHudVisible(rank, grid, total, panel));
            AddStep("switch judge mode", () => ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC));
            AddUntilStep("hypothetical snapshot published", () => environmentAnalysis.CurrentSnapshot.Value?.IsHypothetical == true);
            AddAssert("preview keeps stored summary", () => storedHudVisible(rank, grid, total, panel)
                                                            && currentScore.Rank == ScoreRank.S
                                                            && currentScore.Accuracy == 0.95);
            AddStep("disable preview", () => previewState.IsLayoutEditorPreview = false);
        }

        private void assertEnvironmentChangeUpdatesHud(string changeLabel, Action changeEnvironment)
        {
            EzResultsRankHud rank = null!;
            ArgonScoreStatisticsGrid grid = null!;
            ArgonTotalScorePanel total = null!;
            ScoreInfoPanel panel = null!;
            double storedAccuracy = 0;
            long storedTotal = 0;
            int storedCombo = 0;
            int storedHitEvents = 0;
            int storedHealth = 0;
            int storedJudge = 0;
            ScoreRank storedRank = ScoreRank.S;

            AddStep("set stored mania score", () =>
            {
                currentScore = createManiaScore();
                storedAccuracy = currentScore.Accuracy;
                storedTotal = currentScore.TotalScore;
                storedCombo = currentScore.MaxCombo;
                storedHitEvents = currentScore.HitEvents.Count;
                storedHealth = currentScore.HealthGraph.Count;
                storedJudge = currentScore.JudgeMode;
                storedRank = currentScore.Rank;
                score.Value = currentScore;
                environmentAnalysis.SetScore(currentScore);
            });
            AddStep("show score summary hud", () => Child = createHud(out rank, out grid, out total, out panel));
            AddUntilStep("stored summary loaded", () => storedHudVisible(rank, grid, total, panel));
            AddStep(changeLabel, changeEnvironment);
            AddUntilStep("hypothetical summary loaded", () => environmentAnalysis.CurrentSnapshot.Value?.IsHypothetical == true
                                                             && hypotheticalHudVisible(rank, grid, total, panel));
            AddAssert("rank hud keeps gold invariants", () => rankHudInvariantsHold(rank, ScoreRank.B));
            AddAssert("stored score remains unmodified", () => storedScoreUnchanged(storedAccuracy, storedTotal, storedCombo, storedHitEvents, storedHealth, storedJudge, storedRank));
        }

        private Drawable createHud(out EzResultsRankHud rank, out ArgonScoreStatisticsGrid grid, out ArgonTotalScorePanel total, out ScoreInfoPanel panel)
        {
            rank = new EzResultsRankHud
            {
                Size = new Vector2(220),
            };
            grid = new ArgonScoreStatisticsGrid
            {
                Scale = new Vector2(0.55f),
            };
            total = new ArgonTotalScorePanel
            {
                Scale = new Vector2(0.5f),
            };
            panel = new ScoreInfoPanel
            {
                Width = 0.9f,
            };

            return new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(12),
                Spacing = new Vector2(8),
                Children = new Drawable[] { rank, grid, total, panel },
            };
        }

        private bool storedHudVisible(EzResultsRankHud rank, ArgonScoreStatisticsGrid grid, ArgonTotalScorePanel total, ScoreInfoPanel panel)
            => rank.DisplayedRank == ScoreRank.S
               && gridShows(grid, "95.00%", "20")
               && total.ChildrenOfType<ArgonTotalScorePanel.TotalScoreCounter>().Any(counter => counter.DisplayedCount == 950000)
               && panelShows(panel, 950000, currentScore, HitResult.Perfect, 1);

        private bool hypotheticalHudVisible(EzResultsRankHud rank, ArgonScoreStatisticsGrid grid, ArgonTotalScorePanel total, ScoreInfoPanel panel)
        {
            var displayed = environmentAnalysis.CurrentSnapshot.Value?.DisplayScore;
            return displayed != null
                   && rank.DisplayedRank == ScoreRank.B
                   && gridShows(grid, "50.00%", "7")
                   && total.ChildrenOfType<ArgonTotalScorePanel.TotalScoreCounter>().Any(counter => counter.DisplayedCount == 123456)
                   && panelShows(panel, 123456, displayed, HitResult.Great, 1);
        }

        private static bool gridShows(ArgonScoreStatisticsGrid grid, string accuracy, string combo)
            => grid.ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().Any(cell => cell.Value.ToString() == accuracy)
               && grid.ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().Any(cell => cell.Value.ToString() == combo);

        private static bool panelShows(ScoreInfoPanel panel, long totalScore, IScoreInfo displayed, HitResult result, int count)
        {
            string caption = result.GetJudgeModeDisplayName(EzScoreInfoExtensions.ResolveDisplayJudgeMode(displayed as ScoreInfo)).ToString();
            string totalText = totalScore.ToString("N0");

            return panel.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == totalText)
                   && panel.ChildrenOfType<StatisticValue>().Any(value => value.Value.ToString() == count.ToString("N0")
                                                                          && value.Caption.ToString() == caption);
        }

        private static bool rankHudInvariantsHold(EzResultsRankHud rank, ScoreRank expected)
            => rank.DisplayedRank == expected
               && !rank.DisplayedSilver
               && rank.PlanetOrbitIndices.Keys.All(planet => planet is not ScoreRank.SH and not ScoreRank.XH)
               && rank.FrontOrbitsClearSun()
               && rank.PlanetsClearSun()
               && rank.SunLetterColour.R == EzResultsRankHud.RankLetterColour(expected).R
               && rank.SunLetterColour.G == EzResultsRankHud.RankLetterColour(expected).G
               && rank.SunLetterColour.B == EzResultsRankHud.RankLetterColour(expected).B;

        private bool storedScoreUnchanged(double accuracy, long total, int combo, int hitEvents, int health, int judge, ScoreRank rank)
            => currentScore.Accuracy == accuracy
               && currentScore.TotalScore == total
               && currentScore.MaxCombo == combo
               && currentScore.HitEvents.Count == hitEvents
               && currentScore.HealthGraph.Count == health
               && currentScore.JudgeMode == judge
               && currentScore.Rank == rank
               && currentScore.HitEvents.All(e => e.TimeOffset == 0);

        private void resetEnvironment()
        {
            ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.Lazer);
            ezConfig.SetValue(Ez2Setting.StdJudgeMode, EzEnumJudgeMode.Lazer);
            ezConfig.SetValue(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.Lazer);
            ezConfig.SetValue(Ez2Setting.OffsetPlusMania, 0.0);
            ezConfig.SetValue(Ez2Setting.OffsetPlusNonMania, 0.0);
            ezConfig.SetValue(Ez2Setting.JudgePrecedence, EzEnumJudgePrecedence.Earliest);
            ezConfig.SetValue(Ez2Setting.BmsPoorHitResultEnable, false);
        }

        private ScoreInfo createManiaScore()
        {
            var ruleset = new ManiaRuleset().RulesetInfo;
            var notes = playableBeatmap.HitObjects.Cast<Note>().ToList();

            var created = new ScoreInfo
            {
                Ruleset = ruleset,
                BeatmapInfo = Beatmap.Value.BeatmapInfo,
                Accuracy = 0.95,
                TotalScore = 950000,
                MaxCombo = 20,
                Rank = ScoreRank.S,
                Passed = true,
                JudgeMode = (int)EzEnumJudgeMode.Lazer,
                HealthMode = (int)EzEnumHealthMode.Lazer,
                GameplayEnvironmentSnapshot = new GameplayEnvironment
                {
                    JudgeMode = EzEnumJudgeMode.Lazer,
                    HealthMode = EzEnumHealthMode.Lazer,
                    JudgePrecedence = EzEnumJudgePrecedence.Earliest,
                    BmsPoorHitResultEnable = false,
                },
            };

            created.HitEvents.Add(new HitEvent(0, 1, HitResult.Perfect, notes[0], notes[0], null));
            created.HitEvents.Add(new HitEvent(0, 1, HitResult.Miss, notes[1], notes[0], null));
            created.HealthGraph.Add(new HealthValue(1000, 1));
            created.HealthGraph.Add(new HealthValue(2000, 1));
            created.Statistics[HitResult.Perfect] = 1;
            created.Statistics[HitResult.Miss] = 1;
            created.MaximumStatistics[HitResult.Perfect] = 2;
            return created;
        }

        private static ManiaBeatmap createManiaBeatmap()
        {
            var beatmap = new ManiaBeatmap(new StageDefinition(4))
            {
                HitObjects =
                {
                    new Note { StartTime = 1000, Column = 0 },
                    new Note { StartTime = 2000, Column = 0 },
                },
            };

            foreach (var hitObject in beatmap.HitObjects)
                hitObject.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

            return beatmap;
        }

        private sealed class FakeReplaySession : IEzReplaySession
        {
            public Task<Score> RunAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<EzScoreTimeline> RunTimelineAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<EzScoreTimeline> RunTimelineDirectAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public EzScoreTimeline RunTimelineDirect(Score score, IBeatmap beatmap, ReplayRunPurpose purpose, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<ReplayRunResult> RunRequestAsync(ReplayRunRequest request, CancellationToken cancellationToken = default)
            {
                var notes = request.Beatmap.HitObjects.Cast<HitObject>().ToList();
                var info = request.Score.ScoreInfo.DeepClone();
                info.HitEvents =
                [
                    new HitEvent(40, 1, HitResult.Great, notes[0], notes[0], null),
                    new HitEvent(40, 1, HitResult.Miss, notes[1], notes[0], null),
                ];
                info.Accuracy = 0.5;
                info.TotalScore = 123456;
                info.MaxCombo = 7;
                info.Rank = ScoreRank.B;
                info.Passed = false;
                info.Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Great] = 1,
                    [HitResult.Miss] = 1,
                };

                return Task.FromResult(new ReplayRunResult(new Score { ScoreInfo = info, Replay = request.Score.Replay }, isValidReplay: true));
            }

            public Task<List<HitEvent>> RunHitEventsAsync(Score score, IBeatmap beatmap, ReplayRunPurpose purpose = ReplayRunPurpose.ForLive, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public void AttachBeatmaps(IWorkingBeatmapCache beatmapCache)
            {
            }
        }
    }
}
