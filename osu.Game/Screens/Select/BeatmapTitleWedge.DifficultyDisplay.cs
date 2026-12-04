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
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Online.Chat;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge
    {
        public partial class DifficultyDisplay : CompositeDrawable
        {
            private const float border_weight = 2;

            [Resolved]
            private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

            [Resolved]
            private IBindable<RulesetInfo> ruleset { get; set; } = null!;

            [Resolved]
            private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

            private ModSettingChangeTracker? settingChangeTracker;

            [Resolved]
            private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

            [Resolved]
            private EzAnalysisCache ezAnalysisCache { get; set; } = null!;

            private StarRatingDisplay starRatingDisplay => dualDifficultyDisplay.Official;

            private EzDualDifficultyDisplay dualDifficultyDisplay = null!;
            private EzMetricVariantChip variantChip = null!;
            private FillFlowContainer nameLine = null!;
            private OsuSpriteText difficultyText = null!;
            private OsuSpriteText mappedByText = null!;
            private OsuHoverContainer mapperLink = null!;
            private OsuSpriteText mapperText = null!;

            private EzDisplayKpc ezDisplayKpc = null!;
            private SpreadDisplay spreadDisplay = null!;

            private MeasuredGridContainer ratingAndNameContainer = null!;
            private MeasuredGridContainer difficultyStatisticsContainer = null!;
            private DifficultyStatisticsDisplay countStatisticsDisplay = null!;
            private DifficultyStatisticsDisplay difficultyStatisticsDisplay = null!;

            private CancellationTokenSource? cancellationSource;

            // Mirrors the live difficulty; re-binding the cache's shared bindable per update would stack handlers.
            private readonly Bindable<StarDifficulty> liveDifficulty = new Bindable<StarDifficulty>();
            private CancellationTokenSource? difficultyStatisticsCancellationSource;
            private int difficultyStatisticsGeneration;

            internal double MaxUpdateSubtreeMsForTest { get; private set; }
            internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }
            internal double MaxUpdateDisplayMsForTest { get; private set; }
            internal long MaxUpdateDisplayAtTimestampForTest { get; private set; }

            internal string GetInnerUpdateSubtreeSummaryForTest(Func<long, double> elapsedSinceEntry)
                => $"rating={ratingAndNameContainer.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(ratingAndNameContainer.MaxUpdateSubtreeAtTimestampForTest):F1}ms "
                   + $"statistics={difficultyStatisticsContainer.MaxUpdateSubtreeMsForTest:F1}ms@{elapsedSinceEntry(difficultyStatisticsContainer.MaxUpdateSubtreeAtTimestampForTest):F1}ms";

            internal void ResetPerformanceMeasurementsForTest()
            {
                MaxUpdateSubtreeMsForTest = 0;
                MaxUpdateSubtreeAtTimestampForTest = 0;
                MaxUpdateDisplayMsForTest = 0;
                MaxUpdateDisplayAtTimestampForTest = 0;
                ratingAndNameContainer.ResetMeasurementForTest();
                difficultyStatisticsContainer.ResetMeasurementForTest();
            }

            protected override void Dispose(bool isDisposing)
            {
                if (isDisposing)
                    difficultyStatisticsCancellationSource?.Cancel();

                base.Dispose(isDisposing);

                if (isDisposing)
                    liveDifficulty.UnbindAll();
            }

            public DifficultyDisplay()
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
            private void load(OverlayColourProvider colourProvider)
            {
                Masking = true;
                CornerRadius = CORNER_RADIUS;
                Shear = OsuGame.SHEAR;

                InternalChildren = new Drawable[]
                {
                    new EzSongSelectWedgeBackground(),
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new ShearAligningWrapper(ratingAndNameContainer = new MeasuredGridContainer
                            {
                                Shear = -OsuGame.SHEAR,
                                AlwaysPresent = true,
                                RelativeSizeAxes = Axes.X,
                                Height = 20,
                                Margin = new MarginPadding { Vertical = 5f },
                                Padding = new MarginPadding { Left = SongSelect.WEDGE_CONTENT_MARGIN },
                                RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                ColumnDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.AutoSize),
                                    new Dimension(GridSizeMode.Absolute, 6),
                                    new Dimension(),
                                    new Dimension(GridSizeMode.AutoSize),
                                    new Dimension(GridSizeMode.Absolute, 6),
                                    new Dimension(GridSizeMode.AutoSize, maxSize: 160),
                                },
                                Content = new[]
                                {
                                    new[]
                                    {
                                        dualDifficultyDisplay = new EzDualDifficultyDisplay(animated: true)
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                        Empty(),
                                        nameLine = new FillFlowContainer
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Horizontal,
                                            Margin = new MarginPadding { Bottom = 2f },
                                            Children = new Drawable[]
                                            {
                                                difficultyText = new TruncatingSpriteText
                                                {
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                                },
                                                mappedByText = new OsuSpriteText
                                                {
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Text = " mapped by ",
                                                    Font = OsuFont.Style.Body,
                                                },
                                                mapperLink = new MapperLinkContainer
                                                {
                                                    AutoSizeAxes = Axes.Both,
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Child = mapperText = new TruncatingSpriteText
                                                    {
                                                        Shadow = true,
                                                        Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                                    },
                                                },
                                            },
                                        },
                                        spreadDisplay = new SpreadDisplay
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Margin = new MarginPadding { Left = 8f, Right = 10f },
                                        },
                                        Empty(),
                                        variantChip = new EzMetricVariantChip
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                    }
                                },
                            }),
                            new ShearAligningWrapper(new Container
                            {
                                Shear = -OsuGame.SHEAR,
                                RelativeSizeAxes = Axes.X,
                                Height = 53,
                                Padding = new MarginPadding { Bottom = border_weight, Right = border_weight },
                                Child = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Masking = true,
                                    CornerRadius = EzUIStyleV1.CORNER_RADIUS_WEDGE - border_weight,
                                    Shear = OsuGame.SHEAR,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = colourProvider.Background5.Opacity(0.8f),
                                        },
                                        difficultyStatisticsContainer = new MeasuredGridContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Padding = new MarginPadding { Left = SongSelect.WEDGE_CONTENT_MARGIN, Right = 20f, Vertical = 7.5f },
                                            Shear = -OsuGame.SHEAR,
                                            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                            ColumnDimensions = new[]
                                            {
                                                new Dimension(),
                                                new Dimension(GridSizeMode.Absolute),
                                                new Dimension(GridSizeMode.AutoSize),
                                                new Dimension(GridSizeMode.Absolute, 30),
                                                new Dimension(GridSizeMode.AutoSize),
                                            },
                                            Content = new[]
                                            {
                                                new[]
                                                {
                                                    countStatisticsDisplay = new DifficultyStatisticsDisplay
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                    },
                                                    Empty(),
                                                    // 中间列：容器自动适配并居中放置 KPC 药丸组件，避免与右侧统计重叠
                                                    ezDisplayKpc = new EzDisplayKpc
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        Scale = new Vector2(1.25f),
                                                        ShowBackground = false,
                                                    },
                                                    Empty(),
                                                    difficultyStatisticsDisplay = new DifficultyStatisticsDisplay(autoSize: true),
                                                }
                                            },
                                        }
                                    },
                                }
                            }),
                        }
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                // it is not uncommon for the beatmap and the ruleset to change in conjunction during a single update frame.
                // in that process, it is possible for the global bindable triad (beatmap / ruleset / mods) to briefly be partially invalid in combination (e.g. mods invalid for given ruleset).
                // `updateDisplay()` will initiate a difficulty calculation, and if it is allowed to run in that invalid intermediate state, it will loudly fail.
                // therefore, all changes that may initiate a difficulty calculation are debounced until the next frame to ensure the global bindable state is fully consistent -
                // and it's what you'd want to do anyway for performance reasons.
                beatmap.BindValueChanged(_ => Scheduler.AddOnce(updateDisplay));
                ruleset.BindValueChanged(_ => Scheduler.AddOnce(updateDisplay));

                bool initialModsBinding = true;
                mods.BindValueChanged(m =>
                {
                    bool isInitialBinding = initialModsBinding;
                    initialModsBinding = false;

                    settingChangeTracker?.Dispose();

                    if (!isInitialBinding)
                        updateDifficultyStatistics();

                    if (m.NewValue.Any())
                    {
                        settingChangeTracker = new ModSettingChangeTracker(m.NewValue);
                        settingChangeTracker.SettingChanged += _ => updateDifficultyStatistics();
                    }
                }, true);

                liveDifficulty.BindValueChanged(d => applyOfficialPerformance(d.NewValue));

                updateDisplay();
            }

            [Resolved]
            private ILinkHandler? linkHandler { get; set; }

            private void updateDisplay()
            {
                long updateStart = CarouselTestConfiguration.EnablePerformanceInstrumentation ? Stopwatch.GetTimestamp() : 0;
                cancellationSource?.Cancel();
                cancellationSource = new CancellationTokenSource();

                if (beatmap.IsDefault)
                {
                    ratingAndNameContainer.FadeOut(300, Easing.OutQuint);
                    countStatisticsDisplay.FadeOut(300, Easing.OutQuint);
                    spreadDisplay.Beatmap.Value = null;
                    spreadDisplay.StarDifficulty.UnbindAll();
                    dualDifficultyDisplay.ResetSunnySR();
                    dualDifficultyDisplay.ApplyPerformance(null);
                }
                else
                {
                    ratingAndNameContainer.FadeIn(300, Easing.OutQuint);
                    difficultyText.Text = beatmap.Value.BeatmapInfo.DifficultyName;
                    mapperLink.Action = () => linkHandler?.HandleLink(new LinkDetails(LinkAction.OpenUserProfile, beatmap.Value.Metadata.Author));
                    mapperText.Text = beatmap.Value.Metadata.Author.Username;
                    spreadDisplay.Beatmap.Value = beatmap.Value.BeatmapInfo;

                    if (beatmap.Value.BeatmapInfo is BeatmapInfo beatmapInfo)
                        dualDifficultyDisplay.ApplySkillStar(beatmapInfo, ezAnalysisCache.ReadVariantValues(beatmapInfo, mods.Value).SkillStar);
                }

                // The pp pill follows the same live calculation as the official star pill.
                var difficultyBindable =
                    (Bindable<StarDifficulty>)difficultyCache.GetBindableDifficulty(beatmap.Value.BeatmapInfo, cancellationSource.Token, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
                dualDifficultyDisplay.Official.Current = difficultyBindable;

                liveDifficulty.UnbindAll();
                liveDifficulty.BindTo(difficultyBindable);

                if (!beatmap.IsDefault)
                {
                    spreadDisplay.StarDifficulty.UnbindAll();
                    spreadDisplay.StarDifficulty.BindTo(dualDifficultyDisplay.Official.Current);
                }

                updateCountStatistics(cancellationSource.Token);
                updateDifficultyStatistics();

                if (updateStart != 0)
                {
                    long updateEnd = Stopwatch.GetTimestamp();
                    double updateMs = Stopwatch.GetElapsedTime(updateStart, updateEnd).TotalMilliseconds;

                    if (updateMs > MaxUpdateDisplayMsForTest)
                    {
                        MaxUpdateDisplayMsForTest = updateMs;
                        MaxUpdateDisplayAtTimestampForTest = updateEnd;
                    }
                }
            }

            private void applyOfficialPerformance(StarDifficulty starDifficulty)
            {
                if (beatmap.IsDefault)
                {
                    dualDifficultyDisplay.ApplyPerformance(null);
                    return;
                }

                applyVariantPerformance(beatmap.Value.BeatmapInfo, starDifficulty);
            }

            private sealed partial class MeasuredGridContainer : GridContainer
            {
                internal double MaxUpdateSubtreeMsForTest { get; private set; }
                internal long MaxUpdateSubtreeAtTimestampForTest { get; private set; }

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

            public void ApplyKpcMetrics(in EzSongSelectAnalysisDisplay.PanelMetrics metrics, double? skillStar)
            {
                if (beatmap.IsDefault || beatmap.Value.BeatmapInfo is not BeatmapInfo beatmapInfo)
                {
                    ezDisplayKpc.ManiaSummary = null;
                    ezDisplayKpc.Hide();
                    dualDifficultyDisplay.ResetSunnySR();
                    dualDifficultyDisplay.ApplyPerformance(null);
                    return;
                }

                if (metrics.ManiaSummary?.ColumnCounts.Count > 0)
                {
                    ezDisplayKpc.ManiaSummary = metrics.ManiaSummary;
                    ezDisplayKpc.Show();
                }
                else
                {
                    ezDisplayKpc.ManiaSummary = null;
                    ezDisplayKpc.Hide();
                }

                dualDifficultyDisplay.ApplySkillStar(beatmapInfo, skillStar);
                applyVariantPerformance(beatmapInfo, liveDifficulty.Value);
            }

            /// <summary>
            /// The pp pill follows the selected analysis system; the official difficulty is its live official half.
            /// </summary>
            private void applyVariantPerformance(BeatmapInfo beatmapInfo, in StarDifficulty officialDifficulty)
            {
                var values = ezAnalysisCache.ReadVariantValues(beatmapInfo, mods.Value, EzReadoutValues.Live(officialDifficulty));
                dualDifficultyDisplay.ApplyPerformance(values.PerformancePoints);
            }

            private void updateCountStatistics(CancellationToken cancellationToken)
            {
                if (beatmap.IsDefault)
                {
                    countStatisticsDisplay.FadeOut(300, Easing.OutQuint);
                    return;
                }

                var selectedBeatmap = beatmap.Value;
                var selectedRuleset = ruleset.Value;
                var selectedMods = mods.Value.ToArray();

                Task.Run(() =>
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    // 只读消费者：选歌界面的统计展示与难度/分析/预览共用同一次转换。
                    var playableBeatmap = EzPlayableBeatmapCache.GetShared(selectedBeatmap, selectedRuleset, selectedMods, cancellationToken);

                    cancellationToken.ThrowIfCancellationRequested();

                    var statistics = playableBeatmap.GetStatistics()
                                                    .Select(s => new StatisticDifficulty.Data(s.Name, s.BarDisplayLength ?? 0, s.BarDisplayLength ?? 0, 1, s.Content))
                                                    .ToList();

                    Schedule(() =>
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return;

                        countStatisticsDisplay.FadeIn(200, Easing.OutQuint);
                        countStatisticsDisplay.Statistics = statistics;
                    });
                }, cancellationToken);
            }

            private void updateDifficultyStatistics()
            {
                difficultyStatisticsCancellationSource?.Cancel();
                difficultyStatisticsCancellationSource = null;
                int generation = ++difficultyStatisticsGeneration;

                if (beatmap.IsDefault || ruleset.Value == null)
                {
                    Scheduler.AddOnce(() =>
                    {
                        if (!IsDisposed && generation == difficultyStatisticsGeneration)
                            difficultyStatisticsDisplay.Statistics = Array.Empty<StatisticDifficulty.Data>();
                    });
                    return;
                }

                var selectedBeatmap = beatmap.Value.BeatmapInfo;
                Ruleset rulesetInstance = ruleset.Value.CreateInstance();
                var selectedMods = mods.Value.ToArray();
                var statisticsCancellationSource = difficultyStatisticsCancellationSource = new CancellationTokenSource();
                var cancellationToken = statisticsCancellationSource.Token;

                Task<List<StatisticDifficulty.Data>> statisticsTask = Task.Run(() =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return rulesetInstance.GetBeatmapAttributesForDisplay(selectedBeatmap, selectedMods)
                                          .Select(attribute => new StatisticDifficulty.Data(attribute))
                                          .ToList();
                }, cancellationToken);

                statisticsTask.ContinueWith((Task<List<StatisticDifficulty.Data>> task) =>
                {
                    try
                    {
                        if (task.IsCanceled || cancellationToken.IsCancellationRequested)
                            return;

                        if (task.IsFaulted)
                        {
                            Logger.Error(task.Exception!.GetBaseException(), "Failed to update Song Select difficulty statistics.");
                            return;
                        }

                        var statistics = task.GetResultSafely();

                        Schedule(() =>
                        {
                            if (IsDisposed || cancellationToken.IsCancellationRequested || generation != difficultyStatisticsGeneration)
                                return;

                            difficultyStatisticsDisplay.Statistics = statistics;
                        });
                    }
                    finally
                    {
                        Interlocked.CompareExchange(ref difficultyStatisticsCancellationSource, null, statisticsCancellationSource);
                        statisticsCancellationSource.Dispose();
                    }
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }

            protected override void Update()
            {
                base.Update();

                difficultyText.MaxWidth = Math.Max(nameLine.DrawWidth - mappedByText.DrawWidth - mapperText.DrawWidth - 20, 0);

                // Use difficulty colour until it gets too dark to be visible against dark backgrounds.
                Color4 col = starRatingDisplay.ForegroundTextColour;

                difficultyText.Colour = col;
                mappedByText.Colour = Colour4.WhiteSmoke;
                spreadDisplay.Current.Colour = starRatingDisplay.DisplayedDifficultyColour;
                countStatisticsDisplay.AccentColour = col;
                difficultyStatisticsDisplay.AccentColour = col;
            }

            private partial class MapperLinkContainer : OsuHoverContainer
            {
                [BackgroundDependencyLoader]
                private void load(OverlayColourProvider? overlayColourProvider, OsuColour colours)
                {
                    TooltipText = ContextMenuStrings.ViewProfile;
                    IdleColour = overlayColourProvider?.Light2 ?? colours.Blue;
                }
            }
        }
    }
}
