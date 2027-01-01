// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Overlays;
using osuTK.Input;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneEzDropdown : OsuManualInputManagerTestScene
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        private static readonly string[] material_items = { "HUD 图层", "界面图层" };

        private EzMaterialUiMode? restoreMaterialMode;
        private EzDropdown<string> dropdown = null!;

        [TearDown]
        public void TearDown() => Schedule(() =>
        {
            if (restoreMaterialMode is EzMaterialUiMode mode)
                ezConfig.SetValue(Ez2Setting.MaterialUiMode, mode);
        });

        [Test]
        public void TestStaticDropdownSelectsItem()
        {
            AddStep("create static dropdown", () =>
            {
                Child = new PopoverContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = dropdown = new EzDropdown<string>
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Width = 160,
                        Items = new[] { "HUD 图层", "界面图层", "判定线图层" },
                        Current = { Value = "HUD 图层" },
                    },
                };
            });

            AddUntilStep("dropdown loaded", () => dropdown.IsLoaded);
            AddStep("open dropdown", () =>
            {
                InputManager.MoveMouseTo(dropdown);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("popover shown", () => this.ChildrenOfType<PopoverContainer>().Any(p => p.CurrentPopover != null));
            AddUntilStep("current label kept", () => dropdown.CurrentLabel.ToString() == "HUD 图层");

            AddStep("click second item", () =>
            {
                var item = this.ChildrenOfType<EzDropdown<string>.EzDropdownPopover.MenuItem>().Single(i => i.Text.ToString() == "界面图层");
                InputManager.MoveMouseTo(item);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("selection changed", () => dropdown.Current.Value == "界面图层");
        }

        [Test]
        public void TestSearchableDropdownFiltersInline()
        {
            AddStep("create searchable dropdown", () =>
            {
                Child = new PopoverContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = dropdown = new EzDropdown<string>
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Width = 200,
                        Searchable = true,
                        PlaceholderText = "Search skins...",
                        Items = new[] { "Argon", "Argon Pro", "Argon Lite", "Classic" },
                        Current = { Value = "Argon" },
                    },
                };
            });

            AddUntilStep("dropdown loaded", () => dropdown.IsLoaded);
            AddStep("open dropdown", () =>
            {
                InputManager.MoveMouseTo(dropdown);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("popover shown", () => this.ChildrenOfType<PopoverContainer>().Any(p => p.CurrentPopover != null));
            AddUntilStep("inline search focused", () => dropdown.ChildrenOfType<TextBox>().Any(t => t.HasFocus));

            AddStep("type pro", () => dropdown.ChildrenOfType<TextBox>().Single().Text = "pro");
            AddUntilStep("only argon pro remains", () =>
            {
                var items = this.ChildrenOfType<EzDropdown<string>.EzDropdownPopover.MenuItem>().ToArray();
                return items.Length == 1 && items[0].Text.ToString() == "Argon Pro";
            });
        }

        [TestCase(EzMaterialUiMode.LiquidGlass)]
        [TestCase(EzMaterialUiMode.Acrylic)]
        public void TestPopoverUsesMaterialWhenEnabled(EzMaterialUiMode mode)
        {
            openMaterialDropdown(mode);

            AddUntilStep("material capture enabled", materialCaptureEnabled);
            AddAssert("material mode stays selected", () => materialCaptureEnabled()
                                                            && ezConfig.Get<EzMaterialUiMode>(Ez2Setting.MaterialUiMode) == mode);
        }

        [Test]
        public void TestPopoverUsesSolidFallbackInClassicMode()
        {
            openMaterialDropdown(EzMaterialUiMode.Default);

            AddUntilStep("classic fallback visible", classicFallbackVisible);
            AddAssert("classic mode uses solid background", () =>
            {
                var classic = classicFallback(this.ChildrenOfType<EzMaterialPanelBackground>().FirstOrDefault());
                return classicFallbackVisible() && classic != null && classic.Colour.Equals((ColourInfo)colourProvider.Background6);
            });
        }

        private void openMaterialDropdown(EzMaterialUiMode mode)
        {
            AddStep($"set material {mode}", () =>
            {
                restoreMaterialMode ??= ezConfig.Get<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);
                ezConfig.SetValue(Ez2Setting.MaterialUiMode, mode);
            });
            AddStep("create dropdown", () =>
            {
                Child = new PopoverContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = dropdown = new EzDropdown<string>
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Width = 160,
                        Items = material_items,
                        Current = { Value = material_items[0] },
                    },
                };
            });

            AddUntilStep("dropdown loaded", () => dropdown.IsLoaded);
            AddStep("open dropdown", () =>
            {
                InputManager.MoveMouseTo(dropdown);
                InputManager.Click(MouseButton.Left);
            });
        }

        private bool materialCaptureEnabled()
        {
            var glass = this.ChildrenOfType<EzMaterialPanelBackground>().FirstOrDefault();
            var layer = glass?.Parent;
            var veil = materialVeil(glass);
            var classic = classicFallback(glass);
            return glass != null && layer != null && glass.MaterialCaptureVisible && layer.Alpha > 0 && veil != null && veil.Alpha > 0
                   && classic != null && classic.Alpha == 0;
        }

        private bool classicFallbackVisible()
        {
            var glass = this.ChildrenOfType<EzMaterialPanelBackground>().FirstOrDefault();
            var layer = glass?.Parent;
            var classic = classicFallback(glass);
            return layer != null && layer.Alpha == 0 && classic != null && classic.Alpha > 0;
        }

        private Box? materialVeil(EzMaterialPanelBackground? glass)
        {
            if (glass == null)
                return null;

            return this.ChildrenOfType<Box>().FirstOrDefault(b => b.Parent == glass.Parent && b != glass.TintBox);
        }

        private Box? classicFallback(EzMaterialPanelBackground? glass)
        {
            var body = glass?.Parent?.Parent;
            if (body == null)
                return null;

            return this.ChildrenOfType<Box>().FirstOrDefault(b => b.Parent == body && b.Depth > 0);
        }
    }
}
