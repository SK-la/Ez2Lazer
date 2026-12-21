// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsEditorPreviewTest
    {
        private static readonly Type[] results_components =
        [
            typeof(EzResultsScorePanelList),
            typeof(EzResultsV2MoreStatisticsView),
            typeof(EzResultsOffsetGraph),
            typeof(EzResultsScoreComparison),
            typeof(EzResultsRankHud),
            typeof(EzResultsJudgementDistribution),
            typeof(EzResultsTimingDistribution),
            typeof(EzResultsTimingStatistics),
            typeof(EzResultsHitResultCount),
            typeof(EzResultsColumnTimingGraphs),
            typeof(EzResultsAccuracyHeatmap),
            typeof(EzResultsPerformanceBreakdown),
            typeof(EzResultsHealthGraph),
            typeof(EzResultsSimpleStatistics),
        ];

        [Test]
        public void TestWhitelistedResultsComponentsHaveNonZeroDefaultBounds()
        {
            foreach (var type in results_components)
            {
                Assert.That(EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, type), Is.True, type.Name);
                Assert.That(typeof(ISerialisableDrawable).IsAssignableFrom(type), Is.True, type.Name);

                var component = (Drawable)Activator.CreateInstance(type)!;

                Assert.That(component.Width, Is.GreaterThan(0), type.Name);
                Assert.That(component.Height, Is.GreaterThan(0), type.Name);
            }
        }

        [Test]
        public void TestSyntheticPreviewScoreHasOffsetHitEventsAndHealthGraph()
        {
            assertPreviewScore(EzResultsEditorPreviewScore.CreateSynthetic(new OsuRuleset().RulesetInfo, new BeatmapInfo()));
            assertPreviewScore(EzResultsEditorPreviewScore.CreateSynthetic(new ManiaRuleset().RulesetInfo, new BeatmapInfo()));
        }

        [Test]
        public void TestEmptyWorkingBeatmapFallsBackToSyntheticPreviewScore()
        {
            var working = new FlatWorkingBeatmap(new Beatmap());
            var score = EzResultsEditorPreviewScore.Create(working, new OsuRuleset().RulesetInfo, Array.Empty<Mod>());

            assertPreviewScore(score);
        }

        [Test]
        public void TestPreviewBindingTogglesAndRestoresLayoutEditorPreview()
        {
            var score = TestResources.CreateTestScoreInfo();
            var screen = new EzSoloResultsScreenV2(score);
            var binding = new EzResultsEditorPreviewBinding();

            Assert.That(screen.IsLayoutEditorPreview, Is.False);

            binding.Bind(screen);
            Assert.That(screen.IsLayoutEditorPreview, Is.True);

            binding.Bind(screen);
            Assert.That(screen.IsLayoutEditorPreview, Is.True);

            binding.Release();
            Assert.That(screen.IsLayoutEditorPreview, Is.False);

            screen.IsLayoutEditorPreview = true;
            binding.Bind(screen);
            binding.Bind(null);
            Assert.That(screen.IsLayoutEditorPreview, Is.True);
        }

        [Test]
        public void TestPreviewStateNotifiesWhenLayoutEditorPreviewChanges()
        {
            var preview = new EzResultsV2PreviewState();
            int changes = 0;
            preview.Changed += () => changes++;

            preview.IsLayoutEditorPreview = true;
            preview.IsLayoutEditorPreview = true;
            preview.IsLayoutEditorPreview = false;

            Assert.That(changes, Is.EqualTo(2));
        }

        private static void assertPreviewScore(ScoreInfo score)
        {
            Assert.That(score.HitEvents, Is.Not.Empty);
            Assert.That(score.HitEvents.Any(hitEvent => hitEvent.TimeOffset != 0), Is.True);
            Assert.That(score.HitEvents.All(hitEvent => Math.Abs(hitEvent.TimeOffset) <= 20), Is.True);
            Assert.That(score.HitEvents.Select(hitEvent => hitEvent.TimeOffset).Distinct().Count(), Is.GreaterThan(1));
            Assert.That(score.HitEvents.Any(hitEvent => hitEvent.Result != hitEvent.HitObject.Judgement.MaxResult), Is.True);
            Assert.That(score.HitEvents.CalculateUnstableRate()?.Result, Is.GreaterThan(0));
            Assert.That(score.HealthGraph, Is.Not.Empty);
            Assert.That(score.HealthGraph.Select(point => point.Health).Distinct().Count(), Is.GreaterThan(1));
            Assert.That(score.Statistics.Count, Is.GreaterThan(0));
            Assert.That(score.MaximumStatistics.Count, Is.GreaterThan(0));
            Assert.That(score.Rank, Is.Not.EqualTo(default(ScoreRank)));
        }
    }
}
