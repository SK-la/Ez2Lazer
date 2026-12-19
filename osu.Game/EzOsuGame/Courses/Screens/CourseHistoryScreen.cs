// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Game.Database;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 历史通关记录页：按卡组时间倒序列出已保存的 <see cref="CourseRunResult"/>，
    /// 对与当前卡组 <see cref="CourseDefinition.ContentHash"/> 不一致的条目明确标识「旧版本卡组」，
    /// 点击条目进入 <see cref="CourseResultsScreen"/>。
    /// </summary>
    public partial class CourseHistoryScreen : OsuScreen, IKeyBindingHandler<GlobalAction>
    {
        private readonly CourseDefinition? targetCourse;
        private readonly CourseStore? storeOverride;
        private readonly Func<CourseRunResult, CourseDefinition?, OsuScreen>? resultsScreenFactory;

        private CourseStore? resolvedStore;
        private bool ownsStore;
        private FillFlowContainer rowsFlow = null!;
        private OsuSpriteText summaryText = null!;
        private Container emptyPlaceholder = null!;

        [Resolved(canBeNull: true)]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        [Resolved(canBeNull: true)]
        private CourseDatabase? courseDatabase { get; set; }

        [Resolved(canBeNull: true)]
        private CourseScoreIndex? courseScoreIndex { get; set; }

        [Resolved(canBeNull: true)]
        private DanCourseRelationStore? danCourseRelationStore { get; set; }

        [Resolved(canBeNull: true)]
        private RealmAccess? realm { get; set; }

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Aquamarine);

        /// <summary>
        /// 创建 Course 历史记录页。
        /// </summary>
        /// <param name="course">可选目标卡组；传入时仅列出该卡组历史成绩，为 <see langword="null"/> 时聚合列出所有已知卡组的通关记录。</param>
        /// <param name="store">可选持久化存储实例；未提供时自动通过依赖注入的 <see cref="FrameworkStorage"/> 构造。</param>
        /// <param name="resultsScreenFactory">可选总成绩页工厂；未提供时默认推入 <see cref="CourseResultsScreen"/>。</param>
        public CourseHistoryScreen(
            CourseDefinition? course = null,
            CourseStore? store = null,
            Func<CourseRunResult, CourseDefinition?, OsuScreen>? resultsScreenFactory = null)
        {
            targetCourse = course;
            storeOverride = store;
            this.resultsScreenFactory = resultsScreenFactory;

            FooterContent.Value = ScreenFooterContent.Argon();
        }

        [BackgroundDependencyLoader(true)]
        private void load(FrameworkStorage? storage)
        {
            Padding = new MarginPadding { Bottom = EzUIStyleV1.FOOTER_HEIGHT };

            if (storeOverride != null)
            {
                resolvedStore = storeOverride;
            }
            else if (storage != null)
            {
                resolvedStore = courseDatabase != null && danCourseRelationStore != null && realm != null
                    ? new CourseStore(storage, courseDatabase, courseScoreIndex, danCourseRelationStore, realm)
                    : new CourseStore(storage);
                ownsStore = true;
            }

            string titleText = targetCourse != null && !string.IsNullOrWhiteSpace(targetCourse.Name)
                ? $"{targetCourse.Name} · 历史成绩"
                : "Course 历史成绩";

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4Extensions.FromHex("#0F131A").Opacity(0.92f),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 82),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 28, Top = 16, Bottom = 8 },
                                Children = new Drawable[]
                                {
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 4),
                                        Children = new Drawable[]
                                        {
                                            new TruncatingSpriteText
                                            {
                                                Anchor = Anchor.TopLeft,
                                                Origin = Anchor.TopLeft,
                                                MaxWidth = 680,
                                                Text = titleText,
                                                Font = OsuFont.GetFont(size: 24, weight: FontWeight.Bold),
                                                Colour = Color4.White,
                                            },
                                            summaryText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.TopLeft,
                                                Origin = Anchor.TopLeft,
                                                Font = OsuFont.GetFont(size: 13),
                                                Colour = Color4Extensions.FromHex("#94A3B8"),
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
                                Children = new Drawable[]
                                {
                                    new OsuScrollContainer(Direction.Vertical)
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        ScrollbarVisible = true,
                                        Child = rowsFlow = new FillFlowContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Vertical,
                                            Spacing = new Vector2(0, 10),
                                            Padding = new MarginPadding { Horizontal = 28, Vertical = 12 },
                                        },
                                    },
                                    emptyPlaceholder = new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Alpha = 0,
                                        Child = new FillFlowContainer
                                        {
                                            Anchor = Anchor.Centre,
                                            Origin = Anchor.Centre,
                                            AutoSizeAxes = Axes.Both,
                                            Direction = FillDirection.Vertical,
                                            Spacing = new Vector2(0, 8),
                                            Children = new Drawable[]
                                            {
                                                new OsuSpriteText
                                                {
                                                    Anchor = Anchor.TopCentre,
                                                    Origin = Anchor.TopCentre,
                                                    Text = "暂无 Course 通关记录",
                                                    Font = OsuFont.GetFont(size: 20, weight: FontWeight.SemiBold),
                                                    Colour = Color4Extensions.FromHex("#CBD5E1"),
                                                },
                                                new OsuSpriteText
                                                {
                                                    Anchor = Anchor.TopCentre,
                                                    Origin = Anchor.TopCentre,
                                                    Text = "完整通关卡组全部曲目后，总成绩与各曲明细将保存在此处。",
                                                    Font = OsuFont.GetFont(size: 14),
                                                    Colour = Color4Extensions.FromHex("#94A3B8"),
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

            Reload();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            Reload();
        }

        /// <summary>重新从本地 <see cref="CourseStore"/> 读取并按时间倒序刷新历史列表。</summary>
        public void Reload()
        {
            rowsFlow.Clear();

            var entries = loadHistoryEntries();
            summaryText.Text = entries.Count > 0
                ? $"共 {entries.Count} 条通关记录 · 按时间倒序（点击查看方案 B+ 总成绩详情）"
                : "暂无历史记录";

            if (entries.Count == 0)
            {
                emptyPlaceholder.Show();
                return;
            }

            emptyPlaceholder.Hide();

            foreach (var (run, definition) in entries)
            {
                rowsFlow.Add(new CourseHistoryRow(
                    run,
                    () => openRunResults(run, definition),
                    resolvedStore != null ? () => confirmDeleteRun(run) : null));
            }
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat || !this.IsCurrentScreen())
                return false;

            if (e.Action == GlobalAction.QuickExit)
            {
                this.Exit();
                return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private List<(CourseRunResult Run, CourseDefinition? Definition)> loadHistoryEntries()
        {
            if (resolvedStore == null)
                return new List<(CourseRunResult Run, CourseDefinition? Definition)>();

            return LoadHistoryEntries(resolvedStore, targetCourse);
        }

        internal static List<(CourseRunResult Run, CourseDefinition? Definition)> LoadHistoryEntries(CourseStore store, CourseDefinition? targetCourse)
        {
            ArgumentNullException.ThrowIfNull(store);
            var entries = new List<(CourseRunResult Run, CourseDefinition? Definition)>();

            if (targetCourse != null)
            {
                var latestDefinition = store.LoadDefinition(targetCourse.CourseId) ?? targetCourse;
                var runs = store.LoadRunResults(latestDefinition.CourseId, latestDefinition.ContentHash);

                foreach (var run in runs)
                    entries.Add((run, latestDefinition));

                return entries;
            }

            var definitions = store.LoadAllDefinitions();

            foreach (var definition in definitions)
            {
                var runs = store.LoadRunResults(definition.CourseId, definition.ContentHash);

                foreach (var run in runs)
                    entries.Add((run, definition));
            }

            return entries
                   .OrderByDescending(e => e.Run.Date)
                   .ToList();
        }

        internal static string GetVerifiedModsSummary(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);

            if (run.RelationInvalid)
                return "运行关系不可用";

            if (!run.TrackResults.Any(track => track.State == CourseTrackState.Passed && track.ScoreId.HasValue))
                return "Mod 不可用";

            if (string.IsNullOrWhiteSpace(run.EnvironmentSnapshotJson))
                return "运行环境不可用";

            if (string.IsNullOrWhiteSpace(run.ModsJson))
                return "NoMod";

            try
            {
                var mods = JsonConvert.DeserializeObject<APIMod[]>(run.ModsJson);
                if (mods == null)
                    return "Mod 不可用";

                var acronyms = mods.Select(m => m.Acronym).Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();
                return acronyms.Length > 0 ? string.Join('+', acronyms) : "NoMod";
            }
            catch (JsonException)
            {
                return "Mod 不可用";
            }
        }

        internal static bool HasVerifiedStatistics(CourseRunResult run)
            => !run.RelationInvalid
               && run.TrackResults.Count > 0
               && run.TrackResults.All(track => track.State == CourseTrackState.Passed && track.ScoreId.HasValue);

        internal static string GetRunStatusText(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);
            return run.RelationInvalid
                ? "关系不可用"
                : run.Status switch
                {
                    CourseRunStatus.Failed => "中途失败",
                    CourseRunStatus.Aborted => "主动中止",
                    _ => "已通关",
                };
        }

        internal static string GetRunDiagnosticText(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);
            return run.RelationInvalid && !string.IsNullOrWhiteSpace(run.InvalidReason)
                ? $"关系原因：{run.InvalidReason}"
                : string.Empty;
        }

        private void openRunResults(CourseRunResult run, CourseDefinition? definition)
        {
            if (!this.IsCurrentScreen())
                return;

            var screen = resultsScreenFactory?.Invoke(run, definition)
                         ?? new CourseResultsScreen(
                             run,
                             currentCourseContentHash: definition?.ContentHash,
                             store: resolvedStore);

            this.Push(screen);
        }

        private void confirmDeleteRun(CourseRunResult run)
        {
            if (resolvedStore == null)
                return;

            void performDelete()
            {
                resolvedStore.DeleteRun(run.RunId);
                Reload();

                notifications?.Post(new SimpleNotification
                {
                    Text = "已删除该条段位成绩。",
                    Icon = FontAwesome.Solid.Trash,
                });
            }

            if (dialogOverlay != null)
                dialogOverlay.Push(new DeleteCourseRunDialog(run, performDelete));
            else
                performDelete();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && ownsStore)
                resolvedStore?.Dispose();

            base.Dispose(isDisposing);
        }

        private sealed partial class CourseHistoryRow : OsuClickableContainer
        {
            private static readonly Color4 idle_colour = Color4Extensions.FromHex("#181E29").Opacity(0.92f);
            private static readonly Color4 hover_colour = Color4Extensions.FromHex("#222C3C").Opacity(0.96f);

            private readonly Box background;

            public CourseHistoryRow(CourseRunResult run, Action onClick, Action? onDelete = null)
            {
                Anchor = Anchor.TopLeft;
                Origin = Anchor.TopLeft;
                RelativeSizeAxes = Axes.X;
                Height = 76;
                Masking = true;
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE;
                Action = onClick;

                string courseName = string.IsNullOrWhiteSpace(run.CourseName) ? "Course" : run.CourseName;
                string dateText = run.Date != default ? run.Date.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "—";
                string modsSummary = GetVerifiedModsSummary(run);
                bool allPassedScoresAvailable = HasVerifiedStatistics(run);
                double clampedHealth = allPassedScoresAvailable ? Math.Clamp(run.Aggregate.EndHealth, 0, 1) : 0;
                var healthColour = CourseScorePanelContainer.GetHealthColour(clampedHealth);
                string status = GetRunStatusText(run);
                int passedCount = run.TrackResults.Count(track => track.State == CourseTrackState.Passed && track.ScoreId.HasValue);

                var titleChildren = new List<Drawable>
                {
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        MaxWidth = 360,
                        Text = courseName,
                        Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                        Colour = Color4.White,
                    },
                };

                if (run.IsOutdatedVersion)
                {
                    titleChildren.Add(new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.X,
                        Height = 20,
                        Masking = true,
                        CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = Color4Extensions.FromHex("#F59E0B").Opacity(0.22f),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Margin = new MarginPadding { Horizontal = 8 },
                                Text = "旧版本卡组",
                                Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                                Colour = Color4Extensions.FromHex("#FBBF24"),
                            },
                        },
                    });
                }

                titleChildren.Add(new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    AutoSizeAxes = Axes.X,
                    Height = 20,
                    Masking = true,
                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = (run.RelationInvalid
                                ? Color4Extensions.FromHex("#FBBF24")
                                : run.Status == CourseRunStatus.Cleared
                                ? Color4Extensions.FromHex("#4ADE80")
                                : Color4Extensions.FromHex("#F87171")).Opacity(0.18f),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Margin = new MarginPadding { Horizontal = 8 },
                            Text = status,
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                            Colour = run.RelationInvalid
                                ? Color4Extensions.FromHex("#FBBF24")
                                : run.Status == CourseRunStatus.Cleared
                                ? Color4Extensions.FromHex("#4ADE80")
                                : Color4Extensions.FromHex("#F87171"),
                        },
                    },
                });

                string diagnostic = GetRunDiagnosticText(run);
                string subtitle = $"{dateText}  ·  已核验 {passedCount} 曲  ·  {modsSummary}"
                                  + (diagnostic.Length > 0 ? $"  ·  {diagnostic}" : string.Empty);

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = idle_colour,
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 20 },
                        Children = new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(16, 0),
                                Children = new Drawable[]
                                {
                                    new Container
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(52, 26),
                                        Child = run.RelationInvalid
                                            ? new OsuSpriteText
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                Text = "—",
                                                Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                                                Colour = Color4Extensions.FromHex("#FBBF24"),
                                            }
                                            : new DrawableRank(run.Aggregate.Rank),
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 4),
                                        Children = new Drawable[]
                                        {
                                            new FillFlowContainer
                                            {
                                                Anchor = Anchor.TopLeft,
                                                Origin = Anchor.TopLeft,
                                                AutoSizeAxes = Axes.Both,
                                                Direction = FillDirection.Horizontal,
                                                Spacing = new Vector2(8, 0),
                                                Children = titleChildren,
                                            },
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.TopLeft,
                                                Origin = Anchor.TopLeft,
                                                Text = subtitle,
                                                Font = OsuFont.GetFont(size: 13),
                                                Colour = Color4Extensions.FromHex("#94A3B8"),
                                            },
                                        },
                                    },
                                },
                            },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(20, 0),
                                Children = createRightChildren(run, clampedHealth, healthColour, allPassedScoresAvailable, onDelete),
                            },
                        },
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                background.FadeColour(hover_colour, 140, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                background.FadeColour(idle_colour, 140, Easing.OutQuint);
                base.OnHoverLost(e);
            }

            private static Drawable[] createRightChildren(CourseRunResult run, double clampedHealth, Color4 healthColour, bool allPassedScoresAvailable, Action? onDelete)
            {
                var items = new List<Drawable>
                {
                    createMetricColumn("总分", allPassedScoresAvailable ? run.Aggregate.TotalScore.ToString("N0") : "不可用", Color4.White),
                    createMetricColumn("总准度", allPassedScoresAvailable ? run.Aggregate.OverallAccuracy.FormatAccuracy().ToString() : "不可用", Color4Extensions.FromHex("#38BDF8")),
                    createMetricColumn("余血", allPassedScoresAvailable ? $"{clampedHealth * 100:0.0}%" : "不可用", allPassedScoresAvailable ? healthColour : Color4Extensions.FromHex("#FBBF24")),
                };

                if (onDelete != null)
                {
                    items.Add(new RoundedButton
                    {
                        Width = 72,
                        Height = 32,
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Text = "删除",
                        BackgroundColour = Color4Extensions.FromHex("#8B2635"),
                        Action = onDelete,
                    });
                }

                return items.ToArray();
            }

            private static Drawable createMetricColumn(string label, string value, Color4 colour) => new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 2),
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        Text = label,
                        Font = OsuFont.GetFont(size: 11),
                        Colour = Color4Extensions.FromHex("#94A3B8"),
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        Text = value,
                        Font = OsuFont.Numeric.With(size: 18),
                        Colour = colour,
                    },
                },
            };

        }
    }

    /// <summary>删除单条段位成绩的二次确认弹窗（仅清理 Course 成绩，不影响主 Realm 单曲成绩与回放）。</summary>
    internal sealed partial class DeleteCourseRunDialog : DeletionDialog
    {
        public DeleteCourseRunDialog(CourseRunResult run, Action onConfirm)
        {
            string courseName = string.IsNullOrWhiteSpace(run.CourseName) ? "Course" : run.CourseName;
            string dateText = run.Date != default ? run.Date.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "—";
            HeaderText = $"确认删除「{courseName}」的这条段位成绩？";
            BodyText = $"记录时间：{dateText} · 总分 {run.Aggregate.TotalScore:N0}。删除后不可恢复，但不会删除主曲库中的单曲成绩与回放。";
            DangerousAction = onConfirm;
        }
    }
}
