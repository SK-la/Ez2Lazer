// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.Scoring
{
    public partial class ManiaHealthProcessor : LegacyDrainingHealthProcessor
    {
        /// <summary>
        /// 本局冻结算式下的血量模式。未注入（无头 / 非 gameplay 路径）时按 <see cref="EzEnumHealthMode.Lazer"/> 处理。
        /// </summary>
        /// <remarks>
        /// 实例状态而非 static：同一进程内回放、录像、多规则集（BMS 复用 Mania 的 Drawable）会并存多个处理器，
        /// static 会让后建的那个（甚至根本没建 Mania 处理器的 BMS 局）读到上一局的遗留值。
        /// </remarks>
        public EzEnumHealthMode ActiveHealthMode { get; private set; } = EzEnumHealthMode.Lazer;

        private int row = HealthModeHelper.GetRow(EzEnumHealthMode.Lazer);

        public ManiaHealthProcessor(double drainStartTime)
            : base(drainStartTime)
        {
        }

        /// <summary>
        /// 进局前读一次全局血量模式，之后局内行为一律读本实例的冻结值。
        /// </summary>
        public override void ApplyEzGameplayEnvironment()
        {
            SetActiveHealthMode(GlobalConfigStore.EzConfig.Get<EzEnumHealthMode>(Ez2Setting.ManiaHealthMode));
        }

        /// <summary>
        /// 注入血量档。无头路径（成绩图表用同一份 replay 推演血量）直接调用，不读全局配置。
        /// </summary>
        /// <remarks>必须在 <see cref="JudgementProcessor.ApplyBeatmap"/> 之前调用。</remarks>
        internal void SetActiveHealthMode(EzEnumHealthMode healthMode)
        {
            ActiveHealthMode = healthMode;
            row = HealthModeHelper.GetRow(healthMode);
        }

        protected override double ComputeDrainRate()
        {
            // Base call is run only to compute HP recovery (namely, `HpMultiplierNormal`).
            // This closely mirrors (broken) behaviour of stable and as such is preserved unchanged.
            // 只有Lazer模式下，会调用此方法。从基类中计算HP作用。非Lazer模式禁止使用，否则会出现无限计算。
            if (ActiveHealthMode == EzEnumHealthMode.Lazer)
                base.ComputeDrainRate();

            return 0;
        }

        protected override IEnumerable<HitObject> EnumerateTopLevelHitObjects() => Beatmap.HitObjects;

        protected override IEnumerable<HitObject> EnumerateNestedHitObjects(HitObject hitObject) => hitObject.NestedHitObjects;

        // 特别强调：血量机制异常时会导致无法进入Gameplay，无限加载。
        protected override double GetHealthIncreaseFor(HitObject hitObject, HitResult result)
        {
            if (hitObject is ManiaModBombDrop.BombNote bomb)
            {
                if (result is HitResult.None or HitResult.Miss)
                    return 0;

                double damage = Health.Value > ManiaModBombDrop.HEALTH_ZONE_THRESHOLD
                    ? bomb.HighZoneDamage
                    : bomb.LowZoneDamage;
                double maximumDamage = Health.Value > ManiaModBombDrop.HEALTH_ZONE_THRESHOLD
                    ? (1 - ManiaModBombDrop.HEALTH_ZONE_THRESHOLD) * 0.5
                    : ManiaModBombDrop.HEALTH_ZONE_THRESHOLD * 0.5;

                return -Math.Clamp(damage, 0, maximumDamage);
            }

            double increase = 0;

            if (ActiveHealthMode == EzEnumHealthMode.Lazer)
            {
                switch (result)
                {
                    case HitResult.Miss:
                        switch (hitObject)
                        {
                            case HeadNote:
                            case TailNote:
                                return -(Beatmap.Difficulty.DrainRate + 1) * 0.00375;

                            default:
                                return -(Beatmap.Difficulty.DrainRate + 1) * 0.0075;
                        }

                    case HitResult.Meh:
                        return -(Beatmap.Difficulty.DrainRate + 1) * 0.0016;

                    case HitResult.Ok:
                        return 0;

                    case HitResult.Good:
                        increase = 0.004 - Beatmap.Difficulty.DrainRate * 0.0004;
                        break;

                    case HitResult.Great:
                        increase = 0.005 - Beatmap.Difficulty.DrainRate * 0.0005;
                        break;

                    case HitResult.Perfect:
                        increase = 0.0055 - Beatmap.Difficulty.DrainRate * 0.0005;
                        break;
                }

                return HpMultiplierNormal * increase;
            }

            if (ActiveHealthMode == EzEnumHealthMode.O2JamHard || ActiveHealthMode == EzEnumHealthMode.O2JamEasy || ActiveHealthMode == EzEnumHealthMode.O2JamNormal)
            {
                switch (hitObject)
                {
                    case HoldNoteBody:
                        return 0;
                }
            }

            switch (result)
            {
                case HitResult.Poor:
                    increase = HealthModeHelper.HEALTH_MODE_MAP[row, 6];
                    break;

                case HitResult.Miss:
                    increase = HealthModeHelper.HEALTH_MODE_MAP[row, 5];
                    break;

                case HitResult.Meh:
                    increase = HealthModeHelper.HEALTH_MODE_MAP[row, 4];
                    break;

                case HitResult.Ok:
                    increase = HealthModeHelper.HEALTH_MODE_MAP[row, 3];
                    break;

                case HitResult.Good:
                    increase = HealthModeHelper.HEALTH_MODE_MAP[row, 2];
                    break;

                case HitResult.Great:
                    increase = HealthModeHelper.HEALTH_MODE_MAP[row, 1];
                    break;

                case HitResult.Perfect:
                    increase = HealthModeHelper.HEALTH_MODE_MAP[row, 0];
                    break;
            }

            // 低血量时的特殊扣血处理
            if (increase < 0 && Health.Value <= 0.5)
            {
                if (ActiveHealthMode == EzEnumHealthMode.IIDX_HD)
                {
                    // IIDX模式：血量≤30%时扣血减半
                    if (Health.Value <= 0.3)
                    {
                        increase *= 0.5;
                    }
                }
                else if (ActiveHealthMode == EzEnumHealthMode.LR2_HD)
                {
                    // LR2 Hard模式：血量≤30%时扣血×0.6（60%折扣）
                    if (Health.Value <= 0.3)
                    {
                        increase *= 0.6;
                    }
                }
                else if (ActiveHealthMode == EzEnumHealthMode.Raja_HD)
                {
                    // raja Hard模式：50%-30%之间线性插值递减
                    if (Health.Value <= 0.3)
                    {
                        // ≤30%：使用最低扣血（60%折扣）
                        increase *= 0.6;
                    }
                    else if (Health.Value < 0.5)
                    {
                        // 30%-50%之间：线性插值
                        // t = (health - 0.3) / (0.5 - 0.3)，范围从0到1
                        double t = (Health.Value - 0.3) / (0.5 - 0.3);

                        // 折扣系数从0.6（30%时）线性增加到1.0（50%时）
                        double discount = 0.6 + t * 0.4;
                        increase *= discount;
                    }
                }
            }

            // 约束血量变化幅度
            double scaled = Math.Clamp(increase, -0.2, 0.2);

            const double epsilon = 1e-6;

            if (Math.Abs(scaled) < epsilon)
            {
                scaled = 0;
            }
            else
            {
                // #if DEBUG
                // Logger.Log($"ManiaHealthProcessor: raw health change {scaled} for mode {mode}");
                // #endif
            }

            return scaled;
        }
    }
}
