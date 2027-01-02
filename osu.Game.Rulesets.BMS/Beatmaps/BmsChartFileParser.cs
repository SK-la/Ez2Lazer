// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Parses a BMS chart file from disk without constructing <see cref="BMSWorkingBeatmap"/> (no audio/skin/track IO).
    /// </summary>
    public static class BmsChartFileParser
    {
        public static BMSBeatmap? TryParse(string chartPath, CancellationToken cancellationToken = default)
        {
            if (!File.Exists(chartPath))
                return null;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return parseLines(BmsChartTextEncoding.SplitLines(BmsChartTextEncoding.DecodeFile(chartPath)), chartPath);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Parses chart bytes held in memory (e.g. from the Backbeat store) with the same encoding detection and
        /// decoder as a local chart file, without writing anything to disk.
        /// </summary>
        public static BMSBeatmap? TryParseBytes(byte[] bytes, string? chartPath = null, CancellationToken cancellationToken = default)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return parseLines(BmsChartTextEncoding.SplitLines(BmsChartTextEncoding.DecodeBytes(bytes)), chartPath ?? string.Empty);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        private static BMSBeatmap parseLines(IEnumerable<string> lines, string chartPath)
        {
            var beatmap = new BMSBeatmap();
            var decoder = new BMSBeatmapDecoder().ConfigureForPath(chartPath);
            decoder.ParseLines(lines, beatmap);
            return beatmap;
        }
    }
}
