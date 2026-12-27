// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// #417 step 4: top-right header strip of the dedicated BMS song select.
    /// Four cells, NOTES RADAR / VERSION / LEVEL / SONG TITLE, with a hint line under them.
    /// The reference also has a remaining-time circle; the dedicated screen has no time limit, so no timer is drawn.
    /// </summary>
    internal partial class BmsSongHeaderPanel : CompositeDrawable
    {
        private static readonly Colour4 panel_colour = new Colour4(0.02f, 0.03f, 0.035f, 0.90f);
        private static readonly Colour4 accent_colour = new Colour4(0.86f, 0.93f, 0.32f, 1);
        private static readonly Colour4 label_colour = new Colour4(0.36f, 0.80f, 0.92f, 1);
        private static readonly Colour4 muted_colour = new Colour4(0.61f, 0.68f, 0.68f, 1);
        private static readonly Colour4 divider_colour = new Colour4(0.25f, 0.34f, 0.35f, 1);

        private readonly TruncatingSpriteText notesRadarValue;
        private readonly TruncatingSpriteText versionValue;
        private readonly TruncatingSpriteText levelValue;
        private readonly TruncatingSpriteText songTitleValue;

        public BmsSongHeaderPanel()
        {
            Masking = true;
            CornerRadius = 4;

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
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = 4, Bottom = 3, Horizontal = 6 },
                    RowDimensions = new[]
                    {
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 14),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                ColumnDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.Relative, 0.22f),
                                    new Dimension(GridSizeMode.Absolute, 1),
                                    new Dimension(GridSizeMode.Relative, 0.22f),
                                    new Dimension(GridSizeMode.Absolute, 1),
                                    new Dimension(GridSizeMode.Relative, 0.14f),
                                    new Dimension(GridSizeMode.Absolute, 1),
                                    new Dimension(),
                                },
                                Content = new[]
                                {
                                    new[]
                                    {
                                        createCell("NOTES RADAR", out notesRadarValue),
                                        createDivider(),
                                        createCell("VERSION", out versionValue),
                                        createDivider(),
                                        createCell("LEVEL", out levelValue),
                                        createDivider(),
                                        createCell("SONG TITLE", out songTitleValue),
                                    },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            new TruncatingSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.X,
                                Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                                Colour = muted_colour,
                                Text = "2  切换排序  ·  SORT",
                            },
                        },
                    },
                },
            };
        }

        public void SetSummary(BmsSongHeaderSummary summary)
        {
            notesRadarValue.Text = summary.NotesRadar;
            versionValue.Text = summary.Version;
            levelValue.Text = summary.Level;
            songTitleValue.Text = summary.SongTitle;
        }

        private static Drawable createDivider() => new Box
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Width = 1,
            RelativeSizeAxes = Axes.Y,
            Height = 0.7f,
            Colour = divider_colour,
        };

        private static Drawable createCell(string label, out TruncatingSpriteText value)
        {
            return new FillFlowContainer
            {
                RelativeSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Padding = new MarginPadding { Horizontal = 6 },
                Spacing = new Vector2(0, 1),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Font = OsuFont.GetFont(size: 9, weight: FontWeight.Bold),
                        Colour = label_colour,
                        Text = label,
                    },
                    value = new TruncatingSpriteText
                    {
                        RelativeSizeAxes = Axes.X,
                        Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                        Text = BmsSongHeaderSummary.DASH,
                    },
                },
            };
        }
    }
}
