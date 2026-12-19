// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    internal static class BmsRajaPalette
    {
        public static readonly Color4 Background = Color4Extensions.FromHex("070C0F");
        public static readonly Color4 Surface = Color4Extensions.FromHex("0F191F");
        public static readonly Color4 Surface2 = Color4Extensions.FromHex("15252D");
        public static readonly Color4 Panel = Color4Extensions.FromHex("0B1318");
        public static readonly Color4 Foreground = Color4Extensions.FromHex("EDF3EE");
        public static readonly Color4 Muted = Color4Extensions.FromHex("9FB0B7");
        public static readonly Color4 Faint = Color4Extensions.FromHex("82949C");
        public static readonly Color4 Accent = Color4Extensions.FromHex("D6F36B");
        public static readonly Color4 AccentInk = Color4Extensions.FromHex("0A130C");
        public static readonly Color4 Cyan = Color4Extensions.FromHex("7AD7FF");
        public static readonly Color4 Amber = Color4Extensions.FromHex("F2C46D");
        public static readonly Color4 Danger = Color4Extensions.FromHex("FF8D73");

        public static Color4 Border => new Color4(1f, 1f, 1f, 0.09f);
        public static Color4 BorderStrong => new Color4(1f, 1f, 1f, 0.18f);
    }

    internal sealed partial class BmsRajaRootNavButton : CompositeDrawable
    {
        private readonly Action click;
        private readonly Box background;
        private readonly Container container;
        private readonly SpriteIcon icon;
        private readonly OsuSpriteText labelText;
        private readonly OsuSpriteText countText;
        private bool active;

        public BmsRajaRootCategory Category { get; }

        public BmsRajaRootNavButton(BmsRajaRootCategory category, IconUsage iconUsage, string label, string count, Action click)
        {
            Category = category;
            this.click = click;

            RelativeSizeAxes = Axes.X;
            Height = 44;

            InternalChild = container = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 8,
                BorderThickness = 1,
                BorderColour = Color4.Transparent,
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Transparent,
                    },
                    icon = new SpriteIcon
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 10,
                        Size = new Vector2(17),
                        Icon = iconUsage,
                    },
                    labelText = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 38,
                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                        Text = label,
                    },
                    countText = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        X = -10,
                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                        Text = count,
                    },
                },
            };

            applyState();
        }

        public void SetCount(string count) => countText.Text = count;

        public void SetActive(bool value)
        {
            if (active == value)
                return;

            active = value;
            applyState();
        }

        private void applyState()
        {
            background.FadeColour(active ? BmsRajaPalette.Accent.Opacity(0.11f) : Color4.Transparent, 140, Easing.OutQuint);
            container.BorderColour = active ? BmsRajaPalette.Accent.Opacity(0.28f) : Color4.Transparent;
            icon.FadeColour(active ? BmsRajaPalette.Accent : BmsRajaPalette.Faint, 140, Easing.OutQuint);
            labelText.FadeColour(active ? BmsRajaPalette.Accent : BmsRajaPalette.Muted, 140, Easing.OutQuint);
            countText.FadeColour(active ? BmsRajaPalette.Accent.Opacity(0.75f) : BmsRajaPalette.Faint, 140, Easing.OutQuint);
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (!active)
            {
                background.FadeColour(new Color4(1f, 1f, 1f, 0.045f), 140, Easing.OutQuint);
                labelText.FadeColour(BmsRajaPalette.Foreground, 140, Easing.OutQuint);
            }

            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);

            if (!active)
            {
                background.FadeColour(Color4.Transparent, 140, Easing.OutQuint);
                labelText.FadeColour(BmsRajaPalette.Muted, 140, Easing.OutQuint);
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            click();
            return true;
        }
    }

    internal sealed partial class BmsRajaChip : CompositeDrawable
    {
        public BmsRajaChip(string text, Color4 textColour, Color4 borderColour)
        {
            AutoSizeAxes = Axes.Both;

            InternalChild = new Container
            {
                AutoSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 6,
                BorderThickness = 1,
                BorderColour = borderColour,
                Padding = new MarginPadding { Horizontal = 7, Vertical = 3 },
                Child = new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                    Colour = textColour,
                    Text = text,
                },
            };
        }
    }

    internal sealed partial class BmsRajaMiniStatPill : CompositeDrawable
    {
        public BmsRajaMiniStatPill(string label, string value, Color4 valueColour)
        {
            AutoSizeAxes = Axes.Both;

            InternalChild = new Container
            {
                AutoSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 5,
                BorderThickness = 1,
                BorderColour = BmsRajaPalette.Border,
                Padding = new MarginPadding { Horizontal = 6, Vertical = 3 },
                Child = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(4, 0),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.Regular),
                            Colour = BmsRajaPalette.Muted,
                            Text = label,
                        },
                        new OsuSpriteText
                        {
                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                            Colour = valueColour,
                            Text = value,
                        },
                    },
                },
            };
        }
    }

    internal sealed partial class BmsRajaMetricCell : CompositeDrawable
    {
        private readonly OsuSpriteText valueText;

        public BmsRajaMetricCell(string label, float width)
        {
            Width = width;
            Height = 50;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 7,
                BorderThickness = 1,
                BorderColour = BmsRajaPalette.Border,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(1f, 1f, 1f, 0.025f),
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 8, Vertical = 7 },
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 9, weight: FontWeight.SemiBold),
                                Colour = BmsRajaPalette.Faint,
                                Text = label,
                            },
                            valueText = new OsuSpriteText
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Font = OsuFont.GetFont(size: 15, weight: FontWeight.SemiBold),
                                Colour = BmsRajaPalette.Foreground,
                                Text = "—",
                            },
                        },
                    },
                },
            };
        }

        public void SetValue(string value) => valueText.Text = value;
    }

    internal sealed partial class BmsRajaRecordCell : CompositeDrawable
    {
        private readonly Circle? dot;
        private readonly OsuSpriteText valueText;

        public BmsRajaRecordCell(string label, float width, bool showDot = false)
        {
            Width = width;
            Height = 46;

            valueText = new OsuSpriteText
            {
                Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                Colour = BmsRajaPalette.Foreground,
                Text = "—",
            };

            var valueChildren = new List<Drawable>();

            if (showDot)
            {
                dot = new Circle
                {
                    Size = new Vector2(7),
                    Colour = BmsLampPalette.GetDefaultColour(BmsClearLamp.NoPlay),
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                };
                valueChildren.Add(dot);
            }

            valueChildren.Add(valueText);

            var valueFlow = new FillFlowContainer
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(5, 0),
                Children = valueChildren,
            };

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 7,
                BorderThickness = 1,
                BorderColour = BmsRajaPalette.Border,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(1f, 1f, 1f, 0.025f),
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 8, Vertical = 7 },
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 9, weight: FontWeight.SemiBold),
                                Colour = BmsRajaPalette.Faint,
                                Text = label,
                            },
                            valueFlow,
                        },
                    },
                },
            };
        }

        public void SetValue(string value, Color4? dotColour = null)
        {
            valueText.Text = value;

            if (dot != null && dotColour != null)
                dot.Colour = dotColour.Value;
        }
    }

    internal sealed partial class BmsRajaPagerButton : CompositeDrawable
    {
        private readonly Action click;
        private readonly Box background;
        private readonly Container container;
        private readonly OsuSpriteText labelText;
        private bool active;
        private bool enabled = true;

        public BmsRajaPagerButton(string text, Action click, float width = 42)
        {
            this.click = click;
            Width = width;
            Height = 26;

            InternalChild = container = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 6,
                BorderThickness = 1,
                BorderColour = BmsRajaPalette.Border,
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Transparent,
                    },
                    labelText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Faint,
                        Text = text,
                    },
                },
            };

            applyState();
        }

        public void SetActive(bool value)
        {
            if (active == value)
                return;

            active = value;
            applyState();
        }

        public void SetEnabled(bool value)
        {
            if (enabled == value)
                return;

            enabled = value;
            applyState();
        }

        private void applyState()
        {
            Alpha = enabled ? 1f : 0.35f;
            background.FadeColour(active ? BmsRajaPalette.Accent.Opacity(0.18f) : Color4.Transparent, 120, Easing.OutQuint);
            container.BorderColour = active ? BmsRajaPalette.Accent.Opacity(0.5f) : BmsRajaPalette.Border;
            labelText.FadeColour(active ? BmsRajaPalette.Accent : BmsRajaPalette.Faint, 120, Easing.OutQuint);
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (enabled && !active)
            {
                background.FadeColour(new Color4(1f, 1f, 1f, 0.06f), 120, Easing.OutQuint);
                labelText.FadeColour(BmsRajaPalette.Foreground, 120, Easing.OutQuint);
            }

            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);
            applyState();
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (!enabled)
                return true;

            click();
            return true;
        }
    }

    internal sealed partial class BmsRajaActionButton : CompositeDrawable
    {
        private readonly Action action;
        private readonly bool primary;
        private readonly Box background;
        private readonly Container container;
        private readonly SpriteIcon icon;
        private readonly OsuSpriteText labelText;
        private readonly Container? keyHintContainer;
        private readonly OsuSpriteText? keyHintText;
        private bool enabled = true;

        public BmsRajaActionButton(bool primary, IconUsage iconUsage, string text, string? keyHint, Action action)
        {
            this.primary = primary;
            this.action = action;

            RelativeSizeAxes = Axes.X;
            Height = 42;

            icon = new SpriteIcon
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Size = new Vector2(14),
                Icon = iconUsage,
                Colour = primary ? BmsRajaPalette.AccentInk : BmsRajaPalette.Foreground,
            };

            labelText = new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                Colour = primary ? BmsRajaPalette.AccentInk : BmsRajaPalette.Foreground,
                Text = text,
            };

            var flowChildren = new List<Drawable>
            {
                icon,
                labelText,
            };

            if (keyHint != null)
            {
                keyHintContainer = new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 4,
                    BorderThickness = 1,
                    BorderColour = primary ? new Color4(0f, 0f, 0f, 0.28f) : BmsRajaPalette.Border,
                    Padding = new MarginPadding { Horizontal = 5, Vertical = 2 },
                    Child = keyHintText = new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                        Colour = primary ? BmsRajaPalette.AccentInk : BmsRajaPalette.Muted,
                        Text = keyHint,
                    },
                };
                flowChildren.Add(keyHintContainer);
            }

            var flow = new FillFlowContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(7, 0),
                Children = flowChildren,
            };

            InternalChild = container = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 8,
                BorderThickness = 1,
                BorderColour = primary ? BmsRajaPalette.Accent : BmsRajaPalette.Border,
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = primary ? BmsRajaPalette.Accent : new Color4(1f, 1f, 1f, 0.035f),
                    },
                    flow,
                },
            };
        }

        public void SetText(string text) => labelText.Text = text;

        public void SetEnabled(bool value)
        {
            enabled = value;
            Alpha = value ? 1f : 0.42f;
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (enabled)
            {
                if (primary)
                    background.FadeColour(BmsRajaPalette.Accent, 120, Easing.OutQuint);
                else
                {
                    background.FadeColour(new Color4(1f, 1f, 1f, 0.075f), 120, Easing.OutQuint);
                    container.BorderColour = BmsRajaPalette.BorderStrong;
                }
            }

            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);

            if (primary)
                background.FadeColour(BmsRajaPalette.Accent, 120, Easing.OutQuint);
            else
            {
                background.FadeColour(new Color4(1f, 1f, 1f, 0.035f), 120, Easing.OutQuint);
                container.BorderColour = BmsRajaPalette.Border;
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (!enabled)
                return true;

            action();
            return true;
        }
    }

    internal sealed partial class BmsRajaDifficultyRow : CompositeDrawable
    {
        private readonly Action click;

        public BmsRajaDifficultyRow(BmsSongBar song, bool selected, BmsClearLamp lamp, Color4 lampColour, string formatLabel, Action click)
        {
            this.click = click;

            RelativeSizeAxes = Axes.X;
            Height = 40;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 7,
                BorderThickness = 1,
                BorderColour = selected ? BmsRajaPalette.Accent.Opacity(0.3f) : Color4.Transparent,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = selected ? BmsRajaPalette.Accent.Opacity(0.09f) : new Color4(1f, 1f, 1f, 0.025f),
                    },
                    new Circle
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 10,
                        Size = new Vector2(8),
                        Colour = lampColour,
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 26,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 1),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                                Colour = selected ? BmsRajaPalette.Foreground : BmsRajaPalette.Muted,
                                Text = $"Lv.{song.Summary.PlayLevel}",
                            },
                            new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 10),
                                Colour = BmsRajaPalette.Faint,
                                Text = $"{lamp} · {formatLabel}",
                            },
                        },
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        X = -10,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                        Colour = BmsRajaPalette.Amber,
                        Text = $"{song.Summary.KeyCount}K",
                    },
                },
            };
        }

        protected override bool OnClick(ClickEvent e)
        {
            click();
            return true;
        }
    }
}
