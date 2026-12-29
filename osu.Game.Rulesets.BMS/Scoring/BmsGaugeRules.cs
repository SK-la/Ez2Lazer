// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Beatmaps;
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

    internal enum Lr2GaugeProfile
    {
        FiveKey,
        SevenKey,
        Pms,
        Keyboard24,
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
        public const double DEATH_THRESHOLD = 0;

        private readonly record struct GutsThreshold(double Value, double Multiplier);

        private static readonly GutsThreshold[] hard_guts =
        {
            new GutsThreshold(10, 0.4),
            new GutsThreshold(20, 0.5),
            new GutsThreshold(30, 0.6),
            new GutsThreshold(40, 0.7),
            new GutsThreshold(50, 0.8),
        };

        private static readonly GutsThreshold[] class_guts =
        {
            new GutsThreshold(5, 0.4),
            new GutsThreshold(10, 0.5),
            new GutsThreshold(15, 0.6),
            new GutsThreshold(20, 0.7),
            new GutsThreshold(25, 0.8),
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
            bool UsesLimitIncrement = false,
            bool ModifiesDamage = false,
            GutsThreshold[]? Guts = null);

        // Slot order follows LR2 PG, GR, GD, BD, PR, MS.
        private static readonly GaugeTable[] five_key_tables =
        {
            new GaugeTable(1, 1, 0.5, -1.5, -3, -0.5, Minimum: 2, Initial: 20, Border: 50, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -1.5, -4.5, -1, Minimum: 2, Initial: 20, Border: 75, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -3, -6, -2, Minimum: 2, Initial: 20, Border: 75, UsesTotal: true),
            new GaugeTable(0, 0, 0, -5, -10, -5, UsesLimitIncrement: true),
            new GaugeTable(0, 0, 0, -10, -20, -10, ModifiesDamage: true),
            new GaugeTable(0, 0, 0, -100, -100, -100),
            new GaugeTable(0.01, 0.01, 0, -0.5, -1, -0.5),
            new GaugeTable(0.01, 0.01, 0, -1, -2, -1),
            new GaugeTable(0.01, 0.01, 0, -2.5, -5, -2.5),
        };

        private static readonly GaugeTable[] seven_key_tables =
        {
            new GaugeTable(1, 1, 0.5, -1.5, -3, -0.5, Minimum: 2, Initial: 20, Border: 60, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -1.5, -4.5, -1, Minimum: 2, Initial: 20, Border: 80, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -3, -6, -2, Minimum: 2, Initial: 20, Border: 80, UsesTotal: true),
            new GaugeTable(0.15, 0.12, 0.03, -5, -10, -5, UsesLimitIncrement: true, Guts: hard_guts),
            new GaugeTable(0.15, 0.06, 0, -8, -16, -8, UsesLimitIncrement: true),
            new GaugeTable(0.15, 0.06, 0, -100, -100, -10),
            new GaugeTable(0.15, 0.12, 0.06, -1.5, -3, -1.5, Guts: class_guts),
            new GaugeTable(0.15, 0.12, 0.03, -3, -6, -3, Guts: class_guts),
            new GaugeTable(0.15, 0.06, 0, -5, -10, -5),
        };

        private static readonly GaugeTable[] pms_tables =
        {
            new GaugeTable(1, 1, 0.5, -1, -2, -2, Minimum: 2, Maximum: 120, Initial: 30, Border: 65, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -1, -3, -3, Minimum: 2, Maximum: 120, Initial: 30, Border: 85, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -2, -6, -6, Minimum: 2, Maximum: 120, Initial: 30, Border: 85, UsesTotal: true),
            new GaugeTable(0.15, 0.12, 0.03, -5, -10, -10, UsesLimitIncrement: true, Guts: hard_guts),
            new GaugeTable(0.15, 0.06, 0, -10, -15, -15, UsesLimitIncrement: true),
            new GaugeTable(0.15, 0.06, 0, -100, -100, -100),
            new GaugeTable(0.15, 0.12, 0.06, -1.5, -3, -3, Guts: class_guts),
            new GaugeTable(0.15, 0.12, 0.03, -3, -6, -6, Guts: class_guts),
            new GaugeTable(0.15, 0.06, 0, -5, -10, -10),
        };

        private static readonly GaugeTable[] keyboard24_tables =
        {
            new GaugeTable(1, 1, 0.5, -1, -2, -1, Minimum: 2, Initial: 30, Border: 50, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -1, -3, -1, Minimum: 2, Initial: 20, Border: 70, UsesTotal: true),
            new GaugeTable(1, 1, 0.5, -2, -4, -2, Minimum: 2, Initial: 20, Border: 70, UsesTotal: true),
            new GaugeTable(0.2, 0.2, 0.1, -4, -8, -4, UsesLimitIncrement: true, Guts: hard_guts),
            new GaugeTable(0.2, 0.1, 0, -6, -12, -6, UsesLimitIncrement: true),
            new GaugeTable(0.2, 0.1, 0, -100, -100, -100),
            new GaugeTable(0.2, 0.2, 0.1, -1.5, -3, -1.5, Guts: class_guts),
            new GaugeTable(0.2, 0.2, 0.1, -3, -6, -3, Guts: class_guts),
            new GaugeTable(0.2, 0.1, 0, -5, -10, -5),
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

        public static double GetInitialHealth(Lr2GaugeType gauge, BmsMode? mode = null, int? totalColumns = null)
        {
            GaugeTable table = getTable(gauge, getProfile(mode, totalColumns));
            return table.Initial / table.Maximum;
        }

        public static double GetMinimumHealth(Lr2GaugeType gauge, BmsMode? mode = null, int? totalColumns = null)
        {
            GaugeTable table = getTable(gauge, getProfile(mode, totalColumns));
            return table.Minimum / table.Maximum;
        }

        public static double GetDeathThreshold(Lr2GaugeType gauge, BmsMode? mode = null, int? totalColumns = null)
        {
            GaugeTable table = getTable(gauge, getProfile(mode, totalColumns));
            return IsSurvivalGauge(gauge) ? table.Death / table.Maximum : 0;
        }

        public static double GetClearBorder(Lr2GaugeType gauge, BmsMode? mode = null, int? totalColumns = null)
        {
            GaugeTable table = getTable(gauge, getProfile(mode, totalColumns));
            return table.Border / table.Maximum;
        }

        public static bool IsCleared(Lr2GaugeType gauge, double health, bool failed, BmsMode? mode = null, int? totalColumns = null)
            => IsSurvivalGauge(gauge) ? !failed && health > 0 : health > 0 && health >= GetClearBorder(gauge, mode, totalColumns);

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

        /// <summary>
        /// Returns LR2 <c>LIMIT_INCREMENT</c> scaling for positive recovery.
        /// </summary>
        public static double GetLimitIncrementMultiplier(double total, int totalNotes)
        {
            if (totalNotes <= 0)
                return 0;

            double limit = Math.Clamp((2 * total - 320) / totalNotes, 0, 0.15);
            return limit / 0.15;
        }

        private static GaugeTable[] getTables(Lr2GaugeProfile profile) => profile switch
        {
            Lr2GaugeProfile.FiveKey => five_key_tables,
            Lr2GaugeProfile.Pms => pms_tables,
            Lr2GaugeProfile.Keyboard24 => keyboard24_tables,
            _ => seven_key_tables,
        };

        private static GaugeTable getTable(Lr2GaugeType gauge, Lr2GaugeProfile profile)
            => getTables(profile)[(int)gauge];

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

        private static Lr2GaugeProfile getProfile(BmsMode? mode, int? totalColumns)
            => totalColumns switch
            {
                24 or 48 => Lr2GaugeProfile.Keyboard24,
                6 or 12 => Lr2GaugeProfile.FiveKey,
                9 => Lr2GaugeProfile.Pms,
                8 or 16 => Lr2GaugeProfile.SevenKey,
                _ => mode switch
                {
                    BmsMode.Beat5K or BmsMode.Beat10K => Lr2GaugeProfile.FiveKey,
                    BmsMode.PMS => Lr2GaugeProfile.Pms,
                    _ => Lr2GaugeProfile.SevenKey,
                },
            };

        private static double getHealthChangeUnits(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, Lr2GaugeProfile profile)
        {
            GaugeTable table = getTable(gauge, profile);
            double increase = getBaseHealthChangePercent(table, result);

            if (increase > 0)
            {
                if (table.UsesTotal && totalNotes > 0)
                    increase *= total / totalNotes;

                if (table.UsesLimitIncrement)
                    increase *= GetLimitIncrementMultiplier(total, totalNotes);
            }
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
        public static BmsGaugeUpdateResult ApplyJudgement(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, BmsMode? mode = null, int? totalColumns = null)
        {
            Lr2GaugeProfile profile = getProfile(mode, totalColumns);
            GaugeTable table = getTable(gauge, profile);
            double increase = getHealthChangeUnits(gauge, result, currentHealth, total, totalNotes, profile) / table.Maximum;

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
        public static double GetHealthIncrease(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, BmsMode? mode = null, int? totalColumns = null)
        {
            BmsGaugeUpdateResult update = ApplyJudgement(gauge, result, currentHealth, total, totalNotes, mode, totalColumns);
            return update.Health - currentHealth;
        }

        /// <summary>
        /// Returns the signed per-judgement health delta before applying health bounds, death handling, or the zero-health recovery lock.
        /// The value is normalised to 0..1 units.
        /// </summary>
        public static double GetRawHealthChange(Lr2GaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, BmsMode? mode = null, int? totalColumns = null)
        {
            Lr2GaugeProfile profile = getProfile(mode, totalColumns);
            return getHealthChangeUnits(gauge, result, currentHealth, total, totalNotes, profile) / getTable(gauge, profile).Maximum;
        }

        public static double GetHealthIncrease(BmsGaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, BmsMode? mode = null, int? totalColumns = null)
            => GetHealthIncrease(toLr2Gauge(gauge), result, currentHealth, total, totalNotes, mode, totalColumns);

        public static double GetInitialHealth(BmsGaugeType gauge, BmsMode? mode = null, int? totalColumns = null)
            => GetInitialHealth(toLr2Gauge(gauge), mode, totalColumns);

        public static double GetMinimumHealth(BmsGaugeType gauge, BmsMode? mode = null, int? totalColumns = null)
            => GetMinimumHealth(toLr2Gauge(gauge), mode, totalColumns);

        public static bool IsSurvivalGauge(BmsGaugeType gauge)
            => IsSurvivalGauge(toLr2Gauge(gauge));

        public static BmsGaugeUpdateResult ApplyJudgement(BmsGaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes, BmsMode? mode = null, int? totalColumns = null)
            => ApplyJudgement(toLr2Gauge(gauge), result, currentHealth, total, totalNotes, mode, totalColumns);

        public static bool IsCleared(BmsGaugeType gauge, double health, bool failed = false, BmsMode? mode = null, int? totalColumns = null)
            => IsCleared(toLr2Gauge(gauge), health, failed, mode, totalColumns);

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
