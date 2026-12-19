// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Mania 段位独立编组器：参考 BMS 独立三栏选歌壳层（来源筛选 / 本地 Mania 谱面列表 / 段位编组与封面指定），
    /// 直接读取 Mania 原生本地库，保存时计算内容哈希并落盘至 <see cref="CourseStore"/>。
    /// </summary>
    public partial class CourseBuilderScreen : OsuScreen
    {
        private const int initial_page_size = 120;
        private const int page_step = 120;
        private const float row_height = 28;

        private readonly CourseStore courseStore;
        private readonly CourseDefinition? existingCourse;
        private readonly Action<CourseDefinition>? onSaved;

        private readonly List<CourseTrackEntry> selectedTracks = new List<CourseTrackEntry>();
        private string? selectedCoverMd5;

        private List<CourseBuilderChartItem> allManiaCharts = new List<CourseBuilderChartItem>();
        private List<CourseBuilderChartItem> filteredCharts = new List<CourseBuilderChartItem>();
        private List<SourceFilterOption> sourceOptions = new List<SourceFilterOption>();

        private int selectedSourceIndex;
        private int selectedListIndex;
        private int visibleChartLimit = initial_page_size;
        private BuilderFocusPane focusPane = BuilderFocusPane.List;
        private BuilderSortMode sortMode = BuilderSortMode.StarAscending;
        private CourseDanPreset selectedDanPreset = CourseDanPreset.FollowGlobal;

        private readonly Bindable<string> searchQuery = new Bindable<string>(string.Empty);
        private CancellationTokenSource? loadCts;

        private OsuTextBox searchBox = null!;
        private OsuTextBox nameBox = null!;
        private OsuTextBox descriptionBox = null!;
        private RoundedButton sortButton = null!;
        private RoundedButton danPresetButton = null!;
        private OsuSpriteText listHeaderText = null!;
        private OsuSpriteText deckHeaderText = null!;
        private OsuSpriteText validationText = null!;
        private OsuSpriteText coverCaptionText = null!;
        private Container coverPreviewHost = null!;
        private Container sourcePanel = null!;
        private Container listPanel = null!;
        private Container deckPanel = null!;
        private FillFlowContainer sourceFlow = null!;
        private FillFlowContainer listFlow = null!;
        private FillFlowContainer deckFlow = null!;
        private RoundedButton saveButton = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        public CourseBuilderScreen(
            CourseStore courseStore,
            CourseDefinition? existingCourse = null,
            Action<CourseDefinition>? onSaved = null)
        {
            this.courseStore = courseStore ?? throw new ArgumentNullException(nameof(courseStore));
            this.existingCourse = existingCourse;
            this.onSaved = onSaved;

            if (existingCourse != null)
            {
                foreach (var track in existingCourse.Tracks)
                {
                    selectedTracks.Add(new CourseTrackEntry
                    {
                        BeatmapMd5 = track.BeatmapMd5,
                        Snapshot = new CourseBeatmapSnapshot
                        {
                            RulesetShortName = track.Snapshot.RulesetShortName,
                            Artist = track.Snapshot.Artist,
                            Title = track.Snapshot.Title,
                            Author = track.Snapshot.Author,
                            DifficultyName = track.Snapshot.DifficultyName,
                            StarRating = track.Snapshot.StarRating,
                            Length = track.Snapshot.Length,
                            Bpm = track.Snapshot.Bpm,
                        },
                    });
                }

                selectedCoverMd5 = existingCourse.CoverBeatmapMd5;
            }

            selectedDanPreset = existingCourse?.DanPreset ?? CourseDanPreset.FollowGlobal;

            FooterContent.Value = ScreenFooterContent.Argon();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Bottom = ScreenFooter.HEIGHT },
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"10131C").Opacity(0.94f),
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 16, Top = 14, Bottom = 12 },
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.Distributed),
                        },
                        ColumnDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                        Content = new[]
                        {
                            new Drawable[] { createTopBar() },
                            new Drawable[] { createThreePaneShell() },
                        },
                    },
                },
            };

            nameBox.Text = existingCourse?.Name ?? string.Empty;
            descriptionBox.Text = existingCourse?.Description ?? string.Empty;

            searchBox.Current.BindTo(searchQuery);
            searchQuery.BindValueChanged(_ =>
            {
                visibleChartLimit = initial_page_size;
                applyFilterAndSort();
            });

            nameBox.Current.BindValueChanged(_ => updateValidationState());

            refreshDeckPanel();
            updatePaneFocusVisuals();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            loadManiaLibraryAsync();
        }

        private Drawable createTopBar() => new GridContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Margin = new MarginPadding { Bottom = 10 },
            ColumnDimensions = new[]
            {
                new Dimension(GridSizeMode.Distributed),
                new Dimension(GridSizeMode.AutoSize),
            },
            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
            Content = new[]
            {
                new Drawable[]
                {
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 3),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = existingCourse == null ? "构建段位 · Mania 编组器" : $"编辑段位 · {existingCourse.Name}",
                                Font = OsuFont.GetFont(size: 22, weight: FontWeight.Bold),
                                Colour = Color4.White,
                            },
                            new OsuSpriteText
                            {
                                Text = "↑↓ 选择  ←→ 切换筛选/曲库  Enter 添加曲目  点击右侧「封面」指定卡组封面  Esc 返回",
                                Font = OsuFont.Default.With(size: 12),
                                Colour = Color4.White.Opacity(0.62f),
                            },
                        },
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(8, 0),
                        Children = new Drawable[]
                        {
                            searchBox = new OsuTextBox
                            {
                                Width = 300,
                                Height = 36,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                PlaceholderText = "搜索标题 / 曲师 / 谱师 / 难度 / 键数...",
                            },
                            sortButton = new RoundedButton
                            {
                                Width = 128,
                                Height = 36,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = formatSortLabel(),
                                BackgroundColour = Color4Extensions.FromHex(@"2B3650"),
                                Action = cycleSortMode,
                            },
                        },
                    },
                },
            },
        };

        private Drawable createThreePaneShell() => new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            ColumnDimensions = new[]
            {
                new Dimension(GridSizeMode.Relative, 0.21f),
                new Dimension(GridSizeMode.Absolute, 10),
                new Dimension(GridSizeMode.Relative, 0.43f),
                new Dimension(GridSizeMode.Absolute, 10),
                new Dimension(GridSizeMode.Distributed),
            },
            RowDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
            Content = new[]
            {
                new Drawable[]
                {
                    sourcePanel = createSourcePane(),
                    Empty(),
                    listPanel = createChartListPane(),
                    Empty(),
                    deckPanel = createDeckEditorPane(),
                },
            },
        };

        private Container createSourcePane() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 8,
            BorderColour = Color4Extensions.FromHex(@"60A5FA"),
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.36f),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(10),
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.Distributed),
                    },
                    ColumnDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = "来源与筛选（Mania 本地库）",
                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                Colour = Color4.White.Opacity(0.8f),
                                Margin = new MarginPadding { Bottom = 8 },
                            },
                        },
                        new Drawable[]
                        {
                            new OsuScrollContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = sourceFlow = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 3),
                                },
                            },
                        },
                    },
                },
            },
        };

        private Container createChartListPane() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 8,
            BorderColour = Color4Extensions.FromHex(@"60A5FA"),
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.36f),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(10),
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.Distributed),
                    },
                    ColumnDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            listHeaderText = new OsuSpriteText
                            {
                                Text = "正在扫描本地 Mania 谱面...",
                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                Colour = Color4.White.Opacity(0.82f),
                                Margin = new MarginPadding { Bottom = 8 },
                            },
                        },
                        new Drawable[]
                        {
                            new OsuScrollContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = listFlow = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 2),
                                },
                            },
                        },
                    },
                },
            },
        };

        private Container createDeckEditorPane() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 8,
            BorderThickness = 1,
            BorderColour = Color4.White.Opacity(0.14f),
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.42f),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(12),
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.Distributed),
                        new Dimension(GridSizeMode.AutoSize),
                    },
                    ColumnDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 82,
                                Margin = new MarginPadding { Bottom = 10 },
                                Masking = true,
                                CornerRadius = 8,
                                Children = new Drawable[]
                                {
                                    coverPreviewHost = new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = ColourInfo.GradientVertical(Color4.Black.Opacity(0.25f), Color4.Black.Opacity(0.78f)),
                                    },
                                    coverCaptionText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.BottomLeft,
                                        Origin = Anchor.BottomLeft,
                                        Margin = new MarginPadding { Left = 10, Bottom = 8 },
                                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                                        Colour = Color4.White,
                                    },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 6),
                                Margin = new MarginPadding { Bottom = 10 },
                                Children = new Drawable[]
                                {
                                    nameBox = new OsuTextBox
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 36,
                                        PlaceholderText = "段位名称（必填）...",
                                    },
                                    descriptionBox = new OsuTextBox
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 32,
                                        PlaceholderText = "备注（可选，不改变段位内容哈希）...",
                                    },
                                    danPresetButton = new RoundedButton
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 32,
                                        Text = CourseDanPresetResolver.GetSummary(selectedDanPreset),
                                        BackgroundColour = Color4Extensions.FromHex(@"2B3650"),
                                        Action = cycleDanPreset,
                                    },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            deckHeaderText = new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                Colour = Color4.White.Opacity(0.85f),
                                Margin = new MarginPadding { Bottom = 6 },
                            },
                        },
                        new Drawable[]
                        {
                            new OsuScrollContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = deckFlow = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 6),
                                },
                            },
                        },
                        new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 8),
                                Margin = new MarginPadding { Top = 10 },
                                Children = new Drawable[]
                                {
                                    validationText = new OsuSpriteText
                                    {
                                        Font = OsuFont.GetFont(size: 12),
                                        Colour = Color4Extensions.FromHex(@"FFB4A2"),
                                    },
                                    new GridContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 40,
                                        ColumnDimensions = new[]
                                        {
                                            new Dimension(GridSizeMode.Relative, 0.36f),
                                            new Dimension(GridSizeMode.Absolute, 8),
                                            new Dimension(GridSizeMode.Distributed),
                                        },
                                        RowDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                                        Content = new[]
                                        {
                                            new Drawable[]
                                            {
                                                new RoundedButton
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Text = "取消",
                                                    BackgroundColour = Color4Extensions.FromHex(@"363B4D"),
                                                    Action = () => this.Exit(),
                                                },
                                                Empty(),
                                                saveButton = new RoundedButton
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Text = "保存段位",
                                                    BackgroundColour = Color4Extensions.FromHex(@"2E8B57"),
                                                    Action = saveCourse,
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };

        private void loadManiaLibraryAsync()
        {
            loadCts?.Cancel();
            loadCts?.Dispose();
            loadCts = new CancellationTokenSource();
            var token = loadCts.Token;

            Task.Run(() => CourseBeatmapLookup.LoadAllLocalManiaCharts(realm), token).ContinueWith(t =>
            {
                if (token.IsCancellationRequested || t.IsFaulted)
                    return;

                Schedule(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    allManiaCharts = t.GetResultSafely();
                    rebuildSourceOptions();
                    applyFilterAndSort();
                });
            }, TaskScheduler.Default);
        }

        private void rebuildSourceOptions()
        {
            var options = new List<SourceFilterOption>
            {
                new SourceFilterOption($"全部 Mania 谱面 ({allManiaCharts.Count})", null, null, null),
            };

            foreach (var group in allManiaCharts.GroupBy(static c => c.KeyCount).OrderBy(static g => g.Key))
                options.Add(new SourceFilterOption($"{group.Key}K ({group.Count()})", group.Key, null, null));

            options.Add(new SourceFilterOption("难度 < 3.0★", null, null, 3.0));
            options.Add(new SourceFilterOption("难度 3.0 – 5.0★", null, 3.0, 5.0));
            options.Add(new SourceFilterOption("难度 5.0 – 7.0★", null, 5.0, 7.0));
            options.Add(new SourceFilterOption("难度 7.0★+", null, 7.0, null));

            sourceOptions = options;
            selectedSourceIndex = Math.Clamp(selectedSourceIndex, 0, Math.Max(0, sourceOptions.Count - 1));
            renderSourceRows();
        }

        private void renderSourceRows()
        {
            sourceFlow.Clear();

            for (int i = 0; i < sourceOptions.Count; i++)
            {
                int index = i;
                var option = sourceOptions[i];
                bool selected = index == selectedSourceIndex;

                sourceFlow.Add(new BuilderSelectableRow(
                    selected,
                    focusPane == BuilderFocusPane.Source,
                    option.Label,
                    () =>
                    {
                        selectedSourceIndex = index;
                        focusPane = BuilderFocusPane.Source;
                        visibleChartLimit = initial_page_size;
                        renderSourceRows();
                        updatePaneFocusVisuals();
                        applyFilterAndSort();
                    }));
            }
        }

        private void applyFilterAndSort()
        {
            IEnumerable<CourseBuilderChartItem> query = allManiaCharts;

            if (sourceOptions.Count > 0 && selectedSourceIndex >= 0 && selectedSourceIndex < sourceOptions.Count)
            {
                var opt = sourceOptions[selectedSourceIndex];

                if (opt.KeyCount.HasValue)
                    query = query.Where(c => c.KeyCount == opt.KeyCount.Value);

                if (opt.MinStar.HasValue)
                    query = query.Where(c => c.StarRating >= opt.MinStar.Value);

                if (opt.MaxStar.HasValue)
                    query = query.Where(c => c.StarRating < opt.MaxStar.Value);
            }

            string rawSearch = searchQuery.Value.Trim();

            if (!string.IsNullOrEmpty(rawSearch))
            {
                string[] terms = rawSearch.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                query = query.Where(c => terms.All(term => c.SearchIndex.Contains(term, StringComparison.Ordinal)));
            }

            query = sortMode switch
            {
                BuilderSortMode.StarDescending => query.OrderByDescending(static c => c.StarRating).ThenBy(static c => c.DisplayTitle, StringComparer.CurrentCultureIgnoreCase),
                BuilderSortMode.TitleAscending => query.OrderBy(static c => c.DisplayTitle, StringComparer.CurrentCultureIgnoreCase).ThenBy(static c => c.StarRating),
                BuilderSortMode.KeyCountAscending => query.OrderBy(static c => c.KeyCount).ThenBy(static c => c.StarRating),
                BuilderSortMode.BpmDescending => query.OrderByDescending(static c => c.Bpm).ThenBy(static c => c.StarRating),
                _ => query.OrderBy(static c => c.StarRating).ThenBy(static c => c.DisplayTitle, StringComparer.CurrentCultureIgnoreCase),
            };

            filteredCharts = query.ToList();
            selectedListIndex = filteredCharts.Count == 0 ? 0 : Math.Clamp(selectedListIndex, 0, filteredCharts.Count - 1);
            renderChartList();
        }

        private void renderChartList()
        {
            listFlow.Clear();

            listHeaderText.Text = filteredCharts.Count == 0
                ? "本地 Mania 谱面（0 首匹配）"
                : $"本地 Mania 谱面（共 {filteredCharts.Count} 首 · 双击或按 Enter 添加）";

            if (filteredCharts.Count == 0)
            {
                listFlow.Add(new OsuSpriteText
                {
                    Text = allManiaCharts.Count == 0 ? "本地库中暂无 Mania 谱面。" : "没有符合当前筛选条件的 Mania 谱面。",
                    Font = OsuFont.GetFont(size: 14),
                    Colour = Color4.White.Opacity(0.62f),
                    Margin = new MarginPadding { Top = 12, Left = 6 },
                });
                return;
            }

            var inDeckMd5 = new HashSet<string>(
                selectedTracks.Select(static t => t.BeatmapMd5.Trim().ToLowerInvariant()),
                StringComparer.Ordinal);

            int renderCount = Math.Min(filteredCharts.Count, visibleChartLimit);

            for (int i = 0; i < renderCount; i++)
            {
                int index = i;
                var item = filteredCharts[i];
                bool selected = index == selectedListIndex;
                bool alreadyInDeck = inDeckMd5.Contains(item.Md5);

                listFlow.Add(new BuilderChartListRow(
                    item,
                    selected,
                    focusPane == BuilderFocusPane.List,
                    alreadyInDeck,
                    onSelect: () =>
                    {
                        selectedListIndex = index;
                        focusPane = BuilderFocusPane.List;
                        updatePaneFocusVisuals();
                        renderChartList();
                    },
                    onAdd: () => addChartToDeck(item)));
            }

            if (filteredCharts.Count > renderCount)
            {
                int remaining = filteredCharts.Count - renderCount;
                listFlow.Add(new RoundedButton
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 34,
                    Margin = new MarginPadding { Top = 6 },
                    Text = $"加载更多（剩余 {remaining} 首）",
                    BackgroundColour = Color4Extensions.FromHex(@"2B3650"),
                    Action = () =>
                    {
                        visibleChartLimit += page_step;
                        renderChartList();
                    },
                });
            }
        }

        private void addChartToDeck(CourseBuilderChartItem item)
        {
            var entry = CourseBeatmapLookup.CreateTrackEntry(item);
            selectedTracks.Add(entry);

            if (string.IsNullOrWhiteSpace(selectedCoverMd5))
                selectedCoverMd5 = entry.BeatmapMd5;

            refreshDeckPanel();
            renderChartList();
        }

        private void removeTrackAt(int index)
        {
            if (index < 0 || index >= selectedTracks.Count)
                return;

            string removedMd5 = selectedTracks[index].BeatmapMd5;
            selectedTracks.RemoveAt(index);

            if (string.Equals(selectedCoverMd5, removedMd5, StringComparison.OrdinalIgnoreCase)
                && !selectedTracks.Any(t => string.Equals(t.BeatmapMd5, removedMd5, StringComparison.OrdinalIgnoreCase)))
            {
                selectedCoverMd5 = selectedTracks.Count > 0 ? selectedTracks[0].BeatmapMd5 : null;
            }

            refreshDeckPanel();
            renderChartList();
        }

        private void moveTrack(int index, int delta)
        {
            int target = index + delta;

            if (index < 0 || index >= selectedTracks.Count || target < 0 || target >= selectedTracks.Count)
                return;

            (selectedTracks[index], selectedTracks[target]) = (selectedTracks[target], selectedTracks[index]);
            refreshDeckPanel();
        }

        private void setCoverTrack(string md5)
        {
            selectedCoverMd5 = md5;
            refreshDeckPanel();
        }

        private void refreshDeckPanel()
        {
            deckHeaderText.Text = $"段位曲目顺序（共 {selectedTracks.Count} 首）";

            updateCoverPreview();
            deckFlow.Clear();

            if (selectedTracks.Count == 0)
            {
                deckFlow.Add(new OsuSpriteText
                {
                    Text = "从左侧双击或点击「+」添加 Mania 谱面（推荐 4 首）。",
                    Font = OsuFont.GetFont(size: 13),
                    Colour = Color4.White.Opacity(0.6f),
                    Margin = new MarginPadding { Top = 8 },
                });
            }
            else
            {
                var availableMd5s = new HashSet<string>(allManiaCharts.Select(static c => c.Md5), StringComparer.Ordinal);

                for (int i = 0; i < selectedTracks.Count; i++)
                {
                    int index = i;
                    var track = selectedTracks[i];
                    bool isCover = !string.IsNullOrWhiteSpace(selectedCoverMd5)
                                   && string.Equals(selectedCoverMd5, track.BeatmapMd5, StringComparison.OrdinalIgnoreCase);
                    bool missing = allManiaCharts.Count > 0
                                   && !availableMd5s.Contains(track.BeatmapMd5.Trim().ToLowerInvariant())
                                   && CourseBeatmapLookup.TryFindLocal(beatmaps, track.BeatmapMd5) == null;

                    deckFlow.Add(createDeckTrackRow(index, track, isCover, missing));
                }
            }

            updateValidationState();
        }

        private void updateCoverPreview()
        {
            coverPreviewHost.Clear();

            BeatmapInfo? coverBeatmap = CourseBeatmapLookup.TryFindLocal(beatmaps, selectedCoverMd5);
            coverPreviewHost.Child = new CourseCoverSprite(coverBeatmap);

            int coverIndex = -1;

            if (!string.IsNullOrWhiteSpace(selectedCoverMd5))
            {
                for (int i = 0; i < selectedTracks.Count; i++)
                {
                    if (string.Equals(selectedTracks[i].BeatmapMd5, selectedCoverMd5, StringComparison.OrdinalIgnoreCase))
                    {
                        coverIndex = i;
                        break;
                    }
                }
            }

            if (coverIndex >= 0)
            {
                var track = selectedTracks[coverIndex];
                string title = string.IsNullOrWhiteSpace(track.Snapshot.Title) ? track.BeatmapMd5 : track.Snapshot.Title;
                coverCaptionText.Text = coverBeatmap != null
                    ? $"封面：#{coverIndex + 1} {title}"
                    : $"封面：#{coverIndex + 1} {title}（本地谱面缺失，降级默认背景）";
            }
            else
            {
                coverCaptionText.Text = "封面：默认背景（添加曲目后可指定组内任意曲目作封面）";
            }
        }

        private Drawable createDeckTrackRow(int index, CourseTrackEntry track, bool isCover, bool missing)
        {
            string title = string.IsNullOrWhiteSpace(track.Snapshot.Title) ? track.BeatmapMd5 : track.Snapshot.Title;
            string diff = string.IsNullOrWhiteSpace(track.Snapshot.DifficultyName) ? string.Empty : $" [{track.Snapshot.DifficultyName}]";
            string sub = missing
                ? "本地缺曲（保存后将触发缺曲标红）"
                : $"{track.Snapshot.Artist} · ★{track.Snapshot.StarRating:0.00} · BPM {track.Snapshot.Bpm:0.#}";

            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 52,
                Masking = true,
                CornerRadius = 6,
                BorderThickness = isCover || missing ? 1.5f : 0,
                BorderColour = missing ? Color4Extensions.FromHex(@"E5484D") : Color4Extensions.FromHex(@"F5C451"),
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = missing
                            ? Color4Extensions.FromHex(@"401820")
                            : isCover ? Color4Extensions.FromHex(@"2A3048") : Color4Extensions.FromHex(@"1C2233"),
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 8, Vertical = 6 },
                        ColumnDimensions = new[]
                        {
                            new Dimension(GridSizeMode.Absolute, 28),
                            new Dimension(GridSizeMode.Distributed),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        RowDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = $"#{index + 1}",
                                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
                                    Colour = isCover ? Color4Extensions.FromHex(@"FFD166") : Color4.White.Opacity(0.75f),
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Direction = FillDirection.Vertical,
                                    Padding = new MarginPadding { Right = 6 },
                                    Children = new Drawable[]
                                    {
                                        new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Text = $"{title}{diff}",
                                            Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                                            Colour = Color4.White,
                                        },
                                        new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Text = sub,
                                            Font = OsuFont.GetFont(size: 11),
                                            Colour = missing ? Color4Extensions.FromHex(@"FF9B9E") : Color4.White.Opacity(0.65f),
                                        },
                                    },
                                },
                                new FillFlowContainer
                                {
                                    AutoSizeAxes = Axes.Both,
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(4, 0),
                                    Children = new Drawable[]
                                    {
                                        createCompactActionButton(
                                            isCover ? "★封面" : "设封面",
                                            52,
                                            isCover ? Color4Extensions.FromHex(@"B8860B") : Color4Extensions.FromHex(@"303B56"),
                                            () => setCoverTrack(track.BeatmapMd5)),
                                        createCompactActionButton(
                                            "↑",
                                            26,
                                            Color4Extensions.FromHex(@"303B56"),
                                            () => moveTrack(index, -1),
                                            enabled: index > 0),
                                        createCompactActionButton(
                                            "↓",
                                            26,
                                            Color4Extensions.FromHex(@"303B56"),
                                            () => moveTrack(index, 1),
                                            enabled: index < selectedTracks.Count - 1),
                                        createCompactActionButton(
                                            "×",
                                            26,
                                            Color4Extensions.FromHex(@"7A2834"),
                                            () => removeTrackAt(index)),
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private static RoundedButton createCompactActionButton(string label, float width, Color4 background, Action action, bool enabled = true)
        {
            var button = new RoundedButton
            {
                Width = width,
                Height = 28,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Text = label,
                BackgroundColour = background,
                Action = action,
            };

            button.Enabled.Value = enabled;
            return button;
        }

        private void updateValidationState()
        {
            string name = nameBox.Text.Trim();

            if (string.IsNullOrEmpty(name))
            {
                validationText.Text = "请输入段位名称后保存。";
                saveButton.Enabled.Value = false;
                return;
            }

            if (selectedTracks.Count == 0)
            {
                validationText.Text = "至少需要添加 1 首 Mania 谱面。";
                saveButton.Enabled.Value = false;
                return;
            }

            validationText.Text = string.Empty;
            saveButton.Enabled.Value = true;
        }

        private void saveCourse()
        {
            string name = nameBox.Text.Trim();

            if (string.IsNullOrEmpty(name) || selectedTracks.Count == 0)
            {
                updateValidationState();
                return;
            }

            string? coverMd5 = selectedCoverMd5;

            if (string.IsNullOrWhiteSpace(coverMd5)
                || !selectedTracks.Any(t => string.Equals(t.BeatmapMd5, coverMd5, StringComparison.OrdinalIgnoreCase)))
            {
                coverMd5 = selectedTracks[0].BeatmapMd5;
            }

            var definition = new CourseDefinition
            {
                CourseId = existingCourse?.CourseId ?? Guid.NewGuid(),
                Name = name,
                Description = descriptionBox.Text.Trim(),
                CoverBeatmapMd5 = coverMd5,
                DanPreset = selectedDanPreset == CourseDanPreset.FollowGlobal ? null : selectedDanPreset,
                Tracks = selectedTracks.ToList(),
            };

            definition.ContentHash = CourseContentHash.Compute(definition);
            courseStore.SaveDefinition(definition);

            notifications?.Post(new SimpleNotification
            {
                Text = $"段位「{definition.Name}」（{definition.Tracks.Count} 曲）已保存。",
                Icon = FontAwesome.Solid.CheckCircle,
                IconColour = Color4Extensions.FromHex(@"4ADE80"),
            });

            onSaved?.Invoke(definition);
            this.Exit();
        }

        private void cycleSortMode()
        {
            sortMode = sortMode switch
            {
                BuilderSortMode.StarAscending => BuilderSortMode.StarDescending,
                BuilderSortMode.StarDescending => BuilderSortMode.TitleAscending,
                BuilderSortMode.TitleAscending => BuilderSortMode.KeyCountAscending,
                BuilderSortMode.KeyCountAscending => BuilderSortMode.BpmDescending,
                _ => BuilderSortMode.StarAscending,
            };

            sortButton.Text = formatSortLabel();
            applyFilterAndSort();
        }

        private string formatSortLabel() => sortMode switch
        {
            BuilderSortMode.StarDescending => "排序：星数 ↓",
            BuilderSortMode.TitleAscending => "排序：标题",
            BuilderSortMode.KeyCountAscending => "排序：键数",
            BuilderSortMode.BpmDescending => "排序：BPM ↓",
            _ => "排序：星数 ↑",
        };

        private void cycleDanPreset()
        {
            var values = Enum.GetValues<CourseDanPreset>();
            selectedDanPreset = values[(Array.IndexOf(values, selectedDanPreset) + 1) % values.Length];
            danPresetButton.Text = CourseDanPresetResolver.GetSummary(selectedDanPreset);
        }

        private void updatePaneFocusVisuals()
        {
            sourcePanel.BorderThickness = focusPane == BuilderFocusPane.Source ? 2 : 1;
            sourcePanel.BorderColour = focusPane == BuilderFocusPane.Source
                ? Color4Extensions.FromHex(@"60A5FA")
                : Color4.White.Opacity(0.14f);

            listPanel.BorderThickness = focusPane == BuilderFocusPane.List ? 2 : 1;
            listPanel.BorderColour = focusPane == BuilderFocusPane.List
                ? Color4Extensions.FromHex(@"60A5FA")
                : Color4.White.Opacity(0.14f);
        }

        private bool anyTextBoxFocused => searchBox.HasFocus || nameBox.HasFocus || descriptionBox.HasFocus;

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (anyTextBoxFocused)
                return base.OnKeyDown(e);

            switch (e.Key)
            {
                case Key.Up:
                    if (focusPane == BuilderFocusPane.Source)
                    {
                        if (sourceOptions.Count > 0)
                        {
                            selectedSourceIndex = (selectedSourceIndex - 1 + sourceOptions.Count) % sourceOptions.Count;
                            visibleChartLimit = initial_page_size;
                            renderSourceRows();
                            applyFilterAndSort();
                        }
                    }
                    else if (filteredCharts.Count > 0)
                    {
                        selectedListIndex = Math.Max(0, selectedListIndex - 1);
                        renderChartList();
                    }

                    return true;

                case Key.Down:
                    if (focusPane == BuilderFocusPane.Source)
                    {
                        if (sourceOptions.Count > 0)
                        {
                            selectedSourceIndex = (selectedSourceIndex + 1) % sourceOptions.Count;
                            visibleChartLimit = initial_page_size;
                            renderSourceRows();
                            applyFilterAndSort();
                        }
                    }
                    else if (filteredCharts.Count > 0)
                    {
                        selectedListIndex = Math.Min(filteredCharts.Count - 1, selectedListIndex + 1);
                        if (selectedListIndex >= visibleChartLimit)
                            visibleChartLimit = selectedListIndex + page_step;
                        renderChartList();
                    }

                    return true;

                case Key.Left:
                    focusPane = BuilderFocusPane.Source;
                    updatePaneFocusVisuals();
                    renderSourceRows();
                    renderChartList();
                    return true;

                case Key.Right:
                    focusPane = BuilderFocusPane.List;
                    updatePaneFocusVisuals();
                    renderSourceRows();
                    renderChartList();
                    return true;

                case Key.Enter:
                case Key.KeypadEnter:
                    if (focusPane == BuilderFocusPane.Source)
                    {
                        focusPane = BuilderFocusPane.List;
                        updatePaneFocusVisuals();
                        renderSourceRows();
                        renderChartList();
                    }
                    else if (selectedListIndex >= 0 && selectedListIndex < filteredCharts.Count)
                    {
                        addChartToDeck(filteredCharts[selectedListIndex]);
                    }

                    return true;
            }

            return base.OnKeyDown(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                loadCts?.Cancel();
                loadCts?.Dispose();
                loadCts = null;
            }

            base.Dispose(isDisposing);
        }

        private enum BuilderFocusPane
        {
            Source,
            List,
        }

        private enum BuilderSortMode
        {
            StarAscending,
            StarDescending,
            TitleAscending,
            KeyCountAscending,
            BpmDescending,
        }

        private sealed record SourceFilterOption(string Label, int? KeyCount, double? MinStar, double? MaxStar);

        private sealed partial class BuilderSelectableRow : OsuClickableContainer
        {
            public BuilderSelectableRow(bool selected, bool paneFocused, string label, Action onClick)
            {
                RelativeSizeAxes = Axes.X;
                Height = 28;
                Action = onClick;

                Child = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 4,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = selected
                                ? Color4Extensions.FromHex(@"60A5FA").Opacity(paneFocused ? 0.36f : 0.2f)
                                : Color4.Transparent,
                        },
                        new TruncatingSpriteText
                        {
                            RelativeSizeAxes = Axes.X,
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Padding = new MarginPadding { Horizontal = 8 },
                            Text = label,
                            Font = OsuFont.GetFont(size: 13, weight: selected ? FontWeight.SemiBold : FontWeight.Regular),
                            Colour = selected ? Color4.White : Color4.White.Opacity(0.82f),
                        },
                    },
                };
            }
        }

        private sealed partial class BuilderChartListRow : CompositeDrawable
        {
            private readonly Action onSelect;
            private readonly Action onAdd;
            private double lastClickTime;

            public BuilderChartListRow(
                CourseBuilderChartItem item,
                bool selected,
                bool paneFocused,
                bool alreadyInDeck,
                Action onSelect,
                Action onAdd)
            {
                this.onSelect = onSelect;
                this.onAdd = onAdd;

                RelativeSizeAxes = Axes.X;
                Height = row_height;

                InternalChild = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 4,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = selected
                                ? Color4Extensions.FromHex(@"60A5FA").Opacity(paneFocused ? 0.34f : 0.18f)
                                : alreadyInDeck
                                    ? Color4Extensions.FromHex(@"22C55E").Opacity(0.1f)
                                    : Color4.Transparent,
                        },
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Horizontal = 6 },
                            ColumnDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 36),
                                new Dimension(GridSizeMode.Absolute, 52),
                                new Dimension(GridSizeMode.Distributed),
                                new Dimension(GridSizeMode.Relative, 0.24f),
                                new Dimension(GridSizeMode.Absolute, 48),
                            },
                            RowDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = $"{item.KeyCount}K",
                                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold),
                                        Colour = Color4Extensions.FromHex(@"7DD3FC"),
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = $"★{item.StarRating:0.00}",
                                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                                        Colour = Color4Extensions.FromHex(@"FDE047"),
                                    },
                                    new TruncatingSpriteText
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Padding = new MarginPadding { Right = 8 },
                                        Text = $"{item.DisplayTitle} [{item.DifficultyName}]",
                                        Font = OsuFont.GetFont(size: 13),
                                        Colour = Color4.White,
                                    },
                                    new TruncatingSpriteText
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Padding = new MarginPadding { Right = 6 },
                                        Text = item.DisplayArtist,
                                        Font = OsuFont.GetFont(size: 12),
                                        Colour = Color4.White.Opacity(0.65f),
                                    },
                                    new RoundedButton
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 22,
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Text = alreadyInDeck ? "+1" : "+",
                                        BackgroundColour = alreadyInDeck
                                            ? Color4Extensions.FromHex(@"256347")
                                            : Color4Extensions.FromHex(@"3B5BDB"),
                                        Action = onAdd,
                                    },
                                },
                            },
                        },
                    },
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                double now = Clock.CurrentTime;

                if (now - lastClickTime < 350)
                {
                    lastClickTime = 0;
                    onAdd();
                    return true;
                }

                lastClickTime = now;
                onSelect();
                return true;
            }
        }
    }
}
