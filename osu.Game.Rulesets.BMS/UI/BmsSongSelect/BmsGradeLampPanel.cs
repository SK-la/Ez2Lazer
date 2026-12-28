// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Skinning;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 2: the left grade/lamp panel of the dedicated BMS song select, sitting above the SCORE DATA panel.
    /// Shows the Songs count of the current list, a circular DECISION medal with the DJ LEVEL, the clear lamp name under it,
    /// and up to three small lamp slots for the other difficulties of the selected song.
    /// </summary>
    public partial class BmsGradeLampPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private const float medal_size = 104;

        private static readonly Colour4 panel_colour = new Colour4(0.035f, 0.065f, 0.075f, 0.80f);
        private static readonly Colour4 accent_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);
        private static readonly Colour4 medal_ring_colour = new Colour4(0.04f, 0.05f, 0.06f, 1);
        private static readonly Colour4 medal_rim_colour = new Colour4(0.78f, 0.82f, 0.84f, 1);
        private static readonly Colour4 cup_colour = new Colour4(0.45f, 0.80f, 0.98f, 1);
        private static readonly Colour4 cup_empty_colour = new Colour4(0.30f, 0.36f, 0.40f, 1);
        private static readonly Colour4 muted_colour = new Colour4(0.61f, 0.68f, 0.68f, 1);
        private static readonly Colour4 lamp_badge_colour = new Colour4(0.02f, 0.04f, 0.06f, 1);

        private readonly OsuSpriteText songsCountText;
        private readonly OsuSpriteText gradeText;
        private readonly Box cupBody;
        private readonly OsuSpriteText lampText;
        private readonly Container lampBadge;
        private readonly OsuSpriteText statusText;
        private readonly Container medalGroup;
        private readonly LampSlot[] slots = new LampSlot[BmsGradeLampSummary.MAX_OTHER_DIFFICULTIES];

        public BmsGradeLampPanel()
        {
            Size = new Vector2(620, 164);

            var slotFlow = new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6, 0),
                Margin = new MarginPadding { Left = medal_size + 26 },
            };

            for (int i = 0; i < slots.Length; i++)
                slotFlow.Add(slots[i] = new LampSlot());

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = panel_colour,
                },
                new Box
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 2,
                    Colour = accent_colour,
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Margin = new MarginPadding { Top = 8, Right = 12 },
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                            Colour = Colour4.White.Opacity(0.85f),
                            Text = "Songs",
                        },
                        songsCountText = new OsuSpriteText
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Font = OsuFont.GetFont(size: 20, weight: FontWeight.Bold),
                            Colour = Colour4.White,
                            Spacing = new Vector2(2, 0),
                        },
                    },
                },
                medalGroup = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            Position = new Vector2(12, 22),
                            Size = new Vector2(medal_size),
                            Children = new Drawable[]
                            {
                                new Circle
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = medal_rim_colour,
                                },
                                new Circle
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    RelativeSizeAxes = Axes.Both,
                                    Size = new Vector2(0.94f),
                                    Colour = medal_ring_colour,
                                },
                                new Circle
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    RelativeSizeAxes = Axes.Both,
                                    Size = new Vector2(0.70f),
                                    Colour = new Colour4(0.12f, 0.16f, 0.18f, 1),
                                },
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.Centre,
                                    Position = new Vector2(0, 9),
                                    Font = OsuFont.GetFont(size: 8, weight: FontWeight.Bold),
                                    Colour = Colour4.White.Opacity(0.9f),
                                    Text = "DECISION",
                                },
                                cupBody = new Box
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Position = new Vector2(0, 4),
                                    Size = new Vector2(44, 34),
                                    Colour = cup_colour,
                                },
                                gradeText = new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Position = new Vector2(0, 3),
                                    Font = OsuFont.GetFont(size: 26, weight: FontWeight.Bold),
                                    Colour = Colour4.White,
                                },
                                // Cup stem and base.
                                new Box
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.TopCentre,
                                    Position = new Vector2(0, 21),
                                    Size = new Vector2(6, 8),
                                    Colour = cup_colour,
                                },
                                new Box
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.TopCentre,
                                    Position = new Vector2(0, 29),
                                    Size = new Vector2(30, 4),
                                    Colour = cup_colour,
                                },
                            },
                        },
                        lampBadge = new Container
                        {
                            Position = new Vector2(12 + medal_size / 2, 22 + medal_size - 4),
                            Origin = Anchor.TopCentre,
                            AutoSizeAxes = Axes.Both,
                            Masking = true,
                            CornerRadius = 7,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = lamp_badge_colour,
                                },
                                lampText = new OsuSpriteText
                                {
                                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                    Margin = new MarginPadding { Horizontal = 10, Vertical = 2 },
                                },
                            },
                        },
                        slotFlow,
                    },
                },
                statusText = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                    Colour = muted_colour,
                    Alpha = 0,
                },
            };
        }

        internal void SetSummary(BmsGradeLampSummary summary)
        {
            songsCountText.Text = summary.SongsCount.ToString("D4");

            if (!summary.HasChart)
            {
                medalGroup.Alpha = 0;
                statusText.Alpha = 1;
                statusText.Text = "SELECT A CHART";
                return;
            }

            medalGroup.Alpha = 1;
            statusText.Alpha = 0;

            bool hasGrade = summary.Grade != null;
            gradeText.Text = hasGrade ? summary.Grade!.Value.GetDisplayName() : "-";
            gradeText.Font = OsuFont.GetFont(size: summary.Grade is BmsScoreRank.AA or BmsScoreRank.AAA ? 20 : 26, weight: FontWeight.Bold);
            cupBody.Colour = hasGrade ? cup_colour : cup_empty_colour;

            lampText.Text = BmsGradeLampSummary.GetLampDisplayName(summary.Lamp);
            lampText.Colour = summary.Lamp == BmsClearLamp.NoPlay ? muted_colour : BmsLampPalette.GetDefaultColour(summary.Lamp);
            lampBadge.Alpha = 1;

            IReadOnlyList<BmsGradeLampSlot> others = summary.OtherDifficulties;

            for (int i = 0; i < slots.Length; i++)
            {
                if (i < others.Count)
                    slots[i].Set(others[i]);
                else
                    slots[i].ClearSlot();
            }
        }

        /// <summary>Small trophy for another difficulty, tinted with its stored lamp colour.</summary>
        private partial class LampSlot : CompositeDrawable
        {
            private readonly Box cup;
            private readonly Box stem;
            private readonly Box foot;
            private readonly OsuSpriteText lampText;
            private readonly OsuSpriteText levelText;

            public LampSlot()
            {
                Size = new Vector2(58, 84);
                Alpha = 0;

                InternalChildren = new Drawable[]
                {
                    cup = new Box
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0, 4),
                        Size = new Vector2(30, 26),
                    },
                    stem = new Box
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0, 30),
                        Size = new Vector2(5, 7),
                    },
                    foot = new Box
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0, 37),
                        Size = new Vector2(22, 3),
                    },
                    lampText = new OsuSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0, 44),
                        Font = OsuFont.GetFont(size: 8, weight: FontWeight.Bold),
                    },
                    levelText = new OsuSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0, 58),
                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                        Colour = Colour4.White.Opacity(0.8f),
                    },
                };
            }

            public void Set(BmsGradeLampSlot slot)
            {
                Alpha = 1;
                Colour4 colour = slot.Lamp == BmsClearLamp.NoPlay ? cup_empty_colour : BmsLampPalette.GetDefaultColour(slot.Lamp);
                cup.Colour = stem.Colour = foot.Colour = colour;
                lampText.Text = slot.Lamp == BmsClearLamp.NoPlay ? string.Empty : BmsGradeLampSummary.GetLampDisplayName(slot.Lamp);
                lampText.Colour = colour;
                levelText.Text = $"LV {slot.PlayLevel}";
            }

            public void ClearSlot() => Alpha = 0;
        }
    }
}

