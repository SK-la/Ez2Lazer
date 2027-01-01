// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    public partial class TestSceneBmsSongHeaderPanel : OsuTestScene
    {
        [Test]
        public void TestHeaderPanelDrawsWithoutMaskingBorderCrash()
        {
            BmsSongHeaderPanel panel = null!;

            AddStep("load header panel", () =>
            {
                Child = panel = new BmsSongHeaderPanel
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(520, 96),
                };
            });

            AddUntilStep("panel loaded", () => panel.IsLoaded);
            AddAssert("outer panel stays unmasked without a border", () =>
                !panel.Masking && panel.BorderThickness == 0 && panel.CornerRadius == 0);
            AddAssert("background child owns the rounded border", () =>
            {
                Container? background = panel.ChildrenOfType<Container>().FirstOrDefault(c => c.Masking && c.BorderThickness > 0);
                return background != null && background.CornerRadius > 0;
            });
            AddWaitStep("draw frames", 3);
        }
    }
}
