// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Screens.Select;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    internal sealed record BmsRajaRowInfo(
        string Title,
        string Subtitle,
        string Count,
        IconUsage Icon,
        bool IsSong,
        int KeyCount = 0,
        int PlayLevel = 0,
        string FormatLabel = "",
        BmsClearLamp? Lamp = null,
        BmsAnalyticsRecord? Analytics = null,
        Color4? AccentColour = null,
        Color4? IconColour = null)
    {
        public bool ShowsBottomStats => IsSong;
    }

    /// <summary>
    /// A right-hand Raja browse row styled after Solo's <see cref="PanelBeatmapStandalone"/> carousel card.
    /// The star rating pill is intentionally omitted; only song rows show the bottom analytics row.
    /// </summary>
    internal sealed partial class BmsRajaCarouselRow : CompositeDrawable
    {
        private const float icon_size = 12f;
        private const float icon_strip_width = 4f + icon_size + 3f;

        private readonly Action click;
        private readonly Color4 accentColour;
        private readonly Container topLevelContent;
        private readonly Box gradientBackground;
        private readonly Box hoverLayer;
        private readonly Box selectionLayer;
        private readonly OsuSpriteText? formatText;
        private bool selected;

        public BmsRajaCarouselRow(BmsRajaRowInfo info, bool selected, Action click)
        {
            this.click = click;
            this.selected = selected;

            accentColour = info.AccentColour ?? Color4Extensions.FromHex("3F4248");
            Color4 iconColour = info.IconColour ?? Color4.White;

            RelativeSizeAxes = Axes.X;
            Height = PanelBeatmapStandalone.HEIGHT;

            gradientBackground = new Box
            {
                RelativeSizeAxes = Axes.Both,
            };

            List<Drawable> cardChildren = new List<Drawable>
            {
                gradientBackground,
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Shear = new Vector2(0.8f, 0),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.5f),
                            Width = 0.4f,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.5f), Color4.Black.Opacity(0.3f)),
                            Width = 0.2f,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.3f), Color4.Black.Opacity(0.2f)),
                            Width = 0.45f,
                        },
                    },
                },
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.3f),
                },
            };

            FillFlowContainer mainFlow = new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 2),
                Padding = new MarginPadding { Bottom = 4.8f },
            };

            mainFlow.Add(new TruncatingSpriteText
            {
                RelativeSizeAxes = Axes.X,
                Font = OsuFont.Style.Heading2.With(typeface: Typeface.TitleAlternate, weight: FontWeight.Bold),
                Text = info.Title,
            });

            mainFlow.Add(new TruncatingSpriteText
            {
                RelativeSizeAxes = Axes.X,
                Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                Padding = new MarginPadding { Top = -2, Bottom = -2 },
                Text = info.Subtitle,
            });

            if (info.IsSong)
            {
                var metaChildren = new List<Drawable>
                {
                    new BeatmapSetOnlineStatusPill
                    {
                        Animated = false,
                        Origin = Anchor.BottomLeft,
                        Anchor = Anchor.BottomLeft,
                        TextSize = OsuFont.Style.Caption2.Size,
                        Margin = new MarginPadding { Right = 4f },
                        Status = BeatmapOnlineStatus.LocallyModified,
                    },
                };

                if (info.KeyCount > 0)
                {
                    metaChildren.Add(new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                        Colour = Colour4.LightPink.ToLinear(),
                        Text = $"[{info.KeyCount}K] ",
                    });
                }

                metaChildren.Add(new OsuSpriteText
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                    Margin = new MarginPadding { Right = 3f },
                    Text = $"Lv.{info.PlayLevel}",
                });

                if (!string.IsNullOrWhiteSpace(info.FormatLabel))
                {
                    metaChildren.Add(formatText = new OsuSpriteText
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                        Text = info.FormatLabel,
                    });
                }

                mainFlow.Add(new FillFlowContainer
                {
                    Direction = FillDirection.Horizontal,
                    AutoSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = 2, Bottom = 2 },
                    Spacing = new Vector2(3, 0),
                    Children = metaChildren,
                });

                EzDisplayPP ppDisplay = new EzDisplayPP(StarRatingDisplaySize.Small)
                {
                    Origin = Anchor.CentreLeft,
                    Anchor = Anchor.CentreLeft,
                    Scale = new Vector2(0.875f),
                };
                ppDisplay.Current.Value = info.Analytics?.Pp;

                EzDisplayKps kpsDisplay = new EzDisplayKps
                {
                    Origin = Anchor.CentreLeft,
                    Anchor = Anchor.CentreLeft,
                    Scale = new Vector2(0.875f),
                };
                kpsDisplay.SetKpsMetrics(info.Analytics?.AvgKps ?? 0, info.Analytics?.MaxKps ?? 0);

                mainFlow.Add(new FillFlowContainer
                {
                    Direction = FillDirection.Horizontal,
                    AutoSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = 2, Bottom = 2 },
                    Spacing = new Vector2(3, 0),
                    Children = new Drawable[]
                    {
                        ppDisplay,
                        kpsDisplay,
                    },
                });
            }

            float rightPadding = !info.IsSong && !string.IsNullOrWhiteSpace(info.Count) ? 64f : 14f;

            var contentBackground = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                Children = cardChildren,
            };

            contentBackground.Add(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Left = 6.5f, Right = rightPadding },
                Child = mainFlow,
            });

            if (!info.IsSong && !string.IsNullOrWhiteSpace(info.Count))
            {
                contentBackground.Add(new CircularContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    Margin = new MarginPadding { Right = 14f },
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.3f),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Margin = new MarginPadding { Horizontal = 8f, Vertical = 3f },
                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                            Colour = Colour4.White.Opacity(0.85f),
                            Text = info.Count,
                        },
                    },
                });
            }

            InternalChild = topLevelContent = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = accentColour,
                    },
                    new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.Both,
                        Child = new ConstrainedIconContainer
                        {
                            Size = new Vector2(icon_size),
                            Margin = new MarginPadding { Left = 4f, Right = 3f },
                            Colour = iconColour,
                            Icon = new SpriteIcon
                            {
                                Size = new Vector2(20f),
                                Icon = info.Icon,
                            },
                        },
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Left = icon_strip_width },
                        Child = contentBackground,
                    },
                    hoverLayer = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0,
                        Blending = BlendingParameters.Additive,
                    },
                    selectionLayer = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0,
                        Blending = BlendingParameters.Additive,
                    },
                },
            };
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider, OsuColour colours)
        {
            gradientBackground.Colour = ColourInfo.GradientHorizontal(colourProvider.Background3, colourProvider.Background4);
            hoverLayer.Colour = colours.Blue.Opacity(0.1f);
            selectionLayer.Colour = ColourInfo.GradientHorizontal(accentColour.Opacity(0f), accentColour.Opacity(0.3f));

            if (formatText != null)
                formatText.Colour = colourProvider.Content2;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateSelected(animated: false);
        }

        public void SetSelected(bool value)
        {
            if (selected == value)
                return;

            selected = value;
            updateSelected();
        }

        private void updateSelected(bool animated = true)
        {
            double duration = animated ? 200 : 0;

            if (selected)
            {
                topLevelContent.EdgeEffect = new EdgeEffectParameters
                {
                    Type = EdgeEffectType.Glow,
                    Radius = 3,
                    Roundness = 1f,
                    Hollow = true,
                };
                topLevelContent.FadeEdgeEffectTo(accentColour.Opacity(0.65f), duration, Easing.OutQuint);
                selectionLayer.FadeIn(duration, Easing.OutQuint);
            }
            else
            {
                topLevelContent.EdgeEffect = new EdgeEffectParameters();
                topLevelContent.FadeEdgeEffectTo(Color4.Transparent, duration, Easing.OutQuint);
                selectionLayer.FadeOut(duration, Easing.OutQuint);
            }
        }

        protected override bool OnHover(HoverEvent e)
        {
            hoverLayer.FadeIn(100, Easing.OutQuint);
            return false;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hoverLayer.FadeOut(1000, Easing.OutQuint);
            base.OnHoverLost(e);
        }

        protected override bool OnClick(ClickEvent e)
        {
            click();
            return true;
        }
    }
}
