// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Development;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Screens.Play;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.Multiplayer;
using osu.Game.Online.Rooms;
using osu.Game.Online.Spectator;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Ranking;

namespace osu.Game.Screens.Play
{
    /// <summary>
    /// A player instance which supports submitting scores to an online store.
    /// </summary>
    public abstract partial class SubmittingPlayer : Player
    {
        private ReplaySettingsOverlay pauseReplaySettingsOverlay;
        private PauseSettingsPreviewHint pauseSettingsPreviewHint;
        private PauseForceResultsButton pauseForceResultsButton;
        private bool pauseSettingsPreviewActive;

        /// <summary>
        /// The token to be used for the current submission. This is fetched via a request created by <see cref="CreateTokenRequest"/>.
        /// </summary>
        private long? token;

        [Resolved]
        private IAPIProvider api { get; set; }

        [Resolved]
        private SpectatorClient spectatorClient { get; set; }

        [Resolved]
        private SessionStatics statics { get; set; }

        [Resolved(canBeNull: true)]
        [CanBeNull]
        private UserStatisticsWatcher userStatisticsWatcher { get; set; }

        [Resolved(canBeNull: true)]
        [CanBeNull]
        private INotificationOverlay notifications { get; set; }

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; }

        private readonly Lock scoreSubmissionLock = new Lock();
        private TaskCompletionSource<bool> scoreSubmissionSource;

        protected SubmittingPlayer(PlayerConfiguration configuration = null)
            : base(configuration)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (DrawableRuleset == null)
            {
                // base load must have failed (e.g. due to an unknown mod); bail.
                return;
            }

            AddInternal(new PlayerTouchInputDetector());

            GameplayClockContainer.Add(pauseReplaySettingsOverlay = new ReplaySettingsOverlay
            {
                Alpha = 0
            });
            GameplayClockContainer.Add(pauseSettingsPreviewHint = new PauseSettingsPreviewHint());
            GameplayClockContainer.Add(pauseForceResultsButton = new PauseForceResultsButton
            {
                Action = () =>
                {
                    bool durationMet = GameplayClockContainer.CurrentTime >= GameplayState.Beatmap.GetLastObjectTime();
                    ForceCompleteGameplayAndProgressToResults(!durationMet);
                },
            });

            // We probably want to move this display to something more global.
            // Probably using the OSD somehow.
            AddInternal(new GameplayOffsetControl
            {
                Margin = new MarginPadding(20),
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (DrawableRuleset == null)
                return;

            PauseOverlay.State.ValueChanged += state =>
            {
                bool visible = state.NewValue == Visibility.Visible;
                pauseReplaySettingsOverlay.Alpha = visible ? 1 : 0;

                if (!visible)
                {
                    pauseReplaySettingsOverlay.Expanded.Value = false;
                    updatePauseSettingsPreview(false);
                }

                updatePauseForceResultsVisibility();
            };
            pauseReplaySettingsOverlay.Alpha = PauseOverlay.State.Value == Visibility.Visible ? 1 : 0;
            updatePauseForceResultsVisibility();

            pauseReplaySettingsOverlay.Expanded.BindValueChanged(e =>
            {
                if (PauseOverlay.State.Value != Visibility.Visible)
                    return;

                updatePauseSettingsPreview(e.NewValue);
            });
        }

        private void updatePauseSettingsPreview(bool previewing)
        {
            pauseSettingsPreviewActive = previewing;
            PauseOverlay.SetSettingsPreviewMode(previewing);
            pauseSettingsPreviewHint.SetVisible(previewing);
            updatePauseForceResultsVisibility();
        }

        private void updatePauseForceResultsVisibility()
        {
            if (pauseForceResultsButton == null)
                return;

            bool pauseVisible = PauseOverlay.State.Value == Visibility.Visible;
            bool show = pauseVisible && !pauseSettingsPreviewActive && ShouldShowPauseForceResultsButton();
            pauseForceResultsButton.SetVisible(show);
        }

        protected override GameplayClockContainer CreateGameplayClockContainer(WorkingBeatmap beatmap, double gameplayStart)
        {
            double? firstObjectTimePreempt = DrawableRuleset.Objects.FirstOrDefault() is IHasTimePreempt firstObject
                ? firstObject.TimePreempt
                : null;

            return new MasterGameplayClockContainer(beatmap, gameplayStart, DrawableRuleset.Mods.Any(m => m is IUseClassicGameplayStartTime), firstObjectTimePreempt)
            {
                ShouldValidatePlaybackRate = !DebugUtils.IsNUnitRunning,
            };
        }

        protected override void LoadAsyncComplete()
        {
            base.LoadAsyncComplete();
            handleTokenRetrieval();
        }

        private bool handleTokenRetrieval()
        {
            // Token request construction should happen post-load to allow derived classes to potentially prepare DI backings that are used to create the request.
            var tcs = new TaskCompletionSource<bool>();

            if (Mods.Value.Any(m => !m.UserPlayable))
            {
                handleTokenFailure(new InvalidOperationException("Non-user playable mod selected."));
                return false;
            }

            // 本地模式不提交成绩，直接跳过 token 获取流程
            if (api.IsLocalOnly)
            {
                // token = null;
                return true;
            }

            if (!api.IsLoggedIn || api.State.Value == APIState.Failing)
            {
                handleTokenFailure(new InvalidOperationException("Online functionality is not available."), displayNotification: api.State.Value == APIState.Failing);
                return false;
            }

            var req = CreateTokenRequest();

            if (req == null)
            {
                handleTokenFailure(new InvalidOperationException("Request could not be constructed."));
                return false;
            }

            req.Success += r =>
            {
                Logger.Log($"Score submission token retrieved ({r.ID})");
                token = r.ID;
                tcs.SetResult(true);
            };
            req.Failure += ex => handleTokenFailure(ex, displayNotification: true);

            api.Queue(req);

            // Generally a timeout would not happen here as APIAccess will timeout first.
            if (!tcs.Task.Wait(30000))
                req.TriggerFailure(new InvalidOperationException("Token retrieval timed out (request never run)"));

            return true;

            void handleTokenFailure(Exception exception, bool displayNotification = false)
            {
                tcs.SetResult(false);

                bool shouldExit = ShouldExitOnTokenRetrievalFailure(exception);

                if (displayNotification || shouldExit)
                {
                    LocalisableString whatWillHappen = shouldExit
                        ? NotificationsStrings.CannotStartPlay
                        : NotificationsStrings.ScoreWillNotBeSubmitted;

                    if (string.IsNullOrEmpty(exception.Message))
                        notifications?.Post(new ScoreSubmissionFailureNotification(whatWillHappen, NotificationsStrings.FailedToRetrieveScoreSubmissionToken));
                    else
                        notifications?.Post(new ScoreSubmissionFailureNotification(whatWillHappen, getUserFacingAPIError(exception)));
                }

                if (shouldExit)
                {
                    Schedule(() =>
                    {
                        ValidForResume = false;
                        this.Exit();
                    });
                }
            }
        }

        /// <summary>
        /// Called when a token could not be retrieved for submission.
        /// </summary>
        /// <param name="exception">The error causing the failure.</param>
        /// <returns>Whether gameplay should be immediately exited as a result. Returning false allows the gameplay session to continue. Defaults to true.</returns>
        protected virtual bool ShouldExitOnTokenRetrievalFailure(Exception exception) => true;

        public override bool AllowCriticalSettingsAdjustment
        {
            get
            {
                // General limitations to ensure players don't do anything too weird.
                // These match stable for now.

                // 重写允许在游戏过程中调整关键设置（如速度修改器）大于10秒后、非休息时间且未暂停时不允许调整
                // TODO: the blocking conditions should probably display a message.
                // if (!IsBreakTime.Value && GameplayClockContainer.CurrentTime - GameplayClockContainer.GameplayStartTime > 10000)
                //     return false;

                if (GameplayClockContainer.IsPaused.Value)
                    return false;

                return base.AllowCriticalSettingsAdjustment;
            }
        }

        protected override async Task PrepareScoreForResultsAsync(Score score)
        {
            await base.PrepareScoreForResultsAsync(score).ConfigureAwait(false);

            score.ScoreInfo.Date = DateTimeOffset.Now;

            await submitScore(score).ConfigureAwait(false);
            spectatorClient.EndPlaying(token, GameplayState);
            userStatisticsWatcher?.RegisterForStatisticsUpdateAfter(score.ScoreInfo);
        }

        [Resolved]
        private RealmAccess realm { get; set; }

        protected override void StartGameplay()
        {
            EzOnlineScoreSubmissionPolicy.ApplySessionSettingsSnapshot(Score.ScoreInfo, ezConfig);

            base.StartGameplay();

            // User expectation is that last played should be updated when entering the gameplay loop
            // from multiplayer / playlists / solo.
            realm.WriteAsync(r =>
            {
                var realmBeatmap = r.Find<BeatmapInfo>(Beatmap.Value.BeatmapInfo.ID);
                realmBeatmap?.LastPlayed = DateTimeOffset.Now;
            });

            spectatorClient.BeginPlaying(token, GameplayState, Score);
        }

        public override bool Pause()
        {
            bool wasPaused = GameplayClockContainer.IsPaused.Value;

            bool paused = base.Pause();

            if (!wasPaused && paused)
                Score.ScoreInfo.Pauses.Add((int)Math.Round(GameplayClockContainer.CurrentTime));

            return paused;
        }

        protected override void ConcludeFailedScore(Score score)
        {
            base.ConcludeFailedScore(score);
            submitFromFailOrQuit(score);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            bool exiting = base.OnExiting(e);

            // Passed plays already submit in PrepareScoreForResultsAsync; avoid a second submitScore that reads post-results settings.
            if (GameplayState != null && (GameplayState.HasFailed || GameplayState.HasQuit))
                submitFromFailOrQuit(Score);

            statics.SetValue(Static.LastLocalUserScore, Score?.ScoreInfo.DeepClone());

            // 打完进结算的通知在 Results/抽卡/心流路径。中途退出是否再弹，由临时开关决定。
            LatencyTracker?.GenerateLatencyReport(postNotification: InputAudioLatencyTracker.NotifyOnEarlyExit.Value);

            return exiting;
        }

        private void submitFromFailOrQuit(Score score)
        {
            if (LoadedBeatmapSuccessfully)
            {
                // compare: https://github.com/ppy/osu/blob/ccf1acce56798497edfaf92d3ece933469edcf0a/osu.Game/Screens/Play/Player.cs#L848-L851
                var scoreCopy = score.DeepClone();

                Task.Run(async () =>
                {
                    await submitScore(scoreCopy).ConfigureAwait(false);
                    spectatorClient.EndPlaying(token, GameplayState);
                }).FireAndForget();
            }
        }

        /// <summary>
        /// Construct a request to be used for retrieval of the score token.
        /// Can return null, at which point <see cref="ShouldExitOnTokenRetrievalFailure"/> will be fired.
        /// </summary>
        [CanBeNull]
        protected abstract APIRequest<APIScoreToken> CreateTokenRequest();

        /// <summary>
        /// Construct a request to submit the score.
        /// Will only be invoked if the request constructed via <see cref="CreateTokenRequest"/> was successful.
        /// </summary>
        /// <param name="score">The score to be submitted.</param>
        /// <param name="token">The submission token.</param>
        protected abstract APIRequest<MultiplayerScore> CreateSubmissionRequest(Score score, long token);

        private Task submitScore(Score score)
        {
            var masterClock = GameplayClockContainer as MasterGameplayClockContainer;

            if (masterClock?.PlaybackRateValid.Value != true)
            {
                Logger.Log("Score submission cancelled due to audio playback rate discrepancy.");
                return Task.CompletedTask;
            }

            if (!EzOnlineScoreSubmissionPolicy.AllowsOfficialSubmission(score.ScoreInfo, out string blockReason))
            {
                Logger.Log($"[Ez] Score submission blocked by session snapshot ({blockReason}).", Ez2ConfigManager.LOGGER_NAME, LogLevel.Important);
                return Task.CompletedTask;
            }

            // token may be null if the request failed but gameplay was still allowed (see HandleTokenRetrievalFailure).
            if (token == null)
            {
                Logger.Log("No token, skipping score submission");
                return Task.CompletedTask;
            }

            // if the user never hit anything, this score should not be counted in any way.
            if (!score.ScoreInfo.Statistics.Any(s => s.Key.IsHit() && s.Value > 0))
            {
                Logger.Log("No hits registered, skipping score submission");
                return Task.CompletedTask;
            }

            // zero scores should also never be submitted.
            if (score.ScoreInfo.TotalScore == 0)
            {
                Logger.Log("Zero score, skipping score submission");
                return Task.CompletedTask;
            }

            // mind the timing of this.
            // once `scoreSubmissionSource` is created, it is presumed that submission is taking place in the background,
            // so all exceptional circumstances that would disallow submission must be handled above.
            lock (scoreSubmissionLock)
            {
                if (scoreSubmissionSource != null)
                    return scoreSubmissionSource.Task;

                scoreSubmissionSource = new TaskCompletionSource<bool>();
            }

            Logger.Log($"Beginning score submission (token:{token.Value})...");
            var request = CreateSubmissionRequest(score, token.Value);

            request.Success += s =>
            {
                score.ScoreInfo.OnlineID = s.ID;
                score.ScoreInfo.Position = s.Position;

                queueEzManiaMetadataSubmission(score, s.ID);

                scoreSubmissionSource.SetResult(true);
                Logger.Log($"Score submission completed! (token:{token.Value} id:{s.ID})");
            };

            request.Failure += e =>
            {
                Logger.Error(e, $"{getUserFacingAPIError(e)}\n\nScore was not submitted (id: {token.Value})");
                scoreSubmissionSource.SetResult(false);
            };

            api.Queue(request);
            return scoreSubmissionSource.Task;
        }

        private static LocalisableString getUserFacingAPIError(Exception exception)
        {
            switch (exception.Message)
            {
                case @"missing token header":
                case @"invalid client hash":
                case @"invalid verification hash":
                case @"invalid token":
                case @"outdated client":
                    return NotificationsStrings.PreventSubmittingWithOutdatedClient;

                case @"invalid or missing beatmap_hash":
                    return NotificationsStrings.PreventSubmittingWithInvalidBeatmapHash;

                case @"expired token":
                    return NotificationsStrings.PreventSubmittingWithExpiredToken;

                // Exception message, may be actually displayed to user.
                // See https://github.com/ppy/osu/blob/382c3bf717b7736bc74387b82249757ef5b12947/osu.Game/Screens/Play/SubmittingPlayer.cs#L111
                case @"Online functionality is not available.":
                    return NotificationsStrings.OnlineFunctionalityIsNotAvailable;

                default:
                    return exception.Message;
            }
        }

        protected override ResultsScreen CreateResults(ScoreInfo score) => new SoloResultsScreen(score)
        {
            AllowRetry = true,
            IsLocalPlay = true,
        };
    }
}
