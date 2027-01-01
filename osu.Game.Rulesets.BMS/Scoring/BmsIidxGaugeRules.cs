// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// IIDX gauge slots covered by the calculation rules. DAN / EX-DAN are reserved for future
    /// course support.
    /// </summary>
    internal enum IidxGaugeType
    {
        AssistEasy,
        Easy,
        Normal,
        Hard,
        ExHard,
        Dan,
        ExDan,
        Hazard,
    }

    /// <summary>
    /// IIDX 34 groove gauge calculation, matching the values measured from <c>bm2dx.dll</c>.
    /// Internally the gauge is an integer point value with <c>1 unit = 0.02%</c>:
    /// <c>5000 = 100%</c>, <c>100 = 2%</c>. All divisions are integer truncations towards zero.
    /// </summary>
    internal static class BmsIidxGaugeRules
    {
        public const int UNITS_PER_PERCENT = 50;
        public const int FULL_GAUGE_UNITS = 5000;
        public const int DEATH_THRESHOLD_UNITS = 100;
        public const int EASY_NORMAL_INITIAL_UNITS = 1100;
        public const int SURVIVAL_INITIAL_UNITS = 5000;
        public const int HARD_LOW_HEALTH_THRESHOLD_UNITS = 1666;

        public static double ToHealth(int units) => units / (double)FULL_GAUGE_UNITS;

        public static int ToUnits(double health) => (int)Math.Round(health * FULL_GAUGE_UNITS, MidpointRounding.AwayFromZero);

        public static bool IsSurvivalGauge(IidxGaugeType gauge)
            => gauge is not (IidxGaugeType.AssistEasy or IidxGaugeType.Easy or IidxGaugeType.Normal);

        public static int GetInitialUnits(IidxGaugeType gauge)
            => IsSurvivalGauge(gauge) ? SURVIVAL_INITIAL_UNITS : EASY_NORMAL_INITIAL_UNITS;

        public static double GetInitialHealth(IidxGaugeType gauge) => ToHealth(GetInitialUnits(gauge));

        public static int GetMinimumUnits(IidxGaugeType gauge)
            => IsSurvivalGauge(gauge) ? 0 : DEATH_THRESHOLD_UNITS;

        public static int GetDeathThresholdUnits(IidxGaugeType gauge)
            => IsSurvivalGauge(gauge) ? DEATH_THRESHOLD_UNITS : 0;

        public const double ASSIST_EASY_CLEAR_BORDER = 0.6;
        public const double EASY_NORMAL_CLEAR_BORDER = 0.8;

        /// <summary>
        /// Groove gauges clear at or above their border: 60% (3000 units) for Assist Easy, 80% (4000 units) for Easy / Normal.
        /// Survival gauges have no border and clear while they have not failed.
        /// </summary>
        public static double GetClearBorder(IidxGaugeType gauge) => gauge switch
        {
            IidxGaugeType.AssistEasy => ASSIST_EASY_CLEAR_BORDER,
            IidxGaugeType.Easy or IidxGaugeType.Normal => EASY_NORMAL_CLEAR_BORDER,
            _ => 0,
        };

        public static bool IsCleared(IidxGaugeType gauge, double health, bool failed)
            => IsSurvivalGauge(gauge) ? !failed && health > 0 : health > 0 && health >= GetClearBorder(gauge);

        /// <summary>
        /// Recovery per PGREAT/GREAT (<c>a</c>) and GOOD (<c>b</c>) in 0.02% units, computed from
        /// the chart note count <paramref name="totalNotes"/> for Easy / Normal.
        /// </summary>
        public static (int PgGrUnits, int GoodUnits) GetRecoveryUnits(int totalNotes)
        {
            long n = Math.Max(0, totalNotes) + 1L;

            if (n >= 350)
                n = 350 + (n - 350) / 3;

            int pgGrUnits = (int)(16L * FULL_GAUGE_UNITS / (6L * n));
            int goodUnits = (int)(8L * FULL_GAUGE_UNITS / (6L * n));
            return (pgGrUnits, goodUnits);
        }

        /// <summary>
        /// Signed gauge change in 0.02% units for one judgement, after Hard/DAN low-health
        /// halving. Positive means recovery, negative means damage.
        /// </summary>
        public static int GetHealthDeltaUnits(IidxGaugeType gauge, HitResult result, int currentUnits, int totalNotes)
        {
            (int pgGrUnits, int goodUnits) = GetRecoveryUnits(totalNotes);

            // Assist Easy shares the Easy recovery and 0.8x damage values.
            int units = gauge switch
            {
                IidxGaugeType.Easy or IidxGaugeType.AssistEasy => result switch
                {
                    HitResult.Perfect => pgGrUnits,
                    HitResult.Great => pgGrUnits,
                    HitResult.Good => goodUnits,
                    HitResult.Meh => -80,
                    HitResult.Miss => -240,
                    HitResult.Poor => -80,
                    _ => 0,
                },
                IidxGaugeType.Normal => result switch
                {
                    HitResult.Perfect => pgGrUnits,
                    HitResult.Great => pgGrUnits,
                    HitResult.Good => goodUnits,
                    HitResult.Meh => -100,
                    HitResult.Miss => -300,
                    HitResult.Poor => -100,
                    _ => 0,
                },
                // Hazard shares the Hard recovery and empty POOR damage; BAD and missed POOR fail it outright (see ApplyJudgementUnits).
                IidxGaugeType.Hard or IidxGaugeType.Hazard => result switch
                {
                    HitResult.Perfect => 8,
                    HitResult.Great => 8,
                    HitResult.Good => 0,
                    HitResult.Meh => -250,
                    HitResult.Miss => -450,
                    HitResult.Poor => -250,
                    _ => 0,
                },
                IidxGaugeType.ExHard => result switch
                {
                    HitResult.Perfect => 8,
                    HitResult.Great => 8,
                    HitResult.Good => 0,
                    HitResult.Meh => -500,
                    HitResult.Miss => -900,
                    HitResult.Poor => -500,
                    _ => 0,
                },
                IidxGaugeType.Dan => result switch
                {
                    HitResult.Perfect => 8,
                    HitResult.Great => 8,
                    HitResult.Good => 2,
                    HitResult.Meh => -85,
                    HitResult.Miss => -125,
                    HitResult.Poor => -85,
                    _ => 0,
                },
                // Wiki-recorded EX-DAN values; no independent constant was located in the
                // IIDX 34 DLL. Reserved for future course support and pending verification.
                IidxGaugeType.ExDan => result switch
                {
                    HitResult.Perfect => 8,
                    HitResult.Great => 8,
                    HitResult.Good => 2,
                    HitResult.Meh => -150,
                    HitResult.Miss => -250,
                    HitResult.Poor => -150,
                    _ => 0,
                },
                _ => 0,
            };

            // Hard, Hazard and DAN: current gauge strictly below 33.32% halves damage.
            // Ex-Hard applies its doubled damage directly and has no low-health correction.
            if (units < 0 && gauge is IidxGaugeType.Hard or IidxGaugeType.Hazard or IidxGaugeType.Dan && currentUnits < HARD_LOW_HEALTH_THRESHOLD_UNITS)
                units /= 2;

            return units;
        }

        /// <summary>
        /// Applies one judgement in 0.02% units and returns the new gauge value plus failure state.
        /// </summary>
        /// <remarks>
        /// The gauge is capped at 5000 (100%). A gauge at zero cannot recover. For Easy / Normal,
        /// values below 100 are clamped to 100 (2%) and never fail. For Hard / Ex-Hard / Hazard / DAN /
        /// EX-DAN, values below 100 are zeroed and count as a failure.
        /// </remarks>
        public static int ApplyJudgementUnits(IidxGaugeType gauge, HitResult result, int currentUnits, int totalNotes, out bool failed)
        {
            // Hazard is a survival gauge that drops straight to zero on BAD or missed POOR.
            if (gauge == IidxGaugeType.Hazard && currentUnits > 0 && result is HitResult.Meh or HitResult.Miss)
            {
                failed = true;
                return 0;
            }

            int delta = GetHealthDeltaUnits(gauge, result, currentUnits, totalNotes);
            int next;

            if (currentUnits <= 0)
                next = 0;
            else
                next = Math.Min(currentUnits + delta, FULL_GAUGE_UNITS);

            if (IsSurvivalGauge(gauge))
            {
                failed = next < DEATH_THRESHOLD_UNITS;

                if (failed)
                    next = 0;

                return next;
            }

            next = Math.Clamp(next, DEATH_THRESHOLD_UNITS, FULL_GAUGE_UNITS);
            failed = false;
            return next;
        }

        public static BmsGaugeUpdateResult ApplyJudgement(IidxGaugeType gauge, HitResult result, double currentHealth, int totalNotes)
        {
            int next = ApplyJudgementUnits(gauge, result, ToUnits(currentHealth), totalNotes, out bool failed);
            return new BmsGaugeUpdateResult(ToHealth(next), failed);
        }

        /// <summary>
        /// Returns the final normalised health change after clamping / death handling.
        /// This is not the raw per-judgement delta; use <see cref="GetHealthDeltaUnits"/> for that.
        /// </summary>
        public static double GetHealthIncrease(IidxGaugeType gauge, HitResult result, double currentHealth, int totalNotes)
        {
            BmsGaugeUpdateResult update = ApplyJudgement(gauge, result, currentHealth, totalNotes);
            return update.Health - currentHealth;
        }
    }
}
