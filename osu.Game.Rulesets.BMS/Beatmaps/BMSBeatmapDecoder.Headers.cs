// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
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
                    && double.TryParse(line.Substring(5).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm)
                    && bpm > 0)
                {
                    initial_bpm = bpm;
                    bpm_values.Add(bpm);
                }

                return;
            }

            if (line.Length < 7)
                return;

            int id = parsePair(line, 4, base_value);

            if (id < 0)
                return;

            if (double.TryParse(line.Substring(7).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double extendedBpm) && extendedBpm > 0)
            {
                bpm_table[id] = extendedBpm;
                bpm_values.Add(extendedBpm);
            }
        }

        private void handleWav(string line)
        {
            if (line.Length < 8)
                return;

            int id = parsePair(line, 4, base_value);

            if (id < 0)
                return;

            string file = line.Substring(7).Trim().Replace('\\', '/');
            wm[id] = wav_list.Count;
            wav_list.Add(file);
        }

        private void handleBmp(string line)
        {
            if (line.Length < 8)
                return;

            int id = parsePair(line, 4, base_value);

            if (id < 0)
                return;

            string file = line.Substring(7).Trim().Replace('\\', '/');
            bm[id] = bga_list.Count;
            bga_list.Add(file);
        }

        private void handleStop(string line)
        {
            if (line.Length < 9)
                return;

            int id = parsePair(line, 5, base_value);

            if (id < 0)
                return;

            if (!double.TryParse(line.Substring(8).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return;

            double stop = value / 192.0;

            if (stop < 0)
                stop = Math.Abs(stop);

            stop_table[id] = stop;
        }

        private void handleScroll(string line)
        {
            if (line.Length < 11)
                return;

            int id = parsePair(line, 7, base_value);

            if (id < 0)
                return;

            if (double.TryParse(line.Substring(10).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double scroll))
                scroll_table[id] = scroll;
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
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLnType) && parsedLnType is >= 0 and <= 3)
                        ln_type = parsedLnType;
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

                // PLAYER / DEFEXRANK / TOTAL / VOLWAV / PREVIEW / SUBARTIST / LNMODE / BANNER / COMMENT:
                // parsed for compatibility but not retained (jbms-parser only uses them for display/warnings,
                // and LR2oraja suppresses LNMODE).
            }
        }

    }
}
