// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Online;
using osu.Game.Overlays;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Extended;
using osuTK;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneEzResultsScoreSummaryHudFallback : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        [Cached(typeof(IBindable<ScoreBasedUserStatisticsUpdate>))]
        private readonly Bindable<ScoreBasedUserStatisticsUpdate?> statisticsUpdate = new Bindable<ScoreBasedUserStatisticsUpdate?>();

        [Cached(typeof(IBindable<PerformanceBreakdown?>))]
        private readonly Bindable<PerformanceBreakdown?> breakdown = new Bindable<PerformanceBreakdown?>();

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Test]
        public void TestScoreSummaryHudFallsBackWithoutEnvironmentAnalysis()
        {
            EzResultsRankHud rank = null!;
            ArgonScoreStatisticsGrid grid = null!;
            ArgonTotalScorePanel total = null!;
            ScoreInfoPanel panel = null!;
            ScoreInfo stored = null!;

            AddStep("set stored mania score", () =>
            {
                var beatmap = createManiaBeatmap();
                var notes = beatmap.HitObjects.Cast<Note>().ToList();

                stored = new ScoreInfo
                {
                    Ruleset = new ManiaRuleset().RulesetInfo,
                    BeatmapInfo = Beatmap.Value.BeatmapInfo,
                    Accuracy = 0.95,
                    TotalScore = 950000,
                    MaxCombo = 20,
                    Rank = ScoreRank.S,
                    Passed = true,
                };
                stored.HitEvents.Add(new HitEvent(0, 1, HitResult.Perfect, notes[0], notes[0], null));
                stored.HitEvents.Add(new HitEvent(0, 1, HitResult.Miss, notes[1], notes[0], null));
                stored.HealthGraph.Add(new HealthValue(1000, 1));
                stored.HealthGraph.Add(new HealthValue(2000, 1));
                stored.Statistics[HitResult.Perfect] = 1;
                stored.Statistics[HitResult.Miss] = 1;
                stored.MaximumStatistics[HitResult.Perfect] = 2;
                score.Value = stored;
            });
            AddStep("show score summary hud", () => Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(12),
                Spacing = new Vector2(8),
                Children = new Drawable[]
                {
                    rank = new EzResultsRankHud { Size = new Vector2(220) },
                    grid = new ArgonScoreStatisticsGrid { Scale = new Vector2(0.55f) },
                    total = new ArgonTotalScorePanel { Scale = new Vector2(0.5f) },
                    panel = new ScoreInfoPanel { Width = 0.9f },
                },
            });
            AddUntilStep("stored summary loaded", () => rank.DisplayedRank == ScoreRank.S
                                                       && grid.ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().Any(cell => cell.Value.ToString() == "95.00%")
                                                       && grid.ChildrenOfType<ArgonScoreStatisticsGrid.StatisticsCell>().Any(cell => cell.Value.ToString() == "20")
                                                       && total.ChildrenOfType<ArgonTotalScorePanel.TotalScoreCounter>().Any(counter => counter.DisplayedCount == 950000)
                                                       && panel.ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == 950000.ToString("N0")));
            AddAssert("stored score remains unmodified", () => stored.Accuracy == 0.95
                                                               && stored.TotalScore == 950000
                                                               && stored.MaxCombo == 20
                                                               && stored.Rank == ScoreRank.S);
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
    }
}
