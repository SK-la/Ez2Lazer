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
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osuTK;
using osuTK.Graphics;
using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 独立模式大厅：以类谱面卡片展示本地卡组、封面、曲目数与缺曲警告，
    /// 提供构建/编辑段位、查看历史成绩及进入卡片舞台的统一入口。
    /// </summary>
    public partial class CourseSelectScreen : OsuScreen
    {
        private readonly CourseScreenNavigationHooks hooks;

        private CourseStore courseStore = null!;
        private OsuTextBox searchBox = null!;
        private OsuSpriteText summaryText = null!;
        private Container warningBanner = null!;
        private OsuSpriteText warningText = null!;
        private FillFlowContainer cardFlow = null!;
        private Container emptyStateContainer = null!;
        private Container loadingContainer = null!;

        private readonly Bindable<string> searchQuery = new Bindable<string>(string.Empty);

        private List<CourseLobbyEntry> loadedEntries = new List<CourseLobbyEntry>();
        private CancellationTokenSource? loadCts;

        [Resolved]
        private FrameworkStorage storage { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved(canBeNull: true)]
        private CourseDatabase? courseDatabase { get; set; }

        [Resolved(canBeNull: true)]
        private CourseScoreIndex? courseScoreIndex { get; set; }

        [Resolved(canBeNull: true)]
        private DanCourseRelationStore? danCourseRelationStore { get; set; }

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        public CourseSelectScreen(CourseScreenNavigationHooks? hooks = null)
        {
            this.hooks = hooks ?? CourseScreenNavigationHooks.Default;
            FooterContent.Value = ScreenFooterContent.Argon();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            courseStore = courseDatabase != null && danCourseRelationStore != null
                ? new CourseStore(storage, courseDatabase, courseScoreIndex, danCourseRelationStore, realm)
                : new CourseStore(storage);

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Bottom = ScreenFooter.HEIGHT },
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"11131C").Opacity(0.92f),
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 32, Top = 24, Bottom = 16 },
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.Distributed),
                        },
                        ColumnDimensions = new[] { new Dimension(GridSizeMode.Distributed) },
                        Content = new[]
                        {
                            new Drawable[] { createHeader() },
                            new Drawable[] { createWarningBanner() },
                            new Drawable[] { createBody() },
                        },
                    },
                },
            };

            searchBox.Current.BindTo(searchQuery);
            searchQuery.BindValueChanged(_ => rebuildCardList());
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            reloadCoursesAsync();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            hideWarningBanner();
            reloadCoursesAsync();
        }

        private Drawable createHeader() => new GridContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Margin = new MarginPadding { Bottom = 14 },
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
                        Spacing = new Vector2(0, 4),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = "Course 段位模式",
                                Font = OsuFont.GetFont(size: 30, weight: FontWeight.Bold),
                                Colour = Color4.White,
                            },
                            summaryText = new OsuSpriteText
                            {
                                Text = "正在加载本地段位卡组...",
                                Font = OsuFont.GetFont(size: 14),
                                Colour = Color4.White.Opacity(0.72f),
                            },
                        },
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(10, 0),
                        Children = new Drawable[]
                        {
                            searchBox = new OsuTextBox
                            {
                                Width = 240,
                                Height = 40,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                PlaceholderText = "搜索段位名称...",
                            },
                            new RoundedButton
                            {
                                Width = 112,
                                Height = 40,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = "历史成绩",
                                BackgroundColour = Color4Extensions.FromHex(@"2B4657"),
                                Action = () => openHistory(null),
                            },
                            new RoundedButton
                            {
                                Width = 132,
                                Height = 40,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = "+ 构建段位",
                                BackgroundColour = Color4Extensions.FromHex(@"4D6EF5"),
                                Action = () => openBuilder(null),
                            },
                        },
                    },
                },
            },
        };

        private Drawable createWarningBanner()
        {
            warningBanner = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Margin = new MarginPadding { Bottom = 12 },
                Masking = true,
                CornerRadius = 8,
                Alpha = 0,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex(@"5C1B22").Opacity(0.95f),
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Horizontal,
                        Padding = new MarginPadding { Horizontal = 14, Vertical = 10 },
                        Spacing = new Vector2(8, 0),
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Size = new Vector2(16),
                                Icon = FontAwesome.Solid.ExclamationTriangle,
                                Colour = Color4Extensions.FromHex(@"FF8A8E"),
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                            },
                            warningText = new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium),
                                Colour = Color4.White,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                            },
                        },
                    },
                },
            };

            return warningBanner;
        }

        private Drawable createBody() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Children = new Drawable[]
            {
                new OsuScrollContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Child = cardFlow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 12),
                        Padding = new MarginPadding { Bottom = 20 },
                    },
                },
                emptyStateContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                    Child = new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 12),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Text = "还没有本地段位卡组",
                                Font = OsuFont.GetFont(size: 24, weight: FontWeight.Bold),
                                Colour = Color4.White,
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Text = "挑选 Mania 本地谱面编排固定顺序连打，支持自选封面与跨曲血量继承。",
                                Font = OsuFont.GetFont(size: 14),
                                Colour = Color4.White.Opacity(0.7f),
                            },
                            new RoundedButton
                            {
                                Width = 180,
                                Height = 42,
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Text = "+ 构建第一个段位",
                                BackgroundColour = Color4Extensions.FromHex(@"4D6EF5"),
                                Action = () => openBuilder(null),
                            },
                        },
                    },
                },
                loadingContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                    Child = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = "正在读取本地段位与谱面索引...",
                        Font = OsuFont.GetFont(size: 16),
                        Colour = Color4.White.Opacity(0.75f),
                    },
                },
            },
        };

        private void reloadCoursesAsync()
        {
            loadCts?.Cancel();
            loadCts?.Dispose();
            loadCts = new CancellationTokenSource();
            var token = loadCts.Token;

            loadingContainer.FadeIn(120);

            Task.Run(() =>
            {
                var definitions = courseStore.LoadAllDefinitions()
                                             .OrderBy(static d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                                             .ToList();

                var allMd5s = new HashSet<string>(StringComparer.Ordinal);

                foreach (var def in definitions)
                {
                    if (!string.IsNullOrWhiteSpace(def.CoverBeatmapMd5))
                        allMd5s.Add(def.CoverBeatmapMd5);

                    foreach (var track in def.Tracks)
                    {
                        if (!string.IsNullOrWhiteSpace(track.BeatmapMd5))
                            allMd5s.Add(track.BeatmapMd5);
                    }
                }

                var resolvedByMd5 = CourseBeatmapLookup.ResolveByMd5(realm, allMd5s);
                var entries = new List<CourseLobbyEntry>(definitions.Count);

                foreach (var def in definitions)
                {
                    BeatmapInfo? cover = null;

                    if (!string.IsNullOrWhiteSpace(def.CoverBeatmapMd5))
                        resolvedByMd5.TryGetValue(def.CoverBeatmapMd5.Trim().ToLowerInvariant(), out cover);

                    var missing = CourseBeatmapLookup.FindMissingTracks(def, resolvedByMd5);
                    int clears = CountClearedRuns(courseStore.LoadRunResults(def.CourseId, def.ContentHash));

                    entries.Add(new CourseLobbyEntry(def, cover, missing, clears));
                }

                return entries;
            }, token).ContinueWith(t =>
            {
                if (token.IsCancellationRequested || t.IsFaulted)
                    return;

                Schedule(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    loadedEntries = t.GetResultSafely();
                    loadingContainer.Hide();
                    rebuildCardList();
                });
            }, TaskScheduler.Default);
        }

        internal static int CountClearedRuns(IEnumerable<CourseRunResult> runs)
            => runs.Count(run => !run.RelationInvalid
                                  && run.Status == CourseRunStatus.Cleared
                                  && !string.IsNullOrWhiteSpace(run.EnvironmentSnapshotJson)
                                  && run.TrackResults.Count > 0
                                  && run.TrackResults.All(track => track.State == CourseTrackState.Passed && track.ScoreId.HasValue));

        private void rebuildCardList()
        {
            cardFlow.Clear();

            string query = searchQuery.Value.Trim();

            var filtered = string.IsNullOrEmpty(query)
                ? loadedEntries
                : loadedEntries.Where(e =>
                    e.Definition.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || e.Definition.Description.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

            int missingCourseCount = loadedEntries.Count(static e => e.MissingTracks.Count > 0);
            summaryText.Text = missingCourseCount > 0
                ? $"共 {loadedEntries.Count} 个本地段位（其中 {missingCourseCount} 个存在缺曲） · 跨曲血量继承"
                : $"共 {loadedEntries.Count} 个本地段位 · 固定顺序连打与跨曲血量继承";

            if (loadedEntries.Count == 0)
            {
                emptyStateContainer.FadeIn(150);
                return;
            }

            emptyStateContainer.Hide();

            if (filtered.Count == 0)
            {
                cardFlow.Add(new OsuSpriteText
                {
                    Text = $"未找到包含「{query}」的段位。",
                    Font = OsuFont.GetFont(size: 16),
                    Colour = Color4.White.Opacity(0.7f),
                    Margin = new MarginPadding { Top = 24 },
                });
                return;
            }

            foreach (var entry in filtered)
            {
                cardFlow.Add(new CourseDeckCard(
                    entry.Definition,
                    entry.CoverBeatmap,
                    entry.MissingTracks,
                    entry.ClearCount,
                    onLaunch: _ => tryLaunchCourse(entry),
                    onEdit: openBuilder,
                    onHistory: openHistory,
                    onDelete: _ => confirmDeleteCourse(entry)));
            }
        }

        private void tryLaunchCourse(CourseLobbyEntry entry)
        {
            if (entry.Definition.Tracks.Count == 0)
            {
                showWarning($"段位「{entry.Definition.Name}」未包含任何曲目，请先点击编辑添加谱面。");
                return;
            }

            if (entry.MissingTracks.Count > 0)
            {
                string missingSummary = CourseBeatmapLookup.FormatMissingTrackSummary(entry.MissingTracks);
                showWarning($"无法启动「{entry.Definition.Name}」：缺少 {entry.MissingTracks.Count} 首谱面（{missingSummary}）");
                return;
            }

            hideWarningBanner();
            this.Push(new CourseStageScreen(entry.Definition, courseStore, hooks));
        }

        private void openBuilder(CourseDefinition? existing)
        {
            hideWarningBanner();
            this.Push(new CourseBuilderScreen(courseStore, existing));
        }

        private void openHistory(CourseDefinition? course)
        {
            hideWarningBanner();

            if (hooks.HistoryScreenFactory != null)
            {
                this.Push(hooks.HistoryScreenFactory(course, courseStore));
                return;
            }

            this.Push(new CourseHistoryScreen(course, courseStore));
        }

        private void confirmDeleteCourse(CourseLobbyEntry entry)
        {
            string courseName = string.IsNullOrWhiteSpace(entry.Definition.Name) ? "未命名段位" : entry.Definition.Name;

            void performDelete()
            {
                courseStore.DeleteCourse(entry.Definition.CourseId);
                loadedEntries.RemoveAll(e => e.Definition.CourseId == entry.Definition.CourseId);
                hideWarningBanner();
                rebuildCardList();

                notifications?.Post(new SimpleNotification
                {
                    Text = $"已删除段位「{courseName}」。",
                    Icon = FontAwesome.Solid.Trash,
                });
            }

            if (dialogOverlay != null)
                dialogOverlay.Push(new DeleteCourseDialog(courseName, entry.ClearCount, performDelete));
            else
                performDelete();
        }

        private void showWarning(string message)
        {
            warningText.Text = message;
            warningBanner.FadeIn(150, Easing.OutQuint);

            notifications?.Post(new SimpleNotification
            {
                Text = message,
                Icon = FontAwesome.Solid.ExclamationTriangle,
                IconColour = Color4Extensions.FromHex(@"FF7B7F"),
            });
        }

        private void hideWarningBanner()
        {
            warningBanner.FadeOut(120);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                loadCts?.Cancel();
                loadCts?.Dispose();
                loadCts = null;
                courseStore?.Dispose();
            }

            base.Dispose(isDisposing);
        }

        private sealed record CourseLobbyEntry(
            CourseDefinition Definition,
            BeatmapInfo? CoverBeatmap,
            IReadOnlyList<CourseTrackEntry> MissingTracks,
            int ClearCount);

        private sealed partial class DeleteCourseDialog : DeletionDialog
        {
            public DeleteCourseDialog(string courseName, int clearCount, Action onConfirm)
            {
                HeaderText = $"确认删除段位「{courseName}」？";
                BodyText = clearCount > 0
                    ? $"将同时移除该段位的 {clearCount} 条历史段位成绩（不会删除主曲库中的单曲成绩与回放）。"
                    : "将永久删除该段位定义（不会删除主曲库中的单曲成绩与回放）。";
                DangerousAction = onConfirm;
            }
        }
    }
}
