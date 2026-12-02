// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Configuration;
using osuTK;

namespace osu.Game.Rulesets.Mania.UI
{
    /// <summary>
    /// An overlay that captures and displays osu!mania mouse and touch input.
    /// </summary>
    public partial class ManiaTouchInputArea : VisibilityContainer
    {
        private readonly DrawableManiaRuleset drawableRuleset;

        // visibility state affects our child. we always want to handle input.
        public override bool PropagatePositionalInputSubTree => true;
        public override bool PropagateNonPositionalInputSubTree => true;

        [SettingSource("Spacing", "The spacing between receptors.")]
        public BindableFloat Spacing { get; } = new BindableFloat(10)
        {
            Precision = 1,
            MinValue = 0,
            MaxValue = 100,
        };

        [SettingSource("Opacity", "The receptor opacity.")]
        public BindableFloat Opacity { get; } = new BindableFloat(1)
        {
            Precision = 0.1f,
            MinValue = 0,
            MaxValue = 1
        };

        private readonly List<(ColumnInputReceptor defaultReceptor, ColumnInputReceptor customReceptor, int keyMode, int columnIndex)> columnReceptors
            = new List<(ColumnInputReceptor, ColumnInputReceptor, int, int)>();

        private GridContainer gridContainer = null!;
        private Bindable<string>? stageName;
        private bool touchOverlayShown;

        [Resolved]
        private EzLocalTextureFactory factory { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        public ManiaTouchInputArea(DrawableManiaRuleset drawableRuleset)
        {
            this.drawableRuleset = drawableRuleset;

            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;

            RelativeSizeAxes = Axes.Both;
            Height = 1;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            List<Drawable> receptorGridContent = new List<Drawable>();
            List<Dimension> receptorGridDimensions = new List<Dimension>();
            List<Drawable> customReceptors = new List<Drawable>();

            bool first = true;

            foreach (var stage in drawableRuleset.Playfield.Stages)
            {
                for (int i = 0; i < stage.Columns.Length; i++)
                {
                    Column column = stage.Columns[i];

                    if (!first)
                    {
                        receptorGridContent.Add(new Gutter { Spacing = { BindTarget = Spacing } });
                        receptorGridDimensions.Add(new Dimension(GridSizeMode.AutoSize));
                    }

                    var defaultReceptor = new ColumnInputReceptor
                    {
                        Action = { BindTarget = column.Action },
                        Spacing = { BindTarget = Spacing },
                    };
                    var customReceptor = new ColumnInputReceptor
                    {
                        Action = { BindTarget = column.Action },
                        Spacing = { BindTarget = Spacing },
                    };

                    receptorGridContent.Add(defaultReceptor);
                    receptorGridDimensions.Add(new Dimension());
                    customReceptors.Add(customReceptor);
                    columnReceptors.Add((defaultReceptor, customReceptor, stage.Definition.Columns, i));

                    first = false;
                }
            }

            gridContainer = new GridContainer
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                RelativeSizeAxes = Axes.Both,
                Height = 0.5f,
                AlwaysPresent = true,
                Content = new[] { receptorGridContent.ToArray() },
                ColumnDimensions = receptorGridDimensions.ToArray()
            };

            var children = new List<Drawable>(customReceptors.Count + 1) { gridContainer };
            children.AddRange(customReceptors);
            InternalChildren = children;

            stageName = ezConfig.GetBindable<string>(Ez2Setting.StageName);
            stageName.ValueChanged += onStageNameChanged;
            factory.StageLayoutReloaded += updateTouchAreas;
            updateTouchAreas();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Opacity.BindValueChanged(o => Alpha = o.NewValue, true);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            // Hide whenever the keyboard is used.
            Hide();
            return false;
        }

        protected override bool OnTouchDown(TouchDownEvent e)
        {
            Show();
            return true;
        }

        protected override void PopIn()
        {
            touchOverlayShown = true;
            gridContainer.FadeIn(500, Easing.OutQuint);

            foreach (var (_, customReceptor, _, _) in columnReceptors)
            {
                if (customReceptor.IsTouchAreaActive)
                    customReceptor.FadeIn(500, Easing.OutQuint);
            }
        }

        protected override void PopOut()
        {
            touchOverlayShown = false;
            gridContainer.FadeOut(300);

            foreach (var (_, customReceptor, _, _) in columnReceptors)
            {
                if (customReceptor.IsTouchAreaActive)
                    customReceptor.FadeOut(300);
            }
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            foreach (var (defaultReceptor, customReceptor, _, _) in columnReceptors)
            {
                if (receptorReceivesInputAt(defaultReceptor, customReceptor, screenSpacePos))
                    return true;
            }

            return false;
        }

        internal static bool receptorReceivesInputAt(ColumnInputReceptor defaultReceptor, ColumnInputReceptor customReceptor, Vector2 screenSpacePos)
        {
            ColumnInputReceptor activeReceptor = customReceptor.IsTouchAreaActive ? customReceptor : defaultReceptor;
            return activeReceptor.ReceivePositionalInputAt(screenSpacePos);
        }

        private void onStageNameChanged(ValueChangedEvent<string> _)
            => updateTouchAreas();

        private void updateTouchAreas()
        {
            foreach (var (defaultReceptor, customReceptor, keyMode, columnIndex) in columnReceptors)
            {
                EzStageColumnTouchArea? touchArea = factory.GetStageColumnLayout(keyMode, columnIndex)?.TouchArea;
                bool hasCustomTouchArea = touchArea?.IsValid == true;

                defaultReceptor.SetActive(!hasCustomTouchArea);
                defaultReceptor.Alpha = hasCustomTouchArea ? 0 : 1;
                customReceptor.SetTouchArea(hasCustomTouchArea ? touchArea : null, touchOverlayShown);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && stageName != null)
            {
                stageName.ValueChanged -= onStageNameChanged;
                factory.StageLayoutReloaded -= updateTouchAreas;
            }

            base.Dispose(isDisposing);
        }

        public partial class ColumnInputReceptor : CompositeDrawable
        {
            public readonly IBindable<ManiaAction> Action = new Bindable<ManiaAction>();
            public readonly IBindable<float> Spacing = new BindableFloat();

            private readonly Box highlightOverlay;

            internal bool IsTouchAreaActive { get; private set; } = true;
            private bool includeSpacing = true;

            [Resolved]
            private ManiaInputManager? inputManager { get; set; }

            private bool isPressed;

            public ColumnInputReceptor()
            {
                RelativeSizeAxes = Axes.Both;
                AlwaysPresent = true;

                InternalChildren = new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 10,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Alpha = 0.15f,
                            },
                            highlightOverlay = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Alpha = 0,
                                Blending = BlendingParameters.Additive,
                            }
                        }
                    }
                };
            }

            internal void SetActive(bool active)
            {
                IsTouchAreaActive = active;

                if (!active && isPressed)
                    updateButton(false);
            }

            internal void SetTouchArea(EzStageColumnTouchArea? touchArea, bool touchOverlayShown)
            {
                IsTouchAreaActive = touchArea?.IsValid == true;
                includeSpacing = false;

                if (touchArea == null || !touchArea.IsValid)
                {
                    if (isPressed)
                        updateButton(false);

                    Alpha = 0;
                    return;
                }

                Anchor = Anchor.TopLeft;
                Origin = Anchor.Centre;
                RelativePositionAxes = Axes.Both;
                Size = new Vector2(touchArea.Width, touchArea.Height);
                Position = new Vector2(touchArea.X, touchArea.Y);
                Alpha = touchOverlayShown ? 1 : 0;
            }

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
            {
                if (!IsTouchAreaActive)
                    return false;

                RectangleF drawRectangle = DrawRectangle;

                if (includeSpacing)
                    drawRectangle = drawRectangle.Inflate(new Vector2(Spacing.Value / 2, 0));

                return drawRectangle.Contains(ToLocalSpace(screenSpacePos));
            }

            protected override bool OnTouchDown(TouchDownEvent e)
            {
                if (!IsTouchAreaActive)
                    return false;

                updateButton(true);
                return false; // handled by parent container to show overlay.
            }

            protected override void OnTouchUp(TouchUpEvent e)
            {
                updateButton(false);
            }

            private void updateButton(bool press)
            {
                if (press == isPressed)
                    return;

                isPressed = press;

                if (press)
                {
                    inputManager?.KeyBindingContainer.TriggerPressed(Action.Value);
                    highlightOverlay.FadeTo(0.1f, 80, Easing.OutQuint);
                }
                else
                {
                    inputManager?.KeyBindingContainer.TriggerReleased(Action.Value);
                    highlightOverlay.FadeTo(0, 400, Easing.OutQuint);
                }
            }
        }

        private partial class Gutter : Drawable
        {
            public readonly IBindable<float> Spacing = new Bindable<float>();

            public Gutter()
            {
                Spacing.BindValueChanged(s => Size = new Vector2(s.NewValue));
            }
        }
    }
}
