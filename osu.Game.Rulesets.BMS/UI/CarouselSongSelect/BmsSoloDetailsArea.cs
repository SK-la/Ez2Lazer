// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Online.Leaderboards;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Select;
using osuTK;
using SoloScreen = osu.Game.Screens.Select.SongSelect;

namespace osu.Game.Rulesets.BMS.UI.CarouselSongSelect
{
    // The Solo details layout, reduced to its original metadata and leaderboard wedges.
    internal sealed partial class BmsSoloDetailsArea : VisibilityContainer
    {
        private Header header = null!;
        private Container content = null!;
        private Drawable? wedge;

        public BmsSoloDetailsArea() => RelativeSizeAxes = Axes.X;

        [BackgroundDependencyLoader]
        private void load()
        {
            const float header_height = 35;

            InternalChildren = new Drawable[]
            {
                new ShearAligningWrapper(header = new Header
                {
                    Shear = -OsuGame.SHEAR,
                    RelativeSizeAxes = Axes.X,
                    Height = header_height,
                }),
                new ShearAligningWrapper(content = new Container
                {
                    Shear = -OsuGame.SHEAR,
                    Padding = new MarginPadding { Top = header_height },
                    RelativeSizeAxes = Axes.Both,
                }) { Depth = 1 },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            header.Current.BindValueChanged(e => updateDisplay(e.NewValue), true);
        }

        protected override void PopIn() => this.MoveToX(0, SoloScreen.ENTER_DURATION, Easing.OutQuint).FadeIn(SoloScreen.ENTER_DURATION / 3, Easing.In);

        protected override void PopOut() => this.MoveToX(-150, SoloScreen.ENTER_DURATION, Easing.OutQuint).FadeOut(SoloScreen.ENTER_DURATION / 3, Easing.In);

        private void updateDisplay(Tab tab)
        {
            wedge?.Hide();
            wedge?.Expire();

            wedge = tab == Tab.Ranking
                ? new BeatmapLeaderboardWedge
                {
                    Scope = { BindTarget = header.Scope },
                    Sorting = { BindTarget = header.Sorting },
                    FilterBySelectedMods = { BindTarget = header.SelectedMods },
                    ModFilter = { BindTarget = header.ModFilter },
                }
                : new BeatmapMetadataWedge();

            content.Add(wedge);
            wedge.Show();
        }

        public void Refresh() => (wedge as BeatmapLeaderboardWedge)?.RefetchScores();

        private enum Tab
        {
            [LocalisableDescription(typeof(SongSelectStrings), nameof(SongSelectStrings.Details))]
            Details,

            [LocalisableDescription(typeof(SongSelectStrings), nameof(SongSelectStrings.Ranking))]
            Ranking,
        }

        private sealed partial class Header : CompositeDrawable
        {
            private BeatmapDetailsArea.WedgeSelector<Tab> tabs = null!;
            private ShearedDropdown<BeatmapLeaderboardScope> scope = null!;
            private ShearedDropdown<LeaderboardSortMode> sort = null!;
            private ShearedToggleButton selectedMods = null!;
            private FillFlowContainer leaderboardControls = null!;
            private BeatmapDetailTab initialTab;
            private LeaderboardSortMode localSort;

            public IBindable<Tab> Current => tabs.Current;
            public IBindable<BeatmapLeaderboardScope> Scope => scope.Current;
            public IBindable<LeaderboardSortMode> Sorting => sort.Current;
            public IBindable<bool> SelectedMods => selectedMods.Active;
            public IBindable<LeaderboardModFilter> ModFilter { get; private set; } = null!;

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager config, Ez2ConfigManager ezConfig)
            {
                initialTab = config.Get<BeatmapDetailTab>(OsuSetting.BeatmapDetailTab);
                localSort = config.Get<LeaderboardSortMode>(OsuSetting.BeatmapLeaderboardSortMode);
                ModFilter = ezConfig.GetBindable<LeaderboardModFilter>(Ez2Setting.BeatmapDetailScoreModFilter);

                InternalChild = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = SoloScreen.WEDGE_CONTENT_MARGIN, Right = 5 },
                    Children = new Drawable[]
                    {
                        tabs = new BeatmapDetailsArea.WedgeSelector<Tab>(20)
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Width = 200,
                            Height = 22,
                            Margin = new MarginPadding { Top = 2 },
                            IsSwitchable = true,
                        },
                        leaderboardControls = new FillFlowContainer
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            RelativeSizeAxes = Axes.X,
                            Height = 30,
                            Spacing = new Vector2(5, 0),
                            Direction = FillDirection.Horizontal,
                            Padding = new MarginPadding { Left = 258 },
                            Children = new Drawable[]
                            {
                                selectedMods = new ShearedToggleButton
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    AutoSizeAxes = Axes.X,
                                    Text = UserInterfaceStrings.SelectedMods,
                                    Height = 30,
                                    Margin = new MarginPadding { Left = -9.2f },
                                    Active = { Value = config.Get<bool>(OsuSetting.BeatmapDetailModsFilter) },
                                },
                                sort = new ShearedDropdown<LeaderboardSortMode>(BeatmapLeaderboardWedgeStrings.Sort)
                                {
                                    Anchor = Anchor.TopRight,
                                    Origin = Anchor.TopRight,
                                    RelativeSizeAxes = Axes.X,
                                    Width = 0.4f,
                                    Items = Enum.GetValues<LeaderboardSortMode>(),
                                },
                                scope = new ScopeDropdown
                                {
                                    Anchor = Anchor.TopRight,
                                    Origin = Anchor.TopRight,
                                    RelativeSizeAxes = Axes.X,
                                    Width = 0.4f,
                                },
                            },
                        },
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                scope.Current.Value = initialTab switch
                {
                    BeatmapDetailTab.Global => BeatmapLeaderboardScope.Global,
                    BeatmapDetailTab.Country => BeatmapLeaderboardScope.Country,
                    BeatmapDetailTab.Friends => BeatmapLeaderboardScope.Friend,
                    BeatmapDetailTab.Team => BeatmapLeaderboardScope.Team,
                    _ => BeatmapLeaderboardScope.Local,
                };
                tabs.Current.Value = initialTab == BeatmapDetailTab.Details ? Tab.Details : Tab.Ranking;
                tabs.Current.BindValueChanged(e => leaderboardControls.FadeTo(e.NewValue == Tab.Ranking ? 1 : 0, 300, Easing.OutQuint), true);
                scope.Current.BindValueChanged(e =>
                {
                    sort.Current.Disabled = false;
                    sort.Current.Value = e.NewValue == BeatmapLeaderboardScope.Local ? localSort : LeaderboardSortMode.Score;
                    sort.Current.Disabled = e.NewValue != BeatmapLeaderboardScope.Local;
                }, true);
                sort.Current.BindValueChanged(e =>
                {
                    if (scope.Current.Value == BeatmapLeaderboardScope.Local)
                        localSort = e.NewValue;
                });
            }

            protected override bool OnMouseDown(MouseDownEvent e) => true;
        }

        private sealed partial class ScopeDropdown : ShearedDropdown<BeatmapLeaderboardScope>
        {
            public ScopeDropdown()
                : base(BeatmapLeaderboardWedgeStrings.Scope)
            {
                Items = Enum.GetValues<BeatmapLeaderboardScope>();
            }

            protected override LocalisableString GenerateItemText(BeatmapLeaderboardScope item) => item.GetLocalisableDescription();
        }
    }
}
