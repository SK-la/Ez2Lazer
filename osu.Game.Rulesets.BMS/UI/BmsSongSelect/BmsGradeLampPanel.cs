// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Events;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 2: the left grade/lamp display of the dedicated BMS song select, sitting above the SCORE DATA panel.
    /// The default appearance is a plain rounded rectangle holding the Songs count, the DJ LEVEL, the clear lamp
    /// and up to three other difficulties of the selected song. Artwork is left to the skin: texture names can be
    /// chosen in the skin editor, or textures can be supplied from code, and a supplied texture replaces the
    /// default rounded rectangle behind the same data.
    /// </summary>
    public partial class BmsGradeLampPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        /// <summary>Skin texture drawn behind the whole panel instead of the default rounded rectangle. Empty keeps the default.</summary>
        [SettingSource("Background texture", "Skin texture drawn behind the panel instead of the default rounded rectangle.", SettingControlType = typeof(SkinnableSprite.SpriteSelectorControl))]
        public Bindable<string> BackgroundTextureName { get; } = new Bindable<string>(string.Empty);

        /// <summary>Skin texture drawn behind the DJ LEVEL and clear lamp instead of the default rounded rectangle. Empty keeps the default.</summary>
        [SettingSource("DJ LEVEL texture", "Skin texture drawn behind the DJ LEVEL and clear lamp instead of the default rounded rectangle.", SettingControlType = typeof(SkinnableSprite.SpriteSelectorControl))]
        public Bindable<string> GradeTextureName { get; } = new Bindable<string>(string.Empty);

        /// <summary>Skin texture drawn behind each other difficulty instead of the default rounded rectangle. Empty keeps the default.</summary>
        [SettingSource("Other difficulty texture", "Skin texture drawn behind each other difficulty instead of the default rounded rectangle.", SettingControlType = typeof(SkinnableSprite.SpriteSelectorControl))]
        public Bindable<string> OtherDifficultyTextureName { get; } = new Bindable<string>(string.Empty);

        private static readonly Colour4 panel_colour = new Colour4(0.04f, 0.07f, 0.10f, 0.72f);
        private static readonly Colour4 panel_border_colour = new Colour4(0.62f, 0.80f, 0.88f, 0.55f);
        private static readonly Colour4 block_colour = new Colour4(1f, 1f, 1f, 0.08f);
        private static readonly Colour4 block_border_colour = new Colour4(1f, 1f, 1f, 0.22f);
        private static readonly Colour4 label_colour = new Colour4(0.78f, 0.88f, 0.92f, 1f);
        private static readonly Colour4 muted_colour = new Colour4(0.72f, 0.76f, 0.78f, 1);
        private static readonly Colour4 hover_border_colour = new Colour4(0.86f, 0.93f, 0.32f, 1f);
        private static readonly Colour4 hover_fill_colour = new Colour4(1f, 1f, 1f, 0.24f);

        private readonly Box defaultBackground;
        private readonly Sprite backgroundSprite;
        private readonly TextureBox gradeBox;
        private readonly TextureBox[] slots = new TextureBox[BmsGradeLampSummary.MAX_OTHER_DIFFICULTIES];
        private readonly Guid[] slotBeatmapIds = new Guid[BmsGradeLampSummary.MAX_OTHER_DIFFICULTIES];

        /// <summary>Raised with the beatmap id when one of the other-difficulty slots is clicked.</summary>
        public event Action<Guid>? OtherDifficultyActivated;

        private readonly OsuSpriteText songsCountText;
        private readonly OsuSpriteText gradeText;
        private readonly OsuSpriteText lr2LampText;
        private readonly OsuSpriteText iidxLampText;
        private readonly OsuSpriteText statusText;
        private readonly Container dataGroup;

        private Texture? backgroundOverride;
        private Texture? gradeOverride;
        private Texture? otherDifficultyOverride;
        private bool hasBackgroundOverride;
        private bool hasGradeOverride;
        private bool hasOtherDifficultyOverride;

        [Resolved(canBeNull: true)]
        private ISkinSource? skinSource { get; set; }

        [Resolved(canBeNull: true)]
        private TextureStore? textures { get; set; }

        public BmsGradeLampPanel()
        {
            Size = new Vector2(620, 188);
            Masking = true;
            CornerRadius = 16;
            BorderThickness = 2;
            BorderColour = panel_border_colour;

            var slotColumns = new Dimension[slots.Length];
            var slotCells = new Drawable[slots.Length];

            for (int i = 0; i < slots.Length; i++)
            {
                slotColumns[i] = new Dimension();
                int slotIndex = i;
                slotCells[i] = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 5 },
                    Child = slots[i] = new TextureBox(10)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Interactive = true,
                        Activated = () =>
                        {
                            if (slotBeatmapIds[slotIndex] != Guid.Empty)
                                OtherDifficultyActivated?.Invoke(slotBeatmapIds[slotIndex]);
                        },
                    },
                };
            }

            var slotFlow = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Child = new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    ColumnDimensions = slotColumns,
                    Content = new[] { slotCells },
                },
            };

            InternalChildren = new Drawable[]
            {
                defaultBackground = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = panel_colour,
                },
                backgroundSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    FillMode = FillMode.Fill,
                    Alpha = 0,
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 14, Vertical = 12 },
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 34),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(10, 0),
                                Children = new Drawable[]
                                {
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.BottomLeft,
                                        Origin = Anchor.BottomLeft,
                                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold, italics: true),
                                        Colour = Colour4.White,
                                        Text = "Songs",
                                    },
                                    songsCountText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.BottomLeft,
                                        Origin = Anchor.BottomLeft,
                                        Font = OsuFont.GetFont(size: 28, weight: FontWeight.Bold),
                                        Colour = Colour4.White,
                                        Spacing = new Vector2(6, 0),
                                    },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Children = new Drawable[]
                                {
                                    dataGroup = new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Children = new Drawable[]
                                        {
                                            gradeBox = new TextureBox(12)
                                            {
                                                RelativeSizeAxes = Axes.Y,
                                                Width = 150,
                                                Children = new Drawable[]
                                                {
                                                    new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.TopCentre,
                                                        Origin = Anchor.TopCentre,
                                                        Y = 8,
                                                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                                        Colour = label_colour,
                                                        Text = "DJ LEVEL",
                                                    },
                                                    gradeText = new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.Centre,
                                                        Origin = Anchor.Centre,
                                                        Y = -2,
                                                        Font = OsuFont.GetFont(size: 40, weight: FontWeight.Bold),
                                                        Colour = Colour4.White,
                                                    },
                                                    lr2LampText = new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.BottomCentre,
                                                        Origin = Anchor.BottomCentre,
                                                        Y = -26,
                                                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                                    },
                                                    iidxLampText = new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.BottomCentre,
                                                        Origin = Anchor.BottomCentre,
                                                        Y = -43,
                                                        Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                                    },
                                                },
                                            },
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Padding = new MarginPadding { Left = 162 },
                                                Child = slotFlow,
                                            },
                                        },
                                    },
                                    statusText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                                        Colour = muted_colour,
                                        Text = "SELECT A CHART",
                                        Alpha = 0,
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (skinSource != null)
                skinSource.SourceChanged += refreshTextures;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            BackgroundTextureName.BindValueChanged(_ => refreshTextures());
            GradeTextureName.BindValueChanged(_ => refreshTextures());
            OtherDifficultyTextureName.BindValueChanged(_ => refreshTextures());
            refreshTextures();
        }

        /// <summary>Supplies the panel background texture from code. Null restores the skin setting or the default rounded rectangle.</summary>
        public void SetBackgroundTexture(Texture? texture)
        {
            backgroundOverride = texture;
            hasBackgroundOverride = texture != null;
            refreshTextures();
        }

        /// <summary>Supplies the DJ LEVEL background texture from code. Null restores the skin setting or the default rounded rectangle.</summary>
        public void SetGradeTexture(Texture? texture)
        {
            gradeOverride = texture;
            hasGradeOverride = texture != null;
            refreshTextures();
        }

        /// <summary>Supplies the background texture of each other difficulty from code. Null restores the skin setting or the default rounded rectangle.</summary>
        public void SetOtherDifficultyTexture(Texture? texture)
        {
            otherDifficultyOverride = texture;
            hasOtherDifficultyOverride = texture != null;
            refreshTextures();
        }

        private Texture? lookup(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            return skinSource?.GetTexture(name) ?? textures?.Get(name);
        }

        private void refreshTextures()
        {
            Texture? background = hasBackgroundOverride ? backgroundOverride : lookup(BackgroundTextureName.Value);
            backgroundSprite.Texture = background;
            backgroundSprite.Alpha = background != null ? 1 : 0;
            defaultBackground.Alpha = background != null ? 0 : 1;
            BorderThickness = background != null ? 0 : 2;

            Texture? grade = hasGradeOverride ? gradeOverride : lookup(GradeTextureName.Value);
            gradeBox.SetTexture(grade);

            Texture? other = hasOtherDifficultyOverride ? otherDifficultyOverride : lookup(OtherDifficultyTextureName.Value);

            foreach (TextureBox slot in slots)
                slot.SetTexture(other);
        }

        internal void SetSummary(BmsGradeLampSummary summary)
        {
            songsCountText.Text = summary.SongsCount.ToString("D4");

            if (!summary.HasChart)
            {
                dataGroup.Alpha = 0;
                statusText.Alpha = 1;
                Array.Clear(slotBeatmapIds);
                return;
            }

            dataGroup.Alpha = 1;
            statusText.Alpha = 0;

            bool hasGrade = summary.Grade != null;
            gradeText.Text = hasGrade ? summary.Grade!.Value.GetDisplayName() : "-";
            gradeText.Font = OsuFont.GetFont(size: summary.Grade is BmsScoreRank.AA or BmsScoreRank.AAA ? 30 : 40, weight: FontWeight.Bold);

            setLampText(lr2LampText, "LR2", summary.Lr2Lamp);
            setLampText(iidxLampText, "IIDX", summary.IidxLamp);

            IReadOnlyList<BmsGradeLampSlot> others = summary.OtherDifficulties;

            for (int i = 0; i < slots.Length; i++)
            {
                if (i < others.Count)
                {
                    slots[i].Set(others[i]);
                    slotBeatmapIds[i] = others[i].BeatmapId;
                }
                else
                {
                    slots[i].ClearSlot();
                    slotBeatmapIds[i] = Guid.Empty;
                }
            }
        }

        private static void setLampText(OsuSpriteText text, string mode, BmsClearLamp lamp)
        {
            text.Text = $"{mode}  {BmsGradeLampSummary.GetLampDisplayName(lamp)}";
            text.Colour = lamp == BmsClearLamp.NoPlay ? muted_colour : BmsLampPalette.GetDefaultColour(lamp);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (skinSource != null)
                skinSource.SourceChanged -= refreshTextures;

            base.Dispose(isDisposing);
        }

        /// <summary>Rounded rectangle that shows a supplied texture instead of its default fill.</summary>
        private partial class TextureBox : Container
        {
            private readonly Box fill;
            private readonly Sprite sprite;
            private readonly Container content;

            /// <summary>Whether this box reacts to hover and click (other-difficulty slots).</summary>
            public bool Interactive { get; init; }

            public Action? Activated { get; init; }

            private bool hovered;

            protected override Container<Drawable> Content => content;
            private readonly OsuSpriteText? labelText;
            private readonly OsuSpriteText? lr2LampText;
            private readonly OsuSpriteText? iidxLampText;

            public TextureBox(float cornerRadius)
            {
                Masking = true;
                CornerRadius = cornerRadius;
                BorderThickness = 1.5f;
                BorderColour = block_border_colour;

                fill = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = block_colour,
                };
                sprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    FillMode = FillMode.Fill,
                    Alpha = 0,
                };

                var children = new List<Drawable> { fill, sprite };

                if (cornerRadius <= 10)
                {
                    children.Add(labelText = new OsuSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Y = 12,
                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                    });
                    children.Add(lr2LampText = new OsuSpriteText
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Y = -9,
                        Font = OsuFont.GetFont(size: 8, weight: FontWeight.Bold),
                    });
                    children.Add(iidxLampText = new OsuSpriteText
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Y = -21,
                        Font = OsuFont.GetFont(size: 8, weight: FontWeight.Bold),
                    });
                }

                children.Add(content = new Container { RelativeSizeAxes = Axes.Both });
                InternalChildren = children.ToArray();
            }

            public void SetTexture(Texture? texture)
            {
                sprite.Texture = texture;
                sprite.Alpha = texture != null ? 1 : 0;
                fill.Alpha = texture != null ? 0 : 1;
                BorderThickness = texture != null ? 0 : 1.5f;
            }

            public void Set(BmsGradeLampSlot slot)
            {
                Alpha = 1;

                labelText?.Text = slot.Label;

                if (lr2LampText != null && iidxLampText != null)
                {
                    setLampText(lr2LampText, "LR2", slot.Lr2Lamp);
                    setLampText(iidxLampText, "IIDX", slot.IidxLamp);
                }
            }

            public void ClearSlot() => Alpha = 0;

            protected override bool OnHover(HoverEvent e)
            {
                if (!Interactive)
                    return base.OnHover(e);

                hovered = true;
                updateHover();
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hovered = false;
                updateHover();
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!Interactive || Alpha <= 0)
                    return base.OnClick(e);

                Activated?.Invoke();
                return true;
            }

            private void updateHover()
            {
                if (!Interactive)
                    return;

                BorderColour = hovered ? hover_border_colour : block_border_colour;
                BorderThickness = hovered ? 3 : 1.5f;
                fill.FadeColour(hovered ? hover_fill_colour : block_colour, 120, Easing.OutQuint);
            }
        }
    }
}
