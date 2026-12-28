// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// BMS health processor that never fails by default and has no passive drain.
    /// Health changes only come from judgement results.
    /// </summary>
    /// <remarks>
    /// <para>
    /// End-user behaviour matches <see cref="osu.Game.Rulesets.Mods.ModNoFail"/> for failure:
    /// <see cref="HealthProcessor.Health"/> follows the selected BMS gauge. Easy and Normal have
    /// a 2% minimum, while Hard can reach zero. The run is never aborted for an empty-gauge
    /// condition. Play continues to the end of the chart and the score is settled normally.
    /// </para>
    /// <para>
    /// Layer 1: returning <c>false</c> from <see cref="CheckDefaultFailCondition"/> prevents
    /// the default "health at or below minimum" path from calling
    /// <see cref="HealthProcessor.TriggerFailure"/>.
    /// </para>
    /// <para>
    /// Layer 2: <c>BmsPlayer.CheckModsAllowFailure</c> returns <c>false</c>, same idea as
    /// <c>ModNoFail.PerformFail()</c>, so the <see cref="HealthProcessor.Failed"/> handler never
    /// permits <see cref="HealthProcessor.HasFailed"/> even if a mod registers
    /// <see cref="HealthProcessor.FailConditions"/>.
    /// </para>
    /// </remarks>
    public partial class BMSNoFailHealthProcessor : HealthProcessor
    {
        private double total = 100;
        private int totalNotes;

        private readonly bool gaugeTypeExplicitlySelected;

        public BmsGaugeType GaugeType { get; private set; }

        public bool IsCleared => BmsMode == BmsPlayMode.IIDX
            ? BmsIidxGaugeRules.IsCleared(toIidxGauge(GaugeType), Health.Value, failed: false)
            : BmsGaugeRules.IsCleared(GaugeType, Health.Value);

        public BMSNoFailHealthProcessor(double drainStartTime, BmsGaugeType? gaugeType = null)
        {
            _ = drainStartTime;
            gaugeTypeExplicitlySelected = gaugeType.HasValue;
            GaugeType = gaugeType ?? BmsGaugeType.Normal;
        }

        /// <summary>The BMS mode whose gauge rules this processor is using.</summary>
        public BmsPlayMode BmsMode { get; private set; } = BmsPlayMode.LR2;

        public override void ApplyEzGameplayEnvironment()
            => ApplyBmsMode(readConfiguredMode());

        /// <summary>
        /// Mania health mode does not select the BMS gauge. The combined BMS mode does.
        /// </summary>
        public override void ApplyHealthMode(EzEnumHealthMode healthMode)
            => ApplyBmsMode(readConfiguredMode());

        public void ApplyBmsMode(BmsPlayMode mode)
        {
            if (!Enum.IsDefined(mode))
                mode = BmsPlayMode.LR2;

            BmsMode = mode;

            if (!gaugeTypeExplicitlySelected)
                GaugeType = BmsGaugeType.Normal;

            Health.Value = initialHealth();
        }

        private static BmsPlayMode readConfiguredMode()
        {
            var mode = BmsPlayModeState.Current;
            return Enum.IsDefined(mode) ? mode : BmsPlayMode.LR2;
        }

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
        }

        protected override double GetHealthIncreaseFor(JudgementResult result)
        {
            if (BmsMode == BmsPlayMode.IIDX)
                return BmsIidxGaugeRules.GetHealthIncrease(toIidxGauge(GaugeType), result.Type, Health.Value, totalNotes);

            return BmsGaugeRules.GetHealthIncrease(GaugeType, result.Type, Health.Value, total, totalNotes);
        }

        protected override bool CheckDefaultFailCondition(JudgementResult result) => false;

        private static IidxGaugeType toIidxGauge(BmsGaugeType gauge)
            => gauge switch
            {
                BmsGaugeType.Easy => IidxGaugeType.Easy,
                BmsGaugeType.Hard or BmsGaugeType.PHard => IidxGaugeType.Hard,
                BmsGaugeType.ExHard or BmsGaugeType.PExHard => IidxGaugeType.ExHard,
                _ => IidxGaugeType.Normal,
            };

        protected override void Reset(bool storeResults)
        {
            base.Reset(storeResults);
            Health.Value = initialHealth();
        }
    }
}
