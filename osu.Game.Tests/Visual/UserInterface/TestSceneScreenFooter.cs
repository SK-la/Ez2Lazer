// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Select;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneScreenFooter : ScreenTestScene
    {
        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Test]
        public void TestButtonsIn()
        {
            AddStep("push empty screen", () => LoadScreen(new TestScreen()));
            AddStep("push screen", () => LoadScreen(new TestScreen
            {
                FooterContent =
                {
                    Value = ScreenFooterContent.Argon(
                        leftButtons: () => new[]
                        {
                            new ScreenFooterButton { Text = "Button 1", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 2", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 3", Action = () => { } },
                        },
                        rightButtons: () => new[]
                        {
                            new ShearedButton
                            {
                                Text = "Main action 1",
                                Width = 150,
                                LighterColour = colours.Green1,
                                DarkerColour = colours.Green3,
                                Action = () => { }
                            },
                            new ShearedButton
                            {
                                Text = "Main action 4",
                                Width = 150,
                                LighterColour = colours.Purple1,
                                DarkerColour = colours.Purple3,
                                Action = () => { }
                            },
                        }
                    ),
                },
            }));
        }

        [Test]
        public void TestLeftAndRightFooterButtonsAlignOnScreen()
        {
            AddStep("push screen", () => LoadScreen(new TestScreen
            {
                FooterContent =
                {
                    Value = ScreenFooterContent.Argon(
                        leftButtons: () => new[]
                        {
                            new ScreenFooterButton { Text = "Button 1", Action = () => { } },
                        },
                        rightButtons: () => new[]
                        {
                            new ShearedButton
                            {
                                Text = "Main action 1",
                                Width = 150,
                                LighterColour = colours.Green1,
                                DarkerColour = colours.Green3,
                                Action = () => { }
                            },
                        }
                    ),
                },
            }));
            AddUntilStep("footer buttons sit flush with the footer bar", () =>
            {
                var left = ScreenFooter.ChildrenOfType<ScreenFooterButton>().FirstOrDefault(b => b is not ScreenBackButton);
                var right = ScreenFooter.ChildrenOfType<ShearedButton>().FirstOrDefault();

                if (left?.IsLoaded != true || right?.IsLoaded != true || !ScreenFooter.BackButton.IsLoaded)
                    return false;

                return footerButtonsFlushWithFooterBar(ScreenFooter, left, ScreenFooter.BackButton, right);
            });
            AddUntilStep("left and right footer buttons align on screen", () =>
            {
                var left = ScreenFooter.ChildrenOfType<ScreenFooterButton>().FirstOrDefault(b => b is not ScreenBackButton);
                var right = ScreenFooter.ChildrenOfType<ShearedButton>().FirstOrDefault();

                if (left?.IsLoaded != true || right?.IsLoaded != true || !ScreenFooter.BackButton.IsLoaded)
                    return false;

                return footerButtonsAlignOnScreen(left, ScreenFooter.BackButton, right, ScalingContainer)
                       && footerButtonsFlushWithFooterBar(ScreenFooter, left, ScreenFooter.BackButton, right);
            });
        }

        [Test]
        public void TestButtonsOut()
        {
            AddStep("push empty screen", () => LoadScreen(new TestScreen()));
            AddStep("push screen", () => LoadScreen(new TestScreen
            {
                FooterContent =
                {
                    Value = ScreenFooterContent.Argon(
                        leftButtons: () => new[]
                        {
                            new ScreenFooterButton { Text = "Button 1", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 2", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 3", Action = () => { } },
                        },
                        rightButtons: () => new[]
                        {
                            new ShearedButton
                            {
                                Text = "Main action 1",
                                Width = 150,
                                LighterColour = colours.Green1,
                                DarkerColour = colours.Green3,
                                Action = () => { }
                            },
                            new ShearedButton
                            {
                                Text = "Main action 2",
                                Width = 150,
                                LighterColour = colours.Pink1,
                                DarkerColour = colours.Pink3,
                                Action = () => { }
                            },
                        }
                    ),
                },
            }));
            AddStep("exit screen", () => Stack.Exit());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TestBackButton(bool allowed)
        {
            TestScreen screen = null!;

            AddStep("push empty screen", () => LoadScreen(new TestScreen()));
            AddStep("push screen", () => LoadScreen(screen = new TestScreen
            {
                FooterContent =
                {
                    Value = ScreenFooterContent.Argon(allowBackButton: allowed),
                },
            }));

            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);
            AddUntilStep($"check back button is {(allowed ? "enabled" : "disabled")}", () => ScreenFooter.BackButton.Enabled.Value, () => Is.EqualTo(allowed));
        }

        [Test]
        public void TestReplaceButtons()
        {
            AddStep("push first screen", () => LoadScreen(new TestScreen
            {
                FooterContent =
                {
                    Value = ScreenFooterContent.Argon(
                        leftButtons: () => new[]
                        {
                            new ScreenFooterButton { Text = "Button 1", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 2", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 3", Action = () => { } },
                        },
                        rightButtons: () => new[]
                        {
                            new ShearedButton
                            {
                                Text = "Main action 1",
                                Width = 150,
                                LighterColour = colours.Green1,
                                DarkerColour = colours.Green3,
                                Action = () => { }
                            },
                            new ShearedButton
                            {
                                Text = "Main action 2",
                                Width = 150,
                                LighterColour = colours.Pink1,
                                DarkerColour = colours.Pink3,
                                Action = () => { }
                            },
                        }
                    ),
                },
            }));
            AddStep("push second screen", () => LoadScreen(new TestScreen
            {
                FooterContent =
                {
                    Value = ScreenFooterContent.Argon(
                        leftButtons: () => new[]
                        {
                            new ScreenFooterButton { Text = "Button 4", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 5", Action = () => { } },
                            new ScreenFooterButton { Text = "Button 6", Action = () => { } },
                        },
                        rightButtons: () => new[]
                        {
                            new ShearedButton
                            {
                                Text = "Main action 3",
                                Width = 150,
                                LighterColour = colours.Blue1,
                                DarkerColour = colours.Blue3,
                                Action = () => { }
                            },
                            new ShearedButton
                            {
                                Text = "Main action 4",
                                Width = 150,
                                LighterColour = colours.Purple1,
                                DarkerColour = colours.Purple3,
                                Action = () => { }
                            },
                        }
                    ),
                },
            }));
        }

        [Test]
        public void TestFooterVisibility()
        {
            TestScreen screen = null!;
            TestScreen screenWithoutFooter = null!;

            AddAssert("footer hidden", () => ScreenFooter.State.Value, () => Is.EqualTo(Visibility.Hidden));

            AddStep("push screen", () => LoadScreen(screen = new TestScreen
            {
                FooterContent =
                {
                    Value = ScreenFooterContent.Argon(() => new[]
                    {
                        new ScreenFooterButton { Text = "Button 1", Action = () => { } },
                        new ScreenFooterButton { Text = "Button 2", Action = () => { } },
                        new ScreenFooterButton { Text = "Button 3", Action = () => { } },
                    }),
                },
            }));
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);
            AddAssert("footer shown", () => ScreenFooter.State.Value, () => Is.EqualTo(Visibility.Visible));

            AddStep("push screen with no footer", () => LoadScreen(screenWithoutFooter = new TestScreen
            {
                FooterContent = { Value = ScreenFooterContent.None }
            }));
            AddUntilStep("wait until screen is loaded", () => screenWithoutFooter.IsCurrentScreen(), () => Is.True);
            AddAssert("footer hidden", () => ScreenFooter.State.Value, () => Is.EqualTo(Visibility.Hidden));

            AddStep("exit screen", () => Stack.Exit());
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);
            AddAssert("footer shown", () => ScreenFooter.State.Value, () => Is.EqualTo(Visibility.Visible));
        }

        [Test]
        public void TestExternalOverlayContent()
        {
            TestScreen screen = null!;

            AddStep("push screen", () =>
            {
                ShearedOverlayContainer overlay = new TestShearedOverlayContainer();

                LoadScreen(screen = new TestScreen
                {
                    Overlay = overlay,
                    FooterContent =
                    {
                        Value = ScreenFooterContent.Argon(
                            leftButtons: () => new[]
                            {
                                new ScreenFooterButton(overlay)
                                {
                                    AccentColour = Dependencies.Get<OsuColour>().Orange1,
                                    Icon = FontAwesome.Solid.Toolbox,
                                    Text = "One",
                                },
                                new ScreenFooterButton { Text = "Two", Action = () => { } },
                                new ScreenFooterButton { Text = "Three", Action = () => { } },
                            },
                            rightButtons: () => new[]
                            {
                                new ShearedButton
                                {
                                    Text = "Main action 1",
                                    Width = 150,
                                    LighterColour = colours.Blue1,
                                    DarkerColour = colours.Blue3,
                                    Action = () => { }
                                }
                            }
                        ),
                    },
                });
            });
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);

            AddStep("show overlay", () => screen.Overlay.Show());
            contentDisplayed();
            AddAssert("left buttons hidden", () => contentButtons().Skip(1).All(b => b.Child.Parent!.Y > 0));
            AddAssert("right buttons hidden", () => ScreenFooter.ChildrenOfType<ShearedButton>().Any(b => b.ChildrenOfType<Container>().ElementAt(1).Y > 0));
            AddAssert(
                "right overlay content is at edge of footer",
                () =>
                {
                    var rightContent = ScreenFooter.ChildrenOfType<TestShearedOverlayContainer.TestRightOverlayContent>().Single();
                    return rightContent.ToSpaceOfOtherDrawable(new Vector2(rightContent.DrawWidth, 0), ScreenFooter).X;
                },
                () => Is.EqualTo(ScreenFooter.DrawWidth - OsuGame.SCREEN_EDGE_MARGIN).Within(0.5f)
            );

            AddStep("hide overlay", () => screen.Overlay.Hide());
            contentHidden();
            AddAssert("left buttons returned", () => contentButtons().Skip(1).All(b => b.ChildrenOfType<Container>().First().Y == 0));
            AddAssert("right buttons returned", () => ScreenFooter.ChildrenOfType<ShearedButton>().All(b => b.ChildrenOfType<Container>().ElementAt(1).Y == 0));
        }

        [Test]
        public void TestButtonsHiddenByExternalOverlayContentCannotBeTriggered()
        {
            TestScreen screen = null!;
            bool buttonTriggered = false;

            AddStep("push screen", () =>
            {
                ShearedOverlayContainer overlay = new TestShearedOverlayContainer();

                LoadScreen(screen = new TestScreen
                {
                    Overlay = overlay,
                    FooterContent =
                    {
                        Value = ScreenFooterContent.Argon(
                            leftButtons: () => new[]
                            {
                                new ScreenFooterButton(overlay)
                                {
                                    AccentColour = Dependencies.Get<OsuColour>().Orange1,
                                    Icon = FontAwesome.Solid.Toolbox,
                                    Text = "One",
                                },
                                new ScreenFooterButton { Text = "Two", Hotkey = GlobalAction.Select, Action = () => buttonTriggered = true },
                                new ScreenFooterButton { Text = "Three", Action = () => { } },
                            },
                            rightButtons: () => new[]
                            {
                                new ShearedButton
                                {
                                    Text = "Main action 1",
                                    Width = 150,
                                    LighterColour = colours.Blue1,
                                    DarkerColour = colours.Blue3,
                                    Action = () => buttonTriggered = true,
                                }
                            }
                        ),
                    },
                });
            });
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);

            AddStep("show overlay", () => screen.Overlay.Show());
            contentDisplayed();

            AddStep("try direct click on left button", () => contentButtons().ElementAt(1).TriggerClick());
            AddAssert("action not triggered", () => buttonTriggered, () => Is.False);

            AddStep("try left button hotkey", () => InputManager.Key(Key.Enter));
            AddAssert("action not triggered", () => buttonTriggered, () => Is.False);

            AddStep("try direct click on right button", () => ScreenFooter.ChildrenOfType<ShearedButton>().Single(b => b.Text == "Main action 1").TriggerClick());
            AddAssert("action not triggered", () => buttonTriggered, () => Is.False);
        }

        [Test]
        public void TestTemporarilyShowFooter()
        {
            TestScreen screen = null!;

            AddStep("push screen", () => LoadScreen(screen = new TestScreen
            {
                FooterContent = { Value = ScreenFooterContent.None },
            }));
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);
            AddAssert("footer hidden", () => ScreenFooter.State.Value, () => Is.EqualTo(Visibility.Hidden));

            AddStep("show overlay", () => screen.Overlay.Show());
            AddAssert("footer shown", () => ScreenFooter.State.Value, () => Is.EqualTo(Visibility.Visible));
            contentDisplayed();

            AddStep("hide overlay", () => screen.Overlay.Hide());
            AddAssert("footer hidden", () => ScreenFooter.State.Value, () => Is.EqualTo(Visibility.Hidden));
            contentHidden();
        }

        [Test]
        public void TestShowOverlayHidesOtherOverlays()
        {
            TestScreen screen = null!;

            AddStep("push screen", () =>
            {
                ShearedOverlayContainer overlay = new TestShearedOverlayContainer();
                ModSelectOverlay secondOverlay = new ModSelectOverlay();

                LoadScreen(screen = new TestScreen
                {
                    Overlay = overlay,
                    SecondOverlay = secondOverlay,
                    FooterContent =
                    {
                        Value = ScreenFooterContent.Argon(() => new[]
                        {
                            new ScreenFooterButton(overlay)
                            {
                                AccentColour = Dependencies.Get<OsuColour>().Orange1,
                                Icon = FontAwesome.Solid.Toolbox,
                                Text = "One",
                            },
                            new FooterButtonMods(secondOverlay),
                            new ScreenFooterButton { Text = "Two", Action = () => { } },
                            new ScreenFooterButton { Text = "Three", Action = () => { } },
                        }),
                    },
                });
            });
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);

            AddStep("show mods overlay", () => ScreenFooter.ChildrenOfType<FooterButtonMods>().First().TriggerClick());
            AddUntilStep("wait until overlay is shown", () => screen.SecondOverlay.State.Value, () => Is.EqualTo(Visibility.Visible));
            AddAssert("first button still visible", () => contentButtons().First(b => b.Text == "One").Y, () => Is.EqualTo(0));

            AddStep("show test overlay", () => contentButtons().First(b => b.Text == "One").TriggerClick());
            AddUntilStep("wait until overlay is shown", () => screen.Overlay.State.Value, () => Is.EqualTo(Visibility.Visible));
            AddAssert(
                "button container width isn't larger than the visible buttons",
                () => ScreenFooter.ChildrenOfType<FillFlowContainer<ScreenFooterButton>>().Single(d => d.Name == "Left footer buttons").DrawWidth,
                () => Is.EqualTo(ScreenFooterButton.BUTTON_WIDTH).Within(0.001f)
            );
            AddAssert("mod overlay is hidden", () => screen.SecondOverlay.State.Value, () => Is.EqualTo(Visibility.Hidden));

            AddStep("hide test overlay", () => screen.Overlay.Hide());
            contentHidden();
            AddAssert("other buttons returned", () => contentButtons().Skip(1).All(b => b.ChildrenOfType<Container>().First().Y == 0));
        }

        [Test]
        public void TestButtonResizedAfterFooterIsDisplayed()
        {
            TestScreen screen = null!;

            const float initial_width = 116;
            const float width_increase = 124;

            float secondButtonX = 0;
            float overlayContentX = 0;

            AddStep("push screen", () =>
            {
                ShearedOverlayContainer overlay = new TestShearedOverlayContainer();

                LoadScreen(screen = new TestScreen
                {
                    Overlay = overlay,
                    FooterContent =
                    {
                        Value = ScreenFooterContent.Argon(() => new[]
                        {
                            new ScreenFooterButton(overlay)
                            {
                                AccentColour = Dependencies.Get<OsuColour>().Orange1,
                                Icon = FontAwesome.Solid.Toolbox,
                                Text = "One",
                            },
                            new ScreenFooterButton { Text = "Two", Action = () => { } },
                            new ScreenFooterButton { Text = "Three", Action = () => { } },
                        }),
                    },
                });
            });
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);
            AddStep("save second button position", () => secondButtonX = contentButtons().ElementAt(1).X);

            AddStep("resize active button", () => contentButtons().First().ResizeWidthTo(initial_width + width_increase, 300, Easing.OutQuint));
            AddUntilStep("second button moved", () => contentButtons().ElementAt(1).X, () => Is.EqualTo(secondButtonX + width_increase).Within(0.001));
            AddStep("resize active button back", () => contentButtons().First().ResizeWidthTo(initial_width, 300, Easing.OutQuint));
            AddUntilStep("second button moved back", () => contentButtons().ElementAt(1).X, () => Is.EqualTo(secondButtonX).Within(0.001));

            AddStep("show overlay", () => screen.Overlay.Show());
            contentDisplayed();
            AddAssert("other buttons hidden", () => contentButtons().Skip(1).All(b => b.Child.Parent!.Y > 0));
            AddStep("save overlay content position", () => overlayContentX = ScreenFooter.ChildrenOfType<TestShearedOverlayContainer.TestFooterContent>().First().Parent!.Parent!.X);

            AddStep("resize active button", () => ScreenFooter.ChildrenOfType<ScreenFooterButton>().First().ResizeWidthTo(initial_width + width_increase, 300, Easing.OutQuint));
            AddUntilStep("overlay content moved", () => ScreenFooter.ChildrenOfType<TestShearedOverlayContainer.TestFooterContent>().First().Parent!.Parent!.X,
                () => Is.EqualTo(overlayContentX + width_increase).Within(0.001));
            AddStep("resize active button back", () => this.ChildrenOfType<ScreenFooterButton>().First().ResizeWidthTo(initial_width, 300, Easing.OutQuint));
            AddUntilStep("overlay content moved back", () => ScreenFooter.ChildrenOfType<TestShearedOverlayContainer.TestFooterContent>().First().Parent!.Parent!.X,
                () => Is.EqualTo(overlayContentX).Within(0.001));

            AddStep("hide overlay", () => screen.Overlay.Hide());
            contentHidden();
            AddUntilStep("other buttons returned", () => contentButtons().Skip(1).All(b => b.ChildrenOfType<Container>().First().Y == 0));
        }

        [Test]
        public void TestSceneButtonResizedWhenChangingScreens()
        {
            TestScreen screen = null!;

            AddStep("push screen", () =>
            {
                LoadScreen(screen = new TestScreen
                {
                    FooterContent =
                    {
                        Value = ScreenFooterContent.Argon(() => new[]
                        {
                            new ScreenFooterButton
                            {
                                AccentColour = Dependencies.Get<OsuColour>().Orange1,
                                Icon = FontAwesome.Solid.Toolbox,
                                Text = "One",
                            },
                            new ScreenFooterButton { Text = "Two", Action = () => { } },
                            new ScreenFooterButton { Text = "Three", Action = () => { } },
                        }),
                    },
                });
            });
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);

            AddStep("resize button and immediately push second screen", () =>
            {
                contentButtons().First().ResizeWidthTo(300, 300, Easing.OutQuint);
                LoadScreen(new TestScreen());
            });
        }

        // 返回键也是 ScreenFooterButton，插在仍显示的入口和被收起的按钮之间。按树顺序取下标会点到返回键。
        private IEnumerable<ScreenFooterButton> contentButtons() =>
            ScreenFooter.ChildrenOfType<ScreenFooterButton>().Where(b => b is not ScreenBackButton);

        /// <summary>
        /// This test is meant to catch a specific edge case where the footer content
        /// is initially set in the constructor, and then set again sometime before
        /// or during <see cref="Drawable.LoadComplete"/> (e.g. when the content depends
        /// on something that gets initialized during load, but we still need to show
        /// an empty footer before this happens).
        /// There have been a bug where the second content would appear twice in the footer
        /// for a brief amount of time.
        /// </summary>
        [Test]
        public void TestScreenChangingContentTwoTimesDuringLoad()
        {
            TestScreenWithTwoContentChanges screen = null!;

            AddStep("push screen", () => LoadScreen(screen = new TestScreenWithTwoContentChanges()));
            AddUntilStep("wait until screen is loaded", () => screen.IsCurrentScreen(), () => Is.True);

            AddAssert("only one button was seen in the footer", () => screen.MaxButtonsSeen, () => Is.EqualTo(1));
        }

        private void contentHidden()
        {
            AddUntilStep("content hidden from footer", () => ScreenFooter.ChildrenOfType<TestShearedOverlayContainer.TestFooterContent>().SingleOrDefault()?.IsPresent != true);
        }

        private void contentDisplayed()
        {
            AddUntilStep("content displayed in footer", () => ScreenFooter.ChildrenOfType<TestShearedOverlayContainer.TestFooterContent>().Single().IsPresent);
        }

        private static bool footerButtonsAlignOnScreen(Drawable left, Drawable back, Drawable right, Drawable viewport)
        {
            var leftQuad = left.ScreenSpaceDrawQuad.AABBFloat;
            var backQuad = back.ScreenSpaceDrawQuad.AABBFloat;
            var rightQuad = right.ScreenSpaceDrawQuad.AABBFloat;
            var viewportQuad = viewport.ScreenSpaceDrawQuad.AABBFloat;

            const float tolerance = 0.5f;

            bool aligned = Math.Abs(leftQuad.Top - rightQuad.Top) <= tolerance
                           && Math.Abs(leftQuad.Bottom - rightQuad.Bottom) <= tolerance
                           && Math.Abs(leftQuad.Height - rightQuad.Height) <= tolerance
                           && Math.Abs(leftQuad.Top - backQuad.Top) <= tolerance
                           && Math.Abs(leftQuad.Bottom - backQuad.Bottom) <= tolerance
                           && Math.Abs(leftQuad.Height - backQuad.Height) <= tolerance
                           && Math.Abs(leftQuad.Height - ScreenFooter.HEIGHT) <= tolerance;

            bool onScreen = leftQuad.Top + tolerance >= viewportQuad.Top
                            && leftQuad.Bottom <= viewportQuad.Bottom + tolerance
                            && rightQuad.Top + tolerance >= viewportQuad.Top
                            && rightQuad.Bottom <= viewportQuad.Bottom + tolerance
                            && backQuad.Top + tolerance >= viewportQuad.Top
                            && backQuad.Bottom <= viewportQuad.Bottom + tolerance;

            return aligned && onScreen;
        }

        private static bool footerButtonsFlushWithFooterBar(ScreenFooter footer, params Drawable[] buttons)
        {
            var footerQuad = footer.ScreenSpaceDrawQuad.AABBFloat;
            const float tolerance = 0.5f;

            if (Math.Abs(footerQuad.Height - ScreenFooter.HEIGHT) > tolerance)
                return false;

            foreach (var button in buttons)
            {
                var buttonQuad = button.ScreenSpaceDrawQuad.AABBFloat;

                if (Math.Abs(buttonQuad.Top - footerQuad.Top) > tolerance
                    || Math.Abs(buttonQuad.Bottom - footerQuad.Bottom) > tolerance
                    || Math.Abs(buttonQuad.Height - ScreenFooter.HEIGHT) > tolerance)
                    return false;
            }

            return true;
        }

        private partial class TestScreen : OsuScreen
        {
            public ShearedOverlayContainer Overlay = new TestShearedOverlayContainer();
            public ShearedOverlayContainer SecondOverlay = new TestShearedOverlayContainer();

            private IDisposable? overlayRegistration;
            private IDisposable? secondOverlayRegistration;

            [Cached]
            private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

            [Resolved]
            private IOverlayManager? overlayManager { get; set; }

            public TestScreen()
            {
                FooterContent.Value = ScreenFooterContent.Argon();
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                LoadComponent(Overlay);
                LoadComponent(SecondOverlay);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                overlayRegistration = overlayManager?.RegisterBlockingOverlay(Overlay);
                secondOverlayRegistration = overlayManager?.RegisterBlockingOverlay(SecondOverlay);
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);
                overlayRegistration?.Dispose();
                secondOverlayRegistration?.Dispose();
            }
        }

        /// <remarks>
        /// Specific to <see cref="TestScreenChangingContentTwoTimesDuringLoad"/>.
        /// </remarks>
        private partial class TestScreenWithTwoContentChanges : TestScreen
        {
            public int MaxButtonsSeen { get; private set; }

            public TestScreenWithTwoContentChanges()
            {
                FooterContent.Value = ScreenFooterContent.Argon(() =>
                [
                    new ScreenFooterButton { Text = "First", Action = () => { } }
                ]);
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                FooterContent.Value = ScreenFooterContent.Argon(() =>
                [
                    new ScreenFooterButton { Text = "Second", Action = () => { } }
                ]);
            }

            protected override void Update()
            {
                base.Update();

                // This is kinda ugly, but I would rather this be contained in the
                // test screen rather than pulled out to the test scene, and thus
                // running all the time.
                MaxButtonsSeen = Math.Max(MaxButtonsSeen, Footer.ChildrenOfType<ScreenFooterButton>().Count(b => b is not ScreenBackButton));
            }
        }

        private partial class TestShearedOverlayContainer : ShearedOverlayContainer
        {
            public TestShearedOverlayContainer()
                : base(OverlayColourScheme.Orange)
            {
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Header.Title = "Test overlay";
                Header.Description = "An overlay that is made purely for testing purposes.";
            }

            public override VisibilityContainer CreateFooterContent() => new TestFooterContent();

            public partial class TestFooterContent : VisibilityContainer
            {
                [BackgroundDependencyLoader]
                private void load()
                {
                    RelativeSizeAxes = Axes.Both;

                    InternalChildren = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Children = new[]
                            {
                                new ShearedButton { Width = 200, Text = "Action #1", Action = () => { } },
                                new ShearedButton { Width = 140, Text = "Action #2", Action = () => { } },
                            }
                        },
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Anchor = Anchor.BottomRight,
                            Origin = Anchor.BottomRight,
                            Children = new Drawable[]
                            {
                                new TestRightOverlayContent(),
                            },
                        },
                    };
                }

                protected override void PopIn()
                {
                    this.MoveToY(0, 400, Easing.OutQuint)
                        .FadeIn(400, Easing.OutQuint);
                }

                protected override void PopOut()
                {
                    this.MoveToY(-20f, 200, Easing.OutQuint)
                        .FadeOut(200, Easing.OutQuint);
                }
            }

            public partial class TestRightOverlayContent : ShearedButton
            {
                public TestRightOverlayContent()
                {
                    Width = 150;
                    Text = "Right content";
                }
            }
        }
    }
}
