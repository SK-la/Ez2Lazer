// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// LR2 gauge slots covered by the calculation rules. Besides the four ordinary slots,
    /// the three course slots are reserved for future course/DAN support.
    /// </summary>
    internal enum Lr2GaugeType
    {
        Easy,
        Normal,
        Hard,
        ExHard,
        Class,
        ExClass,
        ExHardClass,
    }

    /// <summary>
    /// Result of applying one judgement to a gauge. Health is normalised to 0..1.
    /// </summary>
    internal readonly record struct BmsGaugeUpdateResult(double Health, bool Failed);

    internal static class BmsGaugeRules
    {
        public const double INITIAL_HEALTH = 0.2;
        public const double MINIMUM_HEALTH = 0.02;
        public const double CLEAR_BORDER = 0.8;

        public const double MAXIMUM_HEALTH = 1;
        public const double SURVIVAL_INITIAL_HEALTH = 1;
        public const double DEATH_THRESHOLD = 0.02;
        public const double HARD_LOW_HEALTH_THRESHOLD = 0.32;
        public const double HARD_LOW_HEALTH_DAMAGE_MULTIPLIER = 0.6;

        public static double ResolveTotal(double total, bool hasExplicitTotal, int totalNotes)
        {
            if (hasExplicitTotal && total > 0)
                return total;

            int notes = Math.Max(0, totalNotes);
            return 160 + (notes + Math.Min(Math.Max(notes - 400, 0), 200)) * 0.16;
        }

        public static bool IsSurvivalGauge(Lr2GaugeType gauge)
            => gauge is not (Lr2GaugeType.Easy or Lr2GaugeType.Normal);

        public static double GetInitialHealth(Lr2GaugeType gauge)
            => IsSurvivalGauge(gauge) ? SURVIVAL_INITIAL_HEALTH : INITIAL_HEALTH;

        public static double GetMinimumHealth(Lr2GaugeType gauge)
            => IsSurvivalGauge(gauge) ? 0 : MINIMUM_HEALTH;

        public static double GetDeathThreshold(Lr2GaugeType gauge)
            => IsSurvivalGauge(gauge) ? DEATH_THRESHOLD : 0;

        public static double GetClearBorder(Lr2GaugeType gauge)
            => IsSurvivalGauge(gauge) ? 0 : CLEAR_BORDER;

        public static bool IsCleared(Lr2GaugeType gauge, double health, bool failed)
            => IsSurvivalGauge(gauge) ? !failed && health > 0 : health > 0 && health >= CLEAR_BORDER;

        /// <summary>
        /// LR2 <c>MODIFY_DAMAGE</c> multiplier for negative gauge changes:
        /// <c>max(fix1, fix2)</c>.
        /// </summary>
        public static double GetDamageMultiplier(double total, int totalNotes)
        {
            double fix1 = 10.0 / Math.Clamp((int)Math.Floor(total / 16.0) - 5, 1, 10);

            int notes = Math.Max(0, totalNotes);
            double fix2 = notes switch
            {
                <= 20 => 10,
                <= 29 => 8 + 0.2 * (30 - notes),
                <= 59 => 5 + 0.2 * (60 - notes) / 3,
                <= 124 => 4 + (125 - notes) / 65.0,
                <= 249 => 3 + 0.008 * (250 - notes),
                <= 499 => 2 + 0.004 * (500 - notes),
                <= 999 => 1 + 0.002 * (1000 - notes),
                _ => 1,
            };

            return Math.Max(fix1, fix2);
        }

        private static double getGutsMultiplier(Lr2GaugeType gauge, double currentHealth)
        {
            bool hasGuts = gauge is Lr2GaugeType.Hard or Lr2GaugeType.Class or Lr2GaugeType.ExClass;
            return hasGuts && currentHealth < HARD_LOW_HEALTH_THRESHOLD ? HARD_LOW_HEALTH_DAMAGE_MULTIPLIER : 1;
        }

        private static double getBaseHealthChangePercent(Lr2GaugeType gauge, HitResult result) => gauge switch
        {
            Lr2GaugeType.Easy => result switch
            {
                HitResult.Perfect => 1.2,
                HitResult.Great => 1.2,
                HitResult.Good => 0.6,
                HitResult.Meh => -3.2,
                HitResult.Miss => -4.8,
                HitResult.Poor => -1.6,
                _ => 0,
            },
            Lr2GaugeType.Normal => result switch
            {
                HitResult.Perfect => 1.0,
                HitResult.Great => 1.0,
                HitResult.Good => 0.5,
                HitResult.Meh => -4.0,
                HitResult.Miss => -6.0,
                HitResult.Poor => -2.0,
                _ => 0,
            },
            Lr2GaugeType.Hard => result switch
            {
                HitResult.Perfect => 0.1,
                HitResult.Great => 0.1,
                HitResult.Good => 0.05,
                HitResult.Meh => -6,
                HitResult.Miss => -10,
                HitResult.Poor => -2,
                _ => 0,
            },
            Lr2GaugeType.ExHard => result switch
            {
                HitResult.Perfect => 0.1,
                HitResult.Great => 0.1,
                HitResult.Good => 0.05,
                HitResult.Meh => -12,
                HitResult.Miss => -20,
                HitResult.Poor => -2,
                _ => 0,
            },
            Lr2GaugeType.Class => result switch
            {
                HitResult.Perfect => 0.10,
                HitResult.Great => 0.10,
                HitResult.Good => 0.05,
                HitResult.Meh => -2,
                HitResult.Miss => -3,
                HitResult.Poor => -2,
                _ => 0,
            },
            Lr2GaugeType.ExClass => result switch
            {
                HitResult.Perfect => 0.10,
                HitResult.Great => 0.10,
                HitResult.Good => 0.05,
                HitResult.Meh => -6,
                HitResult.Miss => -10,
                HitResult.Poor => -2,
                _ => 0,
            },
            Lr2GaugeType.ExHardClass => result switch
            {
                HitResult.Perfect => 0.10,
                HitResult.Great => 0.10,
                HitResult.Good => 0.05,
                HitResult.Meh => -12,
                HitResult.Miss => -20,
                HitResult.Poor => -2,
                _ => 0,
            },
            _ => 0,
        };

        private static double getHealthChangePercent(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
        {
            double increase = getBaseHealthChangePercent(gauge, result);

            if (increase > 0)
            {
                // TOTAL modifies positive recovery only, for the Easy / Normal gauges.
                if (gauge is Lr2GaugeType.Easy or Lr2GaugeType.Normal && totalNotes > 0)
                    increase *= total / totalNotes;
            }
            else if (increase < 0)
            {
                // MODIFY_DAMAGE modifies negative damage only, for Hard / Ex-Hard.
                if (gauge is Lr2GaugeType.Hard or Lr2GaugeType.ExHard)
                    increase *= GetDamageMultiplier(total, totalNotes);

                // Guts applies to negative changes only, for Hard / Class / ExClass.
                increase *= getGutsMultiplier(gauge, currentHealth);
            }

            return increase;
        }

        /// <summary>
        /// Applies one judgement to an LR2 gauge and returns the resulting health and failure state.
        /// </summary>
        /// <remarks>
        /// Easy / Normal clamp to <c>[0.02, 1.0]</c> and never fail. Hard, Ex-Hard and course gauges
        /// use <c>[0.0, 1.0]</c> with a death threshold of <c>0.02</c>: a positive value below 2%
        /// is zeroed, and a gauge at zero cannot recover.
        /// </remarks>
        public static BmsGaugeUpdateResult ApplyJudgement(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
        {
            double increase = getHealthChangePercent(gauge, result, currentHealth, total, totalNotes) / 100.0;

            if (IsSurvivalGauge(gauge))
            {
                double next;

                if (currentHealth <= 0)
                    next = 0;
                else
                {
                    next = Math.Min(currentHealth + increase, MAXIMUM_HEALTH);

                    if (next < DEATH_THRESHOLD)
                        next = 0;
                }

                return new BmsGaugeUpdateResult(next, next <= 0);
            }

            double normalised = Math.Clamp(currentHealth + increase, MINIMUM_HEALTH, MAXIMUM_HEALTH);
            return new BmsGaugeUpdateResult(normalised, false);
        }

        /// <summary>
        /// Returns the final normalised health change after clamping / death handling.
        /// This is not the raw per-judgement delta; use <see cref="GetRawHealthChange"/> for that.
        /// </summary>
        public static double GetHealthIncrease(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
        {
            BmsGaugeUpdateResult update = ApplyJudgement(gauge, result, currentHealth, total, totalNotes);
            return update.Health - currentHealth;
        }

        /// <summary>
        /// Returns the signed per-judgement health delta before applying health bounds, death
        /// handling, or the zero-health recovery lock. The value is normalised to 0..1 units.
        /// </summary>
        public static double GetRawHealthChange(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
            => getHealthChangePercent(gauge, result, currentHealth, total, totalNotes) / 100.0;

        /// <summary>
        /// Legacy entry point kept for the health processor. Routes the ordinary slots to the
        /// full LR2 calculation; unknown slots keep the previous Normal fallback.
        /// </summary>
        public static double GetHealthIncrease(BmsGaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
        {
            return GetHealthIncrease(toLr2Gauge(gauge), result, currentHealth, total, totalNotes);
        }

        public static double GetInitialHealth(BmsGaugeType gauge)
            => GetInitialHealth(toLr2Gauge(gauge));

        public static double GetMinimumHealth(BmsGaugeType gauge)
            => GetMinimumHealth(toLr2Gauge(gauge));

        public static bool IsSurvivalGauge(BmsGaugeType gauge)
            => IsSurvivalGauge(toLr2Gauge(gauge));

        public static BmsGaugeUpdateResult ApplyJudgement(BmsGaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
            => ApplyJudgement(toLr2Gauge(gauge), result, currentHealth, total, totalNotes);

        public static bool IsCleared(BmsGaugeType gauge, double health, bool failed = false)
            => IsCleared(toLr2Gauge(gauge), health, failed);

        public static bool IsCleared(double health) => health > 0 && health >= CLEAR_BORDER;

        private static Lr2GaugeType toLr2Gauge(BmsGaugeType gauge)
            => gauge switch
            {
                BmsGaugeType.Easy => Lr2GaugeType.Easy,
                BmsGaugeType.Hard or BmsGaugeType.PHard => Lr2GaugeType.Hard,
                BmsGaugeType.ExHard or BmsGaugeType.PExHard => Lr2GaugeType.ExHard,
                _ => Lr2GaugeType.Normal,
            };
    }
}

