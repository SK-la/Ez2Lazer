// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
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

        [Test]
        public void TestStaticDropdownSelectsItem()
        {
            EzDropdown<string> dropdown = null!;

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
            EzDropdown<string> dropdown = null!;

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

        [Test]
        public void TestPopoverUsesGlassWhenMaterialEnabled()
        {
            EzDropdown<string> dropdown = null!;

            AddStep("enable liquid glass", () => ezConfig.SetValue(Ez2Setting.MaterialUiMode, EzMaterialUiMode.LiquidGlass));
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
                        Items = new[] { "HUD 图层", "界面图层" },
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
            AddUntilStep("glass capture enabled", () =>
            {
                var glass = this.ChildrenOfType<EzMaterialPanelBackground>().FirstOrDefault();
                return glass != null && glass.MaterialCaptureVisible && glass.Alpha > 0;
            });
        }

        [Test]
        public void TestPopoverUsesSolidFallbackInClassicMode()
        {
            EzDropdown<string> dropdown = null!;

            AddStep("disable material", () => ezConfig.SetValue(Ez2Setting.MaterialUiMode, EzMaterialUiMode.Default));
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
                        Items = new[] { "HUD 图层", "界面图层" },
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
            AddUntilStep("classic fallback visible", () =>
            {
                var glass = this.ChildrenOfType<EzMaterialPanelBackground>().FirstOrDefault();
                var classic = this.ChildrenOfType<osu.Framework.Graphics.Shapes.Box>()
                                  .FirstOrDefault(b => b.Parent == glass?.Parent && b != glass?.TintBox);
                return glass != null && glass.Alpha == 0 && classic != null && classic.Alpha > 0;
            });
        }
    }
}
