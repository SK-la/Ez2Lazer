// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.UserInterface
{
    /// <summary>
    /// Persistent on/off toggle with a flat fill and a seamless dual-rail optical bevel when active.
    /// </summary>
    public partial class EzStateToggleButton : OsuClickableContainer
    {
        public const float DEFAULT_HEIGHT = 40;

        private const float transition_duration = 150;

        /// <summary>
        /// Whether this button is currently toggled to an active state.
        /// </summary>
        public BindableBool Active { get; } = new BindableBool();

        public LocalisableString Text
        {
            get => label.Text;
            set => label.Text = value;
        }

        public float TextSize
        {
            get => label.Font.Size;
            set => label.Font = OsuFont.GetFont(size: value);
        }

        /// <summary>
        /// When true, the on-state uses the pale-yellow attention palette instead of theme cyan.
        /// </summary>
        public bool Attention
        {
            get => attention;
            set
            {
                attention = value;
                accentColour = attention ? EzUIStyleV1.COMPONENT_ATTENTION : EzUIStyleV1.COMPONENT_ACCENT;
                if (IsLoaded)
                    updateDisplay();
            }
        }

        private Color4 accentColour = EzUIStyleV1.COMPONENT_ACCENT;
        private bool attention;

        private readonly Container chrome;
        private readonly Box fill;
        private readonly Box topReflection;
        private readonly Box topRail;
        private readonly Box bottomRail;
        private readonly OsuSpriteText label;

        private Sample? sampleOn;
        private Sample? sampleOff;
        private bool hovered;

        public EzStateToggleButton()
        {
            AutoSizeAxes = Axes.X;
            Height = DEFAULT_HEIGHT;

            Children = new Drawable[]
            {
                chrome = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_FOOTER,
                    BorderThickness = 1,
                    Children = new Drawable[]
                    {
                        fill = new Box { RelativeSizeAxes = Axes.Both },
                        topReflection = new Box
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 1,
                            Y = 1,
                            Alpha = 0,
                        },
                        topRail = new Box
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 1,
                            Alpha = 0,
                        },
                        bottomRail = new Box
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            RelativeSizeAxes = Axes.X,
                            Height = 1,
                            Y = -1,
                            Alpha = 0,
                        },
                    },
                },
                label = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.GetFont(size: 14),
                    Margin = new MarginPadding { Horizontal = 12 },
                },
            };
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            sampleOn = audio.Samples.Get(@"UI/check-on");
            sampleOff = audio.Samples.Get(@"UI/check-off");
        }

        protected override HoverSounds CreateHoverSounds(HoverSampleSet sampleSet) => new HoverSounds(sampleSet);

        protected override void LoadComplete()
        {
            Active.BindDisabledChanged(disabled => Action = disabled ? null : Active.Toggle, true);
            Active.BindValueChanged(_ =>
            {
                updateDisplay();
                playSample();
            });

            Enabled.BindValueChanged(_ => updateDisplay(), true);
            FinishTransforms(true);
            base.LoadComplete();
        }

        protected override bool OnHover(HoverEvent e)
        {
            hovered = true;
            updateDisplay();
            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hovered = false;
            updateDisplay();
        }

        private void playSample()
        {
            if (!IsLoaded)
                return;

            if (Active.Value)
                sampleOn?.Play();
            else
                sampleOff?.Play();
        }

        private void updateDisplay()
        {
            bool on = Active.Value;
            bool enabled = Enabled.Value;
            Color4 accent = accentColour;
            Color4 topHighlight = attention ? EzUIStyleV1.COMPONENT_ATTENTION_LIGHT : EzUIStyleV1.COMPONENT_ACCENT_LIGHT;

            Color4 fillColour;
            Color4 borderColour;
            Color4 textColour;
            float railAlpha = 0;

            if (!enabled)
            {
                fillColour = on ? accent.Opacity(attention ? 0.18f * 0.45f : 0.20f * 0.45f) : Color4.White.Opacity(0.06f);
                borderColour = EzUIStyleV1.COMPONENT_DISABLED_BORDER.Opacity(0.40f);
                textColour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.45f);
                railAlpha = on ? 0.45f : 0;
            }
            else if (on)
            {
                float fillAlpha = hovered
                    ? (attention ? 0.26f : 0.28f)
                    : (attention ? 0.18f : 0.20f);
                fillColour = accent.Opacity(fillAlpha);
                borderColour = accent.Opacity(hovered ? 0.70f : 0.40f);
                textColour = Color4.White;
                railAlpha = 1;
            }
            else if (hovered)
            {
                fillColour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.20f);
                borderColour = EzUIStyleV1.COMPONENT_LIGHT.Opacity(0.70f);
                textColour = EzUIStyleV1.COMPONENT_TEXT;
            }
            else
            {
                fillColour = Color4.White.Opacity(0.10f);
                borderColour = EzUIStyleV1.COMPONENT_BORDER.Opacity(0.45f);
                textColour = EzUIStyleV1.COMPONENT_LIGHT;
            }

            fill.FadeColour(fillColour, transition_duration, Easing.OutQuint);
            chrome.TransformTo(nameof(BorderColour), (ColourInfo)borderColour, transition_duration, Easing.OutQuint);
            label.FadeColour(textColour, transition_duration, Easing.OutQuint);

            topRail.FadeColour(topHighlight.Opacity(0.95f), transition_duration, Easing.OutQuint);
            topRail.FadeTo(railAlpha, transition_duration, Easing.OutQuint);
            topReflection.FadeColour(accent.Opacity(0.18f), transition_duration, Easing.OutQuint);
            topReflection.FadeTo(railAlpha, transition_duration, Easing.OutQuint);
            bottomRail.FadeColour(accent, transition_duration, Easing.OutQuint);
            bottomRail.FadeTo(railAlpha, transition_duration, Easing.OutQuint);
        }
    }
}
