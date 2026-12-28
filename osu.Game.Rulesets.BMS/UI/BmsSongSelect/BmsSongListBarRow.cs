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
    /// #417 step 5: one horizontal bar of the dedicated song list, styled toward the IIDX-style reference.
    /// Folder bars are purple with a chamfered right end; song bars are dark.
    /// The selected bar gets a bright outline and, when the chart has artwork, a preview bubble above its right end.
    /// The left marker is the play level, coloured by the stored clear lamp. The right thumbnail shows the chart's
    /// own banner or background, and stays empty when the chart has neither.
    /// </summary>
    internal partial class BmsSongListBarRow : CompositeDrawable
    {
        private const float marker_width = 30;
        private const float thumbnail_width = 64;
        private const float chamfer = 12;
        private const float bubble_width = 150;
        private const float bubble_height = 84;

        private static readonly Colour4 folder_left = new Colour4(0.36f, 0.27f, 0.72f, 0.96f);
        private static readonly Colour4 folder_right = new Colour4(0.55f, 0.42f, 0.90f, 0.96f);
        private static readonly Colour4 song_left = new Colour4(0.07f, 0.10f, 0.10f, 0.96f);
        private static readonly Colour4 song_right = new Colour4(0.13f, 0.18f, 0.17f, 0.96f);
        private static readonly Colour4 missing_colour = new Colour4(0.10f, 0.09f, 0.09f, 0.80f);
        private static readonly Colour4 selected_fill = new Colour4(0.16f, 0.24f, 0.20f, 0.98f);
        private static readonly Colour4 selected_outline = new Colour4(0.55f, 0.98f, 0.95f, 1f);
        private static readonly Colour4 hover_fill = new Colour4(0.20f, 0.28f, 0.28f, 0.96f);

        private readonly BmsSongListBarKind kind;
        private readonly bool selected;
        private readonly string marker;
        private readonly Colour4 markerColour;
        private readonly string title;
        private readonly Colour4 titleColour;
        private readonly string? artworkChartPath;
        private readonly string? artworkFolderPath;
        private readonly Action onActivate;
        private readonly Action? doubleActivate;

        private Container bar = null!;
        private Box fill = null!;
        private Sprite thumbnail = null!;
        private Container bubble = null!;
        private Sprite bubbleSprite = null!;
        private double lastClickTime;

        [Resolved(canBeNull: true)]
        private BmsSongListArtworkTextures? artworkTextures { get; set; }

        public BmsSongListBarRow(
            BmsSongListBarKind kind,
            bool selected,
            string marker,
            Colour4 markerColour,
            string title,
            Colour4 titleColour,
            string? artworkChartPath,
            string? artworkFolderPath,
            Action onActivate,
            Action? doubleActivate)
        {
            this.kind = kind;
            this.selected = selected;
            this.marker = marker;
            this.markerColour = markerColour;
            this.title = title;
            this.titleColour = titleColour;
            this.artworkChartPath = artworkChartPath;
            this.artworkFolderPath = artworkFolderPath;
            this.onActivate = onActivate;
            this.doubleActivate = doubleActivate;

            RelativeSizeAxes = Axes.X;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            bool folder = kind == BmsSongListBarKind.Folder;
            float rightInset = folder ? chamfer : 0;

            fill = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = baseFill(),
            };

            var barChildren = new List<Drawable>
            {
                fill,
            };

            if (folder)
            {
                // Chamfer the right end of folder bars by cutting the two right corners.
                barChildren.Add(cornerCut(Anchor.TopRight));
                barChildren.Add(cornerCut(Anchor.BottomRight));
            }
            else
            {
                barChildren.Add(new Container
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    RelativeSizeAxes = Axes.Y,
                    Width = thumbnail_width,
                    Padding = new MarginPadding { Right = 3, Vertical = 2 },
                    Masking = true,
                    Child = thumbnail = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        FillMode = FillMode.Fill,
                        Alpha = 0,
                    },
                });
            }

            barChildren.Add(new Box
            {
                RelativeSizeAxes = Axes.Y,
                Width = marker_width - 6,
                Colour = Colour4.Black.Opacity(folder ? 0.18f : 0.45f),
                Margin = new MarginPadding { Left = 3, Vertical = 3 },
            });

            barChildren.Add(new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.Centre,
                X = 3 + (marker_width - 6) / 2,
                Font = OsuFont.GetFont(size: 17, weight: FontWeight.Bold),
                Colour = markerColour,
                Text = marker,
            });

            barChildren.Add(new TruncatingSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                X = marker_width + 6,
                RelativeSizeAxes = Axes.X,
                Width = 1,
                Padding = new MarginPadding { Right = marker_width + 6 + (folder ? rightInset : thumbnail_width + 8) },
                Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
                Colour = titleColour,
                Text = title,
            });

            InternalChildren = new Drawable[]
            {
                bar = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 3,
                    BorderThickness = selected ? 3 : 0,
                    BorderColour = selected_outline,
                    Margin = new MarginPadding { Vertical = 1 },
                    Children = barChildren.ToArray(),
                },
                bubble = new Container
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.BottomRight,
                    Size = new Vector2(bubble_width, bubble_height),
                    X = -18,
                    Y = 6,
                    Masking = true,
                    CornerRadius = 4,
                    BorderThickness = 2,
                    BorderColour = Colour4.White.Opacity(0.9f),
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

        private Drawable cornerCut(Anchor anchor) => new Box
        {
            Anchor = anchor,
            Origin = Anchor.Centre,
            Size = new Vector2(chamfer * 1.4143f),
            Rotation = 45,
            Colour = new Colour4(0.035f, 0.065f, 0.075f, 1f),
        };

        private ColourInfo baseFill()
        {
            if (selected && kind != BmsSongListBarKind.Folder)
                return ColourInfo.GradientHorizontal(selected_fill, new Colour4(0.22f, 0.32f, 0.27f, 0.98f));

            return kind switch
            {
                BmsSongListBarKind.Folder => ColourInfo.GradientHorizontal(folder_left, folder_right),
                BmsSongListBarKind.Missing => missing_colour,
                _ => ColourInfo.GradientHorizontal(song_left, song_right),
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (kind == BmsSongListBarKind.Folder)
                return;

            string? path = BmsSongListArtwork.ResolveArtworkPath(artworkChartPath, artworkFolderPath);

            if (path == null || artworkTextures == null)
                return;

            LoadComponentAsync(new ArtworkLoader(artworkTextures, path), loader =>
            {
                Texture? texture = loader.TakeTexture();

                if (texture == null)
                    return;

                thumbnail.Texture = texture;
                thumbnail.FadeIn(150);

                if (selected)
                {
                    // Each sprite disposes the texture it is given, so the bubble needs its own reference.
                    bubbleSprite.Texture = artworkTextures.Get(path);
                    bubble.FadeIn(150);
                }
            });
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (!selected)
                fill.FadeColour(hover_fill, 120, Easing.OutQuint);

            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);
            fill.FadeColour(baseFill(), 120, Easing.OutQuint);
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
            private readonly string path;
            private readonly Lock textureLock = new Lock();

            private Texture? texture;
            private bool disposed;

            public ArtworkLoader(BmsSongListArtworkTextures textures, string path)
            {
                this.textures = textures;
                this.path = path;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Texture? loaded = textures.Get(path);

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

            /// <summary>
            /// Hands the loaded texture to the caller. The loader will not dispose it afterwards.
            /// </summary>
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
