// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Configuration
{
    public readonly record struct BmsJudgeWindowRates(int PGreat, int Great, int Good)
    {
        public static readonly BmsJudgeWindowRates DEFAULT = new BmsJudgeWindowRates(100, 100, 100);
    }

    public static class BmsJudgeWindowRateState
    {
        private static BMSRulesetConfigManager? config;

        public static void Attach(BMSRulesetConfigManager? manager) => config = manager;

        public static BmsJudgeWindowRates Current
        {
            get
            {
                if (config == null)
                    return BmsJudgeWindowRates.DEFAULT;

                int pg = Math.Max(0, config.Get<int>(BMSRulesetSetting.BmsJudgeWindowRatePGreat));
                int gr = Math.Max(0, config.Get<int>(BMSRulesetSetting.BmsJudgeWindowRateGreat));
                int gd = Math.Max(0, config.Get<int>(BMSRulesetSetting.BmsJudgeWindowRateGood));
                return new BmsJudgeWindowRates(pg, gr, gd);
            }
        }
    }
}
