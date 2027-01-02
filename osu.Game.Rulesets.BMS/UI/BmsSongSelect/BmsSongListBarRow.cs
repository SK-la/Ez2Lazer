// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    internal enum BmsSongListBarKind
    {
        Song,
        Folder,
        Missing,
    }

    /// <summary>
    /// #417 step 5: hierarchical song-list row.
    /// Folder bars are purple chamfered headers with a recessed dark right track (no level box).
    /// Song difficulty rows are indented child bars with a clear-lamp mark, difficulty level,
    /// title, best EX score, and chart background thumbnail (plus selected preview bubble).
    /// </summary>
    internal partial class BmsSongListBarRow : CompositeDrawable
    {
        private const float lamp_strip_width = 6;
        private const float selected_border_thickness = 2.5f;
        private const float unselected_border_thickness = 1f;
        private const float border_content_inset = 3f;
        private const float level_box_width = 30;
        private const float thumbnail_width = 72;
        private const float best_score_width = 150;
        private const float chamfer = 12;
        private const float bubble_width = 160;
        private const float bubble_height = 90;

        private static readonly Colour4 folder_left = new Colour4(0.32f, 0.25f, 0.70f, 0.98f);
        private static readonly Colour4 folder_right = new Colour4(0.54f, 0.42f, 0.92f, 0.98f);
        private static readonly Colour4 folder_track = new Colour4(0.06f, 0.08f, 0.10f, 0.92f);
        private static readonly Colour4 song_left = new Colour4(0.08f, 0.12f, 0.10f, 0.96f);
        private static readonly Colour4 song_right = new Colour4(0.16f, 0.21f, 0.16f, 0.96f);
        private static readonly Colour4 missing_colour = new Colour4(0.12f, 0.09f, 0.09f, 0.85f);
        private static readonly Colour4 selected_fill = new Colour4(0.18f, 0.30f, 0.22f, 0.98f);
        private static readonly Colour4 selected_outline = new Colour4(0.42f, 0.98f, 0.96f, 1f);
        private static readonly Colour4 hover_fill = new Colour4(0.22f, 0.32f, 0.30f, 0.96f);

        private readonly BmsSongListBarKind kind;
        private readonly bool selected;
        private readonly string levelText;
        private readonly Colour4 levelColour;
        private readonly Colour4 lampColour;
        private readonly BmsClearLamp lampState;
        private readonly string title;
        private readonly Colour4 titleColour;
        private readonly string? artworkChartPath;
        private readonly string? artworkFolderPath;
        private readonly string? artworkBackbeatBundleId;
        private readonly string? lr2LampScoreText;
        private readonly string? iidxLampScoreText;
        private readonly Action onActivate;
        private readonly Action? doubleActivate;
        private readonly string? groupCountText;

        private Box fill = null!;
        private Sprite? thumbnail;
        private Container? bubble;
        private Sprite? bubbleSprite;
        private double lastClickTime;

        internal Container? BorderContainer { get; private set; }

        internal Box? LampMark { get; private set; }

        internal static bool ShouldPulseLamp(BmsClearLamp lamp) => lamp.IsClear();

        [Resolved(canBeNull: true)]
        private BmsSongListArtworkTextures? artworkTextures { get; set; }

        public BmsSongListBarRow(
            BmsSongListBarKind kind,
            bool selected,
            string levelText,
            Colour4 levelColour,
            Colour4 lampColour,
            string title,
            Colour4 titleColour,
            string? artworkChartPath,
            string? artworkFolderPath,
            Action onActivate,
            Action? doubleActivate,
            string? lr2LampScoreText = null,
            string? iidxLampScoreText = null,
            BmsClearLamp lampState = BmsClearLamp.NoPlay,
            string? groupCountText = null,
            string? artworkBackbeatBundleId = null)
        {
            this.kind = kind;
            this.selected = selected;
            this.levelText = levelText;
            this.levelColour = levelColour;
            this.lampColour = lampColour;
            this.lampState = lampState;
            this.title = title;
            this.titleColour = titleColour;
            this.artworkChartPath = artworkChartPath;
            this.artworkFolderPath = artworkFolderPath;
            this.lr2LampScoreText = lr2LampScoreText;
            this.iidxLampScoreText = iidxLampScoreText;
            this.onActivate = onActivate;
            this.doubleActivate = doubleActivate;
            this.groupCountText = groupCountText;
            this.artworkBackbeatBundleId = artworkBackbeatBundleId;

            RelativeSizeAxes = Axes.X;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (kind == BmsSongListBarKind.Folder)
            {
                buildFolderRow();
                return;
            }

            buildSongDifficultyRow();
        }

        private void buildFolderRow()
        {
            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 3,
                BorderThickness = selected ? 2.5f : 0,
                BorderColour = selected_outline,
                Margin = new MarginPadding { Vertical = 1 },
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = folder_track,
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Width = 0.78f,
                        Masking = true,
                        Children = new[]
                        {
                            fill = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = baseFill(),
                            },
                            cornerCut(Anchor.TopRight),
                            cornerCut(Anchor.BottomRight),
                            new TruncatingSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                X = 12,
                                RelativeSizeAxes = Axes.X,
                                Width = 1,
                                Padding = new MarginPadding { Right = 24 },
                                Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
                                Colour = titleColour,
                                Text = title,
                            },
                        },
                    },
                    new OsuSpriteText
                    {
                        Name = "GroupCount",
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        X = -12,
                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                        Colour = Colour4.White.Opacity(0.85f),
                        Text = groupCountText ?? string.Empty,
                    },
                },
            };
        }

        private void buildSongDifficultyRow()
        {
            const float content_left = lamp_strip_width + 4 + level_box_width + 8;

            InternalChildren = new Drawable[]
            {
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = 8 },
                    Child = BorderContainer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 3,
                        BorderThickness = selected ? selected_border_thickness : unselected_border_thickness,
                        BorderColour = selected ? selected_outline : Colour4.Black.Opacity(0.55f),
                        Margin = new MarginPadding { Vertical = 1 },
                        Children = new Drawable[]
                        {
                            fill = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = baseFill(),
                            },
                            new Container
                            {
                                Name = "RowContent",
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding(border_content_inset),
                                Children = new Drawable[]
                                {
                                    // 1. Leftmost clear-lamp mark strip (inset inside the selection border so it is never covered)
                                    LampMark = new Box
                                    {
                                        Name = "LampMark",
                                        RelativeSizeAxes = Axes.Y,
                                        Width = lamp_strip_width,
                                        Colour = lampColour,
                                    },
                                    // 2. Framed level number badge
                                    new Container
                                    {
                                        Name = "LevelBadge",
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        X = lamp_strip_width + 4,
                                        Size = new Vector2(level_box_width, 28),
                                        Masking = true,
                                        CornerRadius = 3,
                                        BorderThickness = 1.5f,
                                        BorderColour = levelColour,
                                        Children = new Drawable[]
                                        {
                                            new Box
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Colour = Colour4.Black.Opacity(0.72f),
                                            },
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                Font = OsuFont.GetFont(size: 17, weight: FontWeight.Bold),
                                                Colour = levelColour,
                                                Text = string.IsNullOrEmpty(levelText) ? "-" : levelText,
                                            },
                                        },
                                    },
                                    // 3. Song title
                                    new TruncatingSpriteText
                                    {
                                        Name = "SongTitle",
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        X = content_left,
                                        RelativeSizeAxes = Axes.X,
                                        Width = 1,
                                        Padding = new MarginPadding { Right = content_left + thumbnail_width + best_score_width + 14 },
                                        Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
                                        Colour = titleColour,
                                        Text = title,
                                    },
                                    new OsuSpriteText
                                    {
                                        Name = "Lr2LampAndScore",
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        X = -(thumbnail_width + 10),
                                        Y = -7,
                                        Font = OsuFont.GetFont(size: 8.5f, weight: FontWeight.Bold),
                                        Colour = new Colour4(0.98f, 0.88f, 0.36f, 1f),
                                        Text = lr2LampScoreText ?? string.Empty,
                                    },

                                    new OsuSpriteText
                                    {
                                        Name = "IidxLampAndScore",
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        X = -(thumbnail_width + 10),
                                        Y = 7,
                                        Font = OsuFont.GetFont(size: 8.5f, weight: FontWeight.Bold),
                                        Colour = new Colour4(0.86f, 0.91f, 1f, 1f),
                                        Text = iidxLampScoreText ?? string.Empty,
                                    },
                                    // 4. Right chart background thumbnail
                                    new Container
                                    {
                                        Name = "BackgroundThumbnail",
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        RelativeSizeAxes = Axes.Y,
                                        Width = thumbnail_width,
                                        Padding = new MarginPadding { Right = 1, Vertical = 1 },
                                        Masking = true,
                                        Children = new Drawable[]
                                        {
                                            new Box
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Colour = new Colour4(0.05f, 0.08f, 0.10f, 0.90f),
                                            },
                                            thumbnail = new Sprite
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                FillMode = FillMode.Fill,
                                                Alpha = 0,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                bubble = new Container
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.BottomRight,
                    Size = new Vector2(bubble_width, bubble_height),
                    X = -16,
                    Y = 4,
                    Masking = true,
                    CornerRadius = 4,
                    BorderThickness = 2,
                    BorderColour = Colour4.White.Opacity(0.92f),
                    Alpha = 0,
                    Child = bubbleSprite = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        FillMode = FillMode.Fill,
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            startLampAnimation();

            if (kind == BmsSongListBarKind.Folder || thumbnail == null || bubble == null || bubbleSprite == null)
                return;

            if (artworkTextures == null)
                return;

            string? chartPath = artworkChartPath;
            string? folderPath = artworkFolderPath;
            string? bundleId = artworkBackbeatBundleId;

            LoadComponentAsync(new ArtworkLoader(artworkTextures, chartPath, folderPath, bundleId), loader =>
            {
                Texture? texture = loader.TakeTexture();

                if (texture == null)
                    return;

                thumbnail.Texture = texture;
                thumbnail.FadeIn(150);

                if (selected)
                {
                    // Each sprite disposes the texture it is given, so the bubble needs its own reference.
                    Texture? bubbleTexture = artworkTextures.GetArtwork(chartPath, folderPath, bundleId);

                    if (bubbleTexture != null)
                    {
                        bubbleSprite.Texture = bubbleTexture;
                        bubble.FadeIn(150);
                    }
                }
            });
        }

        private void startLampAnimation()
        {
            if (LampMark == null || !ShouldPulseLamp(lampState))
                return;

            LampMark.ClearTransforms();

            switch (lampState)
            {
                case BmsClearLamp.FullCombo:
                case BmsClearLamp.Perfect:
                case BmsClearLamp.Max:
                    LampMark.FadeColour(Colour4.White, 160, Easing.InOutSine)
                            .Then()
                            .FadeColour(new Colour4(0.42f, 0.98f, 0.96f, 1f), 160, Easing.InOutSine)
                            .Then()
                            .FadeColour(lampColour, 160, Easing.InOutSine)
                            .Loop();
                    break;

                case BmsClearLamp.Hard:
                case BmsClearLamp.ExHard:
                    LampMark.FadeTo(0.35f, 240, Easing.InOutSine)
                            .Then()
                            .FadeTo(1f, 240, Easing.InOutSine)
                            .Loop();
                    LampMark.FadeColour(Colour4.White, 240, Easing.InOutSine)
                            .Then()
                            .FadeColour(lampColour, 240, Easing.InOutSine)
                            .Loop();
                    break;

                default:
                    LampMark.FadeTo(0.45f, 360, Easing.InOutSine)
                            .Then()
                            .FadeTo(1f, 360, Easing.InOutSine)
                            .Loop();
                    break;
            }
        }

        private ColourInfo baseFill() => kind switch
        {
            BmsSongListBarKind.Folder => ColourInfo.GradientHorizontal(folder_left, folder_right),
            BmsSongListBarKind.Missing => missing_colour,
            _ => selected ? selected_fill : ColourInfo.GradientHorizontal(song_left, song_right),
        };

        private static Drawable cornerCut(Anchor anchor) => new Box
        {
            Anchor = anchor,
            Origin = Anchor.Centre,
            Size = new Vector2(chamfer),
            Rotation = 45,
            Colour = folder_track,
        };

        protected override bool OnHover(HoverEvent e)
        {
            if (kind != BmsSongListBarKind.Folder && !selected)
                fill.FadeColour(hover_fill, 100, Easing.OutQuint);

            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);

            if (kind != BmsSongListBarKind.Folder && !selected)
                fill.FadeColour(baseFill(), 100, Easing.OutQuint);
        }

        protected override bool OnClick(ClickEvent e)
        {
            double now = Clock.CurrentTime;

            if (doubleActivate != null && now - lastClickTime < 350)
            {
                doubleActivate.Invoke();
                lastClickTime = 0;
                return true;
            }

            lastClickTime = now;
            onActivate();
            return true;
        }

        /// <summary>
        /// Decodes the artwork off the update thread through the song-select texture store.
        /// </summary>
        private partial class ArtworkLoader : Component
        {
            private readonly BmsSongListArtworkTextures textures;
            private readonly string? chartPath;
            private readonly string? folderPath;
            private readonly string? bundleId;
            private readonly Lock textureLock = new Lock();

            private Texture? texture;
            private bool disposed;

            public ArtworkLoader(BmsSongListArtworkTextures textures, string? chartPath, string? folderPath, string? bundleId)
            {
                this.textures = textures;
                this.chartPath = chartPath;
                this.folderPath = folderPath;
                this.bundleId = bundleId;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Texture? loaded = textures.GetArtwork(chartPath, folderPath, bundleId);

                lock (textureLock)
                {
                    if (disposed)
                    {
                        loaded?.Dispose();
                        return;
                    }

                    texture = loaded;
                }
            }

            public Texture? TakeTexture()
            {
                lock (textureLock)
                {
                    Texture? taken = texture;
                    texture = null;
                    return taken;
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                Texture? leftover;

                lock (textureLock)
                {
                    disposed = true;
                    leftover = texture;
                    texture = null;
                }

                leftover?.Dispose();
                base.Dispose(isDisposing);
            }
        }
    }
}


