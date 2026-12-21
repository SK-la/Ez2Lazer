// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osuTK;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsAnalysisHudTest
    {
        private static readonly Type[] analysis_components =
        [
            typeof(EzResultsOffsetGraph),
            typeof(EzResultsScoreComparison),
            typeof(EzResultsJudgementDistribution),
            typeof(EzResultsTimingDistribution),
            typeof(EzResultsTimingStatistics),
            typeof(EzResultsHitResultCount),
            typeof(EzResultsColumnTimingGraphs),
            typeof(EzResultsPerformanceBreakdown),
            typeof(EzResultsHealthGraph),
            typeof(EzResultsV2MoreStatisticsView),
        ];

        [Test]
        public void TestLoadGateIgnoresStaleGenerations()
        {
            var gate = new EzResultsLoadGate();
            int first = gate.Begin();
            int second = gate.Begin();

            Assert.That(gate.IsCurrent(first), Is.False);
            Assert.That(gate.IsCurrent(second), Is.True);

            gate.Invalidate();
            Assert.That(gate.IsCurrent(second), Is.False);
        }

        [Test]
        public void TestHealthSeriesPrefersStoredGraph()
        {
            var score = TestResources.CreateTestScoreInfo();
            score.HealthGraph.Add(new HealthValue(0, 1));
            score.HealthGraph.Add(new HealthValue(1000, 0.4));

            var series = EzResultsHealthSeries.Resolve(score);

            Assert.That(series, Has.Count.EqualTo(2));
            Assert.That(series[1].Health, Is.EqualTo(0.4));
        }

        [Test]
        public void TestHealthSeriesSimulatesFromHitEvents()
        {
            var hitObject = new HitCircle();
            var score = TestResources.CreateTestScoreInfo();
            score.HitEvents.Add(new HitEvent(0, 1, HitResult.Perfect, hitObject, hitObject, null));
            score.HitEvents.Add(new HitEvent(0, 1, HitResult.Miss, hitObject, hitObject, null));

            var series = EzResultsHealthSeries.Resolve(score);

            Assert.That(series, Has.Count.EqualTo(2));
            Assert.That(series[1].Health, Is.LessThan(series[0].Health));
        }

        [Test]
        public void TestAnalysisComponentsAreSerialisableResultsHudItems()
        {
            Assert.That(analysis_components.All(type =>
                typeof(ISerialisableDrawable).IsAssignableFrom(type)
                && type.GetConstructor(Type.EmptyTypes) != null
                && EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, type)
                && !EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.GameplayHud, type)
                && !EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.SongSelectHud, type)
                && !EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.MusicPlayerHud, type)), Is.True);
        }

        [Test]
        public void TestJudgementDistributionSerialises()
        {
            var info = new SerialisedDrawableInfo(new EzResultsJudgementDistribution());

            Assert.That(info.Type, Is.EqualTo(typeof(EzResultsJudgementDistribution)));
            Assert.That(info.CreateInstance(), Is.TypeOf<EzResultsJudgementDistribution>());
        }

        [Test]
        public void TestHitResultCountSerialises()
        {
            var info = new SerialisedDrawableInfo(new EzResultsHitResultCount());

            Assert.That(info.Type, Is.EqualTo(typeof(EzResultsHitResultCount)));
            Assert.That(info.CreateInstance(), Is.TypeOf<EzResultsHitResultCount>());
        }

        [Test]
        public void TestHealthAndOffsetGraphsShareDefaultSize()
        {
            EzResultsGraphComponent[] graphs =
            [
                new EzResultsHealthGraph(),
                new EzResultsOffsetGraph(),
                new EzResultsJudgementDistribution(),
                new EzResultsTimingDistribution(),
                new EzResultsColumnTimingGraphs(),
                new EzResultsPerformanceBreakdown(),
            ];

            var expected = new Vector2(EzResultsGraphComponent.DEFAULT_WIDTH, EzResultsGraphComponent.DEFAULT_HEIGHT);

            foreach (var graph in graphs)
                Assert.That(graph.Size, Is.EqualTo(expected), graph.GetType().Name);

            var page = EzResultsV2LayoutDefaults.CreateComponentsContainer().Children.OfType<EzResultsV2Page>().First();
            var judgement = page.Children.OfType<EzResultsJudgementDistribution>().Single();

            Assert.That(judgement.Size, Is.EqualTo(expected));
            Assert.That(expected, Is.EqualTo(new Vector2(480, 220)));
        }

        [Test]
        public void TestGraphBackgroundSettingSerialises()
        {
            var health = new EzResultsHealthGraph();
            var offset = new EzResultsOffsetGraph();

            Assert.That(health.ShowBackground.Value, Is.True);
            Assert.That(offset.ShowBackground.Value, Is.True);

            health.ShowBackground.Value = false;
            offset.ShowBackground.Value = false;

            var healthInfo = new SerialisedDrawableInfo(health);
            var offsetInfo = new SerialisedDrawableInfo(offset);

            Assert.That(healthInfo.Settings.ContainsKey("show_background"), Is.True);
            Assert.That(offsetInfo.Settings.ContainsKey("show_background"), Is.True);

            var restoredHealth = (EzResultsHealthGraph)healthInfo.CreateInstance();
            var restoredOffset = (EzResultsOffsetGraph)offsetInfo.CreateInstance();

            Assert.That(restoredHealth.ShowBackground.Value, Is.False);
            Assert.That(restoredOffset.ShowBackground.Value, Is.False);
        }

        [Test]
        public void TestHealthSeriesDoesNotInventPreviewData()
        {
            var score = TestResources.CreateTestScoreInfo();
            score.HitEvents.Clear();
            score.HealthGraph.Clear();

            Assert.That(EzResultsHealthSeries.Resolve(score), Is.Empty);
            Assert.That(EzResultsHealthSeries.Simulate(score.HitEvents), Is.Empty);
        }

        [Test]
        public void TestEnvironmentSnapshotConversionKeepsStoredScoreUntouched()
        {
            var stored = TestResources.CreateTestScoreInfo();
            stored.Accuracy = 0.91;
            stored.TotalScore = 910000;
            stored.HitEvents.Add(new HitEvent(0, 1, HitResult.Perfect, new HitCircle(), null, null));

            var display = stored.DeepClone();
            display.Accuracy = 0.5;
            display.TotalScore = 123456;
            display.HitEvents = [new HitEvent(40, 1, HitResult.Great, stored.HitEvents[0].HitObject, null, null)];
            display.Statistics[HitResult.Great] = 1;

            var environment = new EzResultsEnvironmentSnapshot(
                stored,
                display,
                true,
                new osu.Game.EzOsuGame.Scoring.GameplayEnvironment { JudgeMode = osu.Game.EzOsuGame.Configuration.EzEnumJudgeMode.EZ2AC },
                null,
                display.HitEvents,
                [new HealthValue(1000, 0.4)],
                []);

            var snapshot = EzResultsScoreSnapshot.FromEnvironment(environment);

            Assert.That(snapshot.FromEnvironmentAnalysis, Is.True);
            Assert.That(snapshot.IsHypothetical, Is.True);
            Assert.That(snapshot.StoredScore, Is.SameAs(stored));
            Assert.That(snapshot.Score, Is.SameAs(display));
            Assert.That(snapshot.HitEvents[0].TimeOffset, Is.EqualTo(40));
            Assert.That(snapshot.HealthGraph[0].Health, Is.EqualTo(0.4));
            Assert.That(snapshot.JudgeMode, Is.EqualTo(osu.Game.EzOsuGame.Configuration.EzEnumJudgeMode.EZ2AC));
            Assert.That(snapshot.OffsetPlus, Is.EqualTo(0));
            Assert.That(snapshot.HealthMode, Is.EqualTo(osu.Game.EzOsuGame.Configuration.EzEnumHealthMode.Lazer));
            Assert.That(stored.Accuracy, Is.EqualTo(0.91));
            Assert.That(stored.TotalScore, Is.EqualTo(910000));
            Assert.That(stored.HitEvents[0].TimeOffset, Is.EqualTo(0));
        }
    }
}
