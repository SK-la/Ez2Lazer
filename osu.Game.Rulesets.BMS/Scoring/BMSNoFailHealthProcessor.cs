// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// BMS groove-gauge health processor with no passive drain.
    /// Health changes only come from judgement results.
    /// </summary>
    /// <remarks>
    /// <para>
    /// LR2 uses the same gauge table for every chart key mode. IIDX uses its own gauge rules.
    /// </para>
    /// </remarks>
    public partial class BMSNoFailHealthProcessor : HealthProcessor
    {
        private double total = 100;
        private int totalNotes;

        private readonly bool gaugeTypeExplicitlySelected;

        public BmsGaugeType GaugeType { get; private set; }

        /// <summary>
        /// Whether a survival gauge has reached zero and become unable to recover.
        /// </summary>
        public bool HasGaugeFailed { get; private set; }

        public bool IsSurvivalGauge => BmsMode == BmsPlayMode.IIDX
            ? BmsIidxGaugeRules.IsSurvivalGauge(toIidxGauge(GaugeType))
            : BmsGaugeRules.IsSurvivalGauge(GaugeType);

        /// <summary>The normalised health threshold below which the selected survival gauge fails.</summary>
        public double DeathThreshold => BmsMode == BmsPlayMode.IIDX
            ? BmsIidxGaugeRules.ToHealth(BmsIidxGaugeRules.GetDeathThresholdUnits(toIidxGauge(GaugeType)))
            : BmsGaugeRules.GetDeathThreshold(GaugeType);

        public bool IsCleared => BmsMode == BmsPlayMode.IIDX
            ? BmsIidxGaugeRules.IsCleared(toIidxGauge(GaugeType), Health.Value, failed: HasGaugeFailed || HasFailed)
            : BmsGaugeRules.IsCleared(GaugeType, Health.Value, failed: HasGaugeFailed || HasFailed);

        public BMSNoFailHealthProcessor(double drainStartTime, BmsGaugeType? gaugeType = null)
        {
            _ = drainStartTime;
            gaugeTypeExplicitlySelected = gaugeType.HasValue;
            GaugeType = gaugeType ?? readConfiguredGaugeType();
        }

        /// <summary>The BMS mode whose gauge rules this processor is using.</summary>
        public BmsPlayMode BmsMode { get; private set; } = BmsPlayMode.LR2;

        public override void ApplyEzGameplayEnvironment()
            => ApplyBmsMode(readConfiguredMode());

        /// <summary>
        /// Mania health mode does not select the BMS gauge. The BMS mode and BMS gauge settings do.
        /// </summary>
        public override void ApplyHealthMode(EzEnumHealthMode healthMode)
            => ApplyBmsMode(readConfiguredMode());

        public void ApplyBmsMode(BmsPlayMode mode)
        {
            if (!Enum.IsDefined(mode))
                mode = BmsPlayMode.LR2;

            BmsMode = mode;

            if (!gaugeTypeExplicitlySelected)
                GaugeType = readConfiguredGaugeType();

            HasGaugeFailed = false;
            Health.Value = initialHealth();
        }

        private static BmsPlayMode readConfiguredMode()
        {
            var mode = BmsPlayModeState.Current;
            return Enum.IsDefined(mode) ? mode : BmsPlayMode.LR2;
        }

        private static BmsGaugeType readConfiguredGaugeType()
            => BmsGaugeSelectionState.Current.ToGaugeType();

        private double initialHealth()
        {
            if (BmsMode == BmsPlayMode.IIDX)
                return BmsIidxGaugeRules.GetInitialHealth(toIidxGauge(GaugeType));

            return BmsGaugeRules.GetInitialHealth(GaugeType);
        }

        public override void ApplyBeatmap(IBeatmap beatmap)
        {
            switch (beatmap)
            {
                case BMSBeatmap bmsBeatmap:
                    totalNotes = bmsBeatmap.HitObjects.OfType<BMSHitObject>().Count();
                    total = BmsGaugeRules.ResolveTotal(bmsBeatmap.Total, bmsBeatmap.HasExplicitTotal, totalNotes);
                    break;

                case BmsManiaBeatmap maniaBeatmap:
                    totalNotes = maniaBeatmap.TotalNotes;
                    total = BmsGaugeRules.ResolveTotal(maniaBeatmap.Total, maniaBeatmap.HasExplicitTotal, totalNotes);
                    break;

                default:
                    totalNotes = beatmap.BeatmapInfo.TotalObjectCount > 0 ? beatmap.BeatmapInfo.TotalObjectCount : beatmap.HitObjects.Count;
                    total = BmsGaugeRules.ResolveTotal(100, false, totalNotes);
                    break;
            }

            base.ApplyBeatmap(beatmap);
            Health.Value = initialHealth();
            HasGaugeFailed = false;
        }

        /// <summary>
        /// Applies LR2-style mine note damage (0..100 gauge percentage points) to the current gauge.
        /// </summary>
        public void ApplyMineDamage(double damage)
        {
            if (damage <= 0)
                return;

            if (IsSurvivalGauge && (HasGaugeFailed || Health.Value <= 0))
                return;

            double next = Health.Value - damage / 100.0;

            if (!IsSurvivalGauge)
            {
                Health.Value = Math.Max(BmsGaugeRules.MINIMUM_HEALTH, next);
                return;
            }

            if (next <= 0 || next < DeathThreshold)
            {
                Health.Value = 0;
                HasGaugeFailed = true;
                TriggerFailure();
                return;
            }

            Health.Value = next;
        }

        /// <summary>
        /// Applies an HCN body gauge tick without emitting a note judgement or changing combo / EX score.
        /// The default gauge rules use 0.5x GREAT (recovery) or 0.5x BAD (damage); the arcade gauge rules use PGREAT (recovery) or missed POOR (damage).
        /// </summary>
        public void ApplyHcnBodyTick(bool isRecovery)
        {
            if (IsSurvivalGauge && (HasGaugeFailed || Health.Value <= 0))
                return;

            BmsGaugeUpdateResult update = BmsMode == BmsPlayMode.IIDX
                ? BmsIidxGaugeRules.ApplyJudgement(toIidxGauge(GaugeType), isRecovery ? HitResult.Perfect : HitResult.Miss, Health.Value, totalNotes)
                : BmsGaugeRules.ApplyJudgement(GaugeType, isRecovery ? HitResult.Great : HitResult.Meh, Health.Value, total, totalNotes, rate: 0.5);

            Health.Value = update.Health;

            if (update.Failed)
            {
                HasGaugeFailed = true;
                TriggerFailure();
            }
        }

        protected override double GetHealthIncreaseFor(JudgementResult result)
        {
            BmsGaugeUpdateResult update = BmsMode == BmsPlayMode.IIDX
                ? BmsIidxGaugeRules.ApplyJudgement(toIidxGauge(GaugeType), result.Type, Health.Value, totalNotes)
                : BmsGaugeRules.ApplyJudgement(GaugeType, result.Type, Health.Value, total, totalNotes);

            if (update.Failed)
                HasGaugeFailed = true;

            return update.Health - Health.Value;
        }

        protected override bool CheckDefaultFailCondition(JudgementResult result)
            => IsSurvivalGauge && (HasGaugeFailed || Health.Value <= 0);

        private static IidxGaugeType toIidxGauge(BmsGaugeType gauge)
            => gauge switch
            {
                BmsGaugeType.LightAssistEasy or BmsGaugeType.Assist => IidxGaugeType.AssistEasy,
                BmsGaugeType.Easy => IidxGaugeType.Easy,
                BmsGaugeType.Hard or BmsGaugeType.PHard => IidxGaugeType.Hard,
                BmsGaugeType.ExHard or BmsGaugeType.PExHard => IidxGaugeType.ExHard,
                BmsGaugeType.FullCombo => IidxGaugeType.Hazard,
                BmsGaugeType.Class or BmsGaugeType.ExClass => IidxGaugeType.Hard,
                BmsGaugeType.ExHardClass => IidxGaugeType.ExHard,
                _ => IidxGaugeType.Normal,
            };

        protected override void Reset(bool storeResults)
        {
            base.Reset(storeResults);
            HasGaugeFailed = false;
            Health.Value = initialHealth();
        }
    }
}
