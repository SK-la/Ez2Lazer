// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private void handleBpm(string line)
        {
            if (line.Length > 4 && line[4] == ' ')
            {
                if (line.Length > 5
                    && double.TryParse(line[5..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm)
                    && bpm > 0)
                {
                    initial_bpm = bpm;
                    bpm_values.Add(bpm);
                }

                return;
            }

            if (!tryParseIndexedHeader(line, 4, 7, out int id, out string value))
                return;

            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double extendedBpm) && extendedBpm > 0)
            {
                bpm_table[id] = extendedBpm;
                bpm_values.Add(extendedBpm);
            }
        }

        private void handleWav(string line) => handleFileDefinition(line, wm, wav_list);

        private void handleBmp(string line) => handleFileDefinition(line, bm, bga_list);

        private void handleFileDefinition(string line, int[] fileIndices, List<string> files)
        {
            if (!tryParseIndexedHeader(line, 4, 7, out int id, out string value))
                return;

            fileIndices[id] = files.Count;
            files.Add(value.Replace('\\', '/'));
        }

        private void handleStop(string line)
        {
            if (!tryParseIndexedHeader(line, 5, 8, out int id, out string value)
                || !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double valueNumber))
            {
                return;
            }

            double stop = valueNumber / 192.0;

            if (stop < 0)
                stop = Math.Abs(stop);

            stop_table[id] = stop;
        }

        private void handleScroll(string line)
        {
            if (tryParseIndexedHeader(line, 7, 10, out int id, out string value)
                && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double scroll))
            {
                scroll_table[id] = scroll;
            }
        }

        private bool tryParseIndexedHeader(string line, int idStart, int valueStart, out int id, out string value)
        {
            id = -1;
            value = string.Empty;

            if (line.Length <= valueStart)
                return false;

            id = parsePair(line, idStart, base_value);

            if (id < 0)
                return false;

            value = line[valueStart..].Trim();
            return true;
        }

        private void applyHeaderCommand(string command, string value)
        {
            switch (command)
            {
                case "GENRE":
                    genre = value;
                    break;

                case "TITLE":
                    title = value;
                    break;

                case "SUBTITLE":
                    subtitle = value;
                    break;

                case "ARTIST":
                    artist = value;
                    break;

                case "PLAYER":
                    // The header describes SP, 2P battle, or DP, but mode inference is based on populated note channels.
                    // Keep accepting all valid values without allowing this hint to override the parsed chart shape.
                    break;

                case "SUBARTIST":
                    subartist = value;
                    break;

                case "PLAYLEVEL":
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out play_level);
                    break;

                case "RANK":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedRank) && parsedRank >= 0 && parsedRank < 5)
                        rank = parsedRank;
                    break;

                case "TOTAL":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedTotal) && parsedTotal > 0)
                        total = parsedTotal;
                    break;

                case "PREVIEW":
                    preview_file = value.Replace('\\', '/');
                    break;

                case "LNMODE":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLnMode) && parsedLnMode is >= 0 and <= 3)
                        ln_mode = parsedLnMode;
                    break;

                case "LNTYPE":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLegacyLnType) && parsedLegacyLnType is >= 0 and <= 3)
                        ln_type = parsedLegacyLnType;
                    break;

                case "STAGEFILE":
                    stage_file = value.Replace('\\', '/');
                    break;

                case "BACKBMP":
                    back_bmp = value.Replace('\\', '/');
                    break;

                case "LNOBJ":
                    if (value.Length >= 2)
                    {
                        int parsedLnObj = parsePair(value, 0, base_value);

                        if (parsedLnObj >= 0)
                            lnobj = parsedLnObj;
                    }

                    break;

                case "DIFFICULTY":
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out difficulty);
                    break;

                case "BASE":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedBase) && parsedBase == 62)
                        base_value = 62;
                    break;

                // DEFEXRANK / VOLWAV / PREVIEW / SUBARTIST / LNMODE / BANNER / COMMENT:
                // parsed for compatibility but not retained (jbms-parser only uses them for display/warnings,
                // and LR2oraja suppresses LNMODE).
            }
        }
    }
}
