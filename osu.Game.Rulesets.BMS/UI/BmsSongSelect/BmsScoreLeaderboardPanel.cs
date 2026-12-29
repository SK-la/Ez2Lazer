// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Skinning;
using osu.Game.Localisation;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osuTK;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    public enum BmsScoreLeaderboardTab
    {
        Local,
        Online,
    }

    /// <summary>
    /// #417 step 3: the score leaderboard beside the bottom-left SCORE DATA panel of the dedicated BMS song select.
    /// Styled after the reference "RIVAL SCORE DATA" panel: a dark blue header bar and dark striped rows with the rank on the left,
    /// the BMS grade, clear state and player in the middle, and the score on the right.
    /// The header has the local/online tabs on the left, and the wedge sort dropdown plus the selected-mods toggle on the right.
    /// </summary>
    public partial class BmsScoreLeaderboardPanel : CompositeDrawable, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.SongSelect;

        public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => otherComponents.All(component => component.GetType() != GetType());

        private const float header_height = 46;
        private const float row_height = 22;

        private static readonly Colour4 panel_colour = new Colour4(0.02f, 0.035f, 0.05f, 0.94f);
        private static readonly Colour4 header_colour = new Colour4(0.10f, 0.20f, 0.42f, 1f);
        private static readonly Colour4 header_line_colour = new Colour4(0.30f, 0.50f, 0.80f, 1f);
        private static readonly Colour4 row_even_colour = new Colour4(0.07f, 0.11f, 0.16f, 1f);
        private static readonly Colour4 row_odd_colour = new Colour4(0.035f, 0.06f, 0.09f, 1f);
        private static readonly Colour4 rank_first_colour = new Colour4(0.98f, 0.86f, 0.30f, 1f);
        private static readonly Colour4 rank_colour = new Colour4(0.70f, 0.76f, 0.80f, 1f);
        private static readonly Colour4 grade_colour = new Colour4(0.45f, 0.85f, 0.90f, 1f);
        private static readonly Colour4 failed_colour = new Colour4(0.85f, 0.40f, 0.40f, 1f);
        private static readonly Colour4 muted_colour = new Colour4(0.61f, 0.68f, 0.68f, 1f);

        private readonly TabButton localTab;
        private readonly TabButton onlineTab;
        private readonly FillFlowContainer rowsFlow;
        private readonly OsuSpriteText statusText;
        private readonly SortDropdown sortDropdown;
        private readonly ShearedToggleButton modsToggle;

        public Bindable<BmsScoreLeaderboardTab> Tab { get; } = new Bindable<BmsScoreLeaderboardTab>(BmsScoreLeaderboardTab.Local);

        public IBindable<LeaderboardSortMode> Sorting => sortDropdown.Current;

        public IBindable<bool> FilterBySelectedMods => modsToggle.Active;

        public BmsScoreLeaderboardPanel()
        {
            Size = new Vector2(480, 176);

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = panel_colour,
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Top = header_height },
                    Child = new OsuScrollContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        ScrollbarVisible = false,
                        Child = rowsFlow = new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                        },
                    },
                },
                statusText = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Y = header_height / 2,
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                    Colour = muted_colour,
                },
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = header_height,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = header_colour,
                        },
                        new Box
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            RelativeSizeAxes = Axes.X,
                            Height = 1,
                            Colour = header_line_colour,
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(4, 0),
                            Margin = new MarginPadding { Left = 6 },
                            Children = new Drawable[]
                            {
                                localTab = new TabButton(BmsStrings.BMS_SELECT_LEADERBOARD_LOCAL, () => Tab.Value = BmsScoreLeaderboardTab.Local),
                                onlineTab = new TabButton(BmsStrings.BMS_SELECT_LEADERBOARD_ONLINE, () => Tab.Value = BmsScoreLeaderboardTab.Online),
                            },
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(4, 0),
                            Margin = new MarginPadding { Right = 6 },
                            Children = new Drawable[]
                            {
                                sortDropdown = new SortDropdown
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Width = 118,
                                },
                                modsToggle = new ShearedToggleButton
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Width = 92,
                                    Height = 26,
                                    Text = BmsStrings.BMS_SELECT_LEADERBOARD_MOD_SCORES,
                                },
                            },
                        },
                    },
                },
            };

            Tab.BindValueChanged(_ => updateTabs(), true);
            ShowStatus(BmsStrings.BMS_SELECT_LEADERBOARD_SELECT_CHART);
        }

        private void updateTabs()
        {
            localTab.SetSelected(Tab.Value == BmsScoreLeaderboardTab.Local);
            onlineTab.SetSelected(Tab.Value == BmsScoreLeaderboardTab.Online);
        }

        public void ShowStatus(LocalisableString text)
        {
            rowsFlow.Clear();
            statusText.Text = text;
            statusText.Alpha = 1;
        }

        internal void SetRows(IReadOnlyList<BmsScoreLeaderboardRow> rows, LocalisableString emptyText)
        {
            rowsFlow.Clear();

            if (rows.Count == 0)
            {
                statusText.Text = emptyText;
                statusText.Alpha = 1;
                return;
            }

            statusText.Alpha = 0;

            for (int i = 0; i < rows.Count; i++)
                rowsFlow.Add(new ScoreRow(rows[i], i % 2 == 1));
        }

        private partial class TabButton : OsuClickableContainer
        {
            private readonly Box background;
            private readonly OsuSpriteText text;

            public TabButton(LocalisableString label, Action action)
            {
                Action = action;
                AutoSizeAxes = Axes.Both;

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.White,
                        Alpha = 0,
                    },
                    text = new OsuSpriteText
                    {
                        Margin = new MarginPadding { Horizontal = 8, Vertical = 4 },
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Text = label,
                    },
                };
            }

            public void SetSelected(bool selected)
            {
                background.Alpha = selected ? 0.22f : 0f;
                text.Colour = selected ? Colour4.White : Colour4.White.Opacity(0.55f);
            }
        }

        private partial class SortDropdown : ShearedDropdown<LeaderboardSortMode>
        {
            public SortDropdown()
                : base(BeatmapLeaderboardWedgeStrings.Sort)
            {
                Items = Enum.GetValues<LeaderboardSortMode>();
            }

            protected override LocalisableString GenerateItemText(LeaderboardSortMode item) => item.GetLocalisableDescription();
        }

        private partial class ScoreRow : CompositeDrawable
        {
            public ScoreRow(BmsScoreLeaderboardRow row, bool odd)
            {
                RelativeSizeAxes = Axes.X;
                Height = row_height;

                string lamp = row.Lamp?.GetDisplayName() ?? "—";
                string player = string.IsNullOrEmpty(row.Player) ? "—" : row.Player;
                string middle = string.IsNullOrEmpty(row.Mods) ? $"{row.Mode}  {row.Grade}  {lamp}   {player}" : $"{row.Mode}  {row.Grade}  {lamp}   {player}  [{row.Mods}]";
                Colour4 lampColour = row.Lamp == null ? muted_colour : row.Lamp.Value.IsClear() ? grade_colour : failed_colour;

                InternalChildren = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = odd ? row_odd_colour : row_even_colour,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 8,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = row.Rank == 1 ? rank_first_colour : rank_colour,
                        Text = $"#{row.Rank}",
                    },
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 44,
                        RelativeSizeAxes = Axes.X,
                        Width = 1,
                        Padding = new MarginPadding { Right = 120 },
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = lampColour,
                        Text = middle,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        X = -8,
                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                        Colour = Colour4.White,
                        Text = row.Score.ToString("N0"),
                    },
                };
            }
        }
    }
}
