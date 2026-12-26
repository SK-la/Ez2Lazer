// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    internal static class BmsGaugeRules
    {
        public const double INITIAL_HEALTH = 0.2;
        public const double MINIMUM_HEALTH = 0.02;
        public const double CLEAR_BORDER = 0.8;

        public static double ResolveTotal(double total, bool hasExplicitTotal, int totalNotes)
        {
            if (hasExplicitTotal && total > 0)
                return total;

            int notes = Math.Max(0, totalNotes);
            return 160 + (notes + Math.Min(Math.Max(notes - 400, 0), 200)) * 0.16;
        }

        public static double GetHealthIncrease(BmsGaugeType gauge, HitResult result, double currentHealth, double total, int totalNotes)
        {
            double increase = gauge switch
            {
                BmsGaugeType.Easy => result switch
                {
                    HitResult.Perfect => 1.2,
                    HitResult.Great => 1.2,
                    HitResult.Good => 0.6,
                    HitResult.Meh => -3.2,
                    HitResult.Miss => -4.8,
                    HitResult.Poor => -1.6,
                    _ => 0,
                },
                _ => result switch
                {
                    HitResult.Perfect => 1.0,
                    HitResult.Great => 1.0,
                    HitResult.Good => 0.5,
                    HitResult.Meh => -4.0,
                    HitResult.Miss => -6.0,
                    HitResult.Poor => -2.0,
                    _ => 0,
                },
            };

            if (increase > 0 && totalNotes > 0)
                increase *= total / totalNotes;

            double newHealth = Math.Clamp(currentHealth + increase / 100, MINIMUM_HEALTH, 1);
            return newHealth - currentHealth;
        }

        public static bool IsCleared(double health) => health > 0 && health >= CLEAR_BORDER;
    }
}
