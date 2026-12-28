// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Skinning;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 2: the left grade/lamp display of the dedicated BMS song select, sitting above the SCORE DATA panel.
    /// Drawn without a panel background so the song artwork shows through, matching the #417 reference:
    /// a circular DECISION / DJ LEVEL medal with a trophy and the DJ LEVEL, the clear lamp name in a pill under it,
    /// the Songs count above the row, and up to three glass trophies for the other difficulties of the selected song.
    /// </summary>
    public partial class BmsGradeLampPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private const float medal_size = 148;
        private const float medal_left = 8;
        private const float medal_top = 18;

        private static readonly Colour4 medal_rim_colour = new Colour4(0.86f, 0.88f, 0.90f, 1);
        private static readonly Colour4 medal_ring_colour = new Colour4(0.02f, 0.02f, 0.03f, 0.96f);
        private static readonly Colour4 medal_inner_colour = new Colour4(0.08f, 0.08f, 0.09f, 0.55f);
        private static readonly Colour4 cup_fill_colour = new Colour4(0.55f, 0.84f, 0.96f, 1);
        private static readonly Colour4 cup_edge_colour = new Colour4(0.18f, 0.52f, 0.82f, 1);
        private static readonly Colour4 cup_empty_fill = new Colour4(0.62f, 0.70f, 0.74f, 0.85f);
        private static readonly Colour4 cup_empty_edge = new Colour4(0.38f, 0.46f, 0.50f, 1);
        private static readonly Colour4 grade_colour = new Colour4(0.10f, 0.28f, 0.48f, 1);
        private static readonly Colour4 arc_text_colour = new Colour4(0.82f, 0.84f, 0.86f, 1);
        private static readonly Colour4 muted_colour = new Colour4(0.72f, 0.76f, 0.78f, 1);
        private static readonly Colour4 glass_colour = new Colour4(0.92f, 0.95f, 0.96f, 1f);
        private static readonly Colour4 glass_edge_colour = new Colour4(0.96f, 0.98f, 1f, 1f);
        private static readonly Colour4 plate_colour = new Colour4(0.08f, 0.10f, 0.12f, 0.55f);

        private readonly OsuSpriteText songsCountText;
        private readonly OsuSpriteText gradeText;
        private readonly Container cup;
        private readonly Drawable cupBowl;
        private readonly Drawable cupBowlEdge;
        private readonly Box cupStem;
        private readonly Box cupFoot;
        private readonly Drawable cupHandleLeft;
        private readonly Drawable cupHandleRight;
        private readonly OsuSpriteText lampText;
        private readonly Container lampBadge;
        private readonly Box lampBadgeFill;
        private readonly OsuSpriteText statusText;
        private readonly Container medalGroup;
        private readonly LampSlot[] slots = new LampSlot[BmsGradeLampSummary.MAX_OTHER_DIFFICULTIES];

        public BmsGradeLampPanel()
        {
            Size = new Vector2(620, 188);

            var slotFlow = new FillFlowContainer
            {
                Position = new Vector2(medal_left + medal_size + 18, 28),
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(18, 0),
            };

            for (int i = 0; i < slots.Length; i++)
                slotFlow.Add(slots[i] = new LampSlot());

            InternalChildren = new Drawable[]
            {
                new FillFlowContainer
                {
                    Position = new Vector2(medal_left + medal_size - 8, 0),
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
                            Shadow = true,
                        },
                        songsCountText = new OsuSpriteText
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Font = OsuFont.GetFont(size: 28, weight: FontWeight.Bold),
                            Colour = Colour4.White,
                            Spacing = new Vector2(6, 0),
                            Shadow = true,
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
                            Position = new Vector2(medal_left, medal_top),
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
                                    Size = new Vector2(0.955f),
                                    Colour = medal_ring_colour,
                                },
                                new Circle
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    RelativeSizeAxes = Axes.Both,
                                    Size = new Vector2(0.70f),
                                    Colour = medal_inner_colour,
                                },
                                new Circle
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    RelativeSizeAxes = Axes.Both,
                                    Size = new Vector2(0.685f),
                                    Colour = new Colour4(0.55f, 0.58f, 0.60f, 0.55f),
                                },
                                new Circle
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    RelativeSizeAxes = Axes.Both,
                                    Size = new Vector2(0.66f),
                                    Colour = new Colour4(0.05f, 0.06f, 0.07f, 0.92f),
                                },
                                cup = new Container
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Position = new Vector2(0, 2),
                                    Size = new Vector2(78, 92),
                                    Children = new Drawable[]
                                    {
                                        cupHandleLeft = new Circle
                                        {
                                            Position = new Vector2(6, 18),
                                            Size = new Vector2(14, 24),
                                            Colour = cup_edge_colour,
                                            Alpha = 0,
                                        },
                                        cupHandleRight = new Circle
                                        {
                                            Anchor = Anchor.TopRight,
                                            Origin = Anchor.TopRight,
                                            Position = new Vector2(-6, 18),
                                            Size = new Vector2(14, 24),
                                            Colour = cup_edge_colour,
                                            Alpha = 0,
                                        },
                                        cupBowlEdge = new Container
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Position = new Vector2(0, 6),
                                            Size = new Vector2(50, 58),
                                            Children = new Drawable[]
                                            {
                                                new Box { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre, RelativeSizeAxes = Axes.X, Height = 36, Colour = Colour4.White },
                                                new Circle { Anchor = Anchor.BottomCentre, Origin = Anchor.BottomCentre, RelativeSizeAxes = Axes.X, Size = new Vector2(1, 40), Colour = Colour4.White },
                                            },
                                        },
                                        cupBowl = new Container
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Position = new Vector2(0, 10),
                                            Size = new Vector2(42, 50),
                                            Children = new Drawable[]
                                            {
                                                new Box { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre, RelativeSizeAxes = Axes.X, Height = 36, Colour = Colour4.White },
                                                new Circle { Anchor = Anchor.BottomCentre, Origin = Anchor.BottomCentre, RelativeSizeAxes = Axes.X, Size = new Vector2(1, 40), Colour = Colour4.White },
                                            },
                                        },
                                        cupStem = new Box
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Position = new Vector2(0, 56),
                                            Size = new Vector2(8, 14),
                                            Colour = cup_edge_colour,
                                        },
                                        cupFoot = new Box
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.TopCentre,
                                            Position = new Vector2(0, 68),
                                            Size = new Vector2(36, 7),
                                            Colour = cup_edge_colour,
                                        },
                                        gradeText = new OsuSpriteText
                                        {
                                            Anchor = Anchor.TopCentre,
                                            Origin = Anchor.Centre,
                                            Position = new Vector2(0, 32),
                                            Font = OsuFont.GetFont(size: 32, weight: FontWeight.Bold),
                                            Colour = grade_colour,
                                        },
                                        new Circle
                                        {
                                            Anchor = Anchor.TopRight,
                                            Origin = Anchor.Centre,
                                            Position = new Vector2(-2, 10),
                                            Size = new Vector2(22),
                                            Colour = new Colour4(0.20f, 0.62f, 0.92f, 1),
                                        },
                                        new SpriteIcon
                                        {
                                            Anchor = Anchor.TopRight,
                                            Origin = Anchor.Centre,
                                            Position = new Vector2(-2, 10),
                                            Size = new Vector2(12),
                                            Icon = FontAwesome.Solid.Snowflake,
                                            Colour = Colour4.White,
                                        },
                                    },
                                },
                            },
                        },
                        lampBadge = new Container
                        {
                            Position = new Vector2(medal_left + medal_size / 2, medal_top + medal_size - 10),
                            Origin = Anchor.TopCentre,
                            AutoSizeAxes = Axes.Both,
                            Masking = true,
                            CornerRadius = 9,
                            BorderThickness = 2,
                            BorderColour = new Colour4(0.35f, 0.78f, 1f, 1),
                            Children = new Drawable[]
                            {
                                lampBadgeFill = new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = new Colour4(0.02f, 0.05f, 0.10f, 0.94f),
                                },
                                lampText = new OsuSpriteText
                                {
                                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                    Margin = new MarginPadding { Horizontal = 14, Vertical = 3 },
                                },
                            },
                        },
                        slotFlow,
                    },
                },
                statusText = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Margin = new MarginPadding { Left = 36 },
                    Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                    Colour = muted_colour,
                    Alpha = 0,
                },
            };

            addArcLabel(medalGroup, "DECISION", medal_left + medal_size / 2, medal_top + medal_size / 2, medal_size * 0.40f, -34, 34, false);
            addArcLabel(medalGroup, "DJ LEVEL", medal_left + medal_size / 2, medal_top + medal_size / 2, medal_size * 0.40f, 146, 214, true);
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
            gradeText.Font = OsuFont.GetFont(size: summary.Grade is BmsScoreRank.AA or BmsScoreRank.AAA ? 24 : 32, weight: FontWeight.Bold);

            Colour4 fill = hasGrade ? cup_fill_colour : cup_empty_fill;
            Colour4 edge = hasGrade ? cup_edge_colour : cup_empty_edge;
            cupBowl.Colour = cup_fill_colour;
            cupBowlEdge.Colour = cup_edge_colour;
            cupStem.Colour = cup_edge_colour;
            cupFoot.Colour = cup_edge_colour;
            cupHandleLeft.Colour = cup_edge_colour;
            cupHandleRight.Colour = cup_edge_colour;

            lampText.Text = BmsGradeLampSummary.GetLampDisplayName(summary.Lamp);
            Colour4 lampColour = summary.Lamp == BmsClearLamp.NoPlay ? muted_colour : BmsLampPalette.GetDefaultColour(summary.Lamp);
            lampText.Colour = lampColour;
            lampBadge.BorderColour = lampColour;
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

        /// <summary>
        /// Places characters along a circular arc. Angles are degrees clockwise from the top.
        /// </summary>
        private static void addArcLabel(Container parent, string text, float cx, float cy, float radius, float startDeg, float endDeg, bool bottom)
        {
            if (text.Length == 0)
                return;

            for (int i = 0; i < text.Length; i++)
            {
                float t = text.Length == 1 ? 0.5f : i / (float)(text.Length - 1);
                float deg = bottom
                    ? endDeg + (startDeg - endDeg) * t
                    : startDeg + (endDeg - startDeg) * t;
                float rad = deg * MathF.PI / 180f;
                float x = cx + radius * MathF.Sin(rad);
                float y = cy - radius * MathF.Cos(rad);
                float rotation = bottom ? deg - 180f : deg;

                parent.Add(new OsuSpriteText
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(x, y),
                    Rotation = rotation,
                    Text = text[i].ToString(),
                    Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                    Colour = arc_text_colour,
                });
            }
        }

        /// <summary>Glass trophy for another difficulty, with its difficulty name or play level on a plate underneath.</summary>
        private partial class LampSlot : CompositeDrawable
        {
            private readonly Drawable[] glassParts;
            private readonly OsuSpriteText labelText;
            private readonly Circle slice;

            public LampSlot()
            {
                Size = new Vector2(92, 132);

                var bowlEdge = new BufferedContainer
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(0, 2),
                    Size = new Vector2(56, 66),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Size = new Vector2(56, 34),
                            Colour = glass_edge_colour,
                        },
                        new Circle
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Position = new Vector2(0, 16),
                            Size = new Vector2(56, 50),
                            Colour = glass_edge_colour,
                        },
                    },
                };
                var bowl = new BufferedContainer
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(0, 5),
                    Size = new Vector2(48, 58),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Size = new Vector2(48, 28),
                            Colour = glass_colour,
                        },
                        new Circle
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Position = new Vector2(0, 12),
                            Size = new Vector2(48, 44),
                            Colour = glass_colour,
                        },
                    },
                };
                var stem = new Box
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(0, 64),
                    Size = new Vector2(6, 16),
                    Colour = glass_edge_colour,
                };
                var foot = new Circle
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(0, 76),
                    Size = new Vector2(34, 10),
                    Colour = glass_edge_colour,
                };
                slice = new Circle
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(22, 10),
                    Size = new Vector2(20),
                    Colour = new Colour4(0.95f, 0.97f, 0.98f, 0.55f),
                };

                glassParts = new Drawable[] { bowlEdge, bowl, stem, foot };

                InternalChildren = new Drawable[]
                {
                    bowlEdge,
                    bowl,
                    stem,
                    foot,
                    slice,
                    new Circle
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.Centre,
                        Position = new Vector2(22, 10),
                        Size = new Vector2(8),
                        Colour = new Colour4(1f, 1f, 1f, 0.35f),
                    },
                    new Container
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0, 94),
                        AutoSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 4,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = plate_colour,
                            },
                            labelText = new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                                Colour = Colour4.White.Opacity(0.88f),
                                Margin = new MarginPadding { Horizontal = 8, Vertical = 2 },
                            },
                        },
                    },
                };
            }

            public void Set(BmsGradeLampSlot slot)
            {
                Alpha = 1;
                foreach (Drawable part in glassParts)
                    part.Alpha = 0.55f;
                slice.Alpha = 0.7f;
                labelText.Text = slot.Label;

                if (slot.Lamp != BmsClearLamp.NoPlay)
                {
                    Colour4 colour = BmsLampPalette.GetDefaultColour(slot.Lamp);
                    foreach (Drawable part in glassParts)
                        part.Colour = colour.Opacity(0.72f);
                    slice.Colour = colour.Opacity(0.8f);
                }
                else
                {
                    glassParts[0].Colour = glass_edge_colour;
                    glassParts[1].Colour = glass_colour;
                    glassParts[2].Colour = glass_edge_colour;
                    glassParts[3].Colour = glass_edge_colour;
                    slice.Colour = new Colour4(0.95f, 0.97f, 0.98f, 0.55f);
                }
            }

            public void ClearSlot() => Alpha = 0;
        }
    }
}
