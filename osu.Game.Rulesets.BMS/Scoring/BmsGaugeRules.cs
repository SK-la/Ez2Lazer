// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// LR2 gauge slots covered by the calculation rules.
    /// </summary>
    internal enum Lr2GaugeType
    {
        AssistEasy,
        Easy,
        Normal,
        Hard,
        ExHard,
        Hazard,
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

        private readonly record struct GutsThreshold(double Value, double Multiplier);

        private static readonly GutsThreshold[] low_health_guts =
        {
            new GutsThreshold(32, 0.6),
        };

        private readonly record struct GaugeTable(
            double Perfect,
            double Great,
            double Good,
            double Bad,
            double Poor,
            double Miss,
            double Minimum = 0,
            double Maximum = 100,
            double Initial = 100,
            double Border = 0,
            double Death = 0,
            bool UsesTotal = false,
            bool ModifiesDamage = false,
            GutsThreshold[]? Guts = null);

        // Slot order follows LR2 PG, GR, GD, BD, PR, MS.
        private static readonly GaugeTable[] lr2_tables =
        {
            new GaugeTable(1.2, 1.2, 0.6, -3.2, -4.8, -1.6, Minimum: 2, Initial: 20, Border: 60, UsesTotal: true),
            new GaugeTable(1.2, 1.2, 0.6, -3.2, -4.8, -1.6, Minimum: 2, Initial: 20, Border: 80, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -4, -6, -2, Minimum: 2, Initial: 20, Border: 80, UsesTotal: true),
            new GaugeTable(0.1, 0.1, 0.05, -6, -10, -2, Death: 2, ModifiesDamage: true, Guts: low_health_guts),
            new GaugeTable(0.1, 0.1, 0.05, -12, -20, -2, Death: 2, ModifiesDamage: true),
            new GaugeTable(0.15, 0.06, 0, -100, -100, -10, Death: 2),
            new GaugeTable(0.10, 0.10, 0.05, -2, -3, -2, Death: 2, Guts: low_health_guts),
            new GaugeTable(0.10, 0.10, 0.05, -6, -10, -2, Death: 2, Guts: low_health_guts),
            new GaugeTable(0.10, 0.10, 0.05, -12, -20, -2, Death: 2),
        };

        public static double ResolveTotal(double total, bool hasExplicitTotal, int totalNotes)
        {
            if (hasExplicitTotal && total > 0)
                return total;

            int notes = Math.Max(0, totalNotes);
            return 160 + (notes + Math.Min(Math.Max(notes - 400, 0), 200)) * 0.16;
        }

        public static bool IsSurvivalGauge(Lr2GaugeType gauge)
            => gauge is not (Lr2GaugeType.AssistEasy or Lr2GaugeType.Easy or Lr2GaugeType.Normal);

        public static double GetInitialHealth(Lr2GaugeType gauge)
        {
            GaugeTable table = getTable(gauge);
            return table.Initial / table.Maximum;
        }

        public static double GetMinimumHealth(Lr2GaugeType gauge)
        {
            GaugeTable table = getTable(gauge);
            return table.Minimum / table.Maximum;
        }

        public static double GetDeathThreshold(Lr2GaugeType gauge)
        {
            if (!IsSurvivalGauge(gauge))
                return 0;

            GaugeTable table = getTable(gauge);
            return table.Death / table.Maximum;
        }

        public static double GetClearBorder(Lr2GaugeType gauge)
        {
            GaugeTable table = getTable(gauge);
            return table.Border / table.Maximum;
        }

        public static bool IsCleared(Lr2GaugeType gauge, double health, bool failed)
            => IsSurvivalGauge(gauge) ? !failed && health > 0 : health > 0 && health >= GetClearBorder(gauge);

        /// <summary>
        /// LR2 <c>MODIFY_DAMAGE</c> multiplier for negative gauge changes, calculated as <c>max(fix1, fix2)</c>.
        /// </summary>
        public static double GetDamageMultiplier(double total, int totalNotes)
        {
            double fix1 = 10.0 / Math.Clamp(Math.Floor(total / 16.0) - 5, 1, 10);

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

        private static GaugeTable getTable(Lr2GaugeType gauge) => lr2_tables[(int)gauge];

        private static double getBaseHealthChangePercent(GaugeTable table, HitResult result) => result switch
        {
            HitResult.Perfect => table.Perfect,
            HitResult.Great => table.Great,
            HitResult.Good => table.Good,
            HitResult.Meh => table.Bad,
            HitResult.Poor => table.Poor,
            HitResult.Miss => table.Miss,
            _ => 0,
        };

        private static double getGutsMultiplier(GaugeTable table, double currentHealth)
        {
            if (table.Guts == null)
                return 1;

            double currentValue = currentHealth * table.Maximum;

            foreach (GutsThreshold threshold in table.Guts)
            {
                if (currentValue < threshold.Value)
                    return threshold.Multiplier;
            }

            return 1;
        }

        private static double getHealthChangeUnits(GaugeTable table, HitResult result, double currentHealth, double total, int totalNotes)
        {
            double increase = getBaseHealthChangePercent(table, result);

            if (increase > 0 && table.UsesTotal && totalNotes > 0)
                increase *= total / totalNotes;
            else if (increase < 0)
            {
                if (table.ModifiesDamage)
                    increase *= GetDamageMultiplier(total, totalNotes);

                increase *= getGutsMultiplier(table, currentHealth);
            }

            return increase;
        }

        /// <summary>
        /// Applies one judgement to an LR2 gauge and returns the resulting health and failure state.
        /// </summary>
        /// <remarks>
        /// Groove gauges clamp to their table minimum. Survival gauges follow their table death threshold and a zero gauge cannot recover.
        /// </remarks>
        public static BmsGaugeUpdateResult ApplyJudgement(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, double rate = 1)
        {
            GaugeTable table = getTable(gauge);
            double increase = getHealthChangeUnits(table, result, currentHealth, total, totalNotes) * rate / table.Maximum;

            if (IsSurvivalGauge(gauge))
            {
                double next = currentHealth <= 0 ? 0 : Math.Clamp(currentHealth + increase, table.Minimum / table.Maximum, MAXIMUM_HEALTH);

                if (next < table.Death / table.Maximum)
                    next = 0;

                return new BmsGaugeUpdateResult(next, next <= 0);
            }

            double normalised = Math.Clamp(currentHealth + increase, table.Minimum / table.Maximum, MAXIMUM_HEALTH);
            return new BmsGaugeUpdateResult(normalised, false);
        }

        /// <summary>
        /// Returns the final normalised health change after clamping and death handling.
        /// This is not the raw per-judgement delta; use <see cref="GetRawHealthChange"/> for that.
        /// </summary>
        public static double GetHealthIncrease(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
        {
            BmsGaugeUpdateResult update = ApplyJudgement(gauge, result, currentHealth, total, totalNotes);
            return update.Health - currentHealth;
        }

        /// <summary>
        /// Returns the signed per-judgement health delta before applying health bounds, death handling, or the zero-health recovery lock.
        /// The value is normalised to 0..1 units.
        /// </summary>
        public static double GetRawHealthChange(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
        {
            GaugeTable table = getTable(gauge);
            return getHealthChangeUnits(table, result, currentHealth, total, totalNotes) / table.Maximum;
        }

        public static double GetHealthIncrease(BmsGaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
            => GetHealthIncrease(toLr2Gauge(gauge), result, currentHealth, total, totalNotes);

        public static double GetInitialHealth(BmsGaugeType gauge) => GetInitialHealth(toLr2Gauge(gauge));

        public static double GetMinimumHealth(BmsGaugeType gauge) => GetMinimumHealth(toLr2Gauge(gauge));

        public static double GetDeathThreshold(BmsGaugeType gauge) => GetDeathThreshold(toLr2Gauge(gauge));

        public static bool IsSurvivalGauge(BmsGaugeType gauge)
            => IsSurvivalGauge(toLr2Gauge(gauge));

        public static BmsGaugeUpdateResult ApplyJudgement(BmsGaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, double rate = 1)
            => ApplyJudgement(toLr2Gauge(gauge), result, currentHealth, total, totalNotes, rate);

        public static bool IsCleared(BmsGaugeType gauge, double health, bool failed = false)
            => IsCleared(toLr2Gauge(gauge), health, failed);

        public static bool IsCleared(double health) => health > 0 && health >= CLEAR_BORDER;

        private static Lr2GaugeType toLr2Gauge(BmsGaugeType gauge)
            => gauge switch
            {
                BmsGaugeType.LightAssistEasy => Lr2GaugeType.AssistEasy,
                BmsGaugeType.Easy => Lr2GaugeType.Easy,
                BmsGaugeType.Normal => Lr2GaugeType.Normal,
                BmsGaugeType.Hard => Lr2GaugeType.Hard,
                BmsGaugeType.ExHard => Lr2GaugeType.ExHard,
                BmsGaugeType.FullCombo => Lr2GaugeType.Hazard,
                BmsGaugeType.Class => Lr2GaugeType.Class,
                BmsGaugeType.ExClass => Lr2GaugeType.ExClass,
                BmsGaugeType.ExHardClass => Lr2GaugeType.ExHardClass,
                BmsGaugeType.PNormal or BmsGaugeType.PHard or BmsGaugeType.PExHard => throw new ArgumentOutOfRangeException(nameof(gauge), gauge, "Beatoraja P gauges do not use LR2 gauge rules."),
                _ => Lr2GaugeType.Normal,
            };
    }
}
