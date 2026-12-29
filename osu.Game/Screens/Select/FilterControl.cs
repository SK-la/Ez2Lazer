// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.PPP;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Select.Filter;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    public sealed partial class FilterControl : OverlayContainer
    {
        // taken from draw visualiser. used for carousel alignment purposes.
        public const float HEIGHT_FROM_SCREEN_TOP = 171 - CORNER_RADIUS;

        public const float CORNER_RADIUS = EzUIStyleV1.CORNER_RADIUS_WEDGE;

        public IBindable<BeatmapSetInfo?> ScopedBeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

        private SongSelectSearchTextBox searchTextBox = null!;
        private ShearedToggleButton showConvertedBeatmapsButton = null!;
        private DifficultyRangeSlider difficultyRangeSlider = null!;
        private SortModeDropdown sortDropdown = null!; // Ez功能
        private Bindable<SortDirection> sortDirection = null!;
        private SkillAxisDropdown sortAxisDropdown = null!;
        private GroupModeDropdown groupDropdown = null!;
        private SkillAxisDropdown groupAxisDropdown = null!;
        private GridContainer skillAxisRow = null!;
        private EzKeyModeSelector csSelector = null!;
        private ShearedKSPreviewButton ksPreviewButton = null!;
        private ShearedToggleButton ezAnalysisFilterButton = null!;
        private readonly Bindable<string> configCollectionFilter = new Bindable<string>();
        private Bindable<string> configSkillSortAxis = null!;
        private Bindable<string> configSkillGroupAxis = null!;
        private ScheduledDelegate? searchHistorySaveTask;

        /// <summary>
        /// Relay for wedge right-radar mode. <see cref="SongSelect"/> sets <see cref="Bindable{T}.BindTarget"/> to <see cref="BeatmapDetailsArea.RightRadarMode"/>.
        /// Only this control subscribes to changes for skill-axis refresh.
        /// </summary>
        public Bindable<EzRadarDisplayMode> RightRadarMode { get; } = new Bindable<EzRadarDisplayMode>(EzRadarDisplayMode.MSDSkillDual);

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private ManageCollectionsDialog? manageCollectionsDialog { get; set; }

        /// <summary>
        /// An optional method which can force certain criteria adjustments.
        /// </summary>
        public Action<FilterCriteria>? ApplyRequiredCriteria { get; set; }

        private FilterControlKeyModeOverride? keyModeFilterOverride;

        /// <summary>
        /// Optional replacement for the CS / keys chips in this filter control.
        /// </summary>
        public FilterControlKeyModeOverride? KeyModeFilterOverride
        {
            get => keyModeFilterOverride;
            set
            {
                keyModeFilterOverride = value;

                if (csSelector != null)
                    csSelector.ApplyOverride(value);

                if (IsLoaded)
                    updateCriteria();
            }
        }

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private IBindable<APIUser> localUser = null!;
        private readonly IBindableList<int> localUserFavouriteBeatmapSets = new BindableList<int>();
        private Container? wedgeBackgroundContainer;

        internal void SetThemeTakeoverVisualHidden(bool hidden)
        {
            if (wedgeBackgroundContainer != null)
                wedgeBackgroundContainer.Alpha = hidden ? 0f : 1f;
        }

        public LocalisableString StatusText
        {
            get => searchTextBox.StatusText;
            set => searchTextBox.StatusText = value;
        }

        internal string CurrentSearchText => searchTextBox?.Current.Value ?? string.Empty;

        internal SortMode CurrentSortMode
        {
            get => sortDropdown?.Current.Value ?? SortMode.Title;
            set
            {
                if (sortDropdown != null && sortDropdown.Items.Contains(value))
                    sortDropdown.Current.Value = value;
            }
        }

        internal SortDirection CurrentSortDirection
        {
            get => sortDirection?.Value ?? SortDirection.Ascending;
            set
            {
                if (sortDirection != null)
                    sortDirection.Value = value;
            }
        }

        internal GroupMode CurrentGroupMode
        {
            get => groupDropdown?.Current.Value?.Value ?? GroupMode.None;
            set
            {
                if (groupDropdown == null)
                    return;

                var target = groupDropdown.Items.FirstOrDefault(i => i.Value == value);
                if (target != null)
                    groupDropdown.Current.Value = target;
            }
        }

        internal string CurrentCollectionFilter
        {
            get => configCollectionFilter.Value ?? string.Empty;
            set => configCollectionFilter.Value = value ?? string.Empty;
        }

        internal IReadOnlyList<int> CurrentKeyModeFilter
        {
            get => csSelector == null || ruleset == null
                ? Array.Empty<int>()
                : EzKeyModeSelector.GetSelectedModeValues(ruleset.Value.OnlineID, csSelector.SelectedModeIds);
            set
            {
                if (ezConfig == null || ruleset == null)
                    return;

                int rulesetId = ruleset.Value.OnlineID;
                if (rulesetId == 1)
                    return;

                var validModes = new HashSet<int>(EzKeyModeSelector.GetModesForRuleset(rulesetId));
                var nextIds = new HashSet<string>();

                if (value != null)
                {
                    foreach (int mode in value)
                    {
                        if (validModes.Contains(mode))
                            nextIds.Add(mode.ToString());
                    }
                }

                var byRuleset = EzSelectCsModePersistence.Parse(ezConfig.Get<string>(Ez2Setting.EzSelectCsMode));

                if (nextIds.Count == 0)
                    byRuleset.Remove(rulesetId);
                else
                    byRuleset[rulesetId] = nextIds;

                byRuleset.Remove(EzSelectCsModePersistence.legacy_ruleset_key);
                ezConfig.SetValue(Ez2Setting.EzSelectCsMode, EzSelectCsModePersistence.Serialize(byRuleset));
            }
        }

        internal IReadOnlyList<string> GetCollectionNames() => realm.Run(r =>
            r.All<BeatmapCollection>()
             .OrderBy(c => c.Name)
             .AsEnumerable()
             .Select(c => c.Name)
             .Where(n => !string.IsNullOrWhiteSpace(n))
             .ToArray());

        public event Action<FilterCriteria>? CriteriaChanged;

        private FilterCriteria currentCriteria = null!;

        private IDisposable? collectionsSubscription;

        [BackgroundDependencyLoader]
        private void load(IAPIProvider api, Ez2ConfigManager configManager)
        {
            ezConfig = configManager;
            sortDirection = ezConfig.GetBindable<SortDirection>(Ez2Setting.SongSelectSortDirection);

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            Shear = OsuGame.SHEAR;
            Margin = new MarginPadding { Top = -CORNER_RADIUS, Right = -40 };

            InternalChildren = new Drawable[]
            {
                wedgeBackgroundContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    CornerRadius = CORNER_RADIUS,
                    Masking = true,
                    Child = new EzSongSelectWedgeBackground
                    {
                        Anchor = Anchor.TopRight,
                        Scale = new Vector2(-1, 1),
                    }
                },
                new ReverseChildIDFillFlowContainer<Drawable>
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0f, 5f),
                    Padding = new MarginPadding { Top = CORNER_RADIUS - 0.5f, Bottom = 2, Right = 40f, Left = 2f },
                    Children = new Drawable[]
                    {
                        new ReverseChildIDFillFlowContainer<Drawable>
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0f, 0.5f),
                            Children = new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Shear = -OsuGame.SHEAR,
                                    Child = searchTextBox = new SongSelectSearchTextBox
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        HoldFocus = true,
                                        ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
                                        SaveHistory = SaveSearchHistory,
                                        LoadHistory = loadSearchHistory,
                                        TogglePinnedSearch = togglePinnedSearch,
                                    },
                                },
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Shear = -OsuGame.SHEAR,
                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(),
                                        new Dimension(GridSizeMode.Absolute), // can probably be removed?
                                        new Dimension(GridSizeMode.AutoSize),
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            difficultyRangeSlider = new DifficultyRangeSlider
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                MinRange = 0.1f,
                                            },
                                            Empty(),
                                            showConvertedBeatmapsButton = new ShearedToggleButton
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                AutoSizeAxes = Axes.X,
                                                Text = UserInterfaceStrings.ShowConverts,
                                                Height = 30f,
                                            },
                                            ksPreviewButton = new ShearedKSPreviewButton
                                            {
                                                Anchor = Anchor.TopCentre,
                                                Origin = Anchor.TopCentre,
                                                AutoSizeAxes = Axes.X,
                                                Text = "kSound",
                                                TooltipText = EzSongSelectStrings.KEY_SOUND_PREVIEW_TOOLTIP,
                                                Height = 30f,
                                            },
                                        },
                                    }
                                },
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 30,
                                    Shear = -OsuGame.SHEAR,
                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(maxSize: 180),
                                        new Dimension(GridSizeMode.Absolute, 4),
                                        new Dimension(maxSize: 180),
                                        new Dimension(GridSizeMode.Absolute, 4),
                                        new Dimension(),
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            sortDropdown = new SortModeDropdown(SongSelectStrings.Sort, RightRadarMode)
                                            {
                                                RelativeSizeAxes = Axes.X,
                                            },
                                            Empty(),
                                            groupDropdown = new GroupModeDropdown(SongSelectStrings.Group, RightRadarMode)
                                            {
                                                RelativeSizeAxes = Axes.X,
                                            },
                                            Empty(),
                                            new CollectionDropdown
                                            {
                                                RelativeSizeAxes = Axes.X,
                                            },
                                            new SortDirectionButton(sortDirection)
                                            {
                                                // Anchor = Anchor.Centre,
                                                // Origin = Anchor.Centre,
                                            },
                                        }
                                    }
                                },
                                // Second row for skill-axis pickers; collapses when neither sort nor group uses SkillAxis.
                                skillAxisRow = new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 30,
                                    Shear = -OsuGame.SHEAR,
                                    Alpha = 0,
                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(maxSize: 180),
                                        new Dimension(GridSizeMode.Absolute, 5),
                                        new Dimension(maxSize: 180),
                                        new Dimension(GridSizeMode.Absolute, 5),
                                        new Dimension(),
                                    },
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            sortAxisDropdown = new SkillAxisDropdown(EzSongSelectStrings.SKILL_AXIS_SORT)
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Alpha = 0,
                                            },
                                            Empty(),
                                            groupAxisDropdown = new SkillAxisDropdown(EzSongSelectStrings.SKILL_AXIS_GROUP)
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Alpha = 0,
                                            },
                                            Empty(),
                                            Empty(),
                                        }
                                    }
                                },
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Shear = -OsuGame.SHEAR,
                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(),
                                        new Dimension(GridSizeMode.Absolute), // can probably be removed?
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            csSelector = new EzKeyModeSelector
                                            {
                                                RelativeSizeAxes = Axes.X,
                                            },
                                            Empty(),
                                            ezAnalysisFilterButton = new ShearedToggleButton
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                AutoSizeAxes = Axes.X,
                                                Text = EzSongSelectStrings.EZ_ANALYSIS_FILTER,
                                                TooltipText = EzSongSelectStrings.EZ_ANALYSIS_FILTER_TOOLTIP,
                                                Height = 30f,
                                            },
                                        },
                                    }
                                },
                                new ScopedBeatmapSetDisplay
                                {
                                    ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
                                }
                            },
                        }
                    },
                },
            };

            localUser = api.LocalUser.GetBoundCopy();
            localUserFavouriteBeatmapSets.BindTo(api.LocalUserState.FavouriteBeatmapSets);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            difficultyRangeSlider.LowerBound = config.GetBindable<double>(OsuSetting.DisplayStarsMinimum);
            difficultyRangeSlider.UpperBound = config.GetBindable<double>(OsuSetting.DisplayStarsMaximum);
            config.BindWith(OsuSetting.ShowConvertedBeatmaps, showConvertedBeatmapsButton.Active);
            // SortModeDropdown owns the SongSelectSortingMode binding itself.
            config.BindWith(OsuSetting.SongSelectCollectionFilter, configCollectionFilter);

            ezConfig.BindWith(Ez2Setting.EzAnalysisFilter, ezAnalysisFilterButton.Active);
            ezConfig.BindWith(Ez2Setting.KeySoundPreviewMode, ksPreviewButton.State);
            configSkillSortAxis = ezConfig.GetBindable<string>(Ez2Setting.SongSelectSkillSortAxis);
            configSkillGroupAxis = ezConfig.GetBindable<string>(Ez2Setting.SongSelectSkillGroupAxis);
            sortDirection.ValueChanged += onSortDirectionChanged;

            sortDropdown.SyncRuleset();
            groupDropdown.SyncRuleset();

            ruleset.BindValueChanged(_ =>
            {
                // 切模式会顺带刷新技能轴和分组。那些控件自己也会请求筛选，这里收成一次。
                Schedule(() =>
                {
                    criteriaUpdateSuppression++;

                    try
                    {
                        sortDropdown.RefreshAvailableItems();
                        groupDropdown.RefreshAvailableItems();
                        refreshSkillAxisDropdowns();
                        updateEzControlVisibility();
                    }
                    finally
                    {
                        criteriaUpdateSuppression--;
                    }

                    updateCriteria();
                });
            });
            RightRadarMode.BindValueChanged(_ =>
            {
                refreshSkillAxisDropdowns();
                sortDropdown.NotifyRightRadarModeChanged();
                groupDropdown.NotifyRightRadarModeChanged();
                updateCriteria();
            });
            mods.BindValueChanged(m =>
            {
                // The following is a note carried from old song select and may not be a valid reason anymore:
                // // Mods are updated once by the mod select overlay when song select is entered,
                // // regardless of if there are any mods or any changes have taken place.
                // // Updating the criteria here so early triggers a re-ordering of panels on song select, via... some mechanism.
                // // Todo: Investigate/fix and potentially remove this.
                // TODO: this might be simply removable with the new song select & carousel code.
                if (m.NewValue.SequenceEqual(m.OldValue))
                    return;

                var rulesetCriteria = currentCriteria.RulesetCriteria;
                if (sortDropdown.Current.Value is SortMode.PP or SortMode.SkillAxis || rulesetCriteria?.FilterMayChangeFromMods(currentCriteria, m) == true)
                    updateCriteria();
            });

            searchTextBox.Current.BindValueChanged(_ =>
            {
                searchHistorySaveTask?.Cancel();
                searchHistorySaveTask = Scheduler.AddDelayed(() => saveSearchHistory(searchTextBox.Current.Value), 1000);
                updateCriteria();
                updateVisibleResultsActionAvailability();
            });

            searchTextBox.VisibleResultsAction = () =>
            {
                if (manageCollectionsDialog == null)
                    return;

                manageCollectionsDialog.Show();
            };

            ScheduledDelegate? sliderDebounce = null;

            // For slider dragging (where input events can arrive very often), even creating criteria can have
            // overhead, especially when a collection is selected (see ToImmutableHashSet() call).
            void debouncedUpdateCriteria()
            {
                sliderDebounce?.Cancel();
                sliderDebounce = Scheduler.AddDelayed(() => updateCriteria(), 50);
            }

            difficultyRangeSlider.LowerBound.BindValueChanged(_ => debouncedUpdateCriteria());
            difficultyRangeSlider.UpperBound.BindValueChanged(_ => debouncedUpdateCriteria());

            showConvertedBeatmapsButton.Active.BindValueChanged(_ => updateCriteria());
            sortDropdown.Current.BindValueChanged(_ =>
            {
                updateSkillAxisDropdownVisibility();
                updateCriteria();
            });
            groupDropdown.Current.BindValueChanged(_ =>
            {
                updateSkillAxisDropdownVisibility();
                updateCriteria();
            });
            sortAxisDropdown.Current.BindValueChanged(e =>
            {
                if (e.NewValue != null)
                    configSkillSortAxis.Value = formatAxisConfig(e.NewValue.System, e.NewValue.AxisId);
                updateCriteria();
            });
            groupAxisDropdown.Current.BindValueChanged(e =>
            {
                if (e.NewValue != null)
                    configSkillGroupAxis.Value = formatAxisConfig(e.NewValue.System, e.NewValue.AxisId);
                updateCriteria();
            });
            configCollectionFilter.BindValueChanged(_ => updateCriteria());
            collectionsSubscription = realm.RegisterForNotifications(r => r.All<BeatmapCollection>(), (_, changeSet) =>
            {
                if (changeSet != null && groupDropdown.Current.Value.Value == GroupMode.Collections)
                    updateCriteria();
            });

            localUser.BindValueChanged(_ => updateCriteria());
            localUserFavouriteBeatmapSets.BindCollectionChanged((_, _) => updateCriteria());
            ScopedBeatmapSet.BindValueChanged(_ => updateCriteria(clearScopedSet: false));

            csSelector.ApplyOverride(keyModeFilterOverride);
            csSelector.Current.BindValueChanged(_ => updateCriteria());
            ezAnalysisFilterButton.Active.BindValueChanged(_ => updateCriteria());

            refreshSkillAxisDropdowns();
            updateEzControlVisibility();
            updateVisibleResultsActionAvailability();
            updateCriteria();
        }

        private void updateEzControlVisibility()
        {
            if (keyModeFilterOverride != null)
            {
                csSelector.Show();
                updateSkillAxisDropdownVisibility();
                return;
            }

            int id = ruleset.Value.OnlineID;

            if (id == 3)
            {
                csSelector.Show();
                updateSkillAxisDropdownVisibility();
                return;
            }

            if (id == 1) // Taiko
            {
                csSelector.Hide();
                updateSkillAxisDropdownVisibility();
                return;
            }

            csSelector.Show();
            updateSkillAxisDropdownVisibility();
        }

        private void refreshSkillAxisDropdowns()
        {
            var axes = buildSkillAxisItems(ruleset.Value?.OnlineID ?? -1, RightRadarMode.Value);
            sortAxisDropdown.SetAxes(axes, configSkillSortAxis.Value);
            groupAxisDropdown.SetAxes(axes, configSkillGroupAxis.Value);
            updateSkillAxisDropdownVisibility();
        }

        private void updateSkillAxisDropdownVisibility()
        {
            if (sortDropdown.Current.Value == SortMode.SkillAxis && !sortAxisDropdown.HasAxes)
                sortDropdown.Current.Value = SortMode.Title;

            if (groupDropdown.Current.Value?.Value == GroupMode.SkillAxis && !groupAxisDropdown.HasAxes)
            {
                var noneItem = groupDropdown.Items.FirstOrDefault(i => i.Value == GroupMode.None);
                if (noneItem != null)
                    groupDropdown.Current.Value = noneItem;
            }

            bool showSortAxis = sortDropdown.Current.Value == SortMode.SkillAxis && sortAxisDropdown.HasAxes;
            bool showGroupAxis = groupDropdown.Current.Value?.Value == GroupMode.SkillAxis && groupAxisDropdown.HasAxes;
            bool showRow = showSortAxis || showGroupAxis;

            skillAxisRow.Alpha = showRow ? 1 : 0;
            sortAxisDropdown.Alpha = showSortAxis ? 1 : 0;
            groupAxisDropdown.Alpha = showGroupAxis ? 1 : 0;

            if (!showSortAxis && !string.IsNullOrEmpty(configSkillSortAxis.Value) && sortDropdown.Current.Value != SortMode.SkillAxis)
                configSkillSortAxis.Value = string.Empty;

            if (!showGroupAxis && !string.IsNullOrEmpty(configSkillGroupAxis.Value) && groupDropdown.Current.Value?.Value != GroupMode.SkillAxis)
                configSkillGroupAxis.Value = string.Empty;
        }

        private static List<SkillAxisDropdownItem> buildSkillAxisItems(int rulesetOnlineId, EzRadarDisplayMode rightRadarMode)
        {
            var items = new List<SkillAxisDropdownItem>();

            switch (rightRadarMode.SkillAxisSystemForChart(rulesetOnlineId))
            {
                case EzAnalysisSystem.KeyPattern:
                    if (rulesetOnlineId != EzLocalProfileConstants.MANIA_RULESET_ID)
                        break;

                    foreach (var axis in EzKeyPatternAxisExtensions.RadarAxes)
                        items.Add(new SkillAxisDropdownItem(EzAnalysisSystem.KeyPattern, axis.ToMetaId(), axis.Meta().DisplayName));
                    break;

                case EzAnalysisSystem.Mina:
                    if (rulesetOnlineId != EzLocalProfileConstants.MANIA_RULESET_ID)
                        break;

                    foreach (var axis in EzMinaSkillAxisExtensions.RadarAxes)
                        items.Add(new SkillAxisDropdownItem(EzAnalysisSystem.Mina, axis.ToMetaId(), axis.Meta().DisplayName));
                    break;

                case EzAnalysisSystem.SSR:
                    foreach (var axis in EzSunnySrSkillAxisExtensions.ChartAxes)
                        items.Add(new SkillAxisDropdownItem(EzAnalysisSystem.SSR, axis.ToMetaId(), axis.Meta().DisplayName));
                    break;

                case EzAnalysisSystem.PPP:
                    if (!EzPPPSkillCatalog.SupportsRuleset(rulesetOnlineId))
                        break;

                    foreach (var spec in EzPPPSkillCatalog.MetricsFor(rulesetOnlineId))
                    {
                        if (!spec.InRadar || spec.MetricId.StartsWith("_pad", StringComparison.Ordinal))
                            continue;

                        items.Add(new SkillAxisDropdownItem(EzAnalysisSystem.PPP, spec.MetricId, spec.DisplayName));
                    }

                    break;
            }

            return items;
        }

        private static string formatAxisConfig(EzAnalysisSystem system, string axisId)
            => $"{system.ToStorageId()}:{axisId}";

        private static bool tryParseAxisConfig(string? raw, out EzAnalysisSystem system, out string axisId)
        {
            system = EzAnalysisSystem.None;
            axisId = string.Empty;

            if (string.IsNullOrEmpty(raw))
                return false;

            int separator = raw.IndexOf(':');
            if (separator <= 0 || separator >= raw.Length - 1)
                return false;

            system = EzAnalysisSystemStorage.FromStorageId(raw[..separator]);
            axisId = raw[(separator + 1)..];
            return system != EzAnalysisSystem.None && !string.IsNullOrEmpty(axisId);
        }

        private void updateVisibleResultsActionAvailability()
        {
            bool available = !string.IsNullOrWhiteSpace(searchTextBox.Current.Value);
            searchTextBox.UpdateVisibleResultsActionAvailability(available);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            collectionsSubscription?.Dispose();

            if (!IsLoaded)
                return;

            sortDirection.ValueChanged -= onSortDirectionChanged;
        }

        /// <summary>
        /// Creates a <see cref="FilterCriteria"/> based on the current state of the controls.
        /// </summary>
        public FilterCriteria CreateCriteria()
        {
            string query = searchTextBox.Current.Value;
            bool isValidUser = localUser.Value.Id > 1;

            IEnumerable<string>? collectionBeatmapMD5Hashes = null;

            if (Guid.TryParse(configCollectionFilter.Value, out var collectionId))
                collectionBeatmapMD5Hashes = realm.Run(r => r.Find<BeatmapCollection>(collectionId)?.BeatmapMD5Hashes.ToImmutableHashSet());

            var criteria = new FilterCriteria
            {
                SelectedBeatmapSet = ScopedBeatmapSet.Value,
                Sort = sortDropdown.Current.Value,
                SortDirection = sortDirection.Value,
                Group = groupDropdown.Current.Value?.Value ?? GroupMode.None,
                AllowConvertedBeatmaps = showConvertedBeatmapsButton.Active.Value,
                Ruleset = ruleset.Value,
                Mods = mods.Value,
                SkillTagRadarMode = RightRadarMode.Value,
                CollectionBeatmapMD5Hashes = collectionBeatmapMD5Hashes,
                LocalUserId = isValidUser ? localUser.Value.Id : null,
                LocalUserUsername = isValidUser ? localUser.Value.Username : null,
            };

            if (criteria.Sort == SortMode.SkillAxis && sortAxisDropdown.Current.Value is { } sortAxis)
            {
                criteria.SkillAxisSortSystem = sortAxis.System;
                criteria.SkillAxisSortId = sortAxis.AxisId;
            }

            if (criteria.Group == GroupMode.SkillAxis && groupAxisDropdown.Current.Value is { } groupAxis)
            {
                criteria.SkillAxisGroupSystem = groupAxis.System;
                criteria.SkillAxisGroupId = groupAxis.AxisId;
            }

            if (!difficultyRangeSlider.LowerBound.IsDefault)
                criteria.UserStarDifficulty.Min = difficultyRangeSlider.LowerBound.Value;

            if (!difficultyRangeSlider.UpperBound.IsDefault)
                criteria.UserStarDifficulty.Max = difficultyRangeSlider.UpperBound.Value;

            criteria.RulesetCriteria = ruleset.Value.CreateInstance().CreateRulesetFilterCriteria();

            applyCircleSizeFilter(criteria);

            FilterQueryParser.ApplyQueries(criteria, query);

            ApplyRequiredCriteria?.Invoke(criteria);

            return criteria;
        }

        private void applyCircleSizeFilter(FilterCriteria criteria) => csSelector.ApplyToFilterCriteria(criteria);

        private int criteriaUpdateSuppression;

        private void onSortDirectionChanged(ValueChangedEvent<SortDirection> _) => updateCriteria();

        private void updateCriteria(bool clearScopedSet = true)
        {
            if (criteriaUpdateSuppression > 0)
                return;

            if (clearScopedSet && ScopedBeatmapSet.Value != null)
            {
                songSelect?.UnscopeBeatmapSet();
                // because `ScopedBeatmapSet` has a value change callback bound to it that calls `updateCriteria()` again,
                // we can just do nothing other than clear it to avoid extra work and duplicated `CriteriaChanged` invocations
                return;
            }

            currentCriteria = CreateCriteria();
            CriteriaChanged?.Invoke(currentCriteria);
        }

        /// <summary>
        /// Set the query to the search text box.
        /// </summary>
        /// <param name="query">The string to search.</param>
        public void Search(string query)
        {
            searchTextBox.Current.Value = query;
        }

        public void SaveSearchHistory()
        {
            searchHistorySaveTask?.Cancel();
            saveSearchHistory(searchTextBox.Current.Value);
        }

        private IReadOnlyList<SearchHistoryEntry> loadSearchHistory()
        {
            List<string> pinned = readSearchList(Ez2Setting.SongSelectPinnedSearches);
            List<string> history = readSearchList(Ez2Setting.SongSelectSearchHistory);

            history.RemoveAll(query => pinned.Contains(query, StringComparer.OrdinalIgnoreCase));

            return pinned.Select(query => new SearchHistoryEntry(query, true))
                         .Concat(history.Take(20).Select(query => new SearchHistoryEntry(query, false)))
                         .ToList();
        }

        private List<string> readSearchList(Ez2Setting setting)
        {
            try
            {
                return JsonSerializer.Deserialize<List<string>>(ezConfig.Get<string>(setting)) ?? new List<string>();
            }
            catch (JsonException)
            {
                return new List<string>();
            }
        }

        private void togglePinnedSearch(string query)
        {
            List<string> pinned = readSearchList(Ez2Setting.SongSelectPinnedSearches);
            bool wasPinned = pinned.RemoveAll(item => string.Equals(item, query, StringComparison.OrdinalIgnoreCase)) > 0;

            if (!wasPinned)
            {
                pinned.Insert(0, query);
                List<string> history = readSearchList(Ez2Setting.SongSelectSearchHistory);
                history.RemoveAll(item => string.Equals(item, query, StringComparison.OrdinalIgnoreCase));
                ezConfig.SetValue(Ez2Setting.SongSelectSearchHistory, JsonSerializer.Serialize(history.Take(20)));
            }
            else
            {
                ezConfig.SetValue(Ez2Setting.SongSelectPinnedSearches, JsonSerializer.Serialize(pinned));
                saveSearchHistory(query);
                return;
            }

            ezConfig.SetValue(Ez2Setting.SongSelectPinnedSearches, JsonSerializer.Serialize(pinned));
        }

        private void saveSearchHistory(string query)
        {
            query = query.Trim();
            if (query.Length == 0)
                return;

            List<string> history = readSearchList(Ez2Setting.SongSelectSearchHistory);
            List<string> pinned = readSearchList(Ez2Setting.SongSelectPinnedSearches);

            bool queryIsPinned = pinned.Contains(query, StringComparer.OrdinalIgnoreCase);
            history.RemoveAll(item => pinned.Contains(item, StringComparer.OrdinalIgnoreCase));

            if (queryIsPinned)
            {
                ezConfig.SetValue(Ez2Setting.SongSelectSearchHistory, JsonSerializer.Serialize(history.Take(20)));
                return;
            }

            history.RemoveAll(item => string.Equals(item, query, StringComparison.OrdinalIgnoreCase));
            history.Insert(0, query);
            ezConfig.SetValue(Ez2Setting.SongSelectSearchHistory, JsonSerializer.Serialize(history.Take(20)));
        }

        /// <summary>
        /// Set the query to the search text box.
        /// </summary>
        /// <param name="query">The string to search.</param>
        public void AddToSearch(string query)
        {
            string existingQuery = searchTextBox.Current.Value;

            if (existingQuery.Contains(query))
                return;

            searchTextBox.Current.Value = string.IsNullOrWhiteSpace(existingQuery)
                ? query
                : string.Join(' ', existingQuery.Trim(), query);
        }

        protected override void PopIn()
        {
            this.MoveToX(0, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeIn(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        protected override void PopOut()
        {
            this.MoveToX(150, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeOut(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        internal partial class SongSelectSearchTextBox : ShearedFilterTextBox
        {
            public IBindable<BeatmapSetInfo?> ScopedBeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

            public Action? VisibleResultsAction { get; set; }
            public Action? SaveHistory { get; set; }
            public Func<IReadOnlyList<SearchHistoryEntry>>? LoadHistory { get; set; }
            public Action<string>? TogglePinnedSearch { get; set; }

            private readonly BatchAddToCollectionButton batchAddToCollectionButton;
            private readonly SearchHistoryButton searchHistoryButton;

            public SongSelectSearchTextBox()
            {
                AddInternal(batchAddToCollectionButton = new BatchAddToCollectionButton
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    X = -50,
                    Alpha = 0,
                    TooltipText = "Add all visible beatmaps to collection",
                    Action = () => VisibleResultsAction?.Invoke(),
                });
                AddInternal(searchHistoryButton = new SearchHistoryButton
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Width = 50,
                    Action = ShowSearchHistory,
                });
            }

            public void ShowSearchHistory()
            {
                SaveHistory?.Invoke();
                searchHistoryButton.ShowHistory(LoadHistory?.Invoke() ?? Array.Empty<SearchHistoryEntry>(), query => Current.Value = query, TogglePinnedSearch ?? (_ => { }),
                    LoadHistory ?? (Array.Empty<SearchHistoryEntry>));
            }

            public void UpdateVisibleResultsActionAvailability(bool available)
            {
                batchAddToCollectionButton.Enabled.Value = available;
                batchAddToCollectionButton.FadeTo(available ? 1 : 0, 200, Easing.OutQuint);
            }

            protected override InnerSearchTextBox CreateInnerTextBox() => new InnerTextBox
            {
                ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
            };

            private partial class InnerTextBox : InnerFilterTextBox
            {
                [Resolved]
                private Ez2ConfigManager ezConfig { get; set; } = null!;

                public IBindable<BeatmapSetInfo?> ScopedBeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

                public override bool HandleLeftRightArrows => false;

                public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
                {
                    if (e.Action == GlobalAction.Back
                        && ScopedBeatmapSet.Value == null
                        && ezConfig.Get<bool>(Ez2Setting.SongSelectPreventEscapeSearchClear))
                        return false;

                    if (e.Action == GlobalAction.Back && ScopedBeatmapSet.Value != null)
                        return false;

                    return base.OnPressed(e);
                }

                public override bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
                {
                    // Conflicts with default group navigation keys (shift-left shift-right).
                    if (e.Action == PlatformAction.SelectBackwardChar || e.Action == PlatformAction.SelectForwardChar)
                        return false;

                    // the "cut" platform key binding (shift-delete) conflicts with the beatmap deletion action.
                    if (e.Action == PlatformAction.Cut && e.ShiftPressed && e.CurrentState.Keyboard.Keys.IsPressed(Key.Delete))
                        return false;

                    return base.OnPressed(e);
                }
            }

            private partial class BatchAddToCollectionButton : OsuClickableContainer
            {
                private readonly Box background;

                private Color4 normalColour;
                private Color4 hoverColour;

                public BatchAddToCollectionButton()
                {
                    RelativeSizeAxes = Axes.Y;
                    Width = 50;
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_SHEARED;
                    Masking = true;

                    Child = background = new Box
                    {
                        RelativeSizeAxes = Axes.Both
                    };
                }

                [BackgroundDependencyLoader]
                private void load(OsuColour colours)
                {
                    normalColour = colours.Yellow.Darken(0.45f);
                    hoverColour = colours.Yellow;

                    background.Colour = normalColour;

                    AddInternal(new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Icon = FontAwesome.Solid.Plus,
                                Size = new Vector2(10),
                                Shear = -OsuGame.SHEAR,
                            }
                        }
                    });
                }

                protected override bool OnHover(HoverEvent e)
                {
                    background.FadeColour(hoverColour, 100, Easing.Out);
                    return base.OnHover(e);
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    background.FadeColour(normalColour, 100, Easing.Out);
                    base.OnHoverLost(e);
                }
            }

            private partial class SearchHistoryButton : OsuClickableContainer, IHasPopover
            {
                private IReadOnlyList<SearchHistoryEntry> history = Array.Empty<SearchHistoryEntry>();
                private Action<string>? select;
                private Action<string> togglePin = _ => { };
                private Func<IReadOnlyList<SearchHistoryEntry>> reload = Array.Empty<SearchHistoryEntry>;
                private readonly SpriteIcon icon;

                public override LocalisableString TooltipText => EzSongSelectStrings.SEARCH_HISTORY_TOOLTIP;

                public SearchHistoryButton()
                {
                    RelativeSizeAxes = Axes.Y;
                    Shear = -OsuGame.SHEAR;
                    Child = icon = new SpriteIcon
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Icon = FontAwesome.Solid.Search,
                        Size = new Vector2(16),
                    };
                }

                protected override bool OnHover(HoverEvent e)
                {
                    icon.FadeColour(EzUIStyleV1.FORE, 100, Easing.Out);
                    return base.OnHover(e);
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    icon.FadeColour(Color4.White, 100, Easing.Out);
                    base.OnHoverLost(e);
                }

                public void ShowHistory(IReadOnlyList<SearchHistoryEntry> entries, Action<string> onSelect, Action<string> onTogglePin, Func<IReadOnlyList<SearchHistoryEntry>> reloadHistory)
                {
                    history = entries;
                    select = onSelect;
                    togglePin = onTogglePin;
                    reload = reloadHistory;
                    this.ShowPopover();
                }

                public osu.Framework.Graphics.UserInterface.Popover GetPopover() => new SearchHistoryPopover(
                    history,
                    query =>
                    {
                        select?.Invoke(query);
                        this.HidePopover();
                    },
                    query =>
                    {
                        togglePin(query);
                        history = reload();
                    },
                    () => history);
            }

            private partial class SearchHistoryPopover : OsuPopover
            {
                private const float min_width = 320;
                private const float row_height = 36;

                private IReadOnlyList<SearchHistoryEntry> history;
                private readonly Action<string> select;
                private readonly Action<string> togglePin;
                private readonly Func<IReadOnlyList<SearchHistoryEntry>> reload;
                private FillFlowContainer items = null!;

                public SearchHistoryPopover(IReadOnlyList<SearchHistoryEntry> history, Action<string> select, Action<string> togglePin, Func<IReadOnlyList<SearchHistoryEntry>> reload)
                    : base(withPadding: false)
                {
                    this.history = history;
                    this.select = select;
                    this.togglePin = togglePin;
                    this.reload = reload;

                    Width = min_width;
                    Height = Math.Max(row_height + 16, Math.Min(history.Count, 8) * row_height + 16);
                    Content.Padding = new MarginPadding(8);
                    Content.AutoSizeAxes = Axes.None;
                    Content.RelativeSizeAxes = Axes.Both;
                }

                [BackgroundDependencyLoader]
                private void load()
                {
                    items = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 4),
                    };

                    Child = new OsuScrollContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = items,
                    };

                    rebuildItems();
                }

                private void rebuildItems()
                {
                    items.Clear(false);

                    if (history.Count == 0)
                    {
                        items.Add(new OsuSpriteText
                        {
                            Text = EzSongSelectStrings.SEARCH_HISTORY_EMPTY,
                            Width = min_width - 16,
                            Height = row_height,
                        });
                        return;
                    }

                    foreach (SearchHistoryEntry entry in history)
                    {
                        items.Add(new SearchHistoryItem(entry.Query, entry.IsPinned, () => select(entry.Query), () =>
                        {
                            togglePin(entry.Query);
                            Schedule(() =>
                            {
                                history = reload();
                                Height = Math.Max(row_height + 16, Math.Min(history.Count, 8) * row_height + 16);
                                rebuildItems();
                            });
                        })
                        {
                            Width = min_width - 16,
                            Height = row_height,
                        });
                    }
                }

                private partial class SearchHistoryItem : OsuClickableContainer
                {
                    private readonly Box background;
                    private readonly OsuSpriteText text;

                    public SearchHistoryItem(string query, bool isPinned, Action select, Action togglePin)
                    {
                        Action = select;

                        AddInternal(background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                        });
                        AddInternal(text = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            RelativeSizeAxes = Axes.X,
                            Padding = new MarginPadding { Left = 10, Right = row_height + 6 },
                            Text = query,
                        });
                        AddInternal(new PinButton(isPinned, togglePin)
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            X = -8,
                            Width = row_height,
                            RelativeSizeAxes = Axes.Y,
                        });
                    }

                    [BackgroundDependencyLoader]
                    private void load(OverlayColourProvider colourProvider)
                    {
                        text.Colour = colourProvider.Foreground1;
                        background.Colour = colourProvider.Background5;
                    }

                    protected override bool OnHover(HoverEvent e)
                    {
                        background.FadeTo(0.35f, 100, Easing.OutQuint);
                        return base.OnHover(e);
                    }

                    protected override void OnHoverLost(HoverLostEvent e)
                    {
                        background.FadeTo(0, 100, Easing.OutQuint);
                        base.OnHoverLost(e);
                    }

                    private partial class PinButton : OsuClickableContainer
                    {
                        private readonly SpriteIcon icon;
                        private readonly bool isPinned;

                        public override LocalisableString TooltipText => isPinned
                            ? EzSongSelectStrings.UNPIN_SEARCH_TOOLTIP
                            : EzSongSelectStrings.PIN_SEARCH_TOOLTIP;

                        public PinButton(bool isPinned, Action togglePin)
                        {
                            this.isPinned = isPinned;
                            Action = togglePin;
                            Child = icon = new SpriteIcon
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(14),
                                Icon = FontAwesome.Solid.Thumbtack,
                                Alpha = isPinned ? 1 : 0.55f,
                            };
                        }

                        [BackgroundDependencyLoader]
                        private void load(OsuColour colours)
                        {
                            icon.Colour = isPinned ? colours.Yellow : Color4.White;
                        }
                    }
                }
            }
        }

        internal readonly record struct SearchHistoryEntry(string Query, bool IsPinned);

        private partial class SortModeDropdown : ShearedDropdown<SortMode>
        {
            [Resolved]
            private IBindable<RulesetInfo> ruleset { get; set; } = null!;

            private readonly IBindable<EzRadarDisplayMode> rightRadarMode;

            private Bindable<SortMode> configSortMode { get; } = new Bindable<SortMode>();

            public SortModeDropdown(LocalisableString label, IBindable<EzRadarDisplayMode> rightRadarMode)
                : base(label)
            {
                this.rightRadarMode = rightRadarMode;
            }

            private RulesetInfo? lastRuleset;

            public void NotifyRightRadarModeChanged()
            {
                updateAvailableItems();
                updateCurrentFromConfig();
            }

            public void SyncRuleset()
            {
                if (!ReferenceEquals(lastRuleset, ruleset.Value))
                    RefreshAvailableItems();
            }

            public void RefreshAvailableItems()
            {
                lastRuleset = ruleset.Value;
                updateAvailableItems();
                updateCurrentFromConfig();
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager config)
            {
                config.BindWith(OsuSetting.SongSelectSortingMode, configSortMode);
            }

            protected override void LoadAsyncComplete()
            {
                RefreshAvailableItems();
                configSortMode.BindValueChanged(_ => updateCurrentFromConfig());
                Current.BindValueChanged(currentChanged);

                base.LoadAsyncComplete();
            }

            private void updateAvailableItems()
            {
                bool hasSkillAxes = buildSkillAxisItems(ruleset.Value?.OnlineID ?? -1, rightRadarMode.Value).Count > 0;
                Items = Enum.GetValues<SortMode>().Where(m => m != SortMode.SkillAxis || hasSkillAxes).ToArray();
            }

            private bool synchronisingBindables;

            private void updateCurrentFromConfig()
            {
                if (synchronisingBindables)
                    return;

                synchronisingBindables = true;
                Current.Value = Items.Contains(configSortMode.Value) ? configSortMode.Value : SortMode.Title;
                synchronisingBindables = false;
            }

            private void currentChanged(ValueChangedEvent<SortMode> current)
            {
                if (synchronisingBindables)
                    return;

                // Keep a skill-axis selection out of the upstream config when the active readout has no axes
                // (same pattern as GroupMode.Variant).
                if (current.NewValue == SortMode.SkillAxis && !Items.Contains(SortMode.SkillAxis))
                    return;

                configSortMode.Value = current.NewValue;
            }

            protected override LocalisableString GenerateItemText(SortMode item)
                => item == SortMode.SkillAxis ? EzSongSelectStrings.SKILL_AXIS : item.GetLocalisableDescription();
        }

        private partial class SkillAxisDropdown : ShearedDropdown<SkillAxisDropdownItem>
        {
            public bool HasAxes => Items.Any();

            public SkillAxisDropdown(LocalisableString label)
                : base(label)
            {
            }

            public void SetAxes(IReadOnlyList<SkillAxisDropdownItem> axes, string? preferredConfig)
            {
                Items = axes.ToArray();

                if (axes.Count == 0)
                {
                    Current.Value = null!;
                    return;
                }

                SkillAxisDropdownItem? preferred = null;

                if (tryParseAxisConfig(preferredConfig, out var system, out string axisId))
                    preferred = axes.FirstOrDefault(a => a.System == system && string.Equals(a.AxisId, axisId, StringComparison.Ordinal));

                Current.Value = preferred ?? axes[0];
            }

            protected override LocalisableString GenerateItemText(SkillAxisDropdownItem item) => item.Text;
        }

        private partial class GroupModeDropdown : ShearedDropdown<GroupModeDropdownItem>
        {
            [Resolved]
            private IBindable<RulesetInfo> ruleset { get; set; } = null!;

            private readonly IBindable<EzRadarDisplayMode> rightRadarMode;

            private Bindable<GroupMode> configGroupMode { get; } = new Bindable<GroupMode>();

            public GroupModeDropdown(LocalisableString label, IBindable<EzRadarDisplayMode> rightRadarMode)
                : base(label)
            {
                this.rightRadarMode = rightRadarMode;
            }

            private RulesetInfo? lastRuleset;

            public void NotifyRightRadarModeChanged()
            {
                Schedule(updateAvailableItemsAndCurrent);
            }

            public void SyncRuleset()
            {
                if (!ReferenceEquals(lastRuleset, ruleset.Value))
                    updateAvailableItemsAndCurrent();
            }

            public void RefreshAvailableItems()
            {
                updateAvailableItemsAndCurrent();
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager config)
            {
                config.BindWith(OsuSetting.SongSelectGroupMode, configGroupMode);
            }

            protected override void LoadAsyncComplete()
            {
                // Bindings set up intentionally in `LoadAsyncComplete()` rather than `LoadComplete()` as normal
                // to avoid double-filter on entering song select with the "variant" group mode engaged.
                updateAvailableItemsAndCurrent();
                configGroupMode.BindValueChanged(_ => updateCurrentFromConfig());
                Current.BindValueChanged(currentChanged);

                // Ordering important - base call must run *after* the above bindings
                // because the bindings set up `Items`, and the base call is responsible for calling `GenerateItemText()`.
                base.LoadAsyncComplete();
            }

            private void updateAvailableItemsAndCurrent()
            {
                updatingAvailableItems = true;

                try
                {
                    lastRuleset = ruleset.Value;
                    updateAvailableItems();
                    updateCurrentFromConfig();
                }
                finally
                {
                    updatingAvailableItems = false;
                }
            }

            private void updateAvailableItems()
            {
                var rulesetInstance = ruleset.Value.CreateInstance();
                var items = new List<GroupModeDropdownItem>();

                foreach (var item in Enum.GetValues<GroupMode>())
                {
                    switch (item)
                    {
                        case GroupMode.PP:
                            items.Add(new GroupModeDropdownItem(GroupMode.PP, "PP"));
                            break;

                        case GroupMode.SkillAxis:
                            if (buildSkillAxisItems(ruleset.Value?.OnlineID ?? -1, rightRadarMode.Value).Count == 0)
                                break;

                            items.Add(new GroupModeDropdownItem(GroupMode.SkillAxis, EzSongSelectStrings.SKILL_AXIS));
                            break;

                        default:
                            items.Add(new GroupModeDropdownItem(item, item.GetLocalisableDescription()));
                            break;

                        case GroupMode.Variant:
                            if (rulesetInstance.GameplayVariants.Count() <= 1)
                                break;

                            items.Add(new GroupModeDropdownItem(GroupMode.Variant, rulesetInstance.VariantDescription));
                            break;
                    }
                }

                Menu.Clear();
                Items = items.ToArray();
            }

            private bool updatingAvailableItems;

            private bool synchronisingBindables;

            private void updateCurrentFromConfig()
            {
                if (synchronisingBindables)
                    return;

                synchronisingBindables = true;
                // Only rulesets that actually have variants expose and support the "variant" grouping mode.
                // If it's missing, default to no grouping.
                Current.Value = Items.SingleOrDefault(i => i.Value == configGroupMode.Value) ?? Items.Single(i => i.Value == GroupMode.None);
                synchronisingBindables = false;
            }

            private void currentChanged(ValueChangedEvent<GroupModeDropdownItem> current)
            {
                if (synchronisingBindables || updatingAvailableItems || current.NewValue == null)
                    return;

                // Only rulesets that actually have variants expose and support the "variant" grouping mode.
                // If it's missing, code above will revert to no grouping, which also incurs a `Current` change.
                // However, for better user experience, don't write the new value out to config in this scenario
                // so that the variant grouping is re-engaged on switching to a ruleset that has variant support
                // (this also persists across game restarts).
                if (current.OldValue?.Value == GroupMode.Variant && Items.All(i => i.Value != GroupMode.Variant))
                    return;

                if (current.OldValue?.Value == GroupMode.SkillAxis && Items.All(i => i.Value != GroupMode.SkillAxis))
                    return;

                synchronisingBindables = true;
                configGroupMode.Value = current.NewValue.Value;
                synchronisingBindables = false;
            }

            protected override LocalisableString GenerateItemText(GroupModeDropdownItem item) => item.Text;
        }

        private record GroupModeDropdownItem(GroupMode Value, LocalisableString Text);

        private record SkillAxisDropdownItem(EzAnalysisSystem System, string AxisId, LocalisableString Text);
    }
}
