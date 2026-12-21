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
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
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
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmap : Panel
    {
        public const float HEIGHT = CarouselItem.DEFAULT_HEIGHT + 26f;

        private StarCounter starCounter = null!;
        private Container difficultyIconContainer = null!;
        private ConstrainedIconContainer difficultyIcon = null!;
        private Circle difficultyIconBacking = null!;
        private OsuSpriteText variantText = null!;
        private StarRatingDisplay starRatingDisplay = null!;
        private PanelLocalRankDisplay localRank = null!;
        private OsuSpriteText difficultyText = null!;
        private OsuSpriteText authorText = null!;
        private FillFlowContainer mainFill = null!;
        private FillFlowContainer starMetricsFlow = null!;

        private IBindable<StarDifficulty>? starDifficultyBindable;
        private CancellationTokenSource? starDifficultyCancellationSource;
        private StarDifficulty lastStarDifficulty;
        private double? selectedReadoutStar;

        private Box backgroundBorder = null!;
        private Box backgroundDifficultyTint = null!;

        private TrianglesV2 triangles = null!;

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

        private Bindable<bool>? ezAnalysisFilter;
        private Bindable<string>? analysisSystemSelection;

        private string? scratchText;

        private Bindable<EzMaterialUiMode> materialUiMode = null!;
        private Bindable<bool> useEzPanelColours = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved]
        private EzAnalysisCache ezAnalysisCache { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private IRulesetStore rulesets { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private bool showingStoredBaseline;
        private bool subscribedToBeatmapInvalidation;
        private Guid? liveStarBeatmapId;
        private int storedReloadGeneration;
        private (Guid Id, double Star, double Pp)? storedOfficialOverride;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved(canBeNull: true)]
        private IPanelAccentColourProvider? accentColourProvider { get; set; }

        private BeatmapInfo beatmap => ((GroupedBeatmap)Item!.Model).Beatmap;

        private bool supportsEzAnalysis => EzSSRUnit.SupportsRuleset(ruleset.Value.OnlineID);

        public PanelBeatmap()
        {
            PanelXOffset = 60;
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider)
        {
            Height = HEIGHT;

            Icon = difficultyIconContainer = new Container
            {
                Size = new Vector2(11f),
                Margin = new MarginPadding { Left = 2.5f, Right = 1.5f },
                Children = new Drawable[]
                {
                    difficultyIconBacking = new Circle
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(11f),
                        Colour = colourProvider.Background5,
                    },
                    difficultyIcon = new ConstrainedIconContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(9f),
                        Colour = colourProvider.Background5,
                    },
                },
            };

            Background = backgroundBorder = new Box
            {
                RelativeSizeAxes = Axes.Both,
            };

            materialUiMode = ezConfig.GetBindable<EzMaterialUiMode>(Ez2Setting.MaterialUiMode);
            useEzPanelColours = ezConfig.GetBindable<bool>(Ez2Setting.SongSelectUseEzPanelColours);
            Container colourOverlays;

            Content.Children = new Drawable[]
            {
                colourOverlays = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = ColourInfo.GradientHorizontal(colourProvider.Background3, colourProvider.Background4),
                        },
                        backgroundDifficultyTint = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        triangles = new TrianglesV2
                        {
                            ScaleAdjust = 1.2f,
                            Thickness = 0.01f,
                            Velocity = 0.3f,
                            RelativeSizeAxes = Axes.Both,
                        },
                    }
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
                            AutoSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Bottom = 3.5f },
                            Children = new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    Direction = FillDirection.Horizontal,
                                    AutoSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Bottom = 4 },
                                    Children = new Drawable[]
                                    {
                                        variantText = new OsuSpriteText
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
                                        }
                                    }
                                },
                                new Container
                                {
                                    AutoSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        starMetricsFlow = new FillFlowContainer
                                        {
                                            Direction = FillDirection.Horizontal,
                                            Spacing = new Vector2(2),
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
                                                starCounter = new StarCounter
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Scale = new Vector2(0.4f)
                                                },
                                            },
                                        },
                                        ezDisplayKpsGraph = new EzDisplayKpsGraph
                                        {
                                            ExcludeFromParentAutoSize = true,
                                            OverlayAnchorRow = starMetricsFlow,
                                            Size = new Vector2(300, 15),
                                            Blending = BlendingParameters.Mixture,
                                        },
                                    },
                                },
                                new FillFlowContainer
                                {
                                    Direction = FillDirection.Horizontal,
                                    Padding = new MarginPadding { Top = 2, Bottom = 2 },
                                    Spacing = new Vector2(3),
                                    AutoSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        ezDisplayKps = new EzDisplayKps
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Scale = new Vector2(0.875f),
                                        },
                                        // ezDisplayKpc = new EzDisplayKpc
                                        // {
                                        //     Origin = Anchor.CentreLeft,
                                        //     Anchor = Anchor.CentreLeft,
                                        //     Margin = new MarginPadding(2f),
                                        // },
                                    }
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

            // Glass N lives on Panel; hide classic M overlays when acrylic is on.
            EzMaterialOverlayAlpha.BindHiddenWhenAcrylic(colourOverlays, materialUiMode);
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

            mods.BindValueChanged(modsChanged =>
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
            }, true);

            ezAnalysisFilter = ezConfig.GetBindable<bool>(Ez2Setting.EzAnalysisFilter);
            analysisSystemSelection = ezConfig.GetBindable<string>(Ez2Setting.AnalysisSystemSelection);

            void updateStarFilterIcon()
            {
                // Mirrors the system sorting and grouping read from; the panel's own stars stay official.
                bool useSsrMetric = EzRulesetReadout.Selected(ruleset.Value?.OnlineID ?? -1)?.Rating == EzAnalysisSystem.SSR;

                starCounter.Icon = useSsrMetric
                    ? FontAwesome.Solid.Moon
                    : FontAwesome.Solid.Star;
            }

            ruleset.BindValueChanged(_ => updateStarFilterIcon(), true);
            analysisSystemSelection.BindValueChanged(_ =>
            {
                updateStarFilterIcon();

                // The pills follow the selected system for every ruleset.
                if (Item?.IsVisible == true)
                    updateEzDisplay();
            });
            ezAnalysisFilter.BindValueChanged(_ => updateStarFilterIcon(), true);

            beatmapManager.OnInvalidated += onWorkingBeatmapInvalidated;
            subscribedToBeatmapInvalidation = true;
        }

        private void onWorkingBeatmapInvalidated(WorkingBeatmap working)
        {
            Guid invalidatedId = working.BeatmapInfo.ID;

            Schedule(() =>
            {
                if (Item == null || beatmap.ID != invalidatedId)
                    return;

                // 有 Mod 时画面仍由难度缓存更新，但库存列要记下，关掉 Mod 后不能画回旧数字。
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

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            difficultyIcon.Icon = getRulesetIcon(beatmap.Ruleset);

            localRank.Beatmap = beatmap;
            difficultyText.Text = beatmap.DifficultyName;
            authorText.Text = BeatmapsetsStrings.ShowDetailsMappedBy(beatmap.Metadata.Author.Username);

            applyPanelKps(EzSongSelectAnalysisDisplay.EMPTY);

            computeStarRating();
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

        private Drawable getRulesetIcon(RulesetInfo rulesetInfo)
        {
            var rulesetInstance = rulesets.GetRuleset(rulesetInfo.ShortName)?.CreateInstance();

            if (rulesetInstance is null)
                return new SpriteIcon { Icon = FontAwesome.Regular.QuestionCircle };

            return rulesetInstance.CreateIcon();
        }

        protected override void FreeAfterUse()
        {
            base.FreeAfterUse();

            localRank.Beatmap = null;
            clearStarDifficultyBinding();
            lastStarDifficulty = default;
            selectedReadoutStar = null;
            storedOfficialOverride = null;
            storedReloadGeneration++;

            clearEzAnalysisBinding();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (subscribedToBeatmapInvalidation)
                beatmapManager.OnInvalidated -= onWorkingBeatmapInvalidated;

            analysisSystemSelection?.UnbindAll();
            ezAnalysisFilter?.UnbindAll();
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

            // NoMod 同规则集画库存列。缺的 PP 由后台回填写回，这张卡不解析整谱。
            if (EzSongSelectOfficialReadout.ShowsStoredBaseline(beatmap, ruleset.Value, mods.Value))
            {
                clearStarDifficultyBinding();
                paintStoredBaseline();
                return;
            }

            showingStoredBaseline = false;

            // 已登记的绑定跟着 mod 更新。这里必须留着这次计算的星级，不能改画库存 NoMod。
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
            starCounter.Current = (float)starDifficulty.Stars;

            updateEzDisplay();
        }

        private void applyHeldReadouts()
        {
            // 只画已经算出的结果，不画难度缓存的 NoMod 种子星。
            if (starDifficultyBindable != null && starDifficultyBindable.Value.DifficultyAttributes != null)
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
            // `beatmap` resolves through Item!.Model, so guard against the pool-recycled state where
            // Item is null (FreeAfterUse) — accessing `beatmap` there throws NRE.
            var starColour = starRatingDisplay.DisplayedDifficultyColour;
            bool useEzColours = useEzPanelColours.Value;
            Vector2 iconContainerSize = new Vector2(useEzColours ? 11f : 9f);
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

            if (starCounter.Colour != starColour)
                starCounter.Colour = starColour;

            if (AccentColour != diffColour)
                AccentColour = diffColour;

            ApplyAcrylicIconStripBackground(backgroundBorder, EzMaterialOverlayAlpha.IsEnabled(materialUiMode.Value), diffColour);

            if (!EzMaterialOverlayAlpha.IsEnabled(materialUiMode.Value))
            {
                ColourInfo difficultyTint = ColourInfo.GradientHorizontal(diffColour.Opacity(0.25f), diffColour.Opacity(0f));
                if (!backgroundDifficultyTint.Colour.Equals(difficultyTint))
                    backgroundDifficultyTint.Colour = difficultyTint;

                ColourInfo triangleTint = ColourInfo.GradientVertical(diffColour.Opacity(0.25f), diffColour.Opacity(0f));
                if (!triangles.Colour.Equals(triangleTint))
                    triangles.Colour = triangleTint;
            }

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
                    variantText.Alpha = 1;
                    variantText.Text = LocalisableString.Interpolate($"[{scratchText}] ");
                    variantText.Colour = Colour4.LightPink.ToLinear();
                    return;
                }

                int variant = rulesetInstance.GetVariantForBeatmap(beatmap, mods.Value);
                var variantName = rulesetInstance.GetVariantName(variant);

                variantText.Alpha = 1;
                variantText.Text = LocalisableString.Interpolate($"[{variantName}] ");
                variantText.Colour = Colour4.LightPink.ToLinear();
            }
            else
                variantText.Alpha = 0;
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
