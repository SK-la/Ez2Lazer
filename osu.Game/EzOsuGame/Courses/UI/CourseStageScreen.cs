// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Evaluation;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Courses.UI
{
    /// <summary>
    /// Stage screen orchestrating sequential Course/Dan runs via <see cref="CourseCoordinator"/>,
    /// dual-policy intermission (manual continue / auto-continue countdown with single-advance lock),
    /// single-track and overall results, run history, and Course replay launch restoring start health and frozen environment.
    /// </summary>
    public partial class CourseStageScreen : OsuScreen
    {
        private static readonly JsonSerializerOptions env_json_options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
        };

        private readonly string playerKey;

        [Resolved]
        private EzCourseDanStore courseStore { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private DanEvaluationService? evaluationService { get; set; }

        [Resolved(canBeNull: true)]
        private BeatmapManager? beatmapManager { get; set; }

        [Resolved(canBeNull: true)]
        private ScoreManager? scoreManager { get; set; }

        [Resolved(canBeNull: true)]
        private RealmAccess? realm { get; set; }

        [Resolved(canBeNull: true)]
        private RulesetStore? rulesetStore { get; set; }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private CourseCoordinator coordinator = null!;

        private WorkingBeatmap? savedBeatmap;
        private RulesetInfo? savedRuleset;
        private IReadOnlyList<Mod>? savedMods;
        private bool savedSelectionCaptured;

        private OsuSpriteText statusBannerText = null!;
        private OsuSpriteText healthText = null!;
        private Box healthFillBar = null!;
        private FillFlowContainer tracksFlow = null!;
        private FillFlowContainer intermissionFlow = null!;
        private OsuSpriteText? countdownText;
        private FillFlowContainer summaryFlow = null!;
        private FillFlowContainer historyFlow = null!;

        private CourseRunRecord? inspectedRun;

        public CourseDefinition Definition { get; }

        public CourseCoordinator Coordinator => coordinator;

        public CourseRunRecord? InspectedRun => inspectedRun;

        /// <summary>
        /// Optional resolver override used by headless/visual tests when synthetic scores are not imported into Realm.
        /// </summary>
        public Func<Guid, CourseScoreLookupResult?>? ScoreLookupOverride { get; set; }

        public CourseStageScreen(CourseDefinition definition, string playerKey = "local")
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            this.playerKey = string.IsNullOrWhiteSpace(playerKey) ? "local" : playerKey.Trim();
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            coordinator = new CourseCoordinator(courseStore, evaluationService);
            coordinator.PersistenceFailed += _ => Schedule(() => showBanner(EzCourseStrings.PERSISTENCE_ERROR_NOTICE, colours.RedLight));

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(18, 20, 28, 245),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(24),
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(),
                    },
                    Content = new[]
                    {
                        new Drawable[] { buildHeader() },
                        new Drawable[] { buildHealthAndBannerBar() },
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Top = 14 },
                                ColumnDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.Relative, 0.56f),
                                    new Dimension(GridSizeMode.Absolute, 16),
                                    new Dimension(),
                                },
                                Content = new[]
                                {
                                    new Drawable[]
                                    {
                                        buildTracksPanel(),
                                        Empty(),
                                        buildRightColumn(),
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            refreshAllPanels();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            if (!savedSelectionCaptured)
            {
                savedBeatmap = Beatmap.Value;
                savedRuleset = Ruleset.Value;
                savedMods = Mods.Value.ToArray();
                savedSelectionCaptured = true;
            }
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            refreshAllPanels();
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            bool cancelled = base.OnExiting(e);

            if (!cancelled)
            {
                // Always reset carryover health and active session on exit so normal play is never affected.
                coordinator.Reset();
                restoreSavedSelection();
            }

            return cancelled;
        }

        protected override void Update()
        {
            base.Update();

            var session = coordinator.ActiveSession;
            var intermission = session?.ActiveIntermission;

            if (this.IsCurrentScreen() && session != null && session.Status == CourseRunStatus.InProgress && intermission != null && !intermission.HasResolved)
            {
                if (intermission.Policy == CourseIntermissionPolicy.AutoContinueCountdown)
                {
                    bool shouldAdvance = intermission.Tick(Math.Max(0, Clock.ElapsedFrameTime / 1000.0));

                    if (countdownText != null)
                        countdownText.Text = EzCourseStrings.AutoContinueCountdown((int)Math.Ceiling(intermission.RemainingSeconds));

                    if (shouldAdvance)
                        LaunchCurrentTrack();
                }
            }
        }

        public CourseStartResult StartNewRun()
        {
            clearBanner();

            var modAcronyms = Mods.Value.Select(m => m.Acronym).ToArray();
            var startResult = coordinator.StartRun(Definition, modAcronyms, playerKey);

            if (!startResult.Started)
            {
                showBanner(EzCourseStrings.MOD_BLOCKED_IN_COURSE, colours.RedLight);
                refreshAllPanels();
                return startResult;
            }

            inspectedRun = null;
            refreshAllPanels();
            return startResult;
        }

        public bool TryAdvanceIntermission()
        {
            var session = coordinator.ActiveSession;
            var intermission = session?.ActiveIntermission;
            if (session == null || intermission == null)
                return false;

            if (!tryResolveCurrentTrackBeatmap(session, out _))
            {
                showBanner(EzCourseStrings.BEATMAP_MISSING_FALLBACK, colours.RedLight);
                refreshAllPanels();
                return false;
            }

            if (!intermission.TryAdvanceManually())
                return false;

            return LaunchCurrentTrack();
        }

        public bool AbortActiveRun()
        {
            bool aborted = coordinator.AbortRun();
            refreshAllPanels();
            return aborted;
        }

        public bool LaunchCurrentTrack()
        {
            var session = coordinator.ActiveSession;

            if (session == null || session.Status != CourseRunStatus.InProgress)
                return false;

            if (beatmapManager == null || !tryResolveCurrentTrackBeatmap(session, out var beatmapInfo) || beatmapInfo == null)
            {
                showBanner(EzCourseStrings.BEATMAP_MISSING_FALLBACK, colours.RedLight);
                refreshAllPanels();
                return false;
            }

            var launchContext = coordinator.BeginCurrentTrack();

            if (rulesetStore != null && !string.IsNullOrWhiteSpace(launchContext.Track.RulesetShortName))
            {
                var targetRuleset = rulesetStore.GetRuleset(launchContext.Track.RulesetShortName);
                if (targetRuleset != null)
                    Ruleset.Value = targetRuleset;
            }

            Beatmap.Value = beatmapManager.GetWorkingBeatmap(beatmapInfo);

            var player = new CoursePlayer(launchContext)
            {
                ReturnDirectlyToStage = true,
            };
            player.TrackFinished += outcome => Schedule(() => ApplyTrackOutcome(outcome));

            this.Push(new PlayerLoader(() => player));
            return true;
        }

        public CourseRunTrackRecord? ApplyTrackOutcome(CourseTrackPlayOutcome outcome)
        {
            ArgumentNullException.ThrowIfNull(outcome);

            if (coordinator.ActiveSession == null || coordinator.ActiveSession.Status != CourseRunStatus.InProgress)
                return null;

            if (outcome.Aborted)
            {
                coordinator.AbortRun();
                refreshAllPanels();
                return null;
            }

            var input = new CourseTrackCompletionInput
            {
                ScoreId = outcome.ScoreInfo?.ID,
                ScoreHash = outcome.ScoreInfo?.Hash ?? string.Empty,
                EndHealth = outcome.EndHealth,
                Failed = outcome.Failed,
                Accuracy = outcome.ScoreInfo?.Accuracy,
                MaxCombo = outcome.ScoreInfo?.MaxCombo,
            };

            var trackRecord = coordinator.RecordTrackCompleted(
                input,
                danEvidence: outcome.DanEvidence,
                scoreResolver: resolveScoreLookup);

            if (coordinator.ActiveSession.Status != CourseRunStatus.InProgress)
                inspectedRun = courseStore.GetRun(coordinator.ActiveSession.RunId);

            refreshAllPanels();
            return trackRecord;
        }

        public bool TryOpenTrackResults(CourseRunTrackRecord trackRecord)
        {
            var scoreInfo = resolveDetachedScore(trackRecord.ScoreId);

            if (scoreInfo == null)
            {
                showBanner(EzCourseStrings.SCORE_MISSING_FALLBACK, colours.RedLight);
                return false;
            }

            var results = EzResultsScreenFactory.Create(scoreInfo, useUpstreamResultsV2: false, canRetry: false, allowWatchingReplay: true, isLocalPlay: true);
            this.Push(results);
            return true;
        }

        public bool TryLaunchTrackReplay(CourseRunTrackRecord trackRecord, CourseEnvironmentSnapshot? fallbackEnvironment = null)
        {
            var scoreInfo = resolveDetachedScore(trackRecord.ScoreId);

            if (scoreInfo == null || scoreManager == null || beatmapManager == null)
            {
                showBanner(EzCourseStrings.SCORE_MISSING_FALLBACK, colours.RedLight);
                return false;
            }

            string md5 = trackRecord.BeatmapMd5;
            var beatmapInfo = beatmapManager.QueryBeatmap("MD5Hash == $0 AND BeatmapSet.DeletePending == false", md5);

            if (beatmapInfo == null)
            {
                showBanner(EzCourseStrings.BEATMAP_MISSING_FALLBACK, colours.RedLight);
                return false;
            }

            var score = scoreManager.GetScore(scoreInfo);

            if (score == null || !score.Replay.HasReceivedAllFrames)
            {
                showBanner(EzCourseStrings.REPLAY_UNAVAILABLE_FALLBACK, colours.RedLight);
                return false;
            }

            var frozenEnv = tryDeserializeEnvironment(trackRecord.EnvironmentJson) ?? fallbackEnvironment ?? Definition.Environment;

            Beatmap.Value = beatmapManager.GetWorkingBeatmap(beatmapInfo);
            Ruleset.Value = scoreInfo.Ruleset;

            this.Push(new PlayerLoader(() => new CourseReplayPlayer(score, frozenEnv, trackRecord.StartHealth)));
            return true;
        }

        public void InspectHistoricalRun(Guid runId)
        {
            inspectedRun = courseStore.GetRun(runId);
            refreshAllPanels();
        }

        private bool tryResolveCurrentTrackBeatmap(CourseSession session, out BeatmapInfo? beatmapInfo)
        {
            beatmapInfo = null;

            if (beatmapManager == null || session.CurrentTrackIndex < 0 || session.CurrentTrackIndex >= session.Definition.Tracks.Count)
                return false;

            string md5 = session.Definition.Tracks[session.CurrentTrackIndex].BeatmapMd5;
            if (string.IsNullOrWhiteSpace(md5))
                return false;

            beatmapInfo = beatmapManager.QueryBeatmap("MD5Hash == $0 AND BeatmapSet.DeletePending == false", md5);
            return beatmapInfo != null;
        }

        private CourseScoreLookupResult? resolveScoreLookup(Guid scoreId)
        {
            if (ScoreLookupOverride != null)
                return ScoreLookupOverride(scoreId);

            if (realm == null)
                return null;

            return realm.Run(r =>
            {
                var s = r.Find<ScoreInfo>(scoreId);
                if (s == null)
                    return null;

                bool beatmapExists = s.BeatmapInfo != null && s.BeatmapInfo.BeatmapSet != null && !s.BeatmapInfo.BeatmapSet.DeletePending;

                return new CourseScoreLookupResult
                {
                    ScoreId = s.ID,
                    ScoreHash = s.Hash ?? string.Empty,
                    BeatmapMd5 = s.BeatmapInfo?.MD5Hash ?? string.Empty,
                    BeatmapExists = beatmapExists,
                };
            });
        }

        private ScoreInfo? resolveDetachedScore(Guid? scoreId)
        {
            if (!scoreId.HasValue || realm == null)
                return null;

            return realm.Run(r => r.Find<ScoreInfo>(scoreId.Value)?.DeepClone());
        }

        private static CourseEnvironmentSnapshot? tryDeserializeEnvironment(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                return JsonSerializer.Deserialize<CourseEnvironmentSnapshot>(json, env_json_options);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private void restoreSavedSelection()
        {
            if (!savedSelectionCaptured)
                return;

            if (savedRuleset != null)
                Ruleset.Value = savedRuleset;

            if (savedBeatmap != null)
                Beatmap.Value = savedBeatmap;

            if (savedMods != null)
                Mods.Value = savedMods;
        }

        private Drawable buildHeader() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Children = new Drawable[]
            {
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 4),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = LocalisableString.Interpolate($"{EzCourseStrings.STAGE_HEADER} — {Definition.Name}"),
                            Font = OsuFont.UiDefault.With(size: 26, weight: FontWeight.Bold),
                        },
                        new OsuSpriteText
                        {
                            Text = LocalisableString.Interpolate($"{Definition.Kind.GetLocalisableDescription()} | {EzCourseStrings.TrackCount(Definition.Tracks.Count)} | {Definition.IntermissionPolicy.GetLocalisableDescription()}"),
                            Font = OsuFont.UiDefault.With(size: 13),
                            Colour = colours.GrayB,
                        },
                    },
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Children = new Drawable[]
                    {
                        new RoundedButton
                        {
                            Width = 148,
                            Height = 36,
                            Text = EzCourseStrings.START_NEW_RUN_BUTTON,
                            TooltipText = EzCourseStrings.START_NEW_RUN_TOOLTIP,
                            BackgroundColour = colours.GreenDark,
                            Action = () => StartNewRun(),
                        },
                        new RoundedButton
                        {
                            Width = 110,
                            Height = 36,
                            Text = EzCourseStrings.RETURN_TO_LOBBY_BUTTON,
                            TooltipText = EzCourseStrings.RETURN_TO_LOBBY_TOOLTIP,
                            BackgroundColour = colours.Gray4,
                            Action = this.Exit,
                        },
                    },
                },
            },
        };

        private Drawable buildHealthAndBannerBar() => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Padding = new MarginPadding { Top = 10 },
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 6),
            Children = new Drawable[]
            {
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 28,
                    Masking = true,
                    CornerRadius = 6,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(36, 40, 56, 235),
                        },
                        healthFillBar = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Width = 1f,
                            Colour = colours.GreenDark,
                        },
                        healthText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Margin = new MarginPadding { Left = 10 },
                            Font = OsuFont.UiDefault.With(size: 13, weight: FontWeight.SemiBold),
                        },
                    },
                },
                statusBannerText = new OsuSpriteText
                {
                    Font = OsuFont.UiDefault.With(size: 14, weight: FontWeight.SemiBold),
                    Alpha = 0,
                },
            },
        };

        private Drawable buildTracksPanel() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(28, 31, 44, 235),
                },
                new OsuScrollContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(12),
                    Child = tracksFlow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 8),
                    },
                },
            },
        };

        private Drawable buildRightColumn() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 10,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(28, 31, 44, 235),
                },
                new OsuScrollContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(14),
                    Child = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 14),
                        Children = new Drawable[]
                        {
                            intermissionFlow = new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 8),
                            },
                            summaryFlow = new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 6),
                            },
                            historyFlow = new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 6),
                            },
                        },
                    },
                },
            },
        };

        private void refreshAllPanels()
        {
            var session = coordinator.ActiveSession;
            double displayedHealth = session?.ActiveCarryoverHealth
                ?? inspectedRun?.FinalHealth
                ?? Definition.Environment?.InitialHealth
                ?? 1.0;

            displayedHealth = Math.Clamp(displayedHealth, 0.0, 1.0);
            healthFillBar.Width = (float)displayedHealth;
            healthFillBar.Colour = displayedHealth > 0.35 ? colours.GreenDark : (displayedHealth > 0 ? colours.YellowDark : colours.RedDark);
            healthText.Text = LocalisableString.Interpolate($"{EzCourseStrings.HEALTH_CARRYOVER_LABEL}: {displayedHealth:P0}");

            rebuildTrackCards();
            rebuildIntermissionPanel();
            rebuildSummaryPanel();
            rebuildHistoryPanel();
        }

        private void rebuildTrackCards()
        {
            tracksFlow.Clear();

            var session = coordinator.ActiveSession;
            IReadOnlyList<CourseRunTrackRecord> recordedTracks = session != null
                ? session.CompletedTracks
                : (inspectedRun?.Tracks ?? Array.Empty<CourseRunTrackRecord>());

            CourseRunScoreVerification? verification = inspectedRun != null && realm != null
                ? courseStore.ReconcileScoreAvailability(inspectedRun.RunId, resolveScoreLookup)
                : null;

            for (int i = 0; i < Definition.Tracks.Count; i++)
            {
                var track = Definition.Tracks[i];
                var record = recordedTracks.FirstOrDefault(r => r.TrackOrder == i);
                var trackVerify = verification?.Tracks.FirstOrDefault(t => t.TrackOrder == i);
                bool isCurrent = session != null && session.Status == CourseRunStatus.InProgress && session.CurrentTrackIndex == i;

                string title = string.IsNullOrWhiteSpace(track.TitleSnapshot) ? track.BeatmapMd5 : track.TitleSnapshot;
                string diff = string.IsNullOrWhiteSpace(track.DifficultyNameSnapshot) ? string.Empty : $" [{track.DifficultyNameSnapshot}]";

                LocalisableString statusLabel = record != null
                    ? record.Status.GetLocalisableDescription()
                    : (isCurrent ? EzCourseStrings.TRACK_CURRENT_BADGE : EzCourseStrings.TRACK_UPCOMING_BADGE);

                var cardContent = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Padding = new MarginPadding(12),
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 6),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = LocalisableString.Interpolate($"{EzCourseStrings.TrackOrderHeader(i + 1, Definition.Tracks.Count)} — {title}{diff}"),
                            Font = OsuFont.UiDefault.With(size: 16, weight: FontWeight.SemiBold),
                        },
                        new OsuSpriteText
                        {
                            Text = statusLabel,
                            Font = OsuFont.UiDefault.With(size: 13),
                            Colour = isCurrent ? colours.BlueLight : (record?.Status == CourseTrackEvaluationStatus.Passed ? colours.GreenLight : colours.GrayB),
                        },
                    },
                };

                if (record != null)
                {
                    string accText = record.Accuracy.HasValue ? $"{record.Accuracy.Value:P2}" : "-";
                    cardContent.Add(new OsuSpriteText
                    {
                        Text = $"HP {record.StartHealth:P0} → {record.EndHealth:P0} | Acc {accText}",
                        Font = OsuFont.UiDefault.With(size: 12),
                        Colour = colours.GrayC,
                    });

                    var actions = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(8, 0),
                    };

                    if (trackVerify != null && !trackVerify.ScoreExists)
                    {
                        actions.Add(new OsuSpriteText
                        {
                            Text = EzCourseStrings.SCORE_MISSING_FALLBACK,
                            Font = OsuFont.UiDefault.With(size: 12),
                            Colour = colours.RedLight,
                        });
                    }
                    else if (trackVerify != null && !trackVerify.BeatmapExists)
                    {
                        actions.Add(new OsuSpriteText
                        {
                            Text = EzCourseStrings.BEATMAP_MISSING_FALLBACK,
                            Font = OsuFont.UiDefault.With(size: 12),
                            Colour = colours.RedLight,
                        });
                    }
                    else if (record.ScoreId.HasValue)
                    {
                        actions.Add(new RoundedButton
                        {
                            Width = 104,
                            Height = 28,
                            Text = EzCourseStrings.VIEW_RESULTS_BUTTON,
                            TooltipText = EzCourseStrings.VIEW_RESULTS_TOOLTIP,
                            BackgroundColour = colours.BlueDark,
                            Action = () => TryOpenTrackResults(record),
                        });
                        actions.Add(new RoundedButton
                        {
                            Width = 104,
                            Height = 28,
                            Text = EzCourseStrings.WATCH_REPLAY_BUTTON,
                            TooltipText = EzCourseStrings.WATCH_REPLAY_TOOLTIP,
                            BackgroundColour = colours.PurpleDark,
                            Action = () => TryLaunchTrackReplay(record, session?.FrozenEnvironment),
                        });
                    }

                    cardContent.Add(actions);
                }

                tracksFlow.Add(new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 8,
                    BorderThickness = isCurrent ? 2 : 0,
                    BorderColour = colours.BlueLight,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = isCurrent ? new Color4(46, 56, 82, 245) : new Color4(38, 42, 58, 225),
                        },
                        cardContent,
                    },
                });
            }
        }

        private void rebuildIntermissionPanel()
        {
            intermissionFlow.Clear();
            countdownText = null;

            var session = coordinator.ActiveSession;

            if (session == null || session.Status != CourseRunStatus.InProgress)
                return;

            intermissionFlow.Add(new OsuSpriteText
            {
                Text = session.IsWaitingForIntermission ? EzCourseStrings.INTERMISSION_HEADER : EzCourseStrings.STAGE_HEADER,
                Font = OsuFont.UiDefault.With(size: 17, weight: FontWeight.Bold),
            });

            if (session.IsWaitingForIntermission && session.ActiveIntermission != null)
            {
                if (session.ActiveIntermission.Policy == CourseIntermissionPolicy.AutoContinueCountdown)
                {
                    countdownText = new OsuSpriteText
                    {
                        Text = EzCourseStrings.AutoContinueCountdown((int)Math.Ceiling(session.ActiveIntermission.RemainingSeconds)),
                        Font = OsuFont.UiDefault.With(size: 14, weight: FontWeight.SemiBold),
                        Colour = colours.YellowLight,
                    };
                    intermissionFlow.Add(countdownText);
                }

                intermissionFlow.Add(new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Children = new Drawable[]
                    {
                        new RoundedButton
                        {
                            Width = 156,
                            Height = 36,
                            Text = EzCourseStrings.CONTINUE_NEXT_TRACK_BUTTON,
                            TooltipText = EzCourseStrings.CONTINUE_NEXT_TRACK_TOOLTIP,
                            BackgroundColour = colours.GreenDark,
                            Enabled = { Value = session.ActiveIntermission.Policy == CourseIntermissionPolicy.ManualContinue || session.ActiveIntermission.AllowEarlyManualAdvance },
                            Action = () => TryAdvanceIntermission(),
                        },
                        new RoundedButton
                        {
                            Width = 110,
                            Height = 36,
                            Text = EzCourseStrings.ABORT_RUN_BUTTON,
                            TooltipText = EzCourseStrings.ABORT_RUN_TOOLTIP,
                            BackgroundColour = colours.RedDark,
                            Action = () => AbortActiveRun(),
                        },
                    },
                });
            }
            else
            {
                intermissionFlow.Add(new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Children = new Drawable[]
                    {
                        new RoundedButton
                        {
                            Width = 156,
                            Height = 36,
                            Text = EzCourseStrings.PLAY_CURRENT_TRACK_BUTTON,
                            TooltipText = EzCourseStrings.PLAY_CURRENT_TRACK_TOOLTIP,
                            BackgroundColour = colours.BlueDark,
                            Action = () => LaunchCurrentTrack(),
                        },
                        new RoundedButton
                        {
                            Width = 110,
                            Height = 36,
                            Text = EzCourseStrings.ABORT_RUN_BUTTON,
                            TooltipText = EzCourseStrings.ABORT_RUN_TOOLTIP,
                            BackgroundColour = colours.RedDark,
                            Action = () => AbortActiveRun(),
                        },
                    },
                });
            }
        }

        private void rebuildSummaryPanel()
        {
            summaryFlow.Clear();

            var run = inspectedRun;
            var session = coordinator.ActiveSession;

            if (run == null && (session == null || session.Status == CourseRunStatus.InProgress))
                return;

            CourseRunStatus status = run?.Status ?? session!.Status;
            double? overallAcc = run?.OverallAccuracy ?? session?.OverallAccuracy;
            double finalHealth = run?.FinalHealth ?? session?.CurrentHealth ?? 0;
            string achievedGrade = run?.AchievedGrade ?? session?.AchievedGrade ?? string.Empty;

            summaryFlow.Add(new OsuSpriteText
            {
                Text = EzCourseStrings.SUMMARY_HEADER,
                Font = OsuFont.UiDefault.With(size: 17, weight: FontWeight.Bold),
            });

            summaryFlow.Add(new OsuSpriteText
            {
                Text = LocalisableString.Interpolate($"{status.GetLocalisableDescription()} | {EzCourseStrings.OVERALL_ACCURACY_LABEL}: {(overallAcc.HasValue ? $"{overallAcc.Value:P2}" : "-")}"),
                Font = OsuFont.UiDefault.With(size: 14),
                Colour = status == CourseRunStatus.Cleared ? colours.GreenLight : colours.RedLight,
            });

            summaryFlow.Add(new OsuSpriteText
            {
                Text = LocalisableString.Interpolate($"{EzCourseStrings.FINAL_HEALTH_LABEL}: {finalHealth:P0}"),
                Font = OsuFont.UiDefault.With(size: 13),
                Colour = colours.GrayC,
            });

            if (!string.IsNullOrWhiteSpace(achievedGrade))
            {
                summaryFlow.Add(new OsuSpriteText
                {
                    Text = LocalisableString.Interpolate($"{EzCourseStrings.ACHIEVED_GRADE_LABEL}: {achievedGrade}"),
                    Font = OsuFont.UiDefault.With(size: 15, weight: FontWeight.Bold),
                    Colour = colours.YellowLight,
                });
            }

            if (coordinator.LastEvaluationResult != null && Definition.Kind == CourseDefinitionKind.Dan && (run == null || run.RunId == coordinator.LastEvaluationResult.RunId))
            {
                var eval = coordinator.LastEvaluationResult;
                LocalisableString evalText = eval.EvaluatedStatus switch
                {
                    CourseRunStatus.Cleared => EzCourseStrings.DAN_EVALUATION_PASSED,
                    CourseRunStatus.Invalid => EzCourseStrings.DAN_EVALUATION_INVALID,
                    _ => EzCourseStrings.DAN_EVALUATION_FAILED,
                };

                summaryFlow.Add(new OsuSpriteText
                {
                    Text = evalText,
                    Font = OsuFont.UiDefault.With(size: 13, weight: FontWeight.SemiBold),
                    Colour = eval.EvaluatedStatus == CourseRunStatus.Cleared ? colours.GreenLight : colours.RedLight,
                });

                if (!string.IsNullOrWhiteSpace(eval.AwardedBadgeDisplayName))
                {
                    summaryFlow.Add(new OsuSpriteText
                    {
                        Text = LocalisableString.Interpolate($"{EzCourseStrings.DAN_BADGE_LABEL}: {eval.AwardedBadgeDisplayName}"),
                        Font = OsuFont.UiDefault.With(size: 13),
                        Colour = colours.PurpleLight,
                    });
                }
            }
        }

        private void rebuildHistoryPanel()
        {
            historyFlow.Clear();

            historyFlow.Add(new OsuSpriteText
            {
                Text = EzCourseStrings.RECENT_HISTORY_HEADER,
                Font = OsuFont.UiDefault.With(size: 17, weight: FontWeight.Bold),
            });

            var runs = courseStore.ListRuns(definitionId: Definition.Id, limit: 10);

            if (runs.Count == 0)
            {
                historyFlow.Add(new OsuSpriteText
                {
                    Text = EzCourseStrings.NO_HISTORY_HINT,
                    Font = OsuFont.UiDefault.With(size: 13),
                    Colour = colours.Gray9,
                });
                return;
            }

            foreach (var r in runs)
            {
                var run = r;
                string acc = run.OverallAccuracy.HasValue ? $"{run.OverallAccuracy.Value:P2}" : "-";
                string grade = string.IsNullOrWhiteSpace(run.AchievedGrade) ? string.Empty : $" | {run.AchievedGrade}";

                historyFlow.Add(new ClickableContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 6,
                    Action = () => InspectHistoricalRun(run.RunId),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = inspectedRun?.RunId == run.RunId ? new Color4(52, 62, 88, 255) : new Color4(38, 42, 58, 220),
                        },
                        new OsuSpriteText
                        {
                            Padding = new MarginPadding(8),
                            Text = LocalisableString.Interpolate($"{run.Status.GetLocalisableDescription()} | {acc} | HP {run.FinalHealth:P0}{grade}"),
                            Font = OsuFont.UiDefault.With(size: 13),
                            Colour = run.Status == CourseRunStatus.Cleared ? colours.GreenLight : colours.GrayC,
                        },
                    },
                });
            }
        }

        private void showBanner(LocalisableString text, Color4 colour)
        {
            statusBannerText.Text = text;
            statusBannerText.Colour = colour;
            statusBannerText.Alpha = 1;
        }

        private void clearBanner()
        {
            statusBannerText.Alpha = 0;
        }
    }
}
