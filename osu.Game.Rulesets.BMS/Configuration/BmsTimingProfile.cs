// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.BMS.Configuration
{
    /// <summary>
    /// Frame-rate timing and rapid-input filter profile for the fixed nine-threshold BMS judgement mode.
    /// </summary>
    public enum BmsTimingProfile
    {
        [Description("Arcade 60 Hz")]
        Arcade60Hz = 0,

        [Description("Arcade 120 Hz")]
        Arcade120Hz = 1,

        [Description("Arcade 120 Hz (No Rapid Filter)")]
        Arcade120HzUnfiltered = 2,
    }

    public static class BmsTimingProfileExtensions
    {
        private const int base_frame_rate = 60;
        private const int base_miss_timeout_frames = 15;
        private const int base_hcn_tick_period_frames = 8;
        private const int rapid_input_guard_frames = 4;

        /// <summary>
        /// Nominal simulation frame rate (Hz) used for frame-scaled timers such as miss timeout and charge ticks.
        /// </summary>
        public static int GetFrameRate(this BmsTimingProfile profile) => profile switch
        {
            BmsTimingProfile.Arcade120Hz => 120,
            BmsTimingProfile.Arcade120HzUnfiltered => 120,
            _ => base_frame_rate,
        };

        /// <summary>
        /// Miss timeout in simulation frames: <c>round(15 * fps / 60)</c>.
        /// </summary>
        public static int GetMissTimeoutFrames(this BmsTimingProfile profile)
            => (int)Math.Round(base_miss_timeout_frames * (double)profile.GetFrameRate() / base_frame_rate, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Miss timeout duration in milliseconds for this timing profile.
        /// </summary>
        public static double GetMissTimeoutMs(this BmsTimingProfile profile)
            => profile.GetMissTimeoutFrames() * 1000.0 / profile.GetFrameRate();

        /// <summary>
        /// Hell Charge Note tick period in simulation frames: <c>round(8 * fps / 60)</c>.
        /// </summary>
        public static int GetHcnTickPeriodFrames(this BmsTimingProfile profile)
            => (int)Math.Round(base_hcn_tick_period_frames * (double)profile.GetFrameRate() / base_frame_rate, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Whether this timing profile applies the same-lane rapid-input guard.
        /// </summary>
        public static bool HasRapidInputFilter(this BmsTimingProfile profile)
            => profile == BmsTimingProfile.Arcade120Hz;

        /// <summary>
        /// Same-lane rapid-input guard duration in milliseconds (4 frames at 120 Hz, 0 ms when disabled).
        /// </summary>
        public static double GetRapidInputGuardMs(this BmsTimingProfile profile)
            => profile.HasRapidInputFilter() ? rapid_input_guard_frames * 1000.0 / profile.GetFrameRate() : 0.0;
    }

    /// <summary>
    /// BMS-owned access to the active timing profile for code paths without ruleset config injection.
    /// </summary>
    public static class BmsTimingProfileState
    {
        private static BMSRulesetConfigManager? config;

        public static void Attach(BMSRulesetConfigManager? manager) => config = manager;

        public static BmsTimingProfile Current
        {
            get
            {
                if (config == null)
                    return BmsTimingProfile.Arcade60Hz;

                var profile = config.Get<BmsTimingProfile>(BMSRulesetSetting.BmsTimingProfile);
                return Enum.IsDefined(profile) ? profile : BmsTimingProfile.Arcade60Hz;
            }
        }
    }
}
