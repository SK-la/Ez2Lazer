// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

// ReSharper disable InconsistentNaming

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Key mode inferred from BMS note channels, including the POPN mode used by PMS charts.
    /// </summary>
    public enum BmsMode
    {
        /// <summary>Single-play 5-key mode with one scratch lane.</summary>
        [Description("5K")]
        Beat5K = 0,
        /// <summary>Single-play 7-key mode with one scratch lane.</summary>
        [Description("SP")]
        SP = 1,
        /// <summary>Double-play 5-key mode with a scratch lane on each side.</summary>
        [Description("10K2S")]
        Beat10K = 2,
        /// <summary>Double-play 7-key mode with a scratch lane on each side.</summary>
        [Description("DP")]
        DP = 3,
        /// <summary>POPN 9-key mode used by PMS charts.</summary>
        [Description("PMS")]
        PMS = 4,
    }

    public static class BmsModeExtensions
    {
        private static readonly int[] beat5_key_counts = { 5, 6 };
        private static readonly int[] sp_key_counts = { 7, 8 };
        private static readonly int[] pms_key_counts = { 9 };
        private static readonly int[] beat10_key_counts = { 10, 12 };
        private static readonly int[] dp_key_counts = { 14, 16 };

        public static int GetLaneCount(this BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => 6,
            BmsMode.SP => 8,
            BmsMode.Beat10K => 12,
            BmsMode.DP => 16,
            BmsMode.PMS => 9,
            _ => 8,
        };

        public static string GetFilterId(this BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => "5k",
            BmsMode.SP => "7k",
            BmsMode.PMS => "9k",
            BmsMode.Beat10K => "10k",
            BmsMode.DP => "14k",
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };

        public static IReadOnlyCollection<int> GetCompatibleKeyCounts(this BmsMode mode) => mode switch
        {
            BmsMode.Beat5K => beat5_key_counts,
            BmsMode.SP => sp_key_counts,
            BmsMode.PMS => pms_key_counts,
            BmsMode.Beat10K => beat10_key_counts,
            BmsMode.DP => dp_key_counts,
            _ => Array.Empty<int>(),
        };

        public static BmsMode? FromKeyCount(int keyCount) => keyCount switch
        {
            5 or 6 => BmsMode.Beat5K,
            7 or 8 => BmsMode.SP,
            9 => BmsMode.PMS,
            10 or 12 => BmsMode.Beat10K,
            14 or 16 => BmsMode.DP,
            _ => null,
        };
    }
}
