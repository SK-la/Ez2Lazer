// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private void scanLine(string line)
        {
            if (matchesReserveWord(line, "SCROLL"))
                chartHasScrollDirective = true;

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
                    List<string> list = measureLines[measure] ??= new List<string>();
                    list.Add(line);

                    if (measure > maxMeasure)
                        maxMeasure = measure;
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

            foreach ((string commandName, BmsHeaderCommand command) in header_commands)
            {
                if (line.Length > commandName.Length + 2 && matchesReserveWord(line, commandName))
                {
                    applyHeaderCommand(command, line.Substring(commandName.Length + 2).Trim());
                    return;
                }
            }
        }

        private static bool matchesReserveWord(string line, string word)
        {
            return line.Length > word.Length && string.Compare(line, 1, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0;
        }

        private void handleRandom(string line)
        {
            if (line.Length <= 8)
                return;

            if (!int.TryParse(line.Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int r))
                return;

            randomOccurrence++;

            int chosen;

            if (SelectedRandoms != null)
            {
                int index = randomOccurrence - 1;
                chosen = index < SelectedRandoms.Count ? SelectedRandoms[index] : 1;
            }
            else
            {
                chosen = r < 1 ? 1 : Random.Shared.Next(1, r + 1);
            }

            resolvedRandoms.Add(chosen);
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
