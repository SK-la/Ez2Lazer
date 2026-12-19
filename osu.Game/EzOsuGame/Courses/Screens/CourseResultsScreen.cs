// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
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
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play.HUD;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 方案 B+ 总成绩单 &amp; 历史详情页：顶部轻量总览条 + 主体保序 <see cref="CourseScorePanelContainer"/>，
    /// 底边栏仅提供「返回」（回 Course 大厅或上一页），不提供任何单曲 Retry 按钮。
    /// </summary>
    public partial class CourseResultsScreen : OsuScreen, IKeyBindingHandler<GlobalAction>
    {
        private CourseRunResult run;
        private readonly string? currentCourseContentHash;
        private readonly Action? onBack;
        private readonly CourseStore? storeOverride;

        private CourseStore? resolvedStore;
        private IReadOnlyDictionary<Guid, ScoreInfo> verifiedScores = new Dictionary<Guid, ScoreInfo>();
        private GameplayEnvironment? storedEnvironment;
        private bool ownsStore;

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

        /// <summary>从刚通关的 <see cref="CourseSession"/> 创建总成绩页，保留局内冻结的判定/血槽模式与 Mod。</summary>
        public CourseResultsScreen(CourseSession session, CourseRunResult run, Action? onBack = null)
            : this(
                run,
                session?.Definition.ContentHash,
                onBack)
        {
            ArgumentNullException.ThrowIfNull(session);
        }

        /// <summary>从通关记录或历史存档创建总成绩页。</summary>
        public CourseResultsScreen(
            CourseRunResult run,
            string? currentCourseContentHash = null,
            Action? onBack = null,
            CourseStore? store = null)
        {
            this.run = run ?? throw new ArgumentNullException(nameof(run));
            this.currentCourseContentHash = currentCourseContentHash;
            this.onBack = onBack;
            storeOverride = store;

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

            var projection = CreateVerifiedProjection(resolvedStore, run, currentCourseContentHash);
            run = projection.Run;
            storedEnvironment = projection.Environment;
            verifiedScores = projection.Scores;

            bool isOutdated = resolveIsOutdatedVersion();
            var (mods, modAcronyms) = resolveModsForDisplay(verifiedScores);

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
                        new Dimension(GridSizeMode.Absolute, 122),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Horizontal = 24, Top = 14, Bottom = 8 },
                                Child = createOverviewBar(isOutdated, mods, modAcronyms),
                            },
                        },
                        new Drawable[]
                        {
                            new CourseScorePanelContainer(
                                run.TrackResults,
                                frozenEnvironment: storedEnvironment,
                                verifiedScores: verifiedScores,
                                allowReplay: CanProvideReplay(run, storedEnvironment, verifiedScores)),
                        },
                    },
                },
            };
        }

        public override bool OnBackButton()
        {
            if (onBack != null)
            {
                onBack();
                return true;
            }

            return false;
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat || !this.IsCurrentScreen())
                return false;

            if (e.Action == GlobalAction.QuickExit)
            {
                if (onBack != null)
                    onBack();
                else
                    this.Exit();

                return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private bool resolveIsOutdatedVersion()
        {
            if (run.IsOutdatedVersion)
                return true;

            string? expectedHash = currentCourseContentHash;
            if (string.IsNullOrEmpty(expectedHash) && run.CourseId != Guid.Empty)
                expectedHash = resolvedStore?.LoadDefinition(run.CourseId)?.ContentHash;

            return !string.IsNullOrEmpty(expectedHash)
                   && !string.Equals(run.ContentHash, expectedHash, StringComparison.Ordinal);
        }

        private void confirmDeleteRun()
        {
            if (resolvedStore == null || !this.IsCurrentScreen())
                return;

            void performDelete()
            {
                resolvedStore.DeleteRun(run.RunId);

                notifications?.Post(new SimpleNotification
                {
                    Text = "已删除该条段位成绩。",
                    Icon = FontAwesome.Solid.Trash,
                });

                if (onBack != null)
                    onBack();
                else if (this.IsCurrentScreen())
                    this.Exit();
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

        private (IReadOnlyList<Mod> Mods, IReadOnlyList<string> Acronyms) resolveModsForDisplay(IReadOnlyDictionary<Guid, ScoreInfo> verifiedScores)
        {
            var firstTrack = run.TrackResults.OrderBy(t => t.Order)
                                             .FirstOrDefault(t => t.ScoreId.HasValue && verifiedScores.ContainsKey(t.ScoreId.Value));
            if (firstTrack?.ScoreId is not { } scoreId)
                return (Array.Empty<Mod>(), Array.Empty<string>());

            var mods = verifiedScores[scoreId].Mods;
            var acronyms = mods.Select(m => m.Acronym).ToArray();

            return (mods, acronyms);
        }

        private static CourseRunResult createUnavailableRun(CourseRunResult source)
        {
            return new CourseRunResult
            {
                RunId = source.RunId,
                CourseId = source.CourseId,
                CourseName = source.CourseName,
                ContentHash = source.ContentHash,
                Date = source.Date,
                Status = source.Status,
                IsOutdatedVersion = source.IsOutdatedVersion,
                RelationInvalid = source.RelationInvalid,
                InvalidReason = source.InvalidReason,
                TrackResults = source.TrackResults.Select(track => new CourseTrackResult
                {
                    Order = track.Order,
                    BeatmapMd5 = track.BeatmapMd5,
                    ScoreId = track.ScoreId,
                    ScoreHash = track.ScoreHash,
                    State = CourseTrackState.ImportFailed,
                    InvalidReason = track.InvalidReason,
                    Snapshot = track.Snapshot,
                    Date = track.Date,
                    StartHealth = track.StartHealth,
                    EndHealth = track.EndHealth,
                }).ToList(),
            };
        }

        internal static (CourseRunResult Run, IReadOnlyDictionary<Guid, ScoreInfo> Scores, GameplayEnvironment? Environment) CreateVerifiedProjection(
            CourseStore? store,
            CourseRunResult source,
            string? currentContentHash)
        {
            ArgumentNullException.ThrowIfNull(source);

            CourseRunResult? persisted = store?.LoadRunResults(source.CourseId, currentContentHash)
                                              .FirstOrDefault(candidate => candidate.RunId == source.RunId);
            CourseRunResult run = persisted ?? createUnavailableRun(source);
            if (persisted == null && store != null)
            {
                var diagnostic = store.LoadRunRelationDiagnostic(source.CourseId, source.RunId, source.ContentHash);
                run.RelationInvalid = diagnostic.IsInvalid;
                run.InvalidReason = diagnostic.InvalidReason;

                if (diagnostic.IsInvalid)
                {
                    foreach (var track in run.TrackResults)
                        track.InvalidReason = diagnostic.InvalidReason;
                }
            }
            var scores = new Dictionary<Guid, ScoreInfo>();

            if (store != null)
            {
                foreach (var track in run.TrackResults)
                {
                    if (store.LoadVerifiedScore(run, track) is { } score)
                        scores[score.ID] = score;
                }
            }

            var environment = store?.LoadVerifiedRunEnvironment(run.CourseId, run.RunId, run.ContentHash);
            return (run, scores, environment);
        }

        internal static string GetRunStatusText(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);
            return run.RelationInvalid
                ? "关系不可用"
                : run.Status switch
                {
                    CourseRunStatus.Cleared => "已通关",
                    CourseRunStatus.Failed => "中途失败",
                    CourseRunStatus.Aborted => "主动中止",
                    _ => "进行中",
                };
        }

        internal static string GetRunDiagnosticText(CourseRunResult run)
        {
            ArgumentNullException.ThrowIfNull(run);
            return run.RelationInvalid && !string.IsNullOrWhiteSpace(run.InvalidReason)
                ? $"原因 {run.InvalidReason}"
                : string.Empty;
        }

        internal static bool CanProvideReplay(
            CourseRunResult run,
            GameplayEnvironment? environment,
            IReadOnlyDictionary<Guid, ScoreInfo> verifiedScores)
        {
            ArgumentNullException.ThrowIfNull(run);
            ArgumentNullException.ThrowIfNull(verifiedScores);

            return run.Status == CourseRunStatus.Cleared
                   && !run.RelationInvalid
                   && environment != null
                   && run.TrackResults.Count > 0
                   && run.TrackResults.All(track => track.State == CourseTrackState.Passed
                                                    && track.ScoreId.HasValue
                                                    && verifiedScores.ContainsKey(track.ScoreId.Value));
        }

        private Drawable createOverviewBar(bool isOutdated, IReadOnlyList<Mod> mods, IReadOnlyList<string> modAcronyms)
        {
            string courseName = string.IsNullOrWhiteSpace(run.CourseName) ? "Course" : run.CourseName;
            string dateText = run.Date != default ? run.Date.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "—";
            double clampedHealth = Math.Clamp(run.Aggregate.EndHealth, 0, 1);
            var healthColour = CourseScorePanelContainer.GetHealthColour(clampedHealth);

            var titleChildren = new List<Drawable>
            {
                new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(56, 28),
                    Child = run.RelationInvalid
                        ? new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Text = "—",
                            Font = OsuFont.GetFont(size: 20, weight: FontWeight.Bold),
                            Colour = Color4Extensions.FromHex("#FBBF24"),
                        }
                        : new DrawableRank(run.Aggregate.Rank),
                },
                new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    MaxWidth = 340,
                    Text = courseName,
                    Font = OsuFont.GetFont(size: 22, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
            };

            if (isOutdated)
                titleChildren.Add(createPill("旧版本卡组", Color4Extensions.FromHex("#F59E0B")));

            if (run.RelationInvalid)
                titleChildren.Add(createPill(GetRunStatusText(run), Color4Extensions.FromHex("#FBBF24")));
            else if (run.Status != CourseRunStatus.Cleared)
            {
                string statusText = run.Status == CourseRunStatus.Failed ? "中途失败" : "主动中止";
                titleChildren.Add(createPill(statusText, Color4Extensions.FromHex("#F87171")));
            }

            if (verifiedScores.Count == 0
                || storedEnvironment == null
                || run.TrackResults.Any(track => track.State != CourseTrackState.Passed)
                || run.TrackResults.Any(track => !track.ScoreId.HasValue || !verifiedScores.ContainsKey(track.ScoreId.Value)))
                titleChildren.Add(createPill("部分成绩不可用", Color4Extensions.FromHex("#FBBF24")));

            var metaChildren = new List<Drawable>
            {
                new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = $"{dateText}  ·  {run.TrackResults.Count} 曲",
                    Font = OsuFont.GetFont(size: 13),
                    Colour = Color4Extensions.FromHex("#94A3B8"),
                },
            };

            string diagnostic = GetRunDiagnosticText(run);
            if (diagnostic.Length > 0)
                metaChildren.Add(createPill(diagnostic, Color4Extensions.FromHex("#FBBF24")));

            if (storedEnvironment != null)
            {
                string judgeName = EzScoreInfoExtensions.GetJudgeModeDisplayName((int)storedEnvironment.JudgeMode);
                string healthName = EzScoreInfoExtensions.GetHealthModeDisplayName((int)storedEnvironment.HealthMode);

                metaChildren.Add(createPill($"判定 {judgeName}", Color4Extensions.FromHex("#38BDF8")));
                metaChildren.Add(createPill($"血槽 {healthName}", Color4Extensions.FromHex("#A78BFA")));
            }

            if (mods.Count > 0)
            {
                metaChildren.Add(new ModDisplay
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    ExpansionMode = ExpansionMode.AlwaysExpanded,
                    Scale = new Vector2(0.55f),
                    Current = { Value = mods },
                });
            }
            else if (modAcronyms.Count > 0)
            {
                metaChildren.Add(createPill($"Mod {string.Join('+', modAcronyms)}", Color4Extensions.FromHex("#34D399")));
            }
            else
            {
                metaChildren.Add(createPill("NoMod", Color4Extensions.FromHex("#94A3B8")));
            }

            return new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex("#181E29").Opacity(0.95f),
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 22, Vertical = 12 },
                        Children = new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 8),
                                Children = new Drawable[]
                                {
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.TopLeft,
                                        Origin = Anchor.TopLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(10, 0),
                                        Children = titleChildren,
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.TopLeft,
                                        Origin = Anchor.TopLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(10, 0),
                                        Children = metaChildren,
                                    },
                                },
                            },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(22, 0),
                                Children = createOverviewRightChildren(clampedHealth, healthColour),
                            },
                        },
                    },
                },
            };
        }

        private Drawable[] createOverviewRightChildren(double clampedHealth, Color4 healthColour)
        {
            bool allPassedScoresAvailable = run.TrackResults.Count > 0
                                            && run.TrackResults.All(track => track.State == CourseTrackState.Passed
                                                                             && track.ScoreId.HasValue
                                                                             && verifiedScores.ContainsKey(track.ScoreId.Value));
            var items = new List<Drawable>
            {
                createStatBlock("总分", allPassedScoresAvailable ? run.Aggregate.TotalScore.ToString("N0") : "不可用", Color4.White),
                createStatBlock("总准度", allPassedScoresAvailable ? run.Aggregate.OverallAccuracy.FormatAccuracy().ToString() : "不可用", Color4Extensions.FromHex("#38BDF8")),
                allPassedScoresAvailable
                    ? createHealthStatBlock(clampedHealth, healthColour)
                    : createStatBlock("余血", "不可用", Color4Extensions.FromHex("#FBBF24")),
            };

            if (resolvedStore != null && run.RunId != Guid.Empty)
            {
                items.Add(new RoundedButton
                {
                    Width = 92,
                    Height = 36,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = "删除成绩",
                    BackgroundColour = Color4Extensions.FromHex("#8B2635"),
                    Action = confirmDeleteRun,
                });
            }

            return items.ToArray();
        }

        private static Drawable createStatBlock(string label, string value, Color4 valueColour) => new FillFlowContainer
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 3),
            Children = new Drawable[]
            {
                new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Text = label,
                    Font = OsuFont.GetFont(size: 12),
                    Colour = Color4Extensions.FromHex("#94A3B8"),
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Text = value,
                    Font = OsuFont.Numeric.With(size: 22),
                    Colour = valueColour,
                },
            },
        };

        private static Drawable createHealthStatBlock(double clampedHealth, Color4 healthColour) => new FillFlowContainer
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 4),
            Children = new Drawable[]
            {
                new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Text = "最终余血",
                    Font = OsuFont.GetFont(size: 12),
                    Colour = Color4Extensions.FromHex("#94A3B8"),
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Text = $"{clampedHealth * 100:0.0}%",
                    Font = OsuFont.Numeric.With(size: 20),
                    Colour = healthColour,
                },
                new Container
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Size = new Vector2(92, 6),
                    Masking = true,
                    CornerRadius = 3,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.White.Opacity(0.16f),
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Width = (float)clampedHealth,
                            Colour = healthColour,
                        },
                    },
                },
            },
        };

        private static Drawable createPill(string text, Color4 accentColour) => new Container
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            AutoSizeAxes = Axes.X,
            Height = 22,
            Masking = true,
            CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = accentColour.Opacity(0.2f),
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Margin = new MarginPadding { Horizontal = 8 },
                    Text = text,
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                    Colour = accentColour,
                },
            },
        };
    }
}
