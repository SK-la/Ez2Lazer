// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Analytics;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Bars;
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
        Color4? ArtBackground = null,
        Color4? ArtAccent = null,
        string SortKey = "")
    {
        public bool ShowsBottomStats => IsSong;
    }

    /// <summary>
    /// A compact Raja list row matching the reference design: index, cover tile, title/meta and PP/KPS pills.
    /// </summary>
    internal sealed partial class BmsRajaCarouselRow : CompositeDrawable
    {
        private readonly Action click;
        private readonly Box background;
        private readonly Container container;
        private readonly Container indexContainer;
        private readonly Box indexBackground;
        private readonly OsuSpriteText indexText;
        private readonly FillFlowContainer statsFlow;
        private bool selected;

        public BmsRajaCarouselRow(BmsRajaRowInfo info, int index, bool selected, Action click, BmsSongBar? song = null, Func<BmsSongBar, Task<BmsBackgroundTextureSource?>>? backgroundResolver = null)
        {
            this.click = click;
            this.selected = selected;

            RelativeSizeAxes = Axes.X;
            Height = 70;

            Color4 artBackground = info.ArtBackground ?? BmsRajaPalette.Surface2;
            Color4 artAccent = info.ArtAccent ?? BmsRajaPalette.Accent;

            var artContainer = new Container
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                X = 46,
                Size = new Vector2(48),
                Masking = true,
                CornerRadius = 10,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = artBackground,
                    },
                    new Box
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        X = 8,
                        Y = 6,
                        Width = 1,
                        Height = 36,
                        Colour = new Color4(1f, 1f, 1f, 0.12f),
                    },
                    new Box
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        X = 20,
                        Y = 6,
                        Width = 1,
                        Height = 36,
                        Colour = new Color4(1f, 1f, 1f, 0.12f),
                    },
                    new Box
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        X = 32,
                        Y = 6,
                        Width = 1,
                        Height = 36,
                        Colour = new Color4(1f, 1f, 1f, 0.12f),
                    },
                },
            };

            if (info.IsSong)
            {
                artContainer.Add(new Circle
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    X = -6,
                    Y = 6,
                    Size = new Vector2(15),
                    Colour = artAccent,
                });
            }
            else
            {
                artContainer.Add(new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(20),
                    Colour = artAccent,
                    Icon = info.Icon,
                });
            }

            if (info.IsSong && song != null && backgroundResolver != null)
            {
                BmsSongBar capturedSong = song;
                artContainer.Add(new DelayedLoadUnloadWrapper(() => new BmsRajaRowBackgroundSprite(() => backgroundResolver(capturedSong)), 80, 6000)
                {
                    RelativeSizeAxes = Axes.Both,
                });
            }

            var mainFlow = new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 3),
                Children = new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 19,
                        Masking = true,
                        Child = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                            Colour = BmsRajaPalette.Foreground,
                            Text = info.Title,
                        },
                    },
                },
            };

            var metaFlow = new FillFlowContainer
            {
                Direction = FillDirection.Horizontal,
                AutoSizeAxes = Axes.Both,
                Spacing = new Vector2(5, 0),
            };

            metaFlow.Add(new Container
            {
                Width = 190,
                Height = 16,
                Masking = true,
                Child = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Font = OsuFont.GetFont(size: 11),
                    Colour = BmsRajaPalette.Muted,
                    Text = info.Subtitle,
                },
            });

            if (info.IsSong)
            {
                addMetaSeparator(metaFlow);
                metaFlow.Add(new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                    Colour = BmsRajaPalette.Cyan,
                    Text = info.KeyCount > 0 ? $"{info.KeyCount}K" : "—",
                });
                addMetaSeparator(metaFlow);
                metaFlow.Add(new OsuSpriteText
                {
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                    Colour = BmsRajaPalette.Amber,
                    Text = $"Lv.{info.PlayLevel}",
                });

                if (!string.IsNullOrWhiteSpace(info.FormatLabel))
                {
                    addMetaSeparator(metaFlow);
                    metaFlow.Add(new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 11),
                        Colour = BmsRajaPalette.Muted,
                        Text = info.FormatLabel,
                    });
                }
            }

            mainFlow.Add(metaFlow);

            statsFlow = new FillFlowContainer
            {
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                X = -12,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(5, 0),
            };

            if (info.IsSong)
            {
                string ppValue = info.Analytics?.Pp is double pp ? pp.ToString("0.#") : "—";
                string kpsValue = info.Analytics?.AvgKps is double avgKps && avgKps > 0 ? avgKps.ToString("0.#") : "—";

                statsFlow.Add(new BmsRajaMiniStatPill("PP", ppValue, BmsRajaPalette.Foreground));
                statsFlow.Add(new BmsRajaMiniStatPill("KPS", kpsValue, BmsRajaPalette.Cyan));
            }
            else if (!string.IsNullOrWhiteSpace(info.Count))
            {
                statsFlow.Add(new BmsRajaMiniStatPill(string.Empty, info.Count, BmsRajaPalette.Foreground));
            }

            float rightPadding = info.IsSong ? 156f : Math.Max(88f, 28f + info.Count.Length * 8f);

            InternalChild = container = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 10,
                BorderThickness = 1,
                BorderColour = selected ? BmsRajaPalette.Accent.Opacity(0.42f) : BmsRajaPalette.Border,
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = getBackgroundColour(),
                    },
                    indexContainer = new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 12,
                        Size = new Vector2(22),
                        Masking = true,
                        CornerRadius = 5,
                        BorderThickness = 1,
                        BorderColour = selected ? BmsRajaPalette.Accent : BmsRajaPalette.Border,
                        Children = new Drawable[]
                        {
                            indexBackground = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = selected ? BmsRajaPalette.Accent : Color4.Transparent,
                            },
                            indexText = new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                                Colour = selected ? BmsRajaPalette.AccentInk : BmsRajaPalette.Faint,
                                Text = (index + 1).ToString("00"),
                            },
                        },
                    },
                    artContainer,
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Left = 106, Right = rightPadding },
                        Child = mainFlow,
                    },
                    statsFlow,
                },
            };
        }

        private static void addMetaSeparator(FillFlowContainer flow)
        {
            flow.Add(new OsuSpriteText
            {
                Font = OsuFont.GetFont(size: 11),
                Colour = BmsRajaPalette.Faint,
                Text = "·",
            });
        }

        private Color4 getBackgroundColour()
            => selected
                ? new Color4(0.059f, 0.157f, 0.196f, 0.96f)
                : new Color4(0.059f, 0.098f, 0.122f, 0.72f);

        public void SetSelected(bool value)
        {
            if (selected == value)
                return;

            selected = value;
            background.FadeColour(getBackgroundColour(), 140, Easing.OutQuint);
            container.BorderColour = selected ? BmsRajaPalette.Accent.Opacity(0.42f) : BmsRajaPalette.Border;
            indexContainer.BorderColour = selected ? BmsRajaPalette.Accent : BmsRajaPalette.Border;
            indexBackground.FadeColour(selected ? BmsRajaPalette.Accent : Color4.Transparent, 140, Easing.OutQuint);
            indexText.FadeColour(selected ? BmsRajaPalette.AccentInk : BmsRajaPalette.Faint, 140, Easing.OutQuint);
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (!selected)
                background.FadeColour(new Color4(0.082f, 0.145f, 0.176f, 0.9f), 140, Easing.OutQuint);

            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);

            if (!selected)
                background.FadeColour(getBackgroundColour(), 140, Easing.OutQuint);
        }

        protected override bool OnClick(ClickEvent e)
        {
            click();
            return true;
        }

        private sealed partial class BmsRajaRowBackgroundSprite : Sprite
        {
            private readonly Func<Task<BmsBackgroundTextureSource?>> load;
            private Task<BmsBackgroundTextureSource?>? pending;

            public BmsRajaRowBackgroundSprite(Func<Task<BmsBackgroundTextureSource?>> load)
            {
                this.load = load;
                RelativeSizeAxes = Axes.Both;
                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
                FillMode = FillMode.Fill;
                Alpha = 0;
                // Update() polls the async load; IsPresent would be false while invisible and skip it.
                AlwaysPresent = true;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                pending = load();
            }

            protected override void Update()
            {
                base.Update();

                if (pending == null || !pending.IsCompleted)
                    return;

                Task<BmsBackgroundTextureSource?> task = pending;
                pending = null;

                if (!task.IsCompletedSuccessfully)
                    return;

                Texture? texture = task.GetResultSafely()?.Acquire();

                if (texture == null)
                    return;

                Texture = texture;
                this.FadeIn(160, Easing.OutQuint);
            }

            protected override void Dispose(bool isDisposing)
            {
                pending = null;
                base.Dispose(isDisposing);
            }
        }
    }
}
