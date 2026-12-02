// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text.Json;
using NUnit.Framework;
using osu.Game.EzOsuGame;
using osuTK;

namespace osu.Game.Tests.NonVisual.EzOsuGame
{
    [TestFixture]
    public sealed class EzStageColumnLayoutTest
    {
        [Test]
        public void TestColumnSettingsAreSelectedByKeyModeAndIndex()
        {
            EzStagePlateLayout layout = parse(@"{ ""columns"": {
                ""4"": [ { ""widthRatio"": 2 } ],
                ""7"": [ { ""visible"": false, ""layerOrder"": 5, ""widthRatio"": 4, ""heightRatio"": 0.5, ""offsetX"": 0.1, ""offsetY"": -0.2 } ]
            } }");

            EzStageColumnLayout column = layout.GetColumnLayout(7, 0)!;

            Assert.That(column.Visible, Is.False);
            Assert.That(column.GetLayerOrder(), Is.EqualTo(5));
            Assert.That(column.GetWidthRatio(), Is.EqualTo(4));
            Assert.That(column.GetHeightRatio(), Is.EqualTo(0.5f));
            Assert.That(column.GetOffset(new Vector2(1600, 900), finalColumnWidth: 400), Is.EqualTo(new Vector2(40, -180)));
            Assert.That(layout.GetColumnLayout(4, 0)!.GetWidthRatio(), Is.EqualTo(2));
            Assert.That(layout.GetColumnLayout(7, 1), Is.Null);
            Assert.That(layout.GetColumnLayout(9, 0), Is.Null);
        }

        [Test]
        public void TestColumnDefaultsPreserveFlowLayout()
        {
            EzStagePlateLayout layout = parse(@"{ ""columns"": { ""5"": [ {}, {} ] } }");
            EzStageColumnLayout firstColumn = layout.GetColumnLayout(5, 0)!;
            EzStageColumnLayout secondColumn = layout.GetColumnLayout(5, 1)!;

            Assert.That(firstColumn.Visible, Is.True);
            Assert.That(firstColumn.GetLayerOrder(), Is.Zero);
            Assert.That(secondColumn.Visible, Is.True);
            Assert.That(secondColumn.GetLayerOrder(), Is.EqualTo(firstColumn.GetLayerOrder()));
            Assert.That(firstColumn.GetWidthRatio(), Is.EqualTo(1));
            Assert.That(firstColumn.GetHeightRatio(), Is.EqualTo(1));
            Assert.That(firstColumn.GetOffset(new Vector2(1600, 900), finalColumnWidth: 200), Is.EqualTo(Vector2.Zero));
            Assert.That(firstColumn.TouchArea, Is.Null);
        }

        [Test]
        public void TestNonPositiveRatiosFallBackToOne()
        {
            EzStagePlateLayout layout = parse(@"{ ""columns"": { ""5"": [ { ""widthRatio"": 0, ""heightRatio"": -1 } ] } }");
            EzStageColumnLayout column = layout.GetColumnLayout(5, 0)!;

            Assert.That(column.GetWidthRatio(), Is.EqualTo(1));
            Assert.That(column.GetHeightRatio(), Is.EqualTo(1));
        }

        [Test]
        public void TestTouchAreaHasIndependentNormalizedBounds()
        {
            EzStagePlateLayout layout = parse(@"{ ""columns"": { ""5"": [
                { ""widthRatio"": 4, ""offsetX"": 0.2, ""touchArea"": { ""x"": 0.5, ""y"": 0.8, ""width"": 0.15, ""height"": 0.2 } }
            ] } }");
            EzStageColumnLayout column = layout.GetColumnLayout(5, 0)!;

            Assert.That(column.GetWidthRatio(), Is.EqualTo(4));
            Assert.That(column.GetOffset(new Vector2(1600, 900), finalColumnWidth: 200).X, Is.EqualTo(40));
            Assert.That(column.TouchArea!.IsValid, Is.True);
            Assert.That(column.TouchArea.X, Is.EqualTo(0.5f));
            Assert.That(column.TouchArea.Y, Is.EqualTo(0.8f));
            Assert.That(column.TouchArea.Width, Is.EqualTo(0.15f));
            Assert.That(column.TouchArea.Height, Is.EqualTo(0.2f));
        }

        private static EzStagePlateLayout parse(string json)
            => JsonSerializer.Deserialize<EzStagePlateLayout>(json) ?? new EzStagePlateLayout();
    }
}
