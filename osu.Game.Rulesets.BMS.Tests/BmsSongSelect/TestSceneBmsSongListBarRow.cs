// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    public partial class TestSceneBmsSongListBarRow : OsuTestScene
    {
        [Test]
        public void TestSelectedRowEdgeHighlightDoesNotCoverClearLamp()
        {
            BmsSongListBarRow row = null!;

            AddStep("create selected song row with clear lamp", () =>
            {
                Child = row = new BmsSongListBarRow(
                    BmsSongListBarKind.Song,
                    selected: true,
                    levelText: "12",
                    levelColour: Colour4.Gold,
                    lampColour: BmsLampPalette.GetDefaultColour(BmsClearLamp.Hard),
                    title: "Test Chart",
                    titleColour: Colour4.White,
                    artworkChartPath: null,
                    artworkFolderPath: null,
                    onActivate: () => { },
                    doubleActivate: null,
                    lampState: BmsClearLamp.Hard)
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 420,
                    Height = 42,
                };
            });

            AddAssert("lamp mark and border container exist", () => row.LampMark != null && row.BorderContainer != null);
            AddAssert("lamp mark is strictly inset from selected border", () =>
            {
                var borderQuad = row.BorderContainer!.ScreenSpaceDrawQuad;
                var lampQuad = row.LampMark!.ScreenSpaceDrawQuad;
                float borderThickness = row.BorderContainer.BorderThickness;

                float leftInset = lampQuad.TopLeft.X - borderQuad.TopLeft.X;
                float topInset = lampQuad.TopLeft.Y - borderQuad.TopLeft.Y;
                float bottomInset = borderQuad.BottomLeft.Y - lampQuad.BottomLeft.Y;

                return borderThickness > 0
                       && leftInset >= borderThickness
                       && topInset >= borderThickness
                       && bottomInset >= borderThickness;
            });
            AddAssert("cleared lamp has active pulsing transforms", () => row.LampMark!.Transforms.Any());
        }

        [TestCase(BmsClearLamp.NoPlay, false)]
        [TestCase(BmsClearLamp.Failed, false)]
        [TestCase(BmsClearLamp.Easy, true)]
        [TestCase(BmsClearLamp.Normal, true)]
        [TestCase(BmsClearLamp.Hard, true)]
        [TestCase(BmsClearLamp.ExHard, true)]
        [TestCase(BmsClearLamp.FullCombo, true)]
        [TestCase(BmsClearLamp.Perfect, true)]
        [TestCase(BmsClearLamp.Max, true)]
        public void TestLampPulseMatchesClearState(BmsClearLamp lamp, bool expectPulse)
        {
            BmsSongListBarRow row = null!;

            AddStep($"create row with {lamp}", () =>
            {
                Child = row = new BmsSongListBarRow(
                    BmsSongListBarKind.Song,
                    selected: false,
                    levelText: "10",
                    levelColour: Colour4.White,
                    lampColour: BmsLampPalette.GetDefaultColour(lamp),
                    title: "Lamp Test",
                    titleColour: Colour4.White,
                    artworkChartPath: null,
                    artworkFolderPath: null,
                    onActivate: () => { },
                    doubleActivate: null,
                    lampState: lamp)
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(400, 42),
                };
            });

            AddAssert("lamp transform state matches expectation", () => (row.LampMark!.Transforms.Any()) == expectPulse);
        }
    }
}
