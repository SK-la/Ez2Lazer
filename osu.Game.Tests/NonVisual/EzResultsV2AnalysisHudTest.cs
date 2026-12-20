// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsV2AnalysisHudTest
    {
        private static readonly Type[] analysis_components =
        [
            typeof(EzResultsV2OffsetGraph),
            typeof(EzResultsV2JudgementDistribution),
            typeof(EzResultsV2TimingDistribution),
            typeof(EzResultsV2TimingStatistics),
            typeof(EzResultsV2HitResultCount),
            typeof(EzResultsV2ColumnTimingGraphs),
            typeof(EzResultsV2AccuracyHeatmap),
            typeof(EzResultsV2PerformanceBreakdown),
            typeof(EzResultsV2HealthGraph),
            typeof(EzResultsV2SimpleStatistics),
            typeof(EzResultsV2MoreStatisticsView),
        ];

        [Test]
        public void TestLoadGateIgnoresStaleGenerations()
        {
            var gate = new EzResultsV2LoadGate();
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

            var series = EzResultsV2HealthSeries.Resolve(score);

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

            var series = EzResultsV2HealthSeries.Resolve(score);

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
            var info = new SerialisedDrawableInfo(new EzResultsV2JudgementDistribution());

            Assert.That(info.Type, Is.EqualTo(typeof(EzResultsV2JudgementDistribution)));
            Assert.That(info.CreateInstance(), Is.TypeOf<EzResultsV2JudgementDistribution>());
        }

        [Test]
        public void TestHitResultCountSerialises()
        {
            var info = new SerialisedDrawableInfo(new EzResultsV2HitResultCount());

            Assert.That(info.Type, Is.EqualTo(typeof(EzResultsV2HitResultCount)));
            Assert.That(info.CreateInstance(), Is.TypeOf<EzResultsV2HitResultCount>());
        }

        [Test]
        public void TestHealthSeriesDoesNotInventPreviewData()
        {
            var score = TestResources.CreateTestScoreInfo();
            score.HitEvents.Clear();
            score.HealthGraph.Clear();

            Assert.That(EzResultsV2HealthSeries.Resolve(score), Is.Empty);
            Assert.That(EzResultsV2HealthSeries.Simulate(score.HitEvents), Is.Empty);
        }
    }
}
