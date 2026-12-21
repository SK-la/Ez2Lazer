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
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Beatmaps.Drawables;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.SSR;
using osu.Game.EzOsuGame.UI;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmapStandalone : Panel
    {
        public const float HEIGHT = CarouselItem.DEFAULT_HEIGHT * 1.8f;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved(canBeNull: true)]
        private IPanelAccentColourProvider? accentColourProvider { get; set; }

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private bool showingStoredBaseline;
        private bool subscribedToBeatmapInvalidation;
        private Guid? liveStarBeatmapId;
        private int storedReloadGeneration;
        private (Guid Id, double Star, double Pp)? storedOfficialOverride;

        #region Ez功能

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved]
        private EzAnalysisCache ezAnalysisCache { get; set; } = null!;

        private FillFlowContainer panelMetaFlow = null!;
        private EzDisplayKpsGraph ezDisplayKpsGraph = null!;
        private EzDisplayKps ezDisplayKps = null!;
        // private EzDisplayKpc ezDisplayKpc = null!;
        private EzDisplaySR displaySR = null!;
        private EzDisplayPP displayPP = null!;
        private EzDisplayTag ezDisplayTag = null!;
        private EzDisplaySkillsDan ezDisplaySkillsDan = null!;

        private IBindable<EzAnalysisResult>? ezAnalysisBindable;
        private IBindable<EzChartDanVerdict?>? chartDanBindable;
        private IBindable<EzSkillTag[]>? skillTagBindable;
        private CancellationTokenSource? ezAnalysisCancellationSource;
        private bool readoutsWereVisible;
        private Bindable<string>? analysisSystemSelection;

        private string? scratchText;

        private Bindable<EzMaterialUiMode> materialUiMode = null!;
        private Bindable<bool> useEzPanelColours = null!;

        private bool supportsEzAnalysis => EzSSRUnit.SupportsRuleset(ruleset.Value.OnlineID);

        #endregion

        private IBindable<StarDifficulty>? starDifficultyBindable;
        private CancellationTokenSource? starDifficultyCancellationSource;
        private StarDifficulty lastStarDifficulty;
        private double? selectedReadoutStar;

        private PanelSetBackground beatmapBackground = null!;
        private ScheduledDelegate? scheduledBackgroundRetrieval;

        private OsuSpriteText titleText = null!;
        private OsuSpriteText artistText = null!;
        private PanelUpdateBeatmapButton updateButton = null!;
        private BeatmapSetOnlineStatusPill statusPill = null!;

        private ConstrainedIconContainer difficultyIcon = null!;
        private Circle difficultyIconBacking = null!;
        private Container difficultyIconContainer = null!;
        private StarRatingDisplay starRatingDisplay = null!;

        private PanelLocalRankDisplay localRank = null!;
        private OsuSpriteText keyCountText = null!;
        private OsuSpriteText difficultyText = null!;
        private OsuSpriteText authorText = null!;
        private FillFlowContainer mainFill = null!;

        private Box backgroundBorder = null!;
        private Box backgroundDim = null!;

        private BeatmapInfo beatmap => ((GroupedBeatmap)Item!.Model).Beatmap;

        public PanelBeatmapStandalone()
        {
            PanelXOffset = 20;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Height = HEIGHT;

            materialUiMode = ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);
            useEzPanelColours = ezConfig.GetBindable<bool>(Ez2Setting.SongSelectUseEzPanelColours);

            Icon = difficultyIconContainer = new Container
            {
                Size = new Vector2(14),
                Margin = new MarginPadding { Left = 4f, Right = 3f },
                Children = new Drawable[]
                {
                    difficultyIconBacking = new Circle
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(14),
                        Colour = colourProvider.Background5,
                    },
                    difficultyIcon = new ConstrainedIconContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(12),
                        Colour = colourProvider.Background5,
                    },
                },
            };

            Background = backgroundBorder = new Box
            {
                RelativeSizeAxes = Axes.Both,
            };

            Content.Children = new Drawable[]
            {
                beatmapBackground = new PanelSetBackground(),
                // 背景暗化层，降低图片亮度以避免闪光过亮
                backgroundDim = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.3f),
                },
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Spacing = new Vector2(5),
                    Margin = new MarginPadding { Left = 6.5f },
                    Direction = FillDirection.Horizontal,
                    Children = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 2),
                            Children = new Drawable[]
                            {
                                localRank = new PanelLocalRankDisplay
                                {
                                    Scale = new Vector2(0.8f),
                                    Origin = Anchor.TopCentre,
                                    Anchor = Anchor.TopCentre,
                                },
                                ezDisplaySkillsDan = new EzDisplaySkillsDan
                                {
                                    LayoutDirection = FillDirection.Vertical,
                                    PreferDanImage = true,
                                    Scale = new Vector2(0.85f),
                                    Origin = Anchor.TopCentre,
                                    Anchor = Anchor.TopCentre,
                                    Alpha = 0,
                                    BypassAutoSizeAxes = Axes.Both,
                                },
                            },
                        },
                        mainFill = new FillFlowContainer
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Direction = FillDirection.Vertical,
                            Padding = new MarginPadding { Bottom = 4.8f },
                            AutoSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                titleText = new OsuSpriteText
                                {
                                    Font = OsuFont.Style.Heading2.With(typeface: Typeface.TitleAlternate, weight: FontWeight.Bold),
                                },
                                artistText = new OsuSpriteText
                                {
                                    Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                    Padding = new MarginPadding { Top = -2, Bottom = -2 },
                                },
                                new Container
                                {
                                    AutoSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        panelMetaFlow = new FillFlowContainer
                                        {
                                            Direction = FillDirection.Horizontal,
                                            AutoSizeAxes = Axes.Both,
                                            Padding = new MarginPadding { Top = 2, Bottom = 2 },
                                            Children = new Drawable[]
                                            {
                                                statusPill = new BeatmapSetOnlineStatusPill
                                                {
                                                    Animated = false,
                                                    Origin = Anchor.BottomLeft,
                                                    Anchor = Anchor.BottomLeft,
                                                    TextSize = OsuFont.Style.Caption2.Size,
                                                    Margin = new MarginPadding { Right = 4f },
                                                },
                                                updateButton = new PanelUpdateBeatmapButton
                                                {
                                                    Scale = new Vector2(0.8f),
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Margin = new MarginPadding { Right = 4f, Bottom = -1f },
                                                },
                                                keyCountText = new OsuSpriteText
                                                {
                                                    Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Alpha = 0,
                                                },
                                                difficultyText = new OsuSpriteText
                                                {
                                                    Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Margin = new MarginPadding { Right = 3f },
                                                },
                                                authorText = new OsuSpriteText
                                                {
                                                    Colour = colourProvider.Content2,
                                                    Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft
                                                },
                                            }
                                        },
                                        ezDisplayKpsGraph = new EzDisplayKpsGraph
                                        {
                                            ExcludeFromParentAutoSize = true,
                                            OverlayAnchorRow = panelMetaFlow,
                                            Size = new Vector2(300, 20),
                                            Blending = BlendingParameters.Mixture,
                                        },
                                    }
                                },
                                new FillFlowContainer
                                {
                                    Direction = FillDirection.Horizontal,
                                    Padding = new MarginPadding { Top = 2, Bottom = 2 },
                                    Spacing = new Vector2(3),
                                    AutoSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        starRatingDisplay = new StarRatingDisplay(default, StarRatingDisplaySize.Small, animated: true)
                                        {
                                            Origin = Anchor.CentreLeft,
                                            Anchor = Anchor.CentreLeft,
                                            Scale = new Vector2(0.875f),
                                        },
                                        displaySR = new EzDisplaySR(null, StarRatingDisplaySize.Small, animated: true)
                                        {
                                            Origin = Anchor.CentreLeft,
                                            Anchor = Anchor.CentreLeft,
                                            Scale = new Vector2(0.875f),
                                        },
                                        displayPP = new EzDisplayPP(StarRatingDisplaySize.Small)
                                        {
                                            Origin = Anchor.CentreLeft,
                                            Anchor = Anchor.CentreLeft,
                                            Scale = new Vector2(0.875f),
                                        },
                                        // spreadDisplay = new SpreadDisplay
                                        // {
                                        //     Origin = Anchor.CentreLeft,
                                        //     Anchor = Anchor.CentreLeft,
                                        //     Selected = { BindTarget = Selected },
                                        // },
                                        ezDisplayKps = new EzDisplayKps
                                        {
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft,
                                            Scale = new Vector2(0.875f),
                                        },
                                        // ezDisplayKpc = new EzDisplayKpc
                                        // {
                                        //     Anchor = Anchor.CentreLeft,
                                        //     Origin = Anchor.CentreLeft,
                                        //     Margin = new MarginPadding(0f),
                                        // },
                                    },
                                },
                                ezDisplayTag = new EzDisplayTag
                                {
                                    Margin = new MarginPadding { Top = 2 },
                                    Alpha = 0.9f,
                                }
                            }
                        }
                    }
                }
            };

            // Cover art is skipped under acrylic; the dim layer is only useful over panel sprites.
            EzMaterialOverlayAlpha.BindHiddenWhenAcrylic(backgroundDim, materialUiMode);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            ruleset.BindValueChanged(_ =>
            {
                scratchText = null;
                applyPanelKps(EzSongSelectAnalysisDisplay.EMPTY);
                resetEzDisplay();
                updateKeyCount();

                if (Item != null)
                    computeStarRating();
            }, true);

            mods.BindValueChanged(onModsChanged, true);

            // Mania's pill follows the selection between Sunny and Mina; the other rulesets ignore it.
            analysisSystemSelection = ezConfig.GetBindable<string>(Ez2Setting.AnalysisSystemSelection);
            analysisSystemSelection.BindValueChanged(_ =>
            {
                if (Item?.IsVisible == true)
                    updateEzDisplay();
            });

            Selected.BindValueChanged(s =>
            {
                Expanded.Value = s.NewValue;
            }, true);

            beatmaps.OnInvalidated += onWorkingBeatmapInvalidated;
            subscribedToBeatmapInvalidation = true;
        }

        private void onWorkingBeatmapInvalidated(WorkingBeatmap working)
        {
            Guid invalidatedId = working.BeatmapInfo.ID;

            Schedule(() =>
            {
                if (Item == null || beatmap.ID != invalidatedId)
                    return;

                reloadStoredOfficial(invalidatedId);
            });
        }

        private void reloadStoredOfficial(Guid beatmapId)
        {
            int generation = ++storedReloadGeneration;

            Task.Run(() => realm.Run(r =>
            {
                var live = r.Find<BeatmapInfo>(beatmapId);

                if (live == null)
                    return ((double Star, double Pp)?)null;

                return (live.StarRating, live.PerformancePoints);
            })).ContinueWith(task =>
            {
                if (task.IsCanceled || task.IsFaulted)
                    return;

                var fresh = task.GetResultSafely();

                Schedule(() =>
                {
                    if (generation != storedReloadGeneration || fresh == null)
                        return;

                    if (Item == null || beatmap.ID != beatmapId)
                        return;

                    storedOfficialOverride = (beatmapId, fresh.Value.Star, fresh.Value.Pp);

                    if (starDifficultyBindable != null)
                        return;

                    paintStoredBaseline();
                });
            }, TaskScheduler.Default);
        }

        private void onModsChanged(ValueChangedEvent<IReadOnlyList<Mod>> modsChanged)
        {
            // 有 Mod 时清掉 NoMod 折线；不可见卡也要清，否则滚回来会经 applyHeldReadouts 画回旧 KPS。
            if (modsChanged.NewValue?.Count > 0)
            {
                scratchText = null;
                applyPanelKps(EzSongSelectAnalysisDisplay.EMPTY);
            }

            updateKeyCount();

            if (Item != null)
                computeStarRating();
        }

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            var beatmapSet = beatmap.BeatmapSet!;

            scheduledBackgroundRetrieval?.Cancel();
            scheduledBackgroundRetrieval = Scheduler.AddDelayed(b =>
            {
                if (Item == null)
                    return;

                beatmapBackground.Beatmap = beatmaps.GetWorkingBeatmapIfNotCached(b);
            }, beatmap, BackgroundRetrievalDelayMs);

            titleText.Text = new RomanisableString(beatmap.Metadata.TitleUnicode, beatmap.Metadata.Title);
            artistText.Text = new RomanisableString(beatmap.Metadata.ArtistUnicode, beatmap.Metadata.Artist);
            updateButton.BeatmapSet = beatmapSet;
            statusPill.Status = beatmap.Status;

            difficultyIcon.Icon = beatmap.Ruleset.CreateInstance().CreateIcon();
            difficultyIcon.Show();

            localRank.Beatmap = beatmap;
            difficultyText.Text = beatmap.DifficultyName;
            authorText.Text = BeatmapsetsStrings.ShowDetailsMappedBy(beatmap.Metadata.Author.Username);

            applyPanelKps(EzSongSelectAnalysisDisplay.EMPTY);

            computeStarRating();
            // spreadDisplay.Beatmap.Value = beatmap;
            updateKeyCount();

            resetEzDisplay();
            ezDisplayTag.SetBeatmapMetadata(beatmap);

            updateEzDisplay();

            computeEzAnalysis();
        }

        private void updateEzDisplay()
        {
            var values = ezAnalysisCache.ReadVariantValues(beatmap, mods.Value, EzReadoutValues.Live(lastStarDifficulty));

            // 库存基线缺 PP 时不要拿会话里另一次计算的 PP 来配这颗星。
            if (showingStoredBaseline
                && lastStarDifficulty.PerformanceAttributes == null
                && EzRulesetReadout.Selected(beatmap.Ruleset.OnlineID) is { } readout
                && EzRulesetReadout.IsOfficial(readout))
            {
                values = values with { PerformancePoints = null };
            }

            displaySR.Current.Value = values.SkillStar;
            selectedReadoutStar = values.Star;

            if (values.SkillStar is null)
                displaySR.Hide();
            else
                displaySR.Show();

            displayPP.Current.Value = values.PerformancePoints;
        }

        private void resetEzDisplay()
        {
            if (Item?.IsVisible != true)
                return;

            updateEzDisplay();

            // ezDisplayKpc.ManiaSummary = null;
            // ezDisplayKpc.Hide();
        }

        protected override void FreeAfterUse()
        {
            base.FreeAfterUse();

            scheduledBackgroundRetrieval?.Cancel();
            scheduledBackgroundRetrieval = null;
            beatmapBackground.Beatmap = null;
            updateButton.BeatmapSet = null;
            localRank.Beatmap = null;
            clearStarDifficultyBinding();
            lastStarDifficulty = default;
            selectedReadoutStar = null;
            storedOfficialOverride = null;
            storedReloadGeneration++;
            // spreadDisplay.Beatmap.Value = null;

            clearEzAnalysisBinding();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (subscribedToBeatmapInvalidation)
                beatmaps.OnInvalidated -= onWorkingBeatmapInvalidated;

            analysisSystemSelection?.UnbindAll();
            base.Dispose(isDisposing);
        }

        private void clearEzAnalysisBinding(bool resetDisplay = true)
        {
            ezAnalysisBindable?.UnbindAll();
            ezAnalysisBindable = null;

            ezAnalysisCancellationSource?.Cancel();
            ezAnalysisCancellationSource?.Dispose();
            ezAnalysisCancellationSource = null;

            chartDanBindable?.UnbindAll();
            chartDanBindable = null;
            skillTagBindable?.UnbindAll();
            skillTagBindable = null;

            if (!resetDisplay)
                return;

            ezDisplaySkillsDan.ApplyChartDan(null);
            ezDisplayTag.SetBeatmapMetadata(null);
            ezDisplayTag.SetSkillTags([]);
            scratchText = null;

            displaySR.Current.Value = null;
            // ezDisplayKpc.ManiaSummary = null;
            // ezDisplayKpc.Hide();
            applyPanelKps(EzSongSelectAnalysisDisplay.EMPTY);
            displayPP.Current.Value = null;
        }

        private void applyPanelKps(in EzSongSelectAnalysisDisplay.PanelMetrics metrics)
        {
            ezDisplayKpsGraph.SetPoints(metrics.KpsList);
            ezDisplayKps.SetKpsMetrics(metrics);
        }

        // private void applyPanelKpc(EzManiaSummary? maniaSummary)
        // {
        //     if (maniaSummary?.ColumnCounts.Count > 0)
        //     {
        //         ezDisplayKpc.ManiaSummary = maniaSummary;
        //         ezDisplayKpc.Show();
        //     }
        //     else
        //     {
        //         ezDisplayKpc.ManiaSummary = null;
        //         ezDisplayKpc.Hide();
        //     }
        // }

        private void updateKPS(EzAnalysisResult ezAnalysisResult)
        {
            if (Item == null || Item.IsVisible != true)
                return;

            updateEzDisplay();

            if (!EzSongSelectAnalysisDisplay.ShouldApplyPanelKpsUpdate(ezAnalysisResult, mods.Value))
                return;

            var metrics = EzSongSelectAnalysisDisplay.Resolve(beatmap, ezAnalysisResult, mods.Value);
            applyPanelKps(metrics);

            updateEzDisplay();

            if (!supportsEzAnalysis || !beatmap.SupportsSunnyStarRating())
                return;

            var maniaSummary = metrics.ManiaSummary;
            var columnCounts = maniaSummary?.ColumnCounts;

            // applyPanelKpc(maniaSummary);

            string? scratch = EzBeatmapCalculator.GetScratchFromPrecomputed(columnCounts, metrics.MaxKps);

            if (scratch != null)
                scratchText = scratch;

            updateKeyCount();
        }

        private void computeEzAnalysis()
        {
            if (Item == null)
                return;

            clearEzAnalysisBinding(resetDisplay: false);

            ezAnalysisCancellationSource = new CancellationTokenSource();

            ezAnalysisBindable = ezAnalysisCache.GetBindableAnalysis(beatmap, ezAnalysisCancellationSource.Token, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
            ezAnalysisBindable.BindValueChanged(result => updateKPS(result.NewValue), true);

            chartDanBindable = ezAnalysisCache.GetBindableChartDan(beatmap, ezAnalysisCancellationSource.Token);
            chartDanBindable.BindValueChanged(verdict =>
            {
                if (Item?.IsVisible == true)
                    ezDisplaySkillsDan.ApplyChartDan(verdict.NewValue);
            }, true);

            skillTagBindable = ezAnalysisCache.GetBindableSkillTags(beatmap, ezAnalysisCancellationSource.Token);
            skillTagBindable.BindValueChanged(tags =>
            {
                if (Item?.IsVisible == true)
                    ezDisplayTag.SetSkillTags(tags.NewValue);
            }, true);
        }

        private void computeStarRating()
        {
            if (Item == null)
            {
                clearStarDifficultyBinding();
                return;
            }

            if (EzSongSelectOfficialReadout.ShowsStoredBaseline(beatmap, ruleset.Value, mods.Value))
            {
                clearStarDifficultyBinding();
                paintStoredBaseline();
                return;
            }

            showingStoredBaseline = false;

            if (starDifficultyBindable != null && liveStarBeatmapId == beatmap.ID)
            {
                var current = starDifficultyBindable.Value;

                if (current.PerformanceAttributes == null && current.Stars <= 0 && lastStarDifficulty.Stars > 0)
                    applyPanelDifficulty(lastStarDifficulty);
                else
                    applyPanelDifficulty(current);

                return;
            }

            clearStarDifficultyBinding();

            starDifficultyCancellationSource = new CancellationTokenSource();
            liveStarBeatmapId = beatmap.ID;

            starDifficultyBindable = difficultyCache.GetBindableDifficulty(beatmap, starDifficultyCancellationSource.Token, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
            // 不立刻画种子：那是没有 PP 的 NoMod 星级，会盖住有 Mod 或跨规则集的结果。
            starDifficultyBindable.BindValueChanged(starDifficulty =>
            {
                if (Item?.IsVisible != true)
                    return;

                applyPanelDifficulty(starDifficulty.NewValue);
            });
        }

        private StarDifficulty storedOfficialDifficulty()
        {
            double star = beatmap.StarRating;
            double pp = beatmap.PerformancePoints;

            if (storedOfficialOverride is { } fresher && fresher.Id == beatmap.ID)
            {
                star = fresher.Star;
                pp = fresher.Pp;
            }

            return EzSongSelectOfficialReadout.FromColumns(star, pp);
        }

        private void paintStoredBaseline()
        {
            showingStoredBaseline = true;
            applyPanelDifficulty(storedOfficialDifficulty());
        }

        private void clearStarDifficultyBinding()
        {
            starDifficultyBindable?.UnbindAll();
            starDifficultyBindable = null;
            liveStarBeatmapId = null;
            showingStoredBaseline = false;

            starDifficultyCancellationSource?.Cancel();
            starDifficultyCancellationSource?.Dispose();
            starDifficultyCancellationSource = null;
        }

        private void applyPanelDifficulty(in StarDifficulty starDifficulty)
        {
            lastStarDifficulty = starDifficulty;
            starRatingDisplay.Current.Value = starDifficulty;

            updateEzDisplay();
        }

        private void applyHeldReadouts()
        {
            // 只画已经算出的结果，不画难度缓存的 NoMod 种子星。
            if (starDifficultyBindable?.Value.DifficultyAttributes != null)
                applyPanelDifficulty(starDifficultyBindable.Value);

            if (ezAnalysisBindable != null)
                updateKPS(ezAnalysisBindable.Value);

            if (chartDanBindable != null)
                ezDisplaySkillsDan.ApplyChartDan(chartDanBindable.Value);

            if (skillTagBindable != null)
                ezDisplayTag.SetSkillTags(skillTagBindable.Value);
        }

        protected override void Update()
        {
            base.Update();

            // Item is cleared as soon as the carousel releases the panel, before the fade returns it to the pool.
            if (Item == null)
            {
                scheduledBackgroundRetrieval?.Cancel();
                scheduledBackgroundRetrieval = null;

                clearStarDifficultyBinding();
                storedReloadGeneration++;

                ezAnalysisCancellationSource?.Cancel();
                ezAnalysisCancellationSource?.Dispose();
                ezAnalysisCancellationSource = null;
            }

            bool visible = Item?.IsVisible == true;

            if (visible && !readoutsWereVisible)
                applyHeldReadouts();

            readoutsWereVisible = visible;

            // Dirty hack to make sure we don't take up spacing in parent fill flow when not displaying a rank.
            // I can't find a better way to do this.
            float mainFillLeftMargin = 1 / starRatingDisplay.Scale.X * (localRank.HasRank ? 0 : -3);
            if (mainFill.Margin.Left != mainFillLeftMargin)
                mainFill.Margin = new MarginPadding { Left = mainFillLeftMargin };

            // A local grade colours the panel accent. A neutral grey makes panels without a local grade distinct.
            // `beatmap` resolves through Item!.Model, so guard the pool-recycled state where
            // Item is null (FreeAfterUse) to avoid NRE.
            var starColour = starRatingDisplay.DisplayedDifficultyColour;
            bool useEzColours = useEzPanelColours.Value;
            Vector2 iconContainerSize = new Vector2(useEzColours ? 14f : 12f);
            if (difficultyIconContainer.Size != iconContainerSize)
                difficultyIconContainer.Size = iconContainerSize;

            var diffColour = starColour;

            if (Item != null)
            {
                if (useEzColours)
                    diffColour = localRank.Rank is { } rank ? OsuColour.ForRank(rank) : OsuColour.Gray(0.5f);
                else
                    diffColour = accentColourProvider?.GetAccentColourFor(beatmap) ?? starColour;
            }

            if (AccentColour != diffColour)
                AccentColour = diffColour;
            // spreadDisplay.Current.Colour = starColour;

            ApplyAcrylicIconStripBackground(backgroundBorder, EzMaterialOverlayAlpha.IsEnabled(materialUiMode.Value), diffColour);
            float backingAlpha = useEzColours ? 1 : 0;
            if (difficultyIconBacking.Alpha != backingAlpha)
                difficultyIconBacking.Alpha = backingAlpha;

            if (useEzColours)
            {
                double? difficultyStar = Item != null ? selectedReadoutStar : null;
                var difficultyColour = difficultyStar is { } star
                    ? colours.ForStarDifficulty(star)
                    : starRatingDisplay.DisplayedDifficultyColour;
                var difficultyTextColour = difficultyStar is { } textStar
                    ? colours.ForStarDifficultyText(textStar)
                    : starRatingDisplay.DisplayedDifficultyTextColour;

                if (difficultyIcon.Colour != difficultyColour)
                    difficultyIcon.Colour = difficultyColour;
                if (difficultyIconBacking.Colour != difficultyTextColour)
                    difficultyIconBacking.Colour = difficultyTextColour;
            }
            else if (difficultyIcon.Colour != starRatingDisplay.DisplayedDifficultyTextColour)
            {
                difficultyIcon.Colour = starRatingDisplay.DisplayedDifficultyTextColour;
            }
        }

        private void updateKeyCount()
        {
            if (Item == null)
                return;

            var rulesetInstance = ruleset.Value.CreateInstance();

            if (rulesetInstance.GameplayVariants.Count() > 1)
            {
                if (scratchText != null)
                {
                    keyCountText.Alpha = 1;
                    keyCountText.Text = LocalisableString.Interpolate($"[{scratchText}] ");
                    keyCountText.Colour = Colour4.LightPink.ToLinear();
                    return;
                }

                int variant = rulesetInstance.GetVariantForBeatmap(beatmap, mods.Value);
                var variantName = rulesetInstance.GetVariantName(variant);

                keyCountText.Alpha = 1;
                keyCountText.Text = LocalisableString.Interpolate($"[{variantName}] ");
                keyCountText.Colour = Colour4.LightPink.ToLinear();
            }
            else
                keyCountText.Alpha = 0;
        }

        public override MenuItem[] ContextMenuItems
        {
            get
            {
                if (Item == null)
                    return Array.Empty<MenuItem>();

                List<MenuItem> items = new List<MenuItem>();

                if (songSelect != null)
                    items.AddRange(songSelect.GetForwardActions(beatmap));

                return items.ToArray();
            }
        }
    }
}
