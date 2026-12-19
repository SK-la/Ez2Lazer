// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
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
using osu.Game.Overlays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Ranking.Expanded.Accuracy;
using osuTK;
using osuTK.Graphics;
using FrameworkStorage = osu.Framework.Platform.Storage;

namespace osu.Game.EzOsuGame.Courses.Screens
{
    /// <summary>
    /// Course 每曲通关后的专属单曲结算页：继承 <see cref="ResultsScreen"/> 以直接适配
    /// <see cref="CourseCoordinator.TrackResultsScreenFactory"/>，底边栏仅保留「返回」，
    /// 不使用 <c>ScorePanelList</c>，不提供 Retry、回放与排行榜提交。
    /// </summary>
    public partial class CourseTrackResultsScreen : ResultsScreen
    {
        private const float panel_scale = 0.88f;
        private const float panel_top_headroom = 56f;
        private const float score_panel_expanded_height = 586f;

        private readonly CourseCoordinator coordinator;
        private readonly ScoreInfo? rawScore;

        private CourseStore? resolvedStore;
        private bool ownsStore;
        private ScoreInfo? verifiedScore;
        private GameplayEnvironment? storedEnvironment;
        private double verifiedStartHealth;
        private double verifiedEndHealth;
        private string invalidReason = string.Empty;
        private Container scorePanelHost = null!;
        private int projectionRetryCount;
        private bool projectionRetryCancelled;
        private bool resultsReturnHandled;

        private const int max_projection_retries = 20;
        private const double projection_retry_delay = 100;

        [Resolved(canBeNull: true)]
        private CourseDatabase? courseDatabase { get; set; }

        [Resolved(canBeNull: true)]
        private CourseScoreIndex? courseScoreIndex { get; set; }

        [Resolved(canBeNull: true)]
        private DanCourseRelationStore? danCourseRelationStore { get; set; }

        [Resolved(canBeNull: true)]
        private RealmAccess? realm { get; set; }

        /// <summary>
        /// 创建 Course 单曲结算页。
        /// </summary>
        /// <param name="coordinator">当前 Course 编排器，用于读取进度/余血并在返回时推进状态机。</param>
        /// <param name="rawScore">播放器原始成绩；仅在会话关系缺失时提供谱面名称等不可权威化的占位元数据。</param>
        public CourseTrackResultsScreen(CourseCoordinator coordinator, ScoreInfo? rawScore = null)
            : base(null)
        {
            this.coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
            this.rawScore = rawScore;

            AllowRetry = false;
            AllowWatchingReplay = false;
            IsLocalPlay = false;
            ValidForResume = false;
        }

        /// <summary>单曲结算页不提供回放、Retry 或其他成绩操作。</summary>
        public override IReadOnlyList<ScreenFooterButton> CreateFooterButtons()
            => Array.Empty<ScreenFooterButton>();

        protected override Task<ScoreInfo[]> FetchScores() => Task.FromResult(Array.Empty<ScoreInfo>());

        protected override Task<ScoreInfo[]> FetchNextPage(int direction) => Task.FromResult(Array.Empty<ScoreInfo>());

        [BackgroundDependencyLoader(true)]
        private void load(FrameworkStorage? storage)
        {
            // 隐藏基类 ResultsScreen 的 ScorePanelList 与 StatisticsPanel，避免空列表占位文本与拉榜交互干扰。
            VerticalScrollContent.Hide();
            ScorePanelList.Hide();
            StatisticsPanel.Hide();

            var session = coordinator.Session;
            var trackResult = session?.TrackResults.LastOrDefault() ?? createFallbackTrackResult(rawScore, session);

            if (storage != null)
            {
                resolvedStore = courseDatabase != null && danCourseRelationStore != null && realm != null
                    ? new CourseStore(storage, courseDatabase, courseScoreIndex, danCourseRelationStore, realm)
                    : new CourseStore(storage);
                ownsStore = true;
            }

            if (session != null && resolvedStore != null)
            {
                var projection = CreateVerifiedProjection(resolvedStore, session.Definition.CourseId, coordinator.CurrentRunId, session.Definition.ContentHash, trackResult);
                verifiedScore = projection.Score;
                storedEnvironment = projection.Environment;
                verifiedStartHealth = projection.StartHealth;
                verifiedEndHealth = projection.EndHealth;
                invalidReason = projection.InvalidReason;
            }

            int totalTracks = Math.Max(session?.Definition.Tracks.Count ?? 0, trackResult.Order);
            int completedOrder = trackResult.Order > 0
                ? trackResult.Order
                : Math.Max(session?.CompletedTrackIndexes.Count ?? 1, 1);

            bool isFinalTrack = session?.IsAllTracksCompleted ?? false;
            string courseName = string.IsNullOrWhiteSpace(session?.Definition.Name)
                ? "Course"
                : session!.Definition.Name;

            scorePanelHost = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Margin = new MarginPadding { Top = 36 },
                Size = new Vector2(
                    ScorePanel.EXPANDED_WIDTH * panel_scale,
                    (score_panel_expanded_height + panel_top_headroom) * panel_scale),
                Child = createScorePanel(trackResult, completedOrder),
            };

            AddInternal(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Horizontal = 28, Top = 18, Bottom = 12 },
                Children = new Drawable[]
                {
                    createHeaderBar(courseName, completedOrder, totalTracks, verifiedScore != null ? verifiedEndHealth : null, isFinalTrack),
                    scorePanelHost,
                },
            });

            Scheduler.AddDelayed(() => OverlayActivationMode.Value = OverlayActivation.All, AccuracyCircle.TOTAL_DURATION + 1000);

            scheduleProjectionRetry(session, trackResult, completedOrder);
        }

        private Drawable createScorePanel(CourseTrackResult trackResult, int completedOrder)
            => verifiedScore != null
                ? new ScorePanel(verifiedScore, isNewLocalScore: true)
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Scale = new Vector2(panel_scale),
                    ScorePosition = { Value = completedOrder },
                    State = PanelState.Expanded,
                }
                : createUnavailableScore(trackResult, invalidReason);

        private void scheduleProjectionRetry(CourseSession? session, CourseTrackResult trackResult, int completedOrder)
        {
            if (session == null || resolvedStore == null || verifiedScore != null || invalidReason != "score_not_found" || projectionRetryCount >= max_projection_retries)
                return;

            projectionRetryCount++;
            Scheduler.AddDelayed(() =>
            {
                if (projectionRetryCancelled || resolvedStore == null)
                    return;

                var projection = CreateVerifiedProjection(
                    resolvedStore,
                    session.Definition.CourseId,
                    coordinator.CurrentRunId,
                    session.Definition.ContentHash,
                    trackResult);

                verifiedScore = projection.Score;
                storedEnvironment = projection.Environment;
                verifiedStartHealth = projection.StartHealth;
                verifiedEndHealth = projection.EndHealth;
                invalidReason = projection.InvalidReason;

                if (verifiedScore != null)
                    scorePanelHost.Child = createScorePanel(trackResult, completedOrder);
                else
                    scheduleProjectionRetry(session, trackResult, completedOrder);
            }, projection_retry_delay);
        }

        public override bool OnBackButton() => false;

        public override bool OnExiting(ScreenExitEvent e)
        {
            if (base.OnExiting(e))
                return true;

            handleTrackResultsReturned(e.Destination);
            return false;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                projectionRetryCancelled = true;
                if (ownsStore)
                    resolvedStore?.Dispose();
            }

            base.Dispose(isDisposing);
        }

        internal static (ScoreInfo? Score, GameplayEnvironment? Environment, double StartHealth, double EndHealth, string InvalidReason) CreateVerifiedProjection(
            CourseStore store,
            Guid courseId,
            Guid runId,
            string contentHash,
            CourseTrackResult track)
        {
            ArgumentNullException.ThrowIfNull(store);
            ArgumentNullException.ThrowIfNull(track);

            ScoreInfo? score = store.LoadVerifiedScore(courseId, contentHash, track, allowInProgress: true);
            GameplayEnvironment? environment = store.LoadVerifiedTrackEnvironment(
                courseId,
                contentHash,
                track,
                allowInProgress: true,
                out double startHealth,
                out double endHealth);
            var diagnostic = store.LoadTrackRelationDiagnostic(courseId, runId, contentHash, track);

            return (score, environment, startHealth, endHealth,
                score != null ? string.Empty : diagnostic.IsInvalid ? diagnostic.InvalidReason : "score_unavailable");
        }

        internal static string GetUnavailableMessage(CourseTrackResult track, string invalidReason)
        {
            ArgumentNullException.ThrowIfNull(track);
            return string.IsNullOrWhiteSpace(invalidReason)
                ? "成绩或关系不可用"
                : $"成绩或关系不可用：{invalidReason}";
        }

        private static Drawable createUnavailableScore(CourseTrackResult track, string invalidReason)
        {
            string title = string.IsNullOrWhiteSpace(track.Snapshot.Title) ? track.BeatmapMd5 : track.Snapshot.Title;

            return new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(ScorePanel.EXPANDED_WIDTH * panel_scale, score_panel_expanded_height * panel_scale),
                Masking = true,
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex("#181E29").Opacity(0.96f),
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 12),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Text = title,
                                Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                                Colour = Color4.White,
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Text = GetUnavailableMessage(track, invalidReason),
                                Font = OsuFont.GetFont(size: 13),
                                Colour = Color4Extensions.FromHex("#FBBF24"),
                            },
                        },
                    },
                },
            };
        }

        private void handleTrackResultsReturned(IScreen? destination)
        {
            if (resultsReturnHandled)
                return;

            var session = coordinator.Session;
            if (session == null || session.State != CourseSessionState.TrackResults)
                return;

            resultsReturnHandled = true;

            // 非最后一首：在舞台 OnResuming 前同步推进到 StageReady，使刚通关的卡片立即刷新为置灰状态；
            // CoursePlayer 与 PlayerLoader 的 ValidForResume 均为 false，退栈自动跳过并直达舞台。
            if (!session.IsAllTracksCompleted)
            {
                coordinator.NotifyTrackResultsReturned();
                return;
            }

            // 最后一首：等本页退栈完成、目标舞台成为当前屏后再触发聚合落盘与 EnterCourseResults，
            // 避免导航回调在 OnExiting 期间对尚未成为当前屏的舞台执行 Push。
            void notifyFinal()
            {
                if (coordinator.Session?.State == CourseSessionState.TrackResults)
                    coordinator.NotifyTrackResultsReturned();
            }

            if (destination is Drawable destinationDrawable)
                destinationDrawable.Delay(0).Schedule(notifyFinal);
            else
                notifyFinal();
        }

        private static Drawable createHeaderBar(
            string courseName,
            int completedOrder,
            int totalTracks,
            double? endHealth,
            bool isFinalTrack)
        {
            double clampedHealth = Math.Clamp(endHealth ?? 0, 0, 1);
            var healthColour = endHealth.HasValue
                ? CourseScorePanelContainer.GetHealthColour(clampedHealth)
                : Color4Extensions.FromHex("#94A3B8");

            return new Container
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                AutoSizeAxes = Axes.X,
                Height = 52,
                Masking = true,
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4Extensions.FromHex("#141923").Opacity(0.88f),
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(18, 0),
                        Padding = new MarginPadding { Horizontal = 22 },
                        Children = new Drawable[]
                        {
                            new TruncatingSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                MaxWidth = 320,
                                Text = courseName,
                                Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                                Colour = Color4.White,
                            },
                            createHeaderChip($"进度 {completedOrder} / {Math.Max(totalTracks, 1)}", Color4Extensions.FromHex("#38BDF8")),
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(8, 0),
                                Children = new Drawable[]
                                {
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = endHealth.HasValue ? $"余血 {clampedHealth * 100:0.0}%" : "余血 不可用",
                                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                                        Colour = healthColour,
                                    },
                                    new Container
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(96, 8),
                                        Masking = true,
                                        CornerRadius = 4,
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
                                                Width = endHealth.HasValue ? (float)clampedHealth : 0,
                                                Colour = healthColour,
                                            },
                                        },
                                    },
                                },
                            },
                            createHeaderChip(
                                isFinalTrack ? "全曲通关 · 返回查看总成绩" : "返回舞台继续下一曲",
                                isFinalTrack ? Color4Extensions.FromHex("#4ADE80") : Color4Extensions.FromHex("#CBD5E1")),
                        },
                    },
                },
            };
        }

        private static Drawable createHeaderChip(string text, Color4 accentColour) => new Container
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            AutoSizeAxes = Axes.X,
            Height = 26,
            Masking = true,
            CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = accentColour.Opacity(0.18f),
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Margin = new MarginPadding { Horizontal = 10 },
                    Text = text,
                    Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                    Colour = accentColour,
                },
            },
        };

        private static CourseTrackResult createFallbackTrackResult(ScoreInfo? score, CourseSession? session)
        {
            var entry = session?.CurrentTrackEntry;

            return new CourseTrackResult
            {
                Order = (session?.CurrentTrackIndex ?? 0) + 1,
                BeatmapMd5 = entry?.BeatmapMd5 ?? score?.BeatmapInfo?.MD5Hash ?? string.Empty,
                Snapshot = entry?.Snapshot ?? new CourseBeatmapSnapshot
                {
                    RulesetShortName = score?.Ruleset.ShortName ?? string.Empty,
                    Artist = score?.BeatmapInfo?.Metadata.Artist ?? string.Empty,
                    Title = score?.BeatmapInfo?.Metadata.Title ?? string.Empty,
                    Author = score?.BeatmapInfo?.Metadata.Author.Username ?? string.Empty,
                    DifficultyName = score?.BeatmapInfo?.DifficultyName ?? string.Empty,
                    StarRating = score?.BeatmapInfo?.StarRating ?? 0,
                    Length = score?.BeatmapInfo?.Length ?? 0,
                    Bpm = score?.BeatmapInfo?.BPM ?? 0,
                },
                TotalScore = score?.TotalScore ?? 0,
                Accuracy = score?.Accuracy ?? 0,
                Rank = score?.Rank ?? ScoreRank.D,
                MaxCombo = score?.MaxCombo ?? 0,
                Date = score?.Date ?? DateTimeOffset.Now,
                EndHealth = session?.CarriedHealth ?? 1.0,
                Statistics = score != null ? new Dictionary<HitResult, int>(score.Statistics) : new Dictionary<HitResult, int>(),
                MaximumStatistics = score != null ? new Dictionary<HitResult, int>(score.MaximumStatistics) : new Dictionary<HitResult, int>(),
                ModsJson = score?.ModsJson ?? string.Empty,
            };
        }

    }
}
