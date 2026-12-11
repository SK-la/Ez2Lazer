// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Settings.Sections.Input;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;

namespace osu.Game.Tests.Visual.Settings
{
    public partial class TestSceneKeyBindingRow : OsuManualInputManagerTestScene
    {
        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);

        [Test]
        public void TestChangesAfterConstruction()
        {
            KeyBindingRow row = null!;

            AddStep("create row", () => Child = new Container
            {
                Width = 500,
                AutoSizeAxes = Axes.Y,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = row = new KeyBindingRow(GlobalAction.Back)
                {
                    Defaults = new[]
                    {
                        new KeyCombination(InputKey.Escape),
                        new KeyCombination(InputKey.ExtraMouseButton1)
                    }
                }
            });

            AddStep("change key bindings", () =>
            {
                row.KeyBindings.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.Escape)));
                row.KeyBindings.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.ExtraMouseButton1)));
            });
            AddUntilStep("revert to default button not shown", () => row.ChildrenOfType<SettingsRevertToDefaultButton>().Single().Alpha, () => Is.Zero);

            AddStep("change key bindings", () =>
            {
                row.KeyBindings.Clear();
                row.KeyBindings.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.X)));
                row.KeyBindings.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.Z)));
                row.KeyBindings.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.I)));
            });
            AddUntilStep("revert to default button not shown", () => row.ChildrenOfType<SettingsRevertToDefaultButton>().Single().Alpha, () => Is.Not.Zero);
        }

        [Test]
        public void TestAdditionalBindingUsesSharedClearButton()
        {
            KeyBindingRow row = null!;
            AdditionalBindingControl control = null!;

            AddStep("create row with additional binding", () => Child = new Container
            {
                Width = 500,
                AutoSizeAxes = Axes.Y,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = row = new KeyBindingRow(GlobalAction.Back)
                {
                    AdditionalBindingContent = control = new AdditionalBindingControl(),
                },
            });

            AddStep("add digital binding", () =>
                row.KeyBindings.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.Escape))));

            AddUntilStep("digital and analog keycaps shown", () => row.ChildrenOfType<KeyBindingRow.KeyButton>().Count() == 2);

            AddStep("focus digital binding row", () =>
            {
                InputManager.MoveMouseTo(row.ChildrenOfType<FormFieldCaption>().Single());
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });

            AddAssert("row focused before selecting analog", () => row.HasFocus);

            AddStep("select analog binding", () =>
            {
                InputManager.MoveMouseTo(control);
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });

            AddUntilStep("shared clear button shown", () => row.ChildrenOfType<DangerousRoundedButton>().Single().Alpha > 0);
            AddAssert("row stayed focused", () => row.HasFocus);
            AddAssert("additional binding started", () => control.IsListening);

            AddStep("clear analog binding", () =>
            {
                var clearButton = row.ChildrenOfType<DangerousRoundedButton>().Single();
                InputManager.MoveMouseTo(clearButton);
                InputManager.Click(osuTK.Input.MouseButton.Left);
            });

            AddAssert("shared clear action used", () => control.ClearCount, () => Is.EqualTo(1));
            AddAssert("additional binding stopped", () => !control.IsListening);
            AddAssert("digital binding retained", () => row.ChildrenOfType<KeyBindingRow.KeyButton>().First().KeyBinding.Value.KeyCombination.Equals(new KeyCombination(InputKey.Escape)));
        }

        private sealed partial class AdditionalBindingControl : KeyBindingRow.KeyButton, IFilterable, IAdditionalKeyBindingControl
        {
            private readonly Bindable<bool> isDefault = new BindableBool(true);

            public int ClearCount { get; private set; }

            public bool IsListening { get; private set; }

            IBindable<bool> IAdditionalKeyBindingControl.IsDefault => isDefault;

            public IEnumerable<LocalisableString> FilterTerms => new LocalisableString[] { "analog" };

            public bool MatchingFilter { get; set; }

            public bool FilteringActive { get; set; }

            public AdditionalBindingControl()
            {
                KeyBinding.Value = new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.None));
                SetDisplayText(InputSettingsStrings.ActionHasNoKeyBinding.ToUpper(), 0.4f);
            }

            public void StartBinding(Action completed) => IsListening = true;

            public void CancelBinding()
            {
                IsListening = false;
            }

            public void ClearBinding()
            {
                ClearCount++;
                isDefault.Value = true;
            }
        }
    }
}
