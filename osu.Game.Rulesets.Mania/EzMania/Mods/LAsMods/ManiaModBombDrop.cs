// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania.Mods.ModHelp;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods
{
    /// <summary>
    /// Adds BMS-style bomb traps to converted Mania beatmaps. Hitting a bomb removes a configured fraction of total
    /// health; misses do not trigger bomb damage. Generate mode adds bombs into empty lanes, while Replace mode
    /// converts tap notes. Mixed mode chooses between those operations per row. Holds are not replaced.
    /// Damage is based on total gauge size and uses a 30% health boundary: the default loss is 15% above the
    /// boundary and 5% at or below it. The standard post-conversion path keeps the transformed playable beatmap
    /// within the existing playable-beatmap cache.
    /// </summary>
    public partial class ManiaModBombDrop : Mod, IApplicableAfterBeatmapConversion, IApplicableToDrawableRuleset<ManiaHitObject>, IApplicableHealthProcessor, IHasSeed, IEzApplyOrder
    {
        internal const double HEALTH_ZONE_THRESHOLD = 0.3;

        /// <summary>
        /// Describes how Bomb Drop modifies each eligible row.
        /// </summary>
        public enum ProcessingAlgorithm
        {
            Replace,
            Generate,
            Mixed
        }

        /// <summary>
        /// Selects the built-in note and hit-explosion resource family.
        /// </summary>
        public enum BombDropStyle
        {
            Fortress2Laser,
            Fortress2Missile,
            Fortress3Cannon
        }

        /// <summary>
        /// A playable Mania tap note that applies Bomb Drop's configured health damage when hit.
        /// </summary>
        public class BombNote : Note
        {
            private static readonly Judgement bomb_judgement = new BombJudgement();

            public override Judgement CreateJudgement() => bomb_judgement;

            /// <summary>
            /// Whether pressing this bomb should be treated as a trap miss. Replace-mode bombs use this behavior;
            /// generated bombs remain neutral hazards in their otherwise empty lanes.
            /// </summary>
            internal bool ShouldMissOnPress { get; init; }

            /// <summary>
            /// Whether the player triggered this bomb with a press. Passive misses do not apply bomb damage.
            /// </summary>
            internal bool WasTriggered { get; set; }

            public override bool IsAutoplayPressable => false;

            /// <summary>
            /// Health removed when hit above the BMS health-zone threshold, expressed as a fraction of total health.
            /// </summary>
            public double HighZoneDamage { get; init; } = 0.15;

            /// <summary>
            /// Health removed when hit at or below the BMS health-zone threshold, expressed as a fraction of total health.
            /// </summary>
            public double LowZoneDamage { get; init; } = 0.05;

            /// <summary>
            /// Visual resource family selected for this bomb.
            /// </summary>
            public BombDropStyle Style { get; init; } = BombDropStyle.Fortress2Missile;
        }

        private sealed class BombJudgement : Judgement
        {
            // Poor is a final neutral result in Mania. It closes the judgement slot without affecting score,
            // accuracy, or combo. Replace presses use the Miss result explicitly below.
            public override HitResult MaxResult => HitResult.Poor;

            public override HitResult MinResult => HitResult.Miss;
        }

        public override string Name => "Bomb Drop";

        public override string Acronym => "BD";

        public override LocalisableString Description => BombDropStrings.DESCRIPTION;

        public override IconUsage? Icon => FontAwesome.Solid.Bomb;

        public override ModType Type => ModType.LA_Mod;

        public override bool Ranked => false;
        public override bool ValidForMultiplayer => false;
        public override bool ValidForFreestyleAsRequiredMod => false;

        /// <summary>
        /// Selects note replacement, conservative generation, or a seeded per-row mix of both. Defaults to Generate.
        /// </summary>
        [SettingSource(typeof(BombDropStrings), nameof(BombDropStrings.ALGORITHM_LABEL), nameof(BombDropStrings.ALGORITHM_DESCRIPTION))]
        public Bindable<ProcessingAlgorithm> Algorithm { get; } = new Bindable<ProcessingAlgorithm>(ProcessingAlgorithm.Generate);

        /// <summary>
        /// Maximum bombs that can be placed in one row, from 0 to 5 (default 1). Zero disables bomb placement.
        /// TODO: Consider a separate option for filling an entire row with bombs.
        /// </summary>
        [SettingSource(typeof(BombDropStrings), nameof(BombDropStrings.MAX_PER_ROW_LABEL), nameof(BombDropStrings.MAX_PER_ROW_DESCRIPTION), SettingControlType = typeof(SettingsSlider<int>))]
        public BindableNumber<int> MaxBombsPerRow { get; } = new BindableInt(1)
        {
            MinValue = 0,
            MaxValue = 5,
            Precision = 1
        };

        /// <summary>
        /// Modulates the chance that a row is processed, from 0 to 10 (default 5).
        /// </summary>
        [SettingSource(typeof(BombDropStrings), nameof(BombDropStrings.RANDOM_INTENSITY_LABEL), nameof(BombDropStrings.RANDOM_INTENSITY_DESCRIPTION), SettingControlType = typeof(SettingsSlider<int>))]
        public BindableNumber<int> RandomIntensity { get; } = new BindableInt(3)
        {
            MinValue = 0,
            MaxValue = 10,
            Precision = 1
        };

        /// <summary>
        /// Waveform used to vary processing density across rows. Defaults to a sine curve.
        /// </summary>
        [SettingSource(typeof(BombDropStrings), nameof(BombDropStrings.CURVE_LABEL), nameof(BombDropStrings.CURVE_DESCRIPTION))]
        public Bindable<EzOscillator.EzWaveform> Curve { get; } = new Bindable<EzOscillator.EzWaveform>(EzOscillator.EzWaveform.Sine);

        /// <summary>
        /// Health removed above 30 percent health, expressed as a fraction of total health. Defaults to 15%;
        /// the range is 0-35% in 5% increments, capped at half the remaining gauge above the boundary.
        /// </summary>
        [SettingSource(typeof(BombDropStrings), nameof(BombDropStrings.HIGH_ZONE_DAMAGE_LABEL), nameof(BombDropStrings.HIGH_ZONE_DAMAGE_DESCRIPTION),
            SettingControlType = typeof(SettingsPercentageSlider<double>))]
        public BindableNumber<double> HighZoneDamage { get; } = new BindableDouble(0.15)
        {
            MinValue = 0,
            MaxValue = Math.Min(0.35, (1 - HEALTH_ZONE_THRESHOLD) * 0.5),
            Precision = 0.05
        };

        /// <summary>
        /// Health removed at or below 30 percent health, expressed as a fraction of total health. Defaults to 5%;
        /// the range is 0-15% in 1.5% increments, capped at half the gauge below the boundary.
        /// </summary>
        [SettingSource(typeof(BombDropStrings), nameof(BombDropStrings.LOW_ZONE_DAMAGE_LABEL), nameof(BombDropStrings.LOW_ZONE_DAMAGE_DESCRIPTION),
            SettingControlType = typeof(SettingsPercentageSlider<double>))]
        public BindableNumber<double> LowZoneDamage { get; } = new BindableDouble(0.05)
        {
            MinValue = 0,
            MaxValue = HEALTH_ZONE_THRESHOLD * 0.5,
            Precision = 0.015
        };

        /// <summary>
        /// Selects the bomb-note and explosion art resource family. Defaults to Fortress2Missile.
        /// </summary>
        [SettingSource(typeof(BombDropStrings), nameof(BombDropStrings.STYLE_LABEL), nameof(BombDropStrings.STYLE_DESCRIPTION))]
        public Bindable<BombDropStyle> Style { get; } = new Bindable<BombDropStyle>(BombDropStyle.Fortress2Missile);

        /// <summary>
        /// Seed for reproducible row selection and mixed-mode choices.
        /// </summary>
        [SettingSource(typeof(EzCommonModStrings), nameof(EzCommonModStrings.SEED_LABEL), nameof(EzCommonModStrings.SEED_DESCRIPTION), SettingControlType = typeof(SettingsNumberBox))]
        public Bindable<int?> Seed { get; } = new Bindable<int?>();

        /// <summary>
        /// Ordering position among other post-conversion Mania mods.
        /// </summary>
        [SettingSource(typeof(EzCommonModStrings), nameof(EzCommonModStrings.APPLY_ORDER_LABEL), nameof(EzCommonModStrings.APPLY_ORDER_DESCRIPTION))]
        public BindableNumber<int> ApplyOrderIndex { get; } = new BindableInt(50)
        {
            MinValue = -100,
            MaxValue = 100
        };

        public int ApplyOrder => ApplyOrderIndex.Value;

        public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                yield return (BombDropStrings.ALGORITHM_LABEL, Algorithm.Value.ToString());
                yield return (BombDropStrings.MAX_PER_ROW_LABEL, $"{MaxBombsPerRow.Value}");
                yield return (BombDropStrings.RANDOM_INTENSITY_LABEL, $"{RandomIntensity.Value}");
                yield return (BombDropStrings.CURVE_LABEL, Curve.Value.ToString());
                yield return (BombDropStrings.HIGH_ZONE_DAMAGE_LABEL, $"{HighZoneDamage.Value:P0}");
                yield return (BombDropStrings.LOW_ZONE_DAMAGE_LABEL, $"{LowZoneDamage.Value:P1}");
                yield return (BombDropStrings.STYLE_LABEL, Style.Value.ToString());
                yield return (EzCommonModStrings.SEED_LABEL, Seed.Value?.ToString() ?? "Random");
                yield return (EzCommonModStrings.APPLY_ORDER_LABEL, $"{ApplyOrderIndex.Value}");
            }
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            if (beatmap is not ManiaBeatmap maniaBeatmap)
                return;

            int maximumPerRow = Math.Clamp(MaxBombsPerRow.Value, 0, 5);
            int intensity = Math.Clamp(RandomIntensity.Value, 0, 10);

            if (maximumPerRow == 0 || intensity == 0 || maniaBeatmap.HitObjects.Count == 0)
                return;

            int seed = EzModSeed.Resolve(Seed);
            var random = new Random(seed);
            var oscillator = new EzOscillator(seed, frequency: 0.07, ezWaveform: Curve.Value);
            List<List<ManiaHitObject>> rows = maniaBeatmap.HitObjects
                                                          .GroupBy(hitObject => hitObject.StartTime)
                                                          .OrderBy(group => group.Key)
                                                          .Select(group => group.ToList())
                                                          .ToList();
            List<HoldNote> holds = maniaBeatmap.HitObjects.OfType<HoldNote>().ToList();
            var converted = new List<ManiaHitObject>(maniaBeatmap.HitObjects.Count);
            int columnCount = maniaBeatmap.ResolveColumnCount();

            foreach (List<ManiaHitObject> row in rows)
            {
                var processedRow = row.ToList();
                double rowProbability = intensity / 10.0 * (oscillator.NextSigned() + 1) * 0.5;

                if (random.NextDouble() < rowProbability)
                {
                    ProcessingAlgorithm algorithm = Algorithm.Value;

                    if (algorithm == ProcessingAlgorithm.Mixed)
                        algorithm = random.Next(2) == 0 ? ProcessingAlgorithm.Replace : ProcessingAlgorithm.Generate;

                    if (algorithm == ProcessingAlgorithm.Replace)
                        replaceNotes(processedRow, maximumPerRow, random);
                    else if (algorithm == ProcessingAlgorithm.Generate)
                        generateNotes(processedRow, maximumPerRow, columnCount, holds, random);
                }

                converted.AddRange(processedRow);
            }

            maniaBeatmap.HitObjects = converted.OrderBy(hitObject => hitObject.StartTime)
                                               .ThenBy(hitObject => hitObject.Column)
                                               .ToList();
        }

        public void ApplyToDrawableRuleset(DrawableRuleset<ManiaHitObject> drawableRuleset)
        {
            var maniaRuleset = (DrawableManiaRuleset)drawableRuleset;

            foreach (var stage in maniaRuleset.Playfield.Stages)
            {
                foreach (var column in stage.Columns)
                    column.RegisterPool<BombNote, BombDropDrawableNote>(10, 50);
            }
        }

        public HealthProcessor CreateHealthProcessor(double drainStartTime) => new BombDropHealthProcessor(drainStartTime);

        internal static string GetResourceFolder(BombDropStyle style)
            => style switch
            {
                BombDropStyle.Fortress3Cannon => "fortress3cannon",
                BombDropStyle.Fortress2Laser => "fortress2laser",
                _ => "fortress2missile"
            };

        internal static string? GetFallbackResourceFolder(BombDropStyle style)
            => style == BombDropStyle.Fortress2Laser ? "fortress2missile" : null;

        private void replaceNotes(List<ManiaHitObject> row, int maximumPerRow, Random random)
        {
            var candidates = Enumerable.Range(0, row.Count)
                                       .Where(index => row[index] is Note and not BombNote)
                                       .ToList();
            int count = Math.Min(random.Next(1, maximumPerRow + 1), candidates.Count);

            for (int i = 0; i < count; i++)
            {
                int candidateIndex = random.Next(candidates.Count);
                int objectIndex = candidates[candidateIndex];
                row[objectIndex] = createBomb((Note)row[objectIndex]);
                candidates.RemoveAt(candidateIndex);
            }
        }

        private void generateNotes(List<ManiaHitObject> row, int maximumPerRow, int columnCount, List<HoldNote> holds, Random random)
        {
            if (columnCount <= 0)
                return;

            var occupiedColumns = new HashSet<int>(row.Select(hitObject => hitObject.Column));
            double rowTime = row[0].StartTime;

            foreach (HoldNote hold in holds)
            {
                if (hold.StartTime < rowTime && hold.EndTime > rowTime)
                    occupiedColumns.Add(hold.Column);
            }

            List<int> availableColumns = Enumerable.Range(0, columnCount)
                                                   .Where(column => !occupiedColumns.Contains(column))
                                                   .ToList();
            int count = Math.Min(random.Next(1, maximumPerRow + 1), availableColumns.Count);

            for (int i = 0; i < count; i++)
            {
                int candidateIndex = random.Next(availableColumns.Count);
                int column = availableColumns[candidateIndex];
                availableColumns.RemoveAt(candidateIndex);
                row.Add(createBomb(row[0].StartTime, column));
            }
        }

        private BombNote createBomb(Note source)
            => new BombNote
            {
                StartTime = source.StartTime,
                Column = source.Column,
                Samples = source.Samples,
                HighZoneDamage = Math.Clamp(HighZoneDamage.Value, 0, (1 - HEALTH_ZONE_THRESHOLD) * 0.5),
                LowZoneDamage = Math.Clamp(LowZoneDamage.Value, 0, HEALTH_ZONE_THRESHOLD * 0.5),
                ShouldMissOnPress = true,
                Style = Style.Value
            };

        private BombNote createBomb(double startTime, int column)
            => new BombNote
            {
                StartTime = startTime,
                Column = column,
                HighZoneDamage = Math.Clamp(HighZoneDamage.Value, 0, (1 - HEALTH_ZONE_THRESHOLD) * 0.5),
                LowZoneDamage = Math.Clamp(LowZoneDamage.Value, 0, HEALTH_ZONE_THRESHOLD * 0.5),
                ShouldMissOnPress = false,
                Style = Style.Value
            };

        internal partial class BombDropHealthProcessor : ManiaHealthProcessor
        {
            public BombDropHealthProcessor(double drainStartTime)
                : base(drainStartTime)
            {
            }

            protected override double GetHealthIncreaseFor(HitObject hitObject, HitResult result)
            {
                if (hitObject is not BombNote bomb)
                    return base.GetHealthIncreaseFor(hitObject, result);

                if (result == HitResult.None || !bomb.WasTriggered)
                    return 0;

                double damage = Health.Value > HEALTH_ZONE_THRESHOLD
                    ? bomb.HighZoneDamage
                    : bomb.LowZoneDamage;
                double maximumDamage = Health.Value > HEALTH_ZONE_THRESHOLD
                    ? (1 - HEALTH_ZONE_THRESHOLD) * 0.5
                    : HEALTH_ZONE_THRESHOLD * 0.5;

                return -Math.Clamp(damage, 0, maximumDamage);
            }
        }

        /// <summary>
        /// Draws the selected resource-set note art with a small bomb marker. Missing Fortress2Laser art falls back to
        /// Fortress2Missile, which is currently included in the EzResources package.
        /// </summary>
        public partial class BombDropDrawableNote : DrawableNote
        {
            [Resolved(CanBeNull = true)]
            private EzResourceStore? resources { get; set; }

            private readonly Container bombOverlay = new Container
            {
                RelativeSizeAxes = Axes.Both
            };

            protected override bool DisplayNotePiece => false;

            public BombDropDrawableNote()
                : this(null)
            {
            }

            public BombDropDrawableNote(BombNote? hitObject)
                : base(hitObject)
            {
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                AddInternal(bombOverlay);
                updateBombOverlay();
            }

            protected override void OnApply()
            {
                base.OnApply();
                ((BombNote)HitObject).WasTriggered = false;
                updateBombOverlay();
            }

            protected override void CheckForResult(bool userTriggered, double timeOffset)
            {
                var bomb = (BombNote)HitObject;

                if (!userTriggered)
                {
                    if (!HitObject.HitWindows.CanBeHit(timeOffset))
                        ApplyResult(HitResult.Poor);

                    return;
                }

                if (!HitObject.HitWindows.CanBeHit(timeOffset))
                    return;

                bomb.WasTriggered = true;
                ApplyResult(bomb.ShouldMissOnPress ? HitResult.Miss : HitResult.Poor);
            }

            protected override void OnFree()
            {
                bombOverlay.Clear();
                base.OnFree();
            }

            private void updateBombOverlay()
            {
                if (resources == null || HitObject is not BombNote bomb)
                    return;

                bombOverlay.Clear();

                string resourceFolder = GetResourceFolder(bomb.Style);
                Drawable? noteArt = resources.GetAnimation(new EzAnimationRequest
                {
                    Path = $"note/{resourceFolder}/whitenote",
                    MaxFrames = 60
                });

                if (noteArt == null && GetFallbackResourceFolder(bomb.Style) is string fallbackFolder)
                {
                    noteArt = resources.GetAnimation(new EzAnimationRequest
                    {
                        Path = $"note/{fallbackFolder}/whitenote",
                        MaxFrames = 60
                    });
                }

                if (noteArt != null)
                {
                    noteArt.Anchor = Anchor.Centre;
                    noteArt.Origin = Anchor.Centre;
                    noteArt.RelativeSizeAxes = Axes.Both;
                    noteArt.FillMode = FillMode.Fit;
                    noteArt.Colour = styleColour(bomb.Style);
                    bombOverlay.Add(noteArt);
                }
            }

            private static Color4 styleColour(BombDropStyle style)
                => style switch
                {
                    BombDropStyle.Fortress2Laser => Color4.Cyan,
                    BombDropStyle.Fortress3Cannon => Color4.Yellow,
                    _ => Color4.OrangeRed
                };
        }
    }

    public static class BombDropStrings
    {
        public static readonly LocalisableString DESCRIPTION = new EzLocalizationManager.EzLocalisableString("添加命中时扣血的 BMS 风格炸弹陷阱。", "Adds BMS-style bomb traps that remove health when hit.");
        public static readonly LocalisableString ALGORITHM_LABEL = new EzLocalizationManager.EzLocalisableString("处理算法", "Processing algorithm");
        public static readonly LocalisableString ALGORITHM_DESCRIPTION =
            new EzLocalizationManager.EzLocalisableString(
                "Replace：替换原有 Note，按下炸弹判定为 Miss。\nGenerate：在空列插入炸弹，未触发不计 Miss。\nMixed：每行随机选择 Replace 或 Generate。",
                "Replace: Replaces existing notes, and pressing a bomb gives Miss.\nGenerate: Inserts bombs in empty lanes, and untriggered bombs do not count as Miss.\nMixed: Randomly selects Replace or Generate for each row.");
        public static readonly LocalisableString MAX_PER_ROW_LABEL = new EzLocalizationManager.EzLocalisableString("每行最多炸弹", "Maximum bombs per row");
        public static readonly LocalisableString MAX_PER_ROW_DESCRIPTION =
            new EzLocalizationManager.EzLocalisableString("每行最多放置的炸弹数；设为 0 时不放置炸弹。", "Maximum bombs placed on a row. Set to 0 to disable placement.");
        public static readonly LocalisableString RANDOM_INTENSITY_LABEL = new EzLocalizationManager.EzLocalisableString("随机强度", "Random intensity");
        public static readonly LocalisableString RANDOM_INTENSITY_DESCRIPTION =
            new EzLocalizationManager.EzLocalisableString("调节被随机处理的行数比例。", "Controls the proportion of rows selected for random processing.");
        public static readonly LocalisableString CURVE_LABEL = new EzLocalizationManager.EzLocalisableString("随机曲线", "Random curve");
        public static readonly LocalisableString CURVE_DESCRIPTION = new EzLocalizationManager.EzLocalisableString("选择随机强度随行变化的波形。", "Selects how random intensity varies across rows.");
        public static readonly LocalisableString HIGH_ZONE_DAMAGE_LABEL = new EzLocalizationManager.EzLocalisableString("1 区扣血比例", "High-zone damage");
        public static readonly LocalisableString HIGH_ZONE_DAMAGE_DESCRIPTION =
            new EzLocalizationManager.EzLocalisableString("血量高于 30% 时命中炸弹扣除的总血量比例。", "Fraction of total health removed when a bomb is hit above 30% health.");
        public static readonly LocalisableString LOW_ZONE_DAMAGE_LABEL = new EzLocalizationManager.EzLocalisableString("2 区扣血比例", "Low-zone damage");
        public static readonly LocalisableString LOW_ZONE_DAMAGE_DESCRIPTION =
            new EzLocalizationManager.EzLocalisableString("血量不高于 30% 时命中炸弹扣除的总血量比例。", "Fraction of total health removed when a bomb is hit at or below 30% health.");
        public static readonly LocalisableString STYLE_LABEL = new EzLocalizationManager.EzLocalisableString("炸弹样式", "Bomb style");
        public static readonly LocalisableString STYLE_DESCRIPTION = new EzLocalizationManager.EzLocalisableString("选择炸弹音符及对应的命中爆炸效果。", "Selects the bomb note and matching hit-explosion effect.");
    }
}
