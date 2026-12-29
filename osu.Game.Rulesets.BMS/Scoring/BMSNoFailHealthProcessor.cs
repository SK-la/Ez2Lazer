// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Beatmaps;
using BmsChartMode = osu.Game.Rulesets.BMS.Beatmaps.BmsMode;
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
    /// LR2 groove gauges use chart-mode-specific tables for initial health, recovery, damage,
    /// minimum health, clear border, and survival failure. IIDX mode uses its own gauge rules.
    /// </para>
    /// </remarks>
    public partial class BMSNoFailHealthProcessor : HealthProcessor
    {
        private double total = 100;
        private int totalNotes;
        private int totalColumns = 8;
        private BmsChartMode chartMode = BmsChartMode.SP;

        private readonly bool gaugeTypeExplicitlySelected;

        public BmsGaugeType GaugeType { get; private set; }

        /// <summary>
        /// Whether a survival gauge has reached zero and become unable to recover.
        /// </summary>
        public bool HasGaugeFailed { get; private set; }

        public bool IsSurvivalGauge => BmsMode == BmsPlayMode.IIDX
            ? BmsIidxGaugeRules.IsSurvivalGauge(toIidxGauge(GaugeType))
            : BmsGaugeRules.IsSurvivalGauge(GaugeType);

        public bool IsCleared => BmsMode == BmsPlayMode.IIDX
            ? BmsIidxGaugeRules.IsCleared(toIidxGauge(GaugeType), Health.Value, failed: HasGaugeFailed || HasFailed)
            : BmsGaugeRules.IsCleared(GaugeType, Health.Value, failed: HasGaugeFailed || HasFailed, chartMode, totalColumns);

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

            return BmsGaugeRules.GetInitialHealth(GaugeType, chartMode, totalColumns);
        }

        public override void ApplyBeatmap(IBeatmap beatmap)
        {
            switch (beatmap)
            {
                case BMSBeatmap bmsBeatmap:
                    chartMode = bmsBeatmap.Mode;
                    totalColumns = bmsBeatmap.TotalColumns;
                    totalNotes = bmsBeatmap.HitObjects.OfType<BMSHitObject>().Count();
                    total = BmsGaugeRules.ResolveTotal(bmsBeatmap.Total, bmsBeatmap.HasExplicitTotal, totalNotes);
                    break;

                case BmsManiaBeatmap maniaBeatmap:
                    chartMode = maniaBeatmap.Mode;
                    totalColumns = maniaBeatmap.TotalColumns;
                    totalNotes = maniaBeatmap.TotalNotes;
                    total = BmsGaugeRules.ResolveTotal(maniaBeatmap.Total, maniaBeatmap.HasExplicitTotal, totalNotes);
                    break;

                default:
                    chartMode = BmsChartMode.SP;
                    totalColumns = 8;
                    totalNotes = beatmap.BeatmapInfo.TotalObjectCount > 0 ? beatmap.BeatmapInfo.TotalObjectCount : beatmap.HitObjects.Count;
                    total = BmsGaugeRules.ResolveTotal(100, false, totalNotes);
                    break;
            }

            base.ApplyBeatmap(beatmap);
            Health.Value = initialHealth();
            HasGaugeFailed = false;
        }

        protected override double GetHealthIncreaseFor(JudgementResult result)
        {
            BmsGaugeUpdateResult update = BmsMode == BmsPlayMode.IIDX
                ? BmsIidxGaugeRules.ApplyJudgement(toIidxGauge(GaugeType), result.Type, Health.Value, totalNotes)
                : BmsGaugeRules.ApplyJudgement(GaugeType, result.Type, Health.Value, total, totalNotes, chartMode, totalColumns);

            if (update.Failed)
                HasGaugeFailed = true;

            return update.Health - Health.Value;
        }

        protected override bool CheckDefaultFailCondition(JudgementResult result)
            => IsSurvivalGauge && (HasGaugeFailed || Health.Value <= 0);

        private static IidxGaugeType toIidxGauge(BmsGaugeType gauge)
            => gauge switch
            {
                BmsGaugeType.LightAssistEasy or BmsGaugeType.Assist => IidxGaugeType.Easy,
                BmsGaugeType.Easy => IidxGaugeType.Easy,
                BmsGaugeType.Hard or BmsGaugeType.PHard => IidxGaugeType.Hard,
                BmsGaugeType.ExHard or BmsGaugeType.PExHard => IidxGaugeType.ExHard,
                BmsGaugeType.FullCombo or BmsGaugeType.Class or BmsGaugeType.ExClass => IidxGaugeType.Hard,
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
