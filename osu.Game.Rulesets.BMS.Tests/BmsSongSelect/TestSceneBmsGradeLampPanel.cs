// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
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
