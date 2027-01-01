// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    public partial class TestSceneBmsGradeLampPanel : OsuManualInputManagerTestScene
    {
        private BmsGradeLampPanel panel = null!;
        private Guid lastActivatedId;

        [Test]
        public void TestIncludesSelectedDifficultyAndAdaptiveHorizontalForUpToFive()
        {
            var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
            createPanel(new Vector2(620, 188));

            AddStep("set 3 difficulties including selected lv 18", () =>
            {
                panel.SetSummary(new BmsGradeLampSummary(
                    HasChart: true,
                    SongsCount: 10,
                    Grade: BmsScoreRank.AA,
                    Lr2Lamp: BmsClearLamp.Hard,
                    IidxLamp: BmsClearLamp.Normal,
                    Difficulties: new[]
                    {
                        new BmsGradeLampSlot(18, BmsClearLamp.Hard, BmsClearLamp.Normal, BeatmapId: ids[0], IsSelected: true, Grade: BmsScoreRank.AA),
                        new BmsGradeLampSlot(37, BmsClearLamp.Easy, BmsClearLamp.NoPlay, BeatmapId: ids[1], IsSelected: false),
                        new BmsGradeLampSlot(62, BmsClearLamp.NoPlay, BmsClearLamp.NoPlay, BeatmapId: ids[2], IsSelected: false),
                    }));
            });

            AddAssert("all 3 difficulties shown including selected", () =>
                panel.PadButtons.Count == 3
                && panel.PadButtons[0].Slot.PlayLevel == 18
                && panel.PadButtons[0].Slot.IsSelected);
            AddAssert("uses adaptive horizontal layout", () => !panel.IsScrollableLayout && panel.ActiveScrollDirection == null);

            AddStep("click second difficulty pad button", () =>
            {
                InputManager.MoveMouseTo(panel.PadButtons[1]);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("clicking pad button raises DifficultyActivated for that difficulty", () => lastActivatedId == ids[1]);
        }

        [Test]
        public void TestFewDifficultiesDoNotStretchAcrossFullPanelWidth()
        {
            createPanel(new Vector2(620, 188));

            float singleButtonWidth = 0;

            AddStep("set 1 difficulty", () => setDifficulties(1));
            AddWaitStep("wait for single difficulty layout", 5);
            AddAssert("single difficulty button stays capped to one adaptive slot width", () =>
            {
                if (panel.IsScrollableLayout || panel.PadButtons.Count != 1)
                    return false;

                singleButtonWidth = panel.PadButtons[0].DrawWidth;
                float maxSlotWidth = panel.DrawWidth / BmsGradeLampSummary.ADAPTIVE_HORIZONTAL_THRESHOLD + 1f;
                return singleButtonWidth > 0 && singleButtonWidth <= maxSlotWidth && inside(panel.PadButtons[0], panel);
            });

            AddStep("set 2 difficulties", () => setDifficulties(2));
            AddWaitStep("wait for two difficulty layout", 5);
            AddAssert("two difficulty buttons keep the same compact slot width", () =>
            {
                if (panel.IsScrollableLayout || panel.PadButtons.Count != 2)
                    return false;

                float maxSlotWidth = panel.DrawWidth / BmsGradeLampSummary.ADAPTIVE_HORIZONTAL_THRESHOLD + 1f;
                return panel.PadButtons.All(b =>
                    b.DrawWidth > 0
                    && b.DrawWidth <= maxSlotWidth
                    && Math.Abs(b.DrawWidth - singleButtonWidth) <= 1f
                    && inside(b, panel));
            });
        }

        [Test]
        public void TestScrollableLayoutAdaptsToLandscapeAndPortraitAboveFive()
        {
            var slots = new List<BmsGradeLampSlot>();
            for (int i = 0; i < 7; i++)
                slots.Add(new BmsGradeLampSlot(10 + i, BmsClearLamp.Normal, BmsClearLamp.NoPlay, BeatmapId: Guid.NewGuid(), IsSelected: i == 2));

            createPanel(new Vector2(620, 188));

            AddStep("set 7 difficulties in landscape panel", () =>
            {
                panel.SetSummary(new BmsGradeLampSummary(true, 20, BmsScoreRank.A, BmsClearLamp.Normal, BmsClearLamp.NoPlay, slots));
            });

            AddAssert("all 7 buttons created", () => panel.PadButtons.Count == 7);
            AddAssert("landscape uses horizontal scroll", () => panel.IsScrollableLayout && panel.ActiveScrollDirection == Direction.Horizontal);

            AddStep("resize panel to portrait", () => panel.Size = new Vector2(200, 460));
            AddUntilStep("portrait switches to vertical scroll", () => panel.IsScrollableLayout && panel.ActiveScrollDirection == Direction.Vertical);
        }

        [TestCase(1024f, 768f)]
        [TestCase(1366f, 768f)]
        [TestCase(1920f, 1080f)]
        public void TestDefaultHudBoundsFitAdaptiveAndScrollableDifficulties(float screenWidth, float screenHeight)
        {
            var hud = new BmsGradeLampHudComponent();
            var size = new Vector2(hud.Width * screenWidth, hud.Height);
            createPanel(size);

            AddAssert("default HUD bounds are landscape", () => hud.RelativeSizeAxes == Axes.X && size.X > size.Y);
            AddStep("set five difficulties", () => setDifficulties(5));
            AddWaitStep("wait for adaptive layout", 5);
            AddAssert("five adaptive buttons fit within default bounds", () =>
                !panel.IsScrollableLayout
                && panel.PadButtons.Count == 5
                && panel.PadButtons.All(b => b.DrawWidth > 0 && inside(b, panel)));

            AddStep("set seven difficulties", () => setDifficulties(7));
            AddWaitStep("wait for scrolling layout", 5);
            AddAssert("seven difficulties use horizontal scrolling", () =>
                panel.IsScrollableLayout
                && panel.ActiveScrollDirection == Direction.Horizontal
                && panel.PadButtons.Count == 7
                && panel.ChildrenOfType<OsuScrollContainer>().Single().DrawWidth > 0);
            AddAssert("horizontal scroll container and first button fit", () =>
                inside(panel.ChildrenOfType<OsuScrollContainer>().Single(), panel)
                && inside(panel.PadButtons[0], panel));

            AddStep("resize HUD to portrait", () => panel.Size = new Vector2(200, 460));
            AddUntilStep("portrait HUD uses vertical scrolling", () =>
                panel.IsScrollableLayout && panel.ActiveScrollDirection == Direction.Vertical);
            AddWaitStep("wait for vertical layout", 5);
            AddAssert("vertical scroll container and first button fit", () =>
                inside(panel.ChildrenOfType<OsuScrollContainer>().Single(), panel)
                && inside(panel.PadButtons[0], panel));
        }

        private void setDifficulties(int count)
        {
            var slots = Enumerable.Range(0, count)
                                  .Select(i => new BmsGradeLampSlot(10 + i, BmsClearLamp.Normal, BmsClearLamp.NoPlay, BeatmapId: Guid.NewGuid(), IsSelected: i == 0))
                                  .ToArray();
            panel.SetSummary(new BmsGradeLampSummary(true, 20, BmsScoreRank.A, BmsClearLamp.Normal, BmsClearLamp.NoPlay, slots));
        }

        private static bool inside(Drawable child, Drawable parent)
        {
            const float tolerance = 1;
            Vector2 topLeft = parent.ToLocalSpace(child.ScreenSpaceDrawQuad.TopLeft);
            Vector2 bottomRight = parent.ToLocalSpace(child.ScreenSpaceDrawQuad.BottomRight);

            return child.DrawWidth > 0 && child.DrawHeight > 0
                   && topLeft.X >= -tolerance && topLeft.Y >= -tolerance
                   && bottomRight.X <= parent.DrawWidth + tolerance
                   && bottomRight.Y <= parent.DrawHeight + tolerance;
        }

        private void createPanel(Vector2 size)
        {
            AddStep("create grade lamp panel", () =>
            {
                lastActivatedId = Guid.Empty;
                Child = panel = new BmsGradeLampPanel
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = size,
                };
                panel.DifficultyActivated += id => lastActivatedId = id;
            });
        }
    }
}
