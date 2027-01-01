// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// Grade and clear-lamp HUD panel for dedicated BMS song select.
    /// Displays "DJ LEVEL" as the header title and renders 1-to-1 interactive difficulty pad buttons for every
    /// difficulty of the selected song pack (including the currently selected difficulty).
    /// Up to 5 difficulties are laid out horizontally with adaptive sizing; more than 5 switch to a scrollable list
    /// whose scroll direction follows the panel's aspect ratio.
    /// </summary>
    public partial class BmsGradeLampPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        /// <summary>Skin texture drawn behind the whole panel instead of the default rounded rectangle. Empty keeps the default.</summary>
        [SettingSource("Background texture", "Skin texture drawn behind the panel instead of the default rounded rectangle.", SettingControlType = typeof(SkinnableSprite.SpriteSelectorControl))]
        public Bindable<string> BackgroundTextureName { get; } = new Bindable<string>(string.Empty);

        /// <summary>Skin texture drawn behind the selected difficulty button instead of the default rounded rectangle. Empty keeps the default.</summary>
        [SettingSource("Selected difficulty texture", "Skin texture drawn behind the selected difficulty pad button.", SettingControlType = typeof(SkinnableSprite.SpriteSelectorControl))]
        public Bindable<string> GradeTextureName { get; } = new Bindable<string>(string.Empty);

        /// <summary>Skin texture drawn behind each difficulty pad button instead of the default rounded rectangle. Empty keeps the default.</summary>
        [SettingSource("Difficulty button texture", "Skin texture drawn behind each difficulty pad button.", SettingControlType = typeof(SkinnableSprite.SpriteSelectorControl))]
        public Bindable<string> OtherDifficultyTextureName { get; } = new Bindable<string>(string.Empty);

        private const float scrollable_horizontal_button_width = 112;
        private const float scrollable_vertical_button_height = 68;
        private const float pad_spacing = 8;

        private static readonly Colour4 panel_colour = new Colour4(0.04f, 0.07f, 0.10f, 0.72f);
        private static readonly Colour4 panel_border_colour = new Colour4(0.62f, 0.80f, 0.88f, 0.55f);
        private static readonly Colour4 block_colour = new Colour4(1f, 1f, 1f, 0.08f);
        private static readonly Colour4 block_border_colour = new Colour4(1f, 1f, 1f, 0.22f);
        private static readonly Colour4 selected_fill_colour = new Colour4(0.18f, 0.36f, 0.44f, 0.65f);
        private static readonly Colour4 selected_border_colour = new Colour4(0.42f, 0.98f, 0.96f, 1f);
        private static readonly Colour4 hover_border_colour = new Colour4(0.86f, 0.93f, 0.32f, 1f);
        private static readonly Colour4 hover_fill_colour = new Colour4(1f, 1f, 1f, 0.24f);
        private static readonly Colour4 label_colour = new Colour4(0.78f, 0.88f, 0.92f, 1f);
        private static readonly Colour4 muted_colour = new Colour4(0.72f, 0.76f, 0.78f, 1f);

        private readonly Box defaultBackground;
        private readonly Sprite backgroundSprite;
        private readonly OsuSpriteText titleGradeText;
        private readonly OsuSpriteText songsCountText;
        private readonly OsuSpriteText statusText;
        private readonly Container padHost;

        private readonly List<DifficultyPadButton> padButtons = new List<DifficultyPadButton>();
        private BmsGradeLampSummary currentSummary = BmsGradeLampSummary.NoChart(0);
        private bool? builtForLandscape;

        /// <summary>Raised with the beatmap id when one of the difficulty pad buttons is clicked.</summary>
        public event Action<Guid>? DifficultyActivated;

        internal bool IsScrollableLayout { get; private set; }

        internal Direction? ActiveScrollDirection { get; private set; }

        internal IReadOnlyList<DifficultyPadButton> PadButtons => padButtons;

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
                    Padding = new MarginPadding { Horizontal = 14, Vertical = 10 },
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 30),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Children = new Drawable[]
                                {
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(10, 0),
                                        Children = new Drawable[]
                                        {
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = "DJ LEVEL",
                                                Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                                                Colour = label_colour,
                                            },
                                            titleGradeText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = string.Empty,
                                                Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                                                Colour = selected_border_colour,
                                            },
                                        },
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(8, 0),
                                        Children = new Drawable[]
                                        {
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = "SONGS",
                                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                                Colour = label_colour,
                                            },
                                            songsCountText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = "0000",
                                                Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold, fixedWidth: true),
                                                Colour = Colour4.White,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Top = 6 },
                                Children = new Drawable[]
                                {
                                    padHost = new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                    statusText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        Text = "SELECT A CHART",
                                        Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
                                        Colour = muted_colour,
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            BackgroundTextureName.BindValueChanged(_ => refreshTextures());
            GradeTextureName.BindValueChanged(_ => refreshTextures());
            OtherDifficultyTextureName.BindValueChanged(_ => refreshTextures());

            if (skinSource != null)
                skinSource.SourceChanged += onSkinSourceChanged;

            refreshTextures();
            rebuildPadLayout();
        }

        protected override void Update()
        {
            base.Update();

            if (currentSummary.HasChart && currentSummary.Difficulties.Count > BmsGradeLampSummary.ADAPTIVE_HORIZONTAL_THRESHOLD)
            {
                bool landscape = isLandscape();

                if (builtForLandscape != landscape)
                    rebuildPadLayout();
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && skinSource != null)
                skinSource.SourceChanged -= onSkinSourceChanged;

            base.Dispose(isDisposing);
        }

        private void onSkinSourceChanged() => Scheduler.AddOnce(refreshTextures);

        public void SetTextureOverrides(Texture? background, Texture? grade, Texture? otherDifficulty)
        {
            backgroundOverride = background;
            gradeOverride = grade;
            otherDifficultyOverride = otherDifficulty;
            hasBackgroundOverride = true;
            hasGradeOverride = true;
            hasOtherDifficultyOverride = true;
            refreshTextures();
        }

        private void refreshTextures()
        {
            Texture? background = hasBackgroundOverride ? backgroundOverride : lookup(BackgroundTextureName.Value);
            backgroundSprite.Texture = background;
            backgroundSprite.Alpha = background != null ? 1 : 0;
            defaultBackground.Alpha = background != null ? 0 : 1;
            BorderThickness = background != null ? 0 : 2;

            Texture? selectedTex = hasGradeOverride ? gradeOverride : lookup(GradeTextureName.Value);
            Texture? buttonTex = hasOtherDifficultyOverride ? otherDifficultyOverride : lookup(OtherDifficultyTextureName.Value);

            foreach (DifficultyPadButton button in padButtons)
                button.SetTexture(button.Slot.IsSelected && selectedTex != null ? selectedTex : buttonTex);
        }

        private Texture? lookup(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;

            return skinSource?.GetTexture(name) ?? textures?.Get(name);
        }

        internal void SetSummary(BmsGradeLampSummary summary)
        {
            currentSummary = summary;
            songsCountText.Text = summary.SongsCount.ToString("D4");

            if (!summary.HasChart || summary.Difficulties.Count == 0)
            {
                titleGradeText.Text = string.Empty;
                padHost.Clear();
                padButtons.Clear();
                IsScrollableLayout = false;
                ActiveScrollDirection = null;
                builtForLandscape = null;
                statusText.Alpha = 1;
                return;
            }

            statusText.Alpha = 0;
            titleGradeText.Text = summary.Grade != null ? summary.Grade.Value.GetDisplayName() : string.Empty;
            rebuildPadLayout();
        }

        private bool isLandscape()
        {
            float w = DrawWidth > 0 ? DrawWidth : Width;
            float h = DrawHeight > 0 ? DrawHeight : Height;
            return w >= h;
        }

        private void rebuildPadLayout()
        {
            padHost.Clear();
            padButtons.Clear();

            IReadOnlyList<BmsGradeLampSlot> slots = currentSummary.Difficulties;

            if (!currentSummary.HasChart || slots.Count == 0)
            {
                IsScrollableLayout = false;
                ActiveScrollDirection = null;
                builtForLandscape = null;
                return;
            }

            Texture? selectedTex = hasGradeOverride ? gradeOverride : lookup(GradeTextureName.Value);
            Texture? buttonTex = hasOtherDifficultyOverride ? otherDifficultyOverride : lookup(OtherDifficultyTextureName.Value);

            foreach (BmsGradeLampSlot slot in slots)
            {
                Guid id = slot.BeatmapId;
                var button = new DifficultyPadButton(slot, () =>
                {
                    if (id != Guid.Empty)
                        DifficultyActivated?.Invoke(id);
                });
                button.SetTexture(slot.IsSelected && selectedTex != null ? selectedTex : buttonTex);
                padButtons.Add(button);
            }

            if (slots.Count <= BmsGradeLampSummary.ADAPTIVE_HORIZONTAL_THRESHOLD)
            {
                IsScrollableLayout = false;
                ActiveScrollDirection = null;
                builtForLandscape = null;

                int columnCount = BmsGradeLampSummary.ADAPTIVE_HORIZONTAL_THRESHOLD;
                var columns = new Dimension[columnCount];
                var cells = new Drawable[columnCount];

                for (int i = 0; i < columnCount; i++)
                {
                    columns[i] = new Dimension();

                    if (i < padButtons.Count)
                    {
                        padButtons[i].RelativeSizeAxes = Axes.Both;
                        cells[i] = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Horizontal = 4 },
                            Child = padButtons[i],
                        };
                    }
                    else
                    {
                        cells[i] = Empty();
                    }
                }

                padHost.Child = new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    ColumnDimensions = columns,
                    Content = new[] { cells },
                };

                return;
            }

            bool landscape = isLandscape();
            builtForLandscape = landscape;
            IsScrollableLayout = true;
            ActiveScrollDirection = landscape ? Direction.Horizontal : Direction.Vertical;

            if (landscape)
            {
                var flow = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.Y,
                    AutoSizeAxes = Axes.X,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(pad_spacing, 0),
                };

                foreach (DifficultyPadButton button in padButtons)
                {
                    button.RelativeSizeAxes = Axes.Y;
                    button.Width = scrollable_horizontal_button_width;
                    flow.Add(button);
                }

                padHost.Child = new OsuScrollContainer(Direction.Horizontal)
                {
                    RelativeSizeAxes = Axes.Both,
                    ScrollbarVisible = true,
                    Child = flow,
                };
            }
            else
            {
                var flow = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, pad_spacing),
                };

                foreach (DifficultyPadButton button in padButtons)
                {
                    button.RelativeSizeAxes = Axes.X;
                    button.Height = scrollable_vertical_button_height;
                    flow.Add(button);
                }

                padHost.Child = new OsuScrollContainer(Direction.Vertical)
                {
                    RelativeSizeAxes = Axes.Both,
                    ScrollbarVisible = true,
                    Child = flow,
                };
            }
        }

        private static Colour4 lampColour(BmsClearLamp lamp) => BmsLampPalette.GetDefaultColour(lamp);

        internal partial class DifficultyPadButton : CompositeDrawable
        {
            public BmsGradeLampSlot Slot { get; }

            private readonly Action onActivated;
            private readonly Box fill;
            private readonly Sprite sprite;
            private bool hovered;
            private bool hasTexture;

            public DifficultyPadButton(BmsGradeLampSlot slot, Action onActivated)
            {
                Slot = slot;
                this.onActivated = onActivated;

                Masking = true;
                CornerRadius = 10;

                string lampLine = BmsGradeLampSummary.GetLampDisplayName(slot.BestLamp);
                string gradeLine = slot.Grade != null ? slot.Grade.Value.GetDisplayName() : string.Empty;

                var infoLines = new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 3),
                    Padding = new MarginPadding { Horizontal = 6 },
                    Children = new Drawable[]
                    {
                        new TruncatingSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            MaxWidth = 140,
                            Text = slot.Label,
                            Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                            Colour = Colour4.White,
                        },
                        new TruncatingSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            MaxWidth = 140,
                            Text = string.IsNullOrEmpty(gradeLine) ? lampLine : $"{gradeLine} · {lampLine}",
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                            Colour = slot.BestLamp == BmsClearLamp.NoPlay ? muted_colour : lampColour(slot.BestLamp),
                        },
                    },
                };

                InternalChildren = new Drawable[]
                {
                    fill = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = slot.IsSelected ? selected_fill_colour : block_colour,
                    },
                    sprite = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        FillMode = FillMode.Fill,
                        Alpha = 0,
                    },
                    new Box
                    {
                        Name = "LampIndicatorBar",
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        RelativeSizeAxes = Axes.X,
                        Height = 4,
                        Colour = lampColour(slot.BestLamp),
                    },
                    infoLines,
                };

                updateVisualState(instant: true);
            }

            public void SetTexture(Texture? texture)
            {
                hasTexture = texture != null;
                sprite.Texture = texture;
                sprite.Alpha = hasTexture ? 1 : 0;
                fill.Alpha = hasTexture ? 0 : 1;
                updateVisualState(instant: true);
            }

            protected override bool OnHover(HoverEvent e)
            {
                hovered = true;
                updateVisualState(instant: false);
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hovered = false;
                updateVisualState(instant: false);
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                onActivated();
                return true;
            }

            private void updateVisualState(bool instant)
            {
                Colour4 border = hovered
                    ? hover_border_colour
                    : (Slot.IsSelected ? selected_border_colour : block_border_colour);

                float thickness = hovered || Slot.IsSelected ? 3f : (hasTexture ? 0f : 1.5f);

                BorderColour = border;
                BorderThickness = thickness;

                Colour4 targetFill = hovered
                    ? hover_fill_colour
                    : (Slot.IsSelected ? selected_fill_colour : block_colour);

                if (instant)
                    fill.Colour = targetFill;
                else
                    fill.FadeColour(targetFill, 120, Easing.OutQuint);
            }
        }
    }
}
