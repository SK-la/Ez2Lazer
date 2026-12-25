// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private void scanLine(string line)
        {
            if (line.StartsWith("#SCROLL", StringComparison.OrdinalIgnoreCase))
                chart_has_scroll_directive = true;

            if (matchesReserveWord(line, "RANDOM"))
            {
                if (skip.Count > 0 && skip.Peek())
                    crandom.Push(0);
                else
                    handleRandom(line);
                return;
            }

            if (matchesReserveWord(line, "IF"))
            {
                handleIf(line);
                return;
            }

            if (matchesReserveWord(line, "ENDIF"))
            {
                if (skip.Count > 0)
                    skip.Pop();

                return;
            }

            if (matchesReserveWord(line, "ENDRANDOM"))
            {
                if (crandom.Count > 0)
                    crandom.Pop();

                return;
            }

            if (skip.Count > 0 && skip.Peek())
                return;

            char c = line[1];

            if (c >= '0' && c <= '9' && line.Length > 6)
            {
                char c2 = line[2];
                char c3 = line[3];

                if (c2 >= '0' && c2 <= '9' && c3 >= '0' && c3 <= '9')
                {
                    int measure = (c - '0') * 100 + (c2 - '0') * 10 + (c3 - '0');
                    List<string> list = measure_lines[measure] ??= new List<string>();
                    list.Add(line);

                    if (measure > max_measure)
                        max_measure = measure;
                }

                return;
            }

            if (matchesReserveWord(line, "BPM"))
            {
                handleBpm(line);
                return;
            }

            if (matchesReserveWord(line, "WAV"))
            {
                handleWav(line);
                return;
            }

            if (matchesReserveWord(line, "BMP"))
            {
                handleBmp(line);
                return;
            }

            if (matchesReserveWord(line, "STOP"))
            {
                handleStop(line);
                return;
            }

            if (matchesReserveWord(line, "SCROLL"))
            {
                handleScroll(line);
                return;
            }

            foreach (string command in header_commands)
            {
                if (line.Length > command.Length + 2 && matchesReserveWord(line, command))
                {
                    applyHeaderCommand(command, line.Substring(command.Length + 2).Trim());
                    return;
                }
            }
        }

        private static bool matchesReserveWord(string line, string word)
        {
            int len = word.Length;

            if (line.Length <= len)
                return false;

            for (int i = 0; i < len; i++)
            {
                char c = line[i + 1];
                char c2 = word[i];

                if (c != c2 && c != c2 + 32)
                    return false;
            }

            return true;
        }

        private void handleRandom(string line)
        {
            if (line.Length <= 8)
                return;

            if (!int.TryParse(line.Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r))
                return;

            random_occurrence++;

            int chosen;

            if (SelectedRandoms != null)
            {
                int index = random_occurrence - 1;
                chosen = index < SelectedRandoms.Count ? SelectedRandoms[index] : 1;
            }
            else
            {
                chosen = r < 1 ? 1 : Random.Shared.Next(1, r + 1);
            }

            crandom.Push(chosen);
        }

        private void handleIf(string line)
        {
            if (crandom.Count == 0 || line.Length <= 4)
                return;

            if (int.TryParse(line.Substring(4).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                bool parentSkipped = skip.Count > 0 && skip.Peek();
                skip.Push(parentSkipped || crandom.Peek() != value);
            }
        }

    }
}
