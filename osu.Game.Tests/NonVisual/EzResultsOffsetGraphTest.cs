// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsOffsetGraphTest
    {
        [Test]
        public void TestSplitComponentsAreSerialisableResultsHudItems()
        {
            Assert.That(isResultsHudItem(typeof(EzResultsOffsetGraph)), Is.True);
            Assert.That(isResultsHudItem(typeof(EzResultsScoreComparison)), Is.True);
            Assert.That(isResultsHudItem(typeof(EzResultsHealthGraph)), Is.True);
            Assert.That(EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, typeof(EzResultsV2OffsetGraph)), Is.False);
        }

        [Test]
        public void TestLegacyOffsetGraphNameStillCreatesScatterComponent()
        {
            var info = new SerialisedDrawableInfo(new EzResultsV2OffsetGraph());

            Assert.That(info.CreateInstance(), Is.InstanceOf<EzResultsOffsetGraph>());
        }

        [Test]
        public void TestV1SpaceGraphDefaultsKeepTextAndHealth()
        {
            var mania = new ManiaRuleset();
            var score = TestResources.CreateTestScoreInfo(mania.RulesetInfo);
            var beatmap = new ManiaBeatmap(new StageDefinition(4));
            var item = mania.CreateStatisticsForScore(score, beatmap).Single(statistic => statistic.Name.ToString() == "Space Graph");
            var graph = (EzScoreGraphBase)item.CreateContent();

            Assert.That(graph.ShowText, Is.True);
            Assert.That(graph.ShowHealthGraph, Is.True);
            Assert.That(graph.ShowBoundaryLabels, Is.True);
        }

        private static bool isResultsHudItem(System.Type type)
            => typeof(ISerialisableDrawable).IsAssignableFrom(type)
               && type.GetConstructor(System.Type.EmptyTypes) != null
               && EzSkinEditorHudWhitelist.IsAllowed(EzEditorSceneType.ResultsHud, type);
    }
}
