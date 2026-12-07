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
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Identity;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Ranking.Expanded.Accuracy;
using osuTK;
using osuTK.Graphics;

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

        private readonly CourseCoordinator coordinator;
        private readonly ScoreInfo? rawScore;

        private bool resultsReturnHandled;

        /// <summary>
        /// 创建 Course 单曲结算页。
        /// </summary>
        /// <param name="coordinator">当前 Course 编排器，用于读取进度/余血并在返回时推进状态机。</param>
        /// <param name="rawScore">可选的播放器原始成绩，用于补充署名或在缺会话明细时降级水合。</param>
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

        /// <summary>底边栏仅保留全局「返回」按钮，禁止 Retry、回放与环境调节等附加操作。</summary>
        public override IReadOnlyList<ScreenFooterButton> CreateFooterButtons() => Array.Empty<ScreenFooterButton>();

        protected override Task<ScoreInfo[]> FetchScores() => Task.FromResult(Array.Empty<ScoreInfo>());

        protected override Task<ScoreInfo[]> FetchNextPage(int direction) => Task.FromResult(Array.Empty<ScoreInfo>());

        [BackgroundDependencyLoader(true)]
        private void load(BeatmapManager? beatmaps, Ez2ConfigManager? ezConfig, IAPIProvider? api)
        {
            // 隐藏基类 ResultsScreen 的 ScorePanelList 与 StatisticsPanel，避免空列表占位文本与拉榜交互干扰。
            VerticalScrollContent.Hide();
            ScorePanelList.Hide();
            StatisticsPanel.Hide();

            var session = coordinator.Session;
            var trackResult = session?.TrackResults.LastOrDefault() ?? createFallbackTrackResult(rawScore, session);

            CourseScoreInfoHydrator.BeatmapResolver? resolver = beatmaps != null
                ? md5 => string.IsNullOrEmpty(md5) ? null : beatmaps.QueryBeatmap(b => b.MD5Hash == md5)
                : null;

            APIUser? effectiveUser = rawScore?.User;
            if (effectiveUser == null && ezConfig != null && api != null)
                effectiveUser = EzLocalIdentity.CreateEffectiveUser(ezConfig, api);

            var displayScore = CourseScoreInfoHydrator.Hydrate(trackResult, resolver, effectiveUser);

            if (session != null)
            {
                displayScore.JudgeMode = (int)session.FrozenEnvironment.JudgeMode;
                displayScore.HealthMode = (int)session.FrozenEnvironment.HealthMode;
            }

            int totalTracks = Math.Max(session?.Definition.Tracks.Count ?? 0, trackResult.Order);
            int completedOrder = trackResult.Order > 0
                ? trackResult.Order
                : Math.Max(session?.CompletedTrackIndexes.Count ?? 1, 1);

            bool isFinalTrack = session?.IsAllTracksCompleted ?? false;
            string courseName = string.IsNullOrWhiteSpace(session?.Definition.Name)
                ? "Course"
                : session!.Definition.Name;

            var scorePanel = new ScorePanel(displayScore, isNewLocalScore: true)
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Scale = new Vector2(panel_scale),
                DisplayIndex = Math.Max(completedOrder - 1, 0),
                State = PanelState.Expanded,
            };

            AddInternal(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Horizontal = 28, Top = 18, Bottom = 12 },
                Children = new Drawable[]
                {
                    createHeaderBar(courseName, completedOrder, totalTracks, trackResult.EndHealth, isFinalTrack),
                    new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Margin = new MarginPadding { Top = 36 },
                        Size = new Vector2(
                            ScorePanel.EXPANDED_WIDTH * panel_scale,
                            (ScorePanel.EXPANDED_HEIGHT + panel_top_headroom) * panel_scale),
                        Child = scorePanel,
                    },
                },
            });

            Scheduler.AddDelayed(() => OverlayActivationMode.Value = OverlayActivation.All, AccuracyCircle.TOTAL_DURATION + 1000);
        }

        public override bool OnBackButton() => false;

        public override bool OnExiting(ScreenExitEvent e)
        {
            if (base.OnExiting(e))
                return true;

            handleTrackResultsReturned(e.Destination);
            return false;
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
            double endHealth,
            bool isFinalTrack)
        {
            double clampedHealth = Math.Clamp(endHealth, 0, 1);
            var healthColour = CourseScorePanelContainer.GetHealthColour(clampedHealth);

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
                                        Text = $"余血 {clampedHealth * 100:0.0}%",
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
                                                Width = (float)clampedHealth,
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
