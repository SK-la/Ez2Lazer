// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge : VisibilityContainer
    {
        public const float CORNER_RADIUS = EzUIStyleV1.CORNER_RADIUS_WEDGE;

        [Resolved]
        private IBindable<WorkingBeatmap> working { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private IBindable<SongSelect.BeatmapSetLookupResult?> onlineLookupResult { get; set; } = null!;

        public float TopPadding { get; init; }

        protected override bool StartHidden => true;

        private ModSettingChangeTracker? settingChangeTracker;

        private BeatmapSetOnlineStatusPill statusPill = null!;
        private OsuHoverContainer titleLink = null!;
        private MarqueeContainer titleLabel = null!;
        private OsuHoverContainer artistLink = null!;
        private MarqueeContainer artistLabel = null!;

        internal string DisplayedTitle { get; private set; } = string.Empty;
        internal string DisplayedArtist { get; private set; } = string.Empty;

        private StatisticPlayCount playCount = null!;
        private FavouriteButton favouriteButton = null!;
        private Statistic lengthStatistic = null!;
        private Statistic bpmStatistic = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private LocalisationManager localisation { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private EzAnalysisCache ezAnalysisCache { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        private DifficultyDisplay difficultyDisplay = null!;
        private EzDisplayKpsGraph kpsGraph = null!;

        private IBindable<EzAnalysisResult>? ezAnalysisBindable;
        private CancellationTokenSource? ezAnalysisCancellationSource;
        private Bindable<string>? analysisSystemSelection;

        private double lastDrainLengthMs;
        private double lastBaselineLengthMs;
        private bool wedgeMetricsApplied;
        private bool deferInitialAnalysisUpdate;
        private EzSongSelectAnalysisDisplay.PanelMetrics lastWedgeMetrics;

        private FillFlowContainer statisticsFlow = null!;
        private MeasuredShearAligningWrapper statusContents = null!;
        private MeasuredShearAligningWrapper titleContents = null!;
        private MeasuredShearAligningWrapper artistContents = null!;
        private MeasuredShearAligningWrapper statisticsContents = null!;
        private MeasuredShearAligningWrapper difficultyContents = null!;

        internal double MaxUpdateSubtreeMsForTest { get; private set; }
        internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }
        internal double MaxUpdateDisplayMsForTest { get; private set; }
        internal long MaxUpdateDisplayAtTimestampForTest { get; private set; }
        internal double MaxEzAnalysisDisplayMsForTest { get; private set; }
        internal long MaxEzAnalysisDisplayAtTimestampForTest { get; private set; }
        internal double MaxWedgeMetricsApplyMsForTest { get; private set; }
        internal long MaxWedgeMetricsApplyAtTimestampForTest { get; private set; }
        internal double MaxKpsGraphUpdateMsForTest { get; private set; }
        internal long MaxKpsGraphUpdateAtTimestampForTest { get; private set; }

        internal string GetUpdateSubtreePhaseSummaryForTest(Func<long, double> elapsedSinceEntry)
            => $"status={statusContents.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(statusContents.MaxUpdateSubtreeAtTimestampForTest):F1}ms "
               + $"title={titleContents.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(titleContents.MaxUpdateSubtreeAtTimestampForTest):F1}ms "
               + $"artist={artistContents.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(artistContents.MaxUpdateSubtreeAtTimestampForTest):F1}ms "
               + $"statistics={statisticsContents.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(statisticsContents.MaxUpdateSubtreeAtTimestampForTest):F1}ms "
               + $"difficulty={difficultyContents.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(difficultyContents.MaxUpdateSubtreeAtTimestampForTest):F1}ms "
               + $"difficultyDrawable={difficultyDisplay.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(difficultyDisplay.MaxUpdateSubtreeAtTimestampForTest):F1}ms "
               + $"difficultyUpdate={difficultyDisplay.MaxUpdateDisplayMsForTest:F1}ms@{elapsedSinceEntry(difficultyDisplay.MaxUpdateDisplayAtTimestampForTest):F1}ms "
               + $"difficultyGrids={difficultyDisplay.GetInnerUpdateSubtreeSummaryForTest(elapsedSinceEntry)}";

        internal void ResetPerformanceMeasurementsForTest()
        {
            MaxUpdateSubtreeMsForTest = 0;
            MaxUpdateSubtreeAtTimestampForTest = 0;
            MaxUpdateDisplayMsForTest = 0;
            MaxUpdateDisplayAtTimestampForTest = 0;
            MaxEzAnalysisDisplayMsForTest = 0;
            MaxEzAnalysisDisplayAtTimestampForTest = 0;
            MaxWedgeMetricsApplyMsForTest = 0;
            MaxWedgeMetricsApplyAtTimestampForTest = 0;
            MaxKpsGraphUpdateMsForTest = 0;
            MaxKpsGraphUpdateAtTimestampForTest = 0;
            statusContents.ResetMeasurementForTest();
            titleContents.ResetMeasurementForTest();
            artistContents.ResetMeasurementForTest();
            statisticsContents.ResetMeasurementForTest();
            difficultyContents.ResetMeasurementForTest();
            difficultyDisplay.ResetPerformanceMeasurementsForTest();
        }

        public BeatmapTitleWedge()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        public override bool UpdateSubTree()
        {
            long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            bool updated = base.UpdateSubTree();

            if (updateStart == 0)
                return updated;

            long updateEnd = Stopwatch.GetTimestamp();
            double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

            if (updateMs > MaxUpdateSubtreeMsForTest)
            {
                MaxUpdateSubtreeMsForTest = updateMs;
                MaxUpdateSubtreeAtTimestampForTest = updateEnd;
            }

            return updated;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Masking = true;
            CornerRadius = CORNER_RADIUS;

            InternalChildren = new Drawable[]
            {
                new EzSongSelectWedgeBackground(),
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Padding = new MarginPadding
                    {
                        Top = SongSelect.WEDGE_CONTENT_MARGIN + TopPadding,
                        Left = SongSelect.WEDGE_CONTENT_MARGIN
                    },
                    Spacing = new Vector2(0f, 4f),
                    Children = new Drawable[]
                    {
                        statusContents = new MeasuredShearAligningWrapper(new Container
                        {
                            Shear = -OsuGame.SHEAR,
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Children = new Drawable[]
                            {
                                statusPill = new BeatmapSetOnlineStatusPill
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    ShowUnknownStatus = true,
                                    TextSize = OsuFont.Style.Caption1.Size,
                                    TextPadding = new MarginPadding { Horizontal = 6, Vertical = 1 },
                                },
                                new EzManiaModeFlow
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Margin = new MarginPadding { Right = 10f },
                                },
                            },
                        }),
                        titleContents = new MeasuredShearAligningWrapper(new Container
                        {
                            Shear = -OsuGame.SHEAR,
                            RelativeSizeAxes = Axes.X,
                            Height = OsuFont.Style.Title.Size,
                            Margin = new MarginPadding { Bottom = -4f },
                            Child = titleLink = new OsuHoverContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Child = titleLabel = new MarqueeContainer
                                {
                                    OverflowSpacing = 50,
                                }
                            }
                        }),
                        artistContents = new MeasuredShearAligningWrapper(new Container
                        {
                            Shear = -OsuGame.SHEAR,
                            RelativeSizeAxes = Axes.X,
                            Height = OsuFont.Style.Heading2.Size,
                            Margin = new MarginPadding { Left = 1f },
                            Child = artistLink = new OsuHoverContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Child = artistLabel = new MarqueeContainer
                                {
                                    OverflowSpacing = 50,
                                }
                            }
                        }),
                        statisticsContents = new MeasuredShearAligningWrapper(statisticsFlow = new FillFlowContainer
                        {
                            Shear = -OsuGame.SHEAR,
                            AutoSizeAxes = Axes.X,
                            Height = 30,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(2f, 0f),
                            Children = new Drawable[]
                            {
                                playCount = new StatisticPlayCount(background: true, leftPadding: SongSelect.WEDGE_CONTENT_MARGIN, minSize: 50f)
                                {
                                    Margin = new MarginPadding { Left = -SongSelect.WEDGE_CONTENT_MARGIN },
                                },
                                favouriteButton = new FavouriteButton(),
                                lengthStatistic = new Statistic(OsuIcon.Clock),
                                bpmStatistic = new Statistic(OsuIcon.Metronome)
                                {
                                    TooltipText = BeatmapsetsStrings.ShowStatsBpm,
                                    Margin = new MarginPadding { Left = 5f },
                                },
                                // KPS 折线图，所有模式通用。尺寸保持与统计栏高度一致。
                                kpsGraph = new EzDisplayKpsGraph
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Size = new Vector2(300, 30),
                                    HoverValueEnabled = true,
                                    Margin = new MarginPadding { Left = 5f },
                                    Blending = BlendingParameters.Mixture,
                                    LineColour = Colour4.IndianRed,
                                },
                            },
                        }),
                        difficultyContents = new MeasuredShearAligningWrapper(new Container
                        {
                            Shear = -OsuGame.SHEAR,
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Margin = new MarginPadding { Left = -SongSelect.WEDGE_CONTENT_MARGIN },
                            Padding = new MarginPadding { Right = -SongSelect.WEDGE_CONTENT_MARGIN },
                            Child = difficultyDisplay = new DifficultyDisplay(),
                        }),
                    },
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            deferInitialAnalysisUpdate = true;
            working.BindValueChanged(_ => updateDisplay());
            ruleset.BindValueChanged(_ => updateDisplay());
            onlineLookupResult.BindValueChanged(_ => updateDisplay());

            // The pills read the selected analysis system; switching it re-resolves from the same cached pass.
            analysisSystemSelection = ezConfig.GetBindable<string>(Ez2Setting.AnalysisSystemSelection);
            analysisSystemSelection.BindValueChanged(_ => Scheduler.AddOnce(refreshAnalysisForSystem), true);

            mods.BindValueChanged(m =>
            {
                settingChangeTracker?.Dispose();

                updateLengthAndBpmStatistics();
                computeEzAnalysis();

                settingChangeTracker = new ModSettingChangeTracker(m.NewValue);
                settingChangeTracker.SettingChanged += _ => updateLengthAndBpmStatistics();
            });

            updateDisplay();
            Scheduler.AddDelayed(() =>
            {
                if (IsDisposed)
                    return;

                deferInitialAnalysisUpdate = false;
                updateEzAnalysisDisplay();
            }, 1);

            statisticsFlow.AutoSizeDuration = 100;
            statisticsFlow.AutoSizeEasing = Easing.OutQuint;
        }

        protected override void PopIn()
        {
            this.MoveToX(0, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeIn(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        protected override void PopOut()
        {
            this.MoveToX(-150, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeOut(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        private void updateDisplay()
        {
            long phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            var metadata = working.Value.Metadata;
            var beatmapInfo = working.Value.BeatmapInfo;

            statusPill.Status = beatmapInfo.Status;

            var titleText = new RomanisableString(metadata.TitleUnicode, metadata.Title);
            titleLabel.CreateContent = () => new OsuSpriteText
            {
                Text = titleText,
                Shadow = true,
                Font = OsuFont.Style.Title,
            };
            titleLink.Action = () => songSelect?.AddToSearch(titleText.GetPreferred(localisation.CurrentParameters.Value.PreferOriginalScript));
            DisplayedTitle = titleText.ToString();

            var artistText = new RomanisableString(metadata.ArtistUnicode, metadata.Artist);
            artistLabel.CreateContent = () => new OsuSpriteText
            {
                Text = artistText,
                Shadow = true,
                Font = OsuFont.Style.Heading2,
            };
            artistLink.Action = () => songSelect?.AddToSearch(artistText.GetPreferred(localisation.CurrentParameters.Value.PreferOriginalScript));
            DisplayedArtist = artistText.ToString();

            if (deferInitialAnalysisUpdate)
            {
                clearEzAnalysisBinding();
                kpsGraph.SetPoints(EzSongSelectAnalysisDisplay.EMPTY.KpsList);
                wedgeMetricsApplied = false;
                difficultyDisplay.ApplyKpcMetrics(EzSongSelectAnalysisDisplay.EMPTY, null);
            }
            else
                updateEzAnalysisDisplay();

            updateLengthAndBpmStatistics();
            updateOnlineDisplay();

            (MaxUpdateDisplayMsForTest, MaxUpdateDisplayAtTimestampForTest)
                = recordMaximumPhase(phaseStart, MaxUpdateDisplayMsForTest, MaxUpdateDisplayAtTimestampForTest);
        }

        private void updateEzAnalysisDisplay()
        {
            long phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            clearEzAnalysisBinding();
            kpsGraph.SetPoints(EzSongSelectAnalysisDisplay.EMPTY.KpsList);
            wedgeMetricsApplied = false;

            if (working.Value.BeatmapInfo is not BeatmapInfo beatmapInfo)
            {
                difficultyDisplay.ApplyKpcMetrics(EzSongSelectAnalysisDisplay.EMPTY, null);
                (MaxEzAnalysisDisplayMsForTest, MaxEzAnalysisDisplayAtTimestampForTest)
                    = recordMaximumPhase(phaseStart, MaxEzAnalysisDisplayMsForTest, MaxEzAnalysisDisplayAtTimestampForTest);
                return;
            }

            difficultyDisplay.ApplyKpcMetrics(EzSongSelectAnalysisDisplay.EMPTY, readoutSkillStar(beatmapInfo));
            computeEzAnalysis();
            (MaxEzAnalysisDisplayMsForTest, MaxEzAnalysisDisplayAtTimestampForTest)
                = recordMaximumPhase(phaseStart, MaxEzAnalysisDisplayMsForTest, MaxEzAnalysisDisplayAtTimestampForTest);
        }

        private void clearEzAnalysisBinding()
        {
            ezAnalysisBindable?.UnbindAll();
            ezAnalysisBindable = null;

            ezAnalysisCancellationSource?.Cancel();
            ezAnalysisCancellationSource?.Dispose();
            ezAnalysisCancellationSource = null;
        }

        private void refreshAnalysisForSystem()
        {
            if (!wedgeMetricsApplied || working.Value.BeatmapInfo is not BeatmapInfo beatmapInfo)
                return;

            applyWedgeEzAnalysis(ezAnalysisCache.TryGet(beatmapInfo, mods.Value));
        }

        private void computeEzAnalysis()
        {
            if (working.Value.BeatmapInfo is not BeatmapInfo beatmapInfo)
                return;

            clearEzAnalysisBinding();

            ezAnalysisCancellationSource = new CancellationTokenSource();
            ezAnalysisBindable = ezAnalysisCache.GetBindableAnalysis(beatmapInfo, ezAnalysisCancellationSource.Token, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
            ezAnalysisBindable.BindValueChanged(result => applyWedgeEzAnalysis(result.NewValue), true);
        }

        private void applyWedgeEzAnalysis(EzAnalysisResult? result)
        {
            if (working.Value.BeatmapInfo is not BeatmapInfo beatmapInfo)
                return;

            if (result is { } analysis && !EzSongSelectAnalysisDisplay.ShouldApplyPanelKpsUpdate(analysis, mods.Value))
                return;

            applyWedgeMetrics(EzSongSelectAnalysisDisplay.Resolve(beatmapInfo, result, mods.Value), readoutSkillStar(beatmapInfo));
        }

        private double? readoutSkillStar(BeatmapInfo beatmap)
            => ezAnalysisCache.ReadVariantValues(beatmap, mods.Value).SkillStar;

        private void applyWedgeMetrics(in EzSongSelectAnalysisDisplay.PanelMetrics metrics, double? skillStar)
        {
            long phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            lastWedgeMetrics = metrics;
            wedgeMetricsApplied = true;
            applyWedgeKpsGraph(metrics);
            difficultyDisplay.ApplyKpcMetrics(metrics, skillStar);
            (MaxWedgeMetricsApplyMsForTest, MaxWedgeMetricsApplyAtTimestampForTest)
                = recordMaximumPhase(phaseStart, MaxWedgeMetricsApplyMsForTest, MaxWedgeMetricsApplyAtTimestampForTest);
        }

        private void applyWedgeKpsGraph(in EzSongSelectAnalysisDisplay.PanelMetrics metrics)
        {
            long phaseStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
            kpsGraph.SetPoints(
                metrics.KpsList,
                sourceLengthMs: lastDrainLengthMs,
                baselineLengthMs: lastBaselineLengthMs,
                extendToBaseline: true);

            Scheduler.Add(updateKPSGraphSize);
            (MaxKpsGraphUpdateMsForTest, MaxKpsGraphUpdateAtTimestampForTest)
                = recordMaximumPhase(phaseStart, MaxKpsGraphUpdateMsForTest, MaxKpsGraphUpdateAtTimestampForTest);
        }

        private static (double maximumMs, long maximumAtTimestamp) recordMaximumPhase(long phaseStart, double maximumMs, long maximumAtTimestamp)
        {
            if (phaseStart == 0)
                return (maximumMs, maximumAtTimestamp);

            long endTimestamp = Stopwatch.GetTimestamp();
            double elapsedMs = Stopwatch.GetElapsedTime(phaseStart, endTimestamp).TotalMilliseconds;

            if (elapsedMs > maximumMs)
                return (elapsedMs, endTimestamp);

            return (maximumMs, maximumAtTimestamp);
        }

        private sealed partial class MeasuredShearAligningWrapper : ShearAligningWrapper
        {
            internal double MaxUpdateSubtreeMsForTest { get; private set; }
            internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }

            public MeasuredShearAligningWrapper(Drawable drawable)
                : base(drawable)
            {
            }

            internal void ResetMeasurementForTest()
            {
                MaxUpdateSubtreeMsForTest = 0;
                MaxUpdateSubtreeAtTimestampForTest = 0;
            }

            public override bool UpdateSubTree()
            {
                long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                bool updated = base.UpdateSubTree();

                if (updateStart == 0)
                    return updated;

                long updateEnd = Stopwatch.GetTimestamp();
                double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

                if (updateMs > MaxUpdateSubtreeMsForTest)
                {
                    MaxUpdateSubtreeMsForTest = updateMs;
                    MaxUpdateSubtreeAtTimestampForTest = updateEnd;
                }

                return updated;
            }
        }

        private CancellationTokenSource? lengthBpmCancellationSource;

        private void updateLengthAndBpmStatistics()
        {
            lengthBpmCancellationSource?.Cancel();
            lengthBpmCancellationSource?.Dispose();
            lengthBpmCancellationSource = new CancellationTokenSource();

            var token = lengthBpmCancellationSource.Token;

            Task.Run(() =>
            {
                var beatmapInfo = working.Value.BeatmapInfo;
                // This can take time as it is a synchronous task.
                var beatmap = working.Value.Beatmap;
                var selectedMods = mods.Value;

                double rate = ModUtils.CalculateRateWithMods(selectedMods);

                int bpmMax = FormatUtils.RoundBPM(beatmap.ControlPointInfo.BPMMaximum, rate);
                int bpmMin = FormatUtils.RoundBPM(beatmap.ControlPointInfo.BPMMinimum, rate);
                int mostCommonBPM = FormatUtils.RoundBPM(60000 / beatmap.GetMostCommonBeatLength(), rate);

                double drainLength = Math.Round(beatmap.CalculateDrainLength() / rate);
                double hitLength = Math.Round(beatmapInfo.Length / rate);
                double audioLength = working.Value.TrackLoaded ? Math.Round(working.Value.Track.Length / rate) : hitLength;

                Schedule(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    lengthStatistic.Text = hitLength.ToFormattedDuration();
                    lengthStatistic.TooltipText = BeatmapsetsStrings.ShowStatsTotalLength(drainLength.ToFormattedDuration());

                    bpmStatistic.Text = bpmMin == bpmMax
                        ? $"{bpmMin}"
                        : LocalisableString.Interpolate($"{bpmMin}-{bpmMax} ({SongSelectStrings.MostlyBPM(mostCommonBPM)})");

                    lastDrainLengthMs = drainLength;
                    lastBaselineLengthMs = Math.Max(drainLength, audioLength);

                    if (wedgeMetricsApplied)
                        applyWedgeKpsGraph(lastWedgeMetrics);

                    // 由于 bpmStatistic.Text 变化会触发布局动画（100ms），需要延迟更新 KPS 图表尺寸以确保获取正确的宽度
                    Scheduler.Add(updateKPSGraphSize);
                });
            }, token);
        }

        private void updateKPSGraphSize()
        {
            float availableWidth = DrawWidth - playCount.DrawWidth - favouriteButton.DrawWidth - lengthStatistic.DrawWidth - bpmStatistic.DrawWidth - statisticsFlow.Spacing.X * 3
                                   - SongSelect.WEDGE_CONTENT_MARGIN * 2;
            kpsGraph.Width = availableWidth;
            // Logger.Log($"[EzTest] T: {DrawWidth}, {playCount.DrawWidth}, {favouriteButton.DrawWidth}, {lengthStatistic.DrawWidth}, {bpmStatistic.DrawWidth}", EzAnalysisPersistentStore.LOGGER_NAME);
        }

        private CancellationTokenSource? onlineDisplayCancellationSource;

        private void updateOnlineDisplay()
        {
            onlineDisplayCancellationSource?.Cancel();
            onlineDisplayCancellationSource?.Dispose();
            onlineDisplayCancellationSource = null;

            if (onlineLookupResult.Value?.Status != SongSelect.BeatmapSetLookupStatus.Completed)
            {
                playCount.Value = null;
                favouriteButton.SetLoading();
            }
            else
            {
                var onlineBeatmap = onlineLookupResult.Value.Result?.Beatmaps.SingleOrDefault(b => b.OnlineID == working.Value.BeatmapInfo.OnlineID);
                playCount.Value = new StatisticPlayCount.Data(onlineBeatmap?.PlayCount ?? -1, onlineBeatmap?.UserPlayCount ?? -1);
                favouriteButton.SetBeatmapSet(onlineLookupResult.Value.Result);

                onlineDisplayCancellationSource = new CancellationTokenSource();
                var token = onlineDisplayCancellationSource.Token;

                // the online fetch may have also updated the beatmap's status.
                // this needs to be checked against the *local* beatmap model rather than the online one, because it's not known here whether the status change has occurred or not
                // (think scenarios like the beatmap being locally modified).
                // it also has to be handled explicitly like this because the working beatmap's `BeatmapInfo` will not receive these updates due to being detached
                // (and because of https://github.com/ppy/osu/blob/4b73afd1957a9161e2956fc4191c8114d9958372/osu.Game/Screens/SelectV2/SongSelect.cs#L487-L488
                // which prevents working beatmap refetches caused by changes to the realm model of perceived low importance).
                realm.RunAsync(r =>
                {
                    var refetchedBeatmap = r.Find<BeatmapInfo>(working.Value.BeatmapInfo.ID);
                    return refetchedBeatmap?.Status;
                }, token).ContinueWith(t =>
                {
                    var status = t.GetResultSafely();

                    if (status != null)
                    {
                        Schedule(() =>
                        {
                            if (token.IsCancellationRequested)
                                return;

                            statusPill.Status = status.Value;
                        });
                    }
                }, token);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            clearEzAnalysisBinding();
            analysisSystemSelection?.UnbindAll();
            lengthBpmCancellationSource?.Cancel();
            lengthBpmCancellationSource?.Dispose();
            lengthBpmCancellationSource = null;
            onlineDisplayCancellationSource?.Dispose();
            onlineDisplayCancellationSource = null;
            base.Dispose(isDisposing);
        }
    }
}
