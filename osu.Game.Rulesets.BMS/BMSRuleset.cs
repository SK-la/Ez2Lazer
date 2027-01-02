// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio.Track;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Extensions;
using osu.Game.Graphics;
using osu.Game.Localisation;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Mods;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.BMS.UI;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.MenuEntry;
using osu.Game.Rulesets.Configuration;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Filter;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Difficulty;
using osu.Game.Rulesets.Mania.Edit;
using osu.Game.EzOsuGame.WarmUp;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.WarmUp;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Replays;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Scoring.Legacy;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Storyboards;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Screens.Select;
using osu.Game.Screens;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BMS
{
    public class BMSRuleset : Ruleset, IRulesetSoloSongSelectFactory, IRulesetDedicatedSoloSongSelectFactory, IEzAnalysisRuleset, IEzGameplayWarmUpSource
    {
        public EzAnalysisSystem SupportedAnalysisSystems =>
            EzAnalysisSystem.Official
            | EzAnalysisSystem.SSR
            | EzAnalysisSystem.PPP
            | EzAnalysisSystem.KeyPattern;

        public BMSRuleset()
        {
            EzRulesetAnalysisSupport.Register(this);
        }

        static BMSRuleset()
        {
            BMSBeatmapDecoder.Register();
        }

        public override string Description => "BMS - Be-Music Source";

        public override string ShortName => SHORT_NAME;

        public const string SHORT_NAME = "bms";

        public override string PlayingVerb => "Playing BMS";

        public SoloSongSelect CreateSoloSongSelect() => new BmsSoloSongSelect();

        public OsuScreen CreateDedicatedSoloSongSelect() => new BmsDedicatedSongSelect();

        public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
        {
            BmsRuntimeAudioContext.PreferNativeAutoplayReplay = false;

            ManiaBeatmap maniaBeatmap = beatmap as ManiaBeatmap ?? ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(beatmap);
            var maniaDrawableRuleset = new BmsDrawableManiaRuleset(new ManiaRuleset(), maniaBeatmap, mods);

            attachBmsRuntimeComponents(maniaDrawableRuleset, maniaBeatmap);

            return maniaDrawableRuleset;
        }

        private static void attachBmsRuntimeComponents(DrawableRuleset drawableRuleset, IBeatmap beatmap)
        {
            drawableRuleset.Overlays.Add(new BmsRuntimeAudioRegistrar());

            // The standard osu! Player route does not construct BmsPlayer, so nothing would dispatch the
            // chart's non-note BGM. The driver no-ops on the BMS song-select route (BmsPlayer owns it).
            drawableRuleset.Overlays.Add(new BmsBackgroundSoundDriver());
            drawableRuleset.Overlays.Add(new BmsGameplayExtensionOverlay(beatmap));
        }

        public override ScoreProcessor CreateScoreProcessor() => new BMSScoreProcessor();

        public override ScoreRankScheme CreateScoreRankScheme(int judgeMode) => new ScoreRankScheme(new[]
        {
            new ScoreRankGrade(nameof(BmsScoreRank.AAA), 8d / 9),
            new ScoreRankGrade(nameof(BmsScoreRank.AA), 7d / 9),
            new ScoreRankGrade(nameof(BmsScoreRank.A), 6d / 9),
            new ScoreRankGrade(nameof(BmsScoreRank.B), 5d / 9),
            new ScoreRankGrade(nameof(BmsScoreRank.C), 4d / 9),
            new ScoreRankGrade(nameof(BmsScoreRank.D), 3d / 9),
            new ScoreRankGrade(nameof(BmsScoreRank.E), 2d / 9),
            new ScoreRankGrade(nameof(BmsScoreRank.F), 0),
        });

        public override HealthProcessor CreateHealthProcessor(double drainStartTime) => new BMSNoFailHealthProcessor(drainStartTime);

        public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) => new BMSBeatmapEditorConverter(beatmap);

        public override HitObjectComposer? CreateHitObjectComposer() => new ManiaHitObjectComposer(new ManiaRuleset());

        public override void AugmentEditorStoryboard(Storyboard storyboard, IBeatmap beatmap)
        {
            if (beatmap is BMSBeatmap bmsBeatmap)
                BmsStoryboardPreviewAugment.Augment(storyboard, bmsBeatmap.BackgroundSoundEvents);
        }

        public override PerformanceCalculator CreatePerformanceCalculator() => new ManiaPerformanceCalculator();

        public override IBeatmapVerifier CreateBeatmapVerifier() => new ManiaBeatmapVerifier();

        /// <summary>
        /// BMS mania-compatibility and native routes both reuse mania skin components, so warm-up uses the mania tree
        /// with this chart's column count.
        /// </summary>
        public virtual Drawable? CreateWarmUpDrawable(ISkin? skin, IBeatmapInfo? beatmapInfo, IReadOnlyList<Mod> mods)
        {
            if (skin == null || beatmapInfo == null)
                return null;

            int keyCount = Math.Max(1, (int)Math.Round(beatmapInfo.Difficulty.CircleSize));
            var maniaRuleset = new ManiaRuleset();
            return new ManiaGameplayWarmUpDrawable(maniaRuleset, skin, new ManiaBeatmap(new StageDefinition(keyCount)));
        }

        public override ISkin? CreateSkinTransformer(ISkin skin, IBeatmap beatmap)
        {
            ISkin chain = skin is BMSExternalSampleSkin ext ? ext.Inner : skin;

            var inner = createInnerSkinTransformer(chain, beatmap) ?? chain;

            if (beatmap.BeatmapInfo.BeatmapSet != null && !beatmap.BeatmapInfo.BeatmapSet.IsExternallyHosted)
                return ReferenceEquals(inner, skin) ? null : inner;

            bool hasSelectedExternalSource = BmsBeatmapAudioResolver.HasSelectedContentSource(beatmap.BeatmapInfo);
            return new BMSExternalSampleSkin(inner, null, hasSelectedExternalSource);
        }

        private ISkin? createInnerSkinTransformer(ISkin skin, IBeatmap beatmap)
        {
            var maniaRuleset = new ManiaRuleset();

            try
            {
                return maniaRuleset.CreateSkinTransformer(skin, beatmap) ?? base.CreateSkinTransformer(skin, beatmap);
            }
            catch (InvalidCastException) when (beatmap is not ManiaBeatmap)
            {
                // Some mania transformers assume ManiaBeatmap; provide an adapted beatmap for BMS.
                var adaptedBeatmap = createManiaSkinBeatmap(beatmap);

                try
                {
                    return maniaRuleset.CreateSkinTransformer(skin, adaptedBeatmap) ?? base.CreateSkinTransformer(skin, beatmap);
                }
                catch
                {
                    // Transformer-specific assumptions may still fail (e.g. custom skin configs).
                    return base.CreateSkinTransformer(skin, beatmap);
                }
            }
            catch
            {
                // Never let skin transformer failures crash BMS gameplay startup.
                return base.CreateSkinTransformer(skin, beatmap);
            }
        }

        public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) =>
            new ManiaDifficultyCalculator(new ManiaRuleset().RulesetInfo, new ManiaDifficultyWorkingBeatmapAdapter(beatmap));

        public override IConvertibleReplayFrame CreateConvertibleReplayFrame() => new ManiaReplayFrame();

        public override IRulesetConfigManager CreateConfig(SettingsStore? settings) => new BMSRulesetConfigManager(settings, RulesetInfo);

        public override RulesetSettingsSubsection CreateSettings() => new BMSSettingsSubsection(this);

        public override IEnumerable<Mod> GetModsFor(ModType type)
        {
            switch (type)
            {
                case ModType.DifficultyReduction:
                    return new Mod[]
                    {
                        new BMSModEasy(),
                        new BMSModNoFail(),
                        new ManiaModHalfTime(),
                    };

                case ModType.DifficultyIncrease:
                    return new Mod[]
                    {
                        new BMSModHardRock(),
                        new BMSModSuddenDeath(),
                        new ManiaModPerfect(),
                        new ManiaModDoubleTime(),
                        new ManiaModNightcore(),
                        new ManiaModHidden(),
                        new ManiaModFadeIn(),
                        new ManiaModFlashlight(),
                    };

                case ModType.Automation:
                    return new Mod[]
                    {
                        new BMSModAutoplay(),
                    };

                case ModType.Conversion:
                    return new Mod[]
                    {
                        new BMSModRandom(),
                        new BMSModMirror(),
                        new BMSModScratchLaneRight(),
                    };

                case ModType.Fun:
                    return Array.Empty<Mod>();

                default:
                    return Array.Empty<Mod>();
            }
        }

        public override IEnumerable<KeyBinding> GetDefaultKeyBindings(int variant = 0)
        {
            int totalColumns = Math.Clamp(variant <= 0 ? 8 : variant, 1, 16);

            var maniaRuleset = new ManiaRuleset();
            var maniaBindings = maniaRuleset.GetDefaultKeyBindings((int)PlayfieldType.Single + totalColumns);

            foreach (var binding in maniaBindings)
            {
                if (binding.Action is not ManiaAction maniaAction)
                    continue;
                if (binding.KeyCombination.Equals(InputKey.None))
                    continue;

                int index = (int)maniaAction;
                BMSAction mapped = index switch
                {
                    <= 13 => (BMSAction)((int)BMSAction.Key1 + index),
                    14 => BMSAction.Scratch1,
                    15 => BMSAction.Scratch2,
                    _ => BMSAction.Scratch2
                };

                yield return new KeyBinding(binding.KeyCombination, mapped);
            }
        }

        public override LocalisableString VariantDescription => "Keys";

        public override IEnumerable<int> GameplayVariants => Enumerable.Range(1, 18);

        public override int GetVariantForBeatmap(IBeatmapInfo beatmapInfo, IReadOnlyList<Mod>? mods = null) => (int)getDisplayKeyCount(beatmapInfo, mods);

        public override LocalisableString GetVariantName(int variant) => BmsModeExtensions.FromKeyCount(variant)?.GetDescription() ?? $"{variant}K";

        public override IEnumerable<HitResult> GetValidHitResults()
        {
            return JudgeModeHelper.GetJudgeModeValidHitResults();
        }

        public override LocalisableString GetDisplayNameForHitResult(HitResult result)
        {
            // 获取对应 JudgeMode 的显示名称
            return result.GetJudgeModeDisplayName();
        }

        public override StatisticItem[] CreateStatisticsForScore(ScoreInfo score, IBeatmap playableBeatmap) => new[]
        {
            new StatisticItem("BMS Summary", () => createBmsSummaryTable(score), true),
            new StatisticItem("Performance Breakdown", () => new PerformanceBreakdownChart(score)
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y
            }),
            // new StatisticItem("Space Graph", () => new EzScoreGraphMania(score, playableBeatmap)
            // {
            //     RelativeSizeAxes = Axes.X,
            //     Height = 200
            // }, true),
            new StatisticItem("Timing Distribution", () => new HitEventTimingDistributionGraph(score.HitEvents)
            {
                RelativeSizeAxes = Axes.X,
                Height = 120
            }, true),
            // new StatisticItem("Every Column Timing Graphs", () => new EzScoreEveryColumnTimingGraphs(score)
            // {
            //     RelativeSizeAxes = Axes.X,
            //     Height = 250,
            // }, true),
            // new StatisticItem("HitResult Count", () => new EzManiaScoreHitResultCountGraph(score)
            // {
            //     RelativeSizeAxes = Axes.X
            // }, true),
            new StatisticItem("Statistics", () => new SimpleStatisticTable(2, new SimpleStatisticItem[]
            {
                new AverageHitError(score.HitEvents),
                new UnstableRate(score.HitEvents)
            }), true)
        };

        private static int getChartNoteCount(ScoreInfo score, int judgedNoteCount)
        {
            int maximumStatisticsCount = BmsScoreMetrics.ComputeJudgedNotes(score.MaximumStatistics);
            int beatmapTotal = score.BeatmapInfo?.TotalObjectCount ?? 0;
            return Math.Max(judgedNoteCount, Math.Max(maximumStatisticsCount, Math.Max(0, beatmapTotal)));
        }

        private static SimpleStatisticTable createBmsSummaryTable(ScoreInfo score)
        {
            var stats = score.Statistics;
            int pg = BmsScoreMetrics.GetCount(stats, HitResult.Perfect);
            int gr = BmsScoreMetrics.GetCount(stats, HitResult.Great);
            int gd = BmsScoreMetrics.GetCount(stats, HitResult.Good) + BmsScoreMetrics.GetCount(stats, HitResult.Ok);
            int bd = BmsScoreMetrics.GetCount(stats, HitResult.Meh);
            int miss = BmsScoreMetrics.GetCount(stats, HitResult.Miss);
            int kpoor = BmsScoreMetrics.GetCount(stats, HitResult.Poor);
            int exScore = BmsScoreMetrics.ComputeExScore(stats);
            int totalNotes = getChartNoteCount(score, BmsScoreMetrics.ComputeJudgedNotes(stats));
            int maxEx = BmsScoreMetrics.ComputeMaxExScore(totalNotes, stats);
            double exRate = maxEx > 0 ? (double)exScore / maxEx : 0;
            int bp = BmsScoreMetrics.ComputeBp(stats);

            bool hasOutcome = BmsPlayOutcomeCache.TryGet(score, out var outcome);
            string resultText = hasOutcome ? outcome.Lamp.GetDisplayName() : "N/A";
            string gaugeText = hasOutcome
                ? $"{outcome.Mode} {outcome.GaugeType} ({outcome.FinalGauge * 100.0:0.0}%)"
                : "N/A";
            string judgeText = kpoor > 0
                ? $"PG {pg} / GR {gr} / GD {gd} / BD {bd} / PR {miss} (KP {kpoor})"
                : $"PG {pg} / GR {gr} / GD {gd} / BD {bd} / PR {miss}";

            return new SimpleStatisticTable(2, new SimpleStatisticItem[]
            {
                new SimpleStatisticItem<string>("Result") { Value = resultText },
                new SimpleStatisticItem<string>("Gauge") { Value = gaugeText },
                new SimpleStatisticItem<string>("EX Score") { Value = $"{exScore} / {maxEx} ({exRate * 100.0:0.00}%)" },
                new SimpleStatisticItem<string>("BP (BAD+POOR)") { Value = bp.ToString() },
                new SimpleStatisticItem<string>("Max Combo") { Value = $"{score.MaxCombo}x" },
                new SimpleStatisticItem<string>("Judgements") { Value = judgeText },
            });
        }

        /// <seealso cref="ManiaHitWindows"/>
        public override BeatmapDifficulty GetAdjustedDisplayDifficulty(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod> mods)
        {
            BeatmapDifficulty adjustedDifficulty = base.GetAdjustedDisplayDifficulty(beatmapInfo, mods);

            // notably, in mania, hit windows are designed to be independent of track playback rate (see `ManiaHitWindows.SpeedMultiplier`).
            // *however*, to not make matters *too* simple, mania Hard Rock and Easy differ from all other rulesets
            // in that they apply multipliers *to hit window durations directly* rather than to the Overall Difficulty attribute itself.
            // because the duration of hit window durations as a function of OD is not a linear function,
            // this means that multiplying the OD is *not* the same thing as multiplying the hit window duration.
            // in fact, the second operation is *much* harsher and will produce values much farther outside of normal operating range
            // (even negative in the case of Easy).
            // stable handles this wrong on song select and just assumes that it can handle mania EZ / HR the same way as all other rulesets.

            double perfectHitWindow = IBeatmapDifficultyInfo.DifficultyRange(adjustedDifficulty.OverallDifficulty, ManiaHitWindows.PERFECT_WINDOW_RANGE);

            if (mods.Any(m => m is ManiaModHardRock))
                perfectHitWindow /= ManiaModHardRock.HIT_WINDOW_DIFFICULTY_MULTIPLIER;
            else if (mods.Any(m => m is ManiaModEasy))
                perfectHitWindow /= ManiaModEasy.HIT_WINDOW_DIFFICULTY_MULTIPLIER;

            adjustedDifficulty.OverallDifficulty = (float)IBeatmapDifficultyInfo.InverseDifficultyRange(perfectHitWindow, ManiaHitWindows.PERFECT_WINDOW_RANGE);
            adjustedDifficulty.CircleSize = getDisplayKeyCount(beatmapInfo, mods);

            return adjustedDifficulty;
        }

        private static float getDisplayKeyCount(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod>? mods = null)
        {
            if (string.Equals(beatmapInfo.Ruleset.ShortName, SHORT_NAME, StringComparison.OrdinalIgnoreCase))
                return Math.Max(1, (int)Math.Round(beatmapInfo.Difficulty.CircleSize));

            return ManiaBeatmapConverter.GetColumnCount(LegacyBeatmapConversionDifficultyInfo.FromBeatmapInfo(beatmapInfo), mods);
        }

        public override IEnumerable<RulesetBeatmapAttribute> GetBeatmapAttributesForDisplay(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod> mods)
        {
            // 清理残留
            ManiaHitWindows.ClearModOverride();

            // a special touch-up of key count is required to the original difficulty, since key conversion mods are not `IApplicableToDifficulty`
            var originalDifficulty = new BeatmapDifficulty(beatmapInfo.Difficulty)
            {
                CircleSize = getDisplayKeyCount(beatmapInfo)
            };
            var adjustedDifficulty = GetAdjustedDisplayDifficulty(beatmapInfo, mods);

            // 单独接口追踪Mod中的变化
            var range = mods.OfType<IManiaHitRangeProvider>().FirstOrDefault()?.GetDisplayHitRange(beatmapInfo);

            if (range != null)
                ManiaHitWindows.SetModOverride(range.Value);

            var colours = new OsuColour();

            yield return new RulesetBeatmapAttribute(SongSelectStrings.KeyCount, @"KC", originalDifficulty.CircleSize, adjustedDifficulty.CircleSize, 18)
            {
                Description = "Affects the number of key columns on the playfield."
            };

            var bmsMode = BmsPlayModeState.Current;
            if (!Enum.IsDefined(bmsMode))
                bmsMode = BmsPlayMode.LR2;

            int chartJudgePercent = resolveDisplayJudgePercent(beatmapInfo);
            var hitWindows = new BmsHitWindows(chartJudgePercent, longNoteEnd: false);
            hitWindows.SetJudgeMode(bmsMode == BmsPlayMode.IIDX ? EzEnumJudgeMode.IIDX_HD : EzEnumJudgeMode.LR2_HD);

            // LR2 shows the percentage actually judged, which a fixed LR2 override replaces. IIDX ignores the override.
            var judgementOverride = BmsJudgementOverrideState.Current;
            int judgePercent = bmsMode == BmsPlayMode.IIDX
                ? chartJudgePercent
                : judgementOverride.ResolveJudgePercent(chartJudgePercent);
            bool fixedOverride = bmsMode != BmsPlayMode.IIDX && judgementOverride != BmsJudgementOverride.ChartRank;

            string modeName = bmsMode.GetDescription();

            yield return new RulesetBeatmapAttribute("Judge Rank", "RANK", judgePercent, judgePercent, 100)
            {
                Description = bmsMode == BmsPlayMode.IIDX
                    ? $"IIDX judgement windows. Chart judge percentage {judgePercent} is shown for reference; IIDX windows do not scale with #RANK, and the LR2 judgement override does not apply."
                    : fixedOverride
                        ? $"LR2 judgement windows for the fixed LR2 override {judgePercent}, replacing the chart judge percentage {chartJudgePercent}. OD is not used."
                        : $"LR2 judgement windows for the chart judge percentage {judgePercent}. OD is not used.",
                AdditionalMetrics = new[]
                {
                    metric("PGREAT", HitResult.Perfect),
                    metric("GREAT", HitResult.Great),
                    metric("GOOD", HitResult.Good),
                    metric("BAD", HitResult.Meh),
                    metric("POOR", HitResult.Poor),
                }
            };

            RulesetBeatmapAttribute.AdditionalMetric metric(string name, HitResult result)
            {
                double early = hitWindows.WindowFor(result, true);
                double late = hitWindows.WindowFor(result, false);
                string windowText = Math.Abs(early - late) > 0.01
                    ? $"-{early:0.##}/+{late:0.##} ms"
                    : $"±{early:0.##} ms";

                return new RulesetBeatmapAttribute.AdditionalMetric(
                    $"{modeName} {name} hit window",
                    windowText,
                    colours.ForHitResult(result));
            }

            yield return new RulesetBeatmapAttribute(SongSelectStrings.HPDrain, @"HP", originalDifficulty.DrainRate, adjustedDifficulty.DrainRate, 10)
            {
                Description = "Affects the harshness of health drain and the health penalties for missing."
            };
        }

        private static int resolveDisplayJudgePercent(IBeatmapInfo beatmapInfo)
        {
            try
            {
                if (beatmapInfo is BeatmapInfo concrete && concrete.BeatmapSet is BeatmapSetInfo set)
                {
                    var filenames = set.Files.Select(f => f.Filename);

                    if (BMSExternalPath.TryResolveExternalChartPath(set, concrete.Path, filenames, out string chartPath))
                    {
                        BMSBeatmap? decoded = BmsChartFileParser.TryParse(chartPath);
                        if (decoded != null)
                            return decoded.Lr2JudgePercent;
                    }
                }
            }
            catch
            {
                // Fall back to the stored rank mapping when the chart file cannot be read.
            }

            int rank = beatmapInfo.Difficulty.OverallDifficulty switch
            {
                >= 8.5f => 0,
                >= 7.5f => 1,
                >= 6f => 2,
                _ => 3,
            };

            return BmsJudgeRankProfile.Lr2Compatible.ResolveRankPercent(rank);
        }

        public override IRulesetFilterCriteria CreateRulesetFilterCriteria() => new BmsFilterCriteria();

        public override Drawable CreateIcon() => new BmsRulesetIcon();

        public override string RulesetAPIVersionSupported => CURRENT_RULESET_API_VERSION;

        private static ManiaBeatmap createManiaSkinBeatmap(IBeatmap beatmap)
        {
            int totalColumns = Math.Max(1, getManiaSkinTotalColumns(beatmap));
            var maniaBeatmap = new ManiaBeatmap(new StageDefinition(totalColumns))
            {
                BeatmapInfo = beatmap.BeatmapInfo,
                ControlPointInfo = beatmap.ControlPointInfo,
            };

            foreach (BMSHitObject obj in beatmap.HitObjects.OfType<BMSHitObject>())
            {
                ManiaHitObject converted = obj switch
                {
                    BMSHoldNote hold => new HoldNote
                    {
                        StartTime = hold.StartTime,
                        Duration = hold.Duration,
                        Column = hold.Column
                    },
                    _ => new Note
                    {
                        StartTime = obj.StartTime,
                        Column = obj.Column
                    }
                };

                maniaBeatmap.HitObjects.Add(converted);
            }

            return maniaBeatmap;
        }

        private static int getManiaSkinTotalColumns(IBeatmap beatmap)
        {
            int fromLayout = BMSStageLayout.FromBeatmap(beatmap).TotalColumns;
            int fromBeatmap = beatmap is BMSBeatmap bmsBeatmap ? bmsBeatmap.TotalColumns : 0;
            int fromDifficulty = (int)Math.Round(beatmap.Difficulty.CircleSize);
            int fromHitObjects = beatmap.HitObjects.OfType<BMSHitObject>().Select(h => h.Column + 1).DefaultIfEmpty(0).Max();
            return Math.Max(Math.Max(fromLayout, fromBeatmap), Math.Max(fromDifficulty, fromHitObjects));
        }
    }

    public class BMSNativeRuleset : BMSRuleset
    {
        public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) => new BMSBeatmapConverter(beatmap, this);

        public override HitObjectComposer? CreateHitObjectComposer() => null;

        public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
        {
            BmsRuntimeAudioContext.PreferNativeAutoplayReplay = true;
            var drawable = new DrawableBMSRuleset(this, beatmap, mods);
            drawable.Overlays.Add(new BmsGameplayExtensionOverlay(drawable.Beatmap));
            return drawable;
        }
    }

    internal class ManiaDifficultyWorkingBeatmapAdapter : WorkingBeatmap
    {
        private readonly IWorkingBeatmap source;
        private readonly ManiaBeatmap maniaBeatmap;

        public ManiaDifficultyWorkingBeatmapAdapter(IWorkingBeatmap source)
            : base((BeatmapInfo)source.BeatmapInfo, null)
        {
            this.source = source;
            maniaBeatmap = ManiaConvertedWorkingBeatmap.ConvertToManiaBeatmap(resolveSourceBeatmap(source));
        }

        private static IBeatmap resolveSourceBeatmap(IWorkingBeatmap source)
        {
            IBeatmap? sourceBeatmap = source.Beatmap;

            if (sourceBeatmap is BMSBeatmap || (sourceBeatmap?.HitObjects.OfType<BMSHitObject>().Any() ?? false))
                return sourceBeatmap;

            return sourceBeatmap ?? new BMSBeatmap();
        }

        protected override IBeatmap GetBeatmap() => maniaBeatmap;

        protected override bool CanCachePlayableBeatmap => false;

        public override IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod> mods, CancellationToken token) => maniaBeatmap;

        public override Texture? GetBackground() => source.GetBackground();

        protected override Track GetBeatmapTrack() => source.Track;

        protected override ISkin GetSkin() => source.Skin;

        public override Stream? GetStream(string storagePath) => source.GetStream(storagePath);
    }
}
