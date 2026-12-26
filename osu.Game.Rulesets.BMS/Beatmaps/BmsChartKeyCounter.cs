// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Counts playable lanes in raw BMS chart bytes without running the full <see cref="BMSBeatmapDecoder"/>.
    /// Used by library syncs that project thousands of charts and cannot afford one decode per chart.
    /// </summary>
    /// <remarks>
    /// Follows lr2oraja (jbms-parser) mode detection: the chart mode is inferred from the note channels
    /// that actually carry objects, and the lane count is the mode's fixed key count. The key counts are
    /// the same as jbms-parser's <c>Mode.key</c> values — 5K = 6 lanes, 7K = 8, 10K = 12, 14K = 16,
    /// POPN 9K = 9 — so scratch lanes are always included and a DP chart reports 16 lanes even when a few
    /// lanes are unused. <c>#PLAYER</c> alone does not widen the mode; jbms-parser only uses it to emit
    /// consistency warnings.
    /// </remarks>
    public static class BmsChartKeyCounter
    {
        /// <summary>Key count used when the chart bytes could not be scanned at all.</summary>
        public const int FALLBACK_KEY_COUNT = 7;

        private const int beat_5_k_lanes = 6;
        private const int beat_7_k_lanes = 8;
        private const int beat_10_k_lanes = 12;
        private const int beat_14_k_lanes = 16;
        private const int popn_9_k_lanes = 9;

        // Note channel bases as base-36 channel values: "11", "21", "31", "41", "51", "61", "D1", "E1".
        // Each base covers the next 9 channels (1..9 offset), mirroring jbms-parser's NOTE_CHANNELS.
        private static readonly int[] note_channel_bases = { 37, 73, 109, 145, 181, 217, 469, 505 };

        /// <summary>
        /// Counts BMS chart lanes. PMS mode must be provided by extension because its 9K mode has no unique note-channel signature.
        /// </summary>
        public static int CountLanes(ReadOnlySpan<byte> chart, string? extension)
        {
            if (string.Equals(extension?.TrimStart('.'), "pms", StringComparison.OrdinalIgnoreCase))
                return popn_9_k_lanes;

            bool hasPlayerTwo = false;
            bool hasSevenKeyExtension = false;
            int position = 0;

            while (position < chart.Length && !(hasPlayerTwo && hasSevenKeyExtension))
            {
                int lineLength = chart[position..].IndexOf((byte)'\n');

                if (lineLength < 0)
                    lineLength = chart.Length - position;

                scanLine(chart.Slice(position, lineLength), ref hasPlayerTwo, ref hasSevenKeyExtension);
                position += lineLength + 1;
            }

            if (hasPlayerTwo)
                return hasSevenKeyExtension ? beat_14_k_lanes : beat_10_k_lanes;

            return hasSevenKeyExtension ? beat_7_k_lanes : beat_5_k_lanes;
        }

        private static void scanLine(ReadOnlySpan<byte> line, ref bool hasPlayerTwo, ref bool hasSevenKeyExtension)
        {
            if (!line.IsEmpty && line[^1] == (byte)'\r')
                line = line[..^1];

            // The decoder trims lines before inspecting them; charts commonly indent their lines.
            int start = 0;

            while (start < line.Length && (line[start] == (byte)' ' || line[start] == (byte)'\t'))
                start++;

            line = line[start..];

            // Measure lines are "#mmmcc:data" (3-digit measure, 2 base-36 channel characters).
            if (line.Length < 7 || line[0] != (byte)'#' || line[6] != (byte)':')
                return;

            for (int i = 1; i <= 3; i++)
            {
                if (line[i] is < (byte)'0' or > (byte)'9')
                    return;
            }

            int high = parseBase36(line[4]);
            int low = parseBase36(line[5]);

            if (high < 0 || low < 0)
                return;

            int channel = high * 36 + low;
            int channelBase = -1;

            foreach (int candidate in note_channel_bases)
            {
                if (channel >= candidate && channel <= candidate + 8)
                {
                    channelBase = candidate;
                    break;
                }
            }

            if (channelBase < 0)
                return;

            // A zero-filled measure line carries no notes; it must not widen the mode on its own.
            bool hasObject = false;

            for (int i = 7; i + 1 < line.Length; i += 2)
            {
                if (line[i] != (byte)'0' || line[i + 1] != (byte)'0')
                {
                    hasObject = true;
                    break;
                }
            }

            if (!hasObject)
                return;

            int offset = channel - channelBase;

            if (isPlayerTwoBase(channelBase))
                hasPlayerTwo = true;

            if (offset is 7 or 8)
                hasSevenKeyExtension = true;
        }

        private static int parseBase36(byte value)
        {
            if (value >= (byte)'0' && value <= (byte)'9')
                return value - '0';

            if (value >= (byte)'A' && value <= (byte)'Z')
                return value - 'A' + 10;

            if (value >= (byte)'a' && value <= (byte)'z')
                return value - 'a' + 10;

            return -1;
        }

        private static bool isPlayerTwoBase(int channelBase) => channelBase is 73 or 145 or 217 or 505;
    }
}
