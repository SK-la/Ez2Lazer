// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Overlays;

namespace osu.Game.Tests.Visual.RankingV2
{
    public partial class TestSceneArgonScorePanelListEmpty : OsuTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Test]
        public void TestEmptyState()
        {
            ArgonScorePanelList panel = null!;

            AddStep("create panel without scores", () => Child = new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = panel = new ArgonScorePanelList(),
            });
            AddUntilStep("empty state visible", () => panel.EmptyStateVisible && panel.DisplayedScores.Count == 0);
        }
    }
}
