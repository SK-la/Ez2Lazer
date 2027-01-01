// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Overlays;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneEzStateToggleButton : OsuManualInputManagerTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        private EzStateToggleButton cyanToggle = null!;
        private EzStateToggleButton attentionToggle = null!;

        [SetUp]
        public void Setup() => Schedule(() =>
        {
            Child = new FillFlowContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(8, 0),
                Children = new Drawable[]
                {
                    cyanToggle = new EzStateToggleButton
                    {
                        Text = "着色预览器",
                    },
                    attentionToggle = new EzStateToggleButton
                    {
                        Text = "锁定布局",
                        Attention = true,
                    },
                },
            };
        });

        [Test]
        public void TestTogglePersistsState()
        {
            AddUntilStep("toggles loaded", () => cyanToggle.IsLoaded && attentionToggle.IsLoaded);
            AddAssert("starts off", () => !cyanToggle.Active.Value);

            AddStep("click cyan toggle", () =>
            {
                InputManager.MoveMouseTo(cyanToggle);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("cyan stays on", () => cyanToggle.Active.Value);

            AddStep("click attention toggle", () =>
            {
                InputManager.MoveMouseTo(attentionToggle);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("attention stays on", () => attentionToggle.Active.Value);

            AddStep("click cyan again", () =>
            {
                InputManager.MoveMouseTo(cyanToggle);
                InputManager.Click(MouseButton.Left);
            });
            AddAssert("cyan turns off", () => !cyanToggle.Active.Value);
        }
    }
}
