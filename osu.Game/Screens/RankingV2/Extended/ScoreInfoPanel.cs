// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using SkinEditorComponent = osu.Game.Overlays.SkinEditor.SkinEditor;

namespace osu.Game.Screens.RankingV2.Extended
{
    public partial class ScoreInfoPanel : CompositeDrawable
    {
        public BindableBool ShowGlobalStatistics { get; } = new BindableBool(true);

        private Sprite rankSprite = null!;
        private OsuSpriteText totalScoreText = null!;
        private FillFlowContainer modsFlow = null!;
        private ModDisplay modDisplay = null!;
        private OsuSpriteText modMultiplierSpriteText = null!;
        private FillFlowContainer<StatisticValue> basicHitStatisticsFlow = null!;
        private FillFlowContainer<StatisticValue> nonBasicHitStatisticsFlow = null!;
        private FillFlowContainer modMultiplierFlow = null!;
        private LoadingLayer loadingLayer = null!;
        private FillFlowContainer leftStatisticsColumn = null!;
        private FillFlowContainer rightStatisticsColumn = null!;
        private GlobalStatisticsUpdatePanel globalStatistics = null!;

        private CancellationTokenSource? loadCancellation;

        private Bindable<ScoringMode> scoringMode { get; } = new Bindable<ScoringMode>();

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<IScoreInfo> score { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private EzResultsScoreDataCache? scoreDataCache { get; set; }

        [Resolved(CanBeNull = true)]
        private EzResultsEnvironmentAnalysis? environmentAnalysis { get; set; }

        [Resolved(CanBeNull = true)]
        private EzResultsV2PreviewState? previewState { get; set; }

        [Resolved(CanBeNull = true)]
        private SkinEditorComponent? skinEditor { get; set; }

        private EzResultsDisplayScoreBinder? displayScoreBinder;

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(IResultsScreenV2? results, OverlayColourProvider colourProvider, OsuConfigManager configManager)
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Masking = true;
            CornerRadius = 20;

            InternalChildren =
            [
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background4,
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Children =
                    [
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            ColumnDimensions =
                            [
                                new Dimension(GridSizeMode.AutoSize),
                                new Dimension(),
                            ],
                            RowDimensions = [new Dimension(GridSizeMode.AutoSize)],
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    new FillFlowContainer
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(15),
                                        Padding = new MarginPadding
                                        {
                                            Vertical = 5,
                                            Left = 15,
                                        },
                                        Children =
                                        [
                                            new Container
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Size = new Vector2(50, 60),
                                                Child = rankSprite = new Sprite
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    FillMode = FillMode.Fit,
                                                    Anchor = Anchor.Centre,
                                                    Origin = Anchor.Centre,
                                                },
                                            },
                                            totalScoreText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Font = OsuFont.TitleAlternate.With(size: 54, weight: FontWeight.Light),
                                                Colour = ArgonTotalScorePanel.TEXT_GRADIENT,
                                                UseFullGlyphHeight = false,
                                            },
                                            modsFlow = new FillFlowContainer
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Direction = FillDirection.Vertical,
                                                Children =
                                                [
                                                    new OsuSpriteText
                                                    {
                                                        Text = BeatmapsetsStrings.ShowScoreboardHeadersMods.ToUpper(),
                                                        Font = OsuFont.Default.With(weight: FontWeight.Bold),
                                                        Colour = colourProvider.Content2,
                                                    },
                                                    modDisplay = new ModDisplay
                                                    {
                                                        ExpansionMode = ExpansionMode.AlwaysContracted,
                                                        Scale = new Vector2(0.6f),
                                                    }
                                                ]
                                            },
                                            modMultiplierFlow = new FillFlowContainer
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Direction = FillDirection.Vertical,
                                                Children =
                                                [
                                                    new OsuSpriteText
                                                    {
                                                        Text = ResultsScreenStrings.ModScoreMultiplierCaption.ToUpper(),
                                                        Font = OsuFont.Default.With(weight: FontWeight.Bold),
                                                        Colour = colourProvider.Content2,
                                                    },
                                                    modMultiplierSpriteText = new OsuSpriteText
                                                    {
                                                        Font = OsuFont.Default.With(size: 28),
                                                        Colour = ColourInfo.GradientVertical(colours.Red0, colours.Red1),
                                                    },
                                                ]
                                            },
                                        ],
                                    },
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Spacing = new Vector2(10, 0),
                                        Padding = new MarginPadding
                                        {
                                            Vertical = 5,
                                            Horizontal = 15,
                                        },
                                        Children =
                                        [
                                            nonBasicHitStatisticsFlow = new FillFlowContainer<StatisticValue>
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Anchor = Anchor.BottomRight,
                                                Origin = Anchor.BottomRight,
                                                Spacing = new Vector2(10, 0),
                                            },
                                            basicHitStatisticsFlow = new FillFlowContainer<StatisticValue>
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Anchor = Anchor.BottomRight,
                                                Origin = Anchor.BottomRight,
                                                Spacing = new Vector2(10, 0),
                                            },
                                        ],
                                    },
                                },
                            },
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            CornerRadius = 20,
                            Masking = true,
                            Children =
                            [
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = colourProvider.Background5,
                                },
                                new GridContainer
                                {
                                    Padding = new MarginPadding(15),
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    ColumnDimensions =
                                    [
                                        new Dimension(GridSizeMode.Absolute, 300),
                                        new Dimension(GridSizeMode.Absolute, 10),
                                        new Dimension(),
                                    ],
                                    RowDimensions = [new Dimension(GridSizeMode.AutoSize)],
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            leftStatisticsColumn = new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Spacing = new Vector2(10),
                                                Direction = FillDirection.Vertical,
                                                Children =
                                                [
                                                    globalStatistics = new GlobalStatisticsUpdatePanel(),
                                                ]
                                            },
                                            Empty(),
                                            rightStatisticsColumn = new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Spacing = new Vector2(0, 10),
                                                Direction = FillDirection.Full,
                                            },
                                        },
                                    },
                                },
                                loadingLayer = new LoadingLayer(dimBackground: true)
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    State = { Value = Visibility.Hidden },
                                },
                            ]
                        }
                    ],
                },
            ];

            // TODO: This is a shortcut that will stop working if (when) the screen supports switching between scores.
            // At that point this will need to become a more dynamic check.
            if (results != null)
                ShowGlobalStatistics.Value = results.IsLocalPlay;

            configManager.BindWith(OsuSetting.ScoreDisplayMode, scoringMode);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            displayScoreBinder = new EzResultsDisplayScoreBinder(environmentAnalysis, previewState, () => Schedule(updateScore));

            scoringMode.BindValueChanged(_ => updateTotalScore());
            score.BindValueChanged(_ => updateScore(), true);
            ShowGlobalStatistics.BindValueChanged(val => globalStatistics.Alpha = val.NewValue ? 1 : 0, true);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                displayScoreBinder?.Dispose();
                loadCancellation?.Cancel();
                loadCancellation?.Dispose();
            }

            base.Dispose(isDisposing);
        }

        private IScoreInfo displayedScore()
            => EzResultsDisplayScore.Resolve(score.Value, environmentAnalysis, previewState, skinEditor);

        private void updateScore()
        {
            var current = displayedScore();

            rankSprite.Texture = skins.DefaultClassicSkin.GetTexture(DrawableRank.GetLegacyRankTextureName(current.Rank));
            updateTotalScore();

            var rulesetInstance = current.Ruleset.CreateInstance();
            var scoreMultiplierCalculator = rulesetInstance.CreateScoreMultiplierCalculator(new ScoreMultiplierContext(current.Beatmap!.Difficulty));
            var mods = current.Mods.ToMods(rulesetInstance);

            modsFlow.Alpha = modMultiplierFlow.Alpha = mods.Length > 0 ? 1 : 0;

            modDisplay.Current.Value = mods;
            double scoreMultiplier = scoreMultiplierCalculator.CalculateFor(mods);
            modMultiplierSpriteText.Text = ModUtils.FormatScoreMultiplier(scoreMultiplier);
            modMultiplierSpriteText.Colour = scoreMultiplier switch
            {
                < 1 => ColourInfo.GradientVertical(colours.Lime0, colours.Lime1),
                > 1 => ColourInfo.GradientVertical(colours.Red0, colours.Red1),
                _ => ArgonTotalScorePanel.TEXT_GRADIENT,
            };

            basicHitStatisticsFlow.Clear();
            nonBasicHitStatisticsFlow.Clear();

            var statistics = current.GetStatisticsForDisplay();

            foreach (var statistic in statistics.Reverse())
            {
                (statistic.Result.IsBasic() ? basicHitStatisticsFlow : nonBasicHitStatisticsFlow).Add(new StatisticValue
                {
                    AccentColour = statistic.Result.IsBasic() ? colours.ForHitResult(statistic.Result) : null,
                    Caption = statistic.DisplayName,
                    Value = statistic.Count.ToLocalisableString(@"N0"),
                    MaxValue = statistic.MaxCount?.ToLocalisableString(@"N0") ?? default,
                    Anchor = Anchor.BottomRight,
                    Origin = Anchor.BottomRight,
                });
            }

            loadingLayer.Show();

            loadCancellation?.Cancel();
            loadCancellation = new CancellationTokenSource();
            var cancellationToken = loadCancellation.Token;
            var currentCache = scoreDataCache;
            bool allowBackfill = !EzResultsDisplayScore.IsHypotheticalDisplay(score.Value, current);

            _ = loadStatisticsAsync(rulesetInstance, current, mods, currentCache, allowBackfill, cancellationToken);

            ScheduleAfterChildren(() =>
            {
                unifyWidths(basicHitStatisticsFlow);
                unifyWidths(nonBasicHitStatisticsFlow);
            });
        }

        private async Task loadStatisticsAsync(Ruleset rulesetInstance, IScoreInfo currentScore, Mod[] mods, EzResultsScoreDataCache? currentCache, bool allowBackfill, CancellationToken cancellationToken)
        {
            IBeatmap playableBeatmap;

            try
            {
                playableBeatmap = await Task.Run(() => beatmap.Value.GetPlayableBeatmap(currentScore.Ruleset, mods), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                scheduleStatisticsFallback(rulesetInstance, currentScore, null, cancellationToken);
                return;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to load playable beatmap for ScoreInfoPanel.");
                scheduleStatisticsFallback(rulesetInstance, currentScore, null, cancellationToken);
                return;
            }

            if (allowBackfill && currentCache != null && currentScore is ScoreInfo scoreInfo && EzResultsScoreDataCache.NeedsBackfill(scoreInfo))
            {
                try
                {
                    var snapshot = await currentCache.EnsureAsync(scoreInfo, cancellationToken).ConfigureAwait(false);

                    Schedule(() =>
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return;

                        int hitEventsBefore = scoreInfo.HitEvents.Count;
                        int healthBefore = scoreInfo.HealthGraph.Count;
                        EzResultsScoreDataCache.ApplyToScore(scoreInfo, snapshot);

                        if (scoreInfo.HitEvents.Count != hitEventsBefore || scoreInfo.HealthGraph.Count != healthBefore)
                            currentCache.NotifyBackfilled();
                        presentStatistics(rulesetInstance, displayedScore(), playableBeatmap);
                    });
                }
                catch (OperationCanceledException)
                {
                    scheduleStatisticsFallback(rulesetInstance, currentScore, playableBeatmap, cancellationToken);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Failed to backfill results score data for ScoreInfoPanel.");
                    scheduleStatisticsFallback(rulesetInstance, currentScore, playableBeatmap, cancellationToken);
                }

                return;
            }

            scheduleStatisticsFallback(rulesetInstance, currentScore, playableBeatmap, cancellationToken);
        }

        private void scheduleStatisticsFallback(Ruleset rulesetInstance, IScoreInfo currentScore, IBeatmap? playableBeatmap, CancellationToken cancellationToken)
        {
            Schedule(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                if (playableBeatmap != null)
                    presentStatistics(rulesetInstance, currentScore, playableBeatmap);
                else
                    loadingLayer.Hide();
            });
        }

        private void presentStatistics(Ruleset rulesetInstance, IScoreInfo currentScore, IBeatmap playableBeatmap)
        {
            var rulesetContent = rulesetInstance.CreateStatisticsForResults(currentScore, playableBeatmap);

            int loadsCompleted = 0;

            var leftStatistics = rulesetContent.LeftColumn.Invoke().ToArray();
            var rightStatistics = rulesetContent.RightColumn.Invoke().ToArray();

            if (leftStatistics.Length > 0)
            {
                LoadComponentsAsync(leftStatistics, loaded =>
                {
                    leftStatisticsColumn.RemoveAll(r => r is not GlobalStatisticsUpdatePanel, true);
                    leftStatisticsColumn.AddRange(loaded);
                    completeLoad();
                });
            }
            else
            {
                leftStatisticsColumn.RemoveAll(r => r is not GlobalStatisticsUpdatePanel, true);
                completeLoad();
            }

            if (rightStatistics.Length > 0)
            {
                LoadComponentsAsync(rightStatistics, loaded =>
                {
                    rightStatisticsColumn.Clear();
                    rightStatisticsColumn.AddRange(loaded);
                    completeLoad();
                });
            }
            else
            {
                rightStatisticsColumn.Clear();
                completeLoad();
            }

            void completeLoad()
            {
                // ReSharper disable once AccessToModifiedClosure
                if (Interlocked.Increment(ref loadsCompleted) == 2)
                    loadingLayer.Hide();
            }
        }

        private void unifyWidths(FillFlowContainer<StatisticValue> flow)
        {
            if (flow.Count == 0)
                return;

            float maxWidth = flow.Max(d => d.DrawWidth);

            foreach (var d in flow)
            {
                d.AutoSizeAxes = Axes.Y;
                d.Width = maxWidth;
            }
        }

        private void updateTotalScore()
        {
            totalScoreText.Text = displayedScore().GetDisplayScore(scoringMode.Value).ToLocalisableString(@"N0");
        }
    }
}
