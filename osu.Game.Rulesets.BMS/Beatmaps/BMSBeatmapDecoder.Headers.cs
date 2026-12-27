// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Globalization;
using osu.Game.Rulesets.BMS.Scoring;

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
                    initialBPM = bpm;
                    bpmValues.Add(bpm);
                }

                return;
            }

            if (!tryParseIndexedHeader(line, 4, 7, out int id, out string value))
                return;

            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double extendedBpm) && extendedBpm > 0)
            {
                bpmTable[id] = extendedBpm;
                bpmValues.Add(extendedBpm);
            }
        }

        private void handleWav(string line) => handleFileDefinition(line, wm, wavList);

        private void handleBmp(string line) => handleFileDefinition(line, bm, bgaList);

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

            stopTable[id] = stop;
        }

        private void handleScroll(string line)
        {
            if (tryParseIndexedHeader(line, 7, 10, out int id, out string value)
                && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double scroll))
            {
                scrollTable[id] = scroll;
            }
        }

        private bool tryParseIndexedHeader(string line, int idStart, int valueStart, out int id, out string value)
        {
            id = -1;
            value = string.Empty;

            if (line.Length <= valueStart)
                return false;

            id = parsePair(line, idStart, objectRadix);

            if (id < 0)
                return false;

            value = line[valueStart..].Trim();
            return true;
        }

        private void applyHeaderCommand(BmsHeaderCommand command, string value)
        {
            switch (command)
            {
                case BmsHeaderCommand.GENRE:
                    genre = value;
                    break;

                case BmsHeaderCommand.TITLE:
                    title = value;
                    break;

                case BmsHeaderCommand.SUBTITLE:
                    subtitle = value;
                    break;

                case BmsHeaderCommand.ARTIST:
                    artist = value;
                    break;

                case BmsHeaderCommand.PLAYER:
                    // The header describes SP, 2P battle, or DP, but mode inference is based on populated note channels.
                    // Keep accepting all valid values without allowing this hint to override the parsed chart shape.
                    break;

                case BmsHeaderCommand.SUBARTIST:
                    subArtist = value;
                    break;

                case BmsHeaderCommand.PLAYLEVEL:
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out playLevel);
                    break;

                case BmsHeaderCommand.RANK:
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedRank))
                    {
                        // Keep the raw value, including values below 0 and >= 5, so the rule profile can decide the mapping.
                        rank = parsedRank;

                        // Reference parser (jbms-parser) only accepts #RANK 0..4; other values are ignored for judgement,
                        // leaving the previously accepted command in effect.
                        if (parsedRank >= 0 && parsedRank < 5)
                        {
                            judgementRank = parsedRank;
                            judgeRankSource = BmsJudgeRankSource.Rank;
                        }
                    }
                    break;

                case BmsHeaderCommand.TOTAL:
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedTotal) && parsedTotal > 0)
                    {
                        total = parsedTotal;
                        hasExplicitTotal = true;
                    }
                    break;

                case BmsHeaderCommand.PREVIEW:
                    previewFile = value.Replace('\\', '/');
                    break;

                case BmsHeaderCommand.LNMODE:
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLnMode) && parsedLnMode is >= 0 and <= 3)
                        lnMode = parsedLnMode;
                    break;

                case BmsHeaderCommand.LNTYPE:
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLegacyLnType) && parsedLegacyLnType is >= 0 and <= 3)
                        lnType = parsedLegacyLnType;
                    break;

                case BmsHeaderCommand.STAGEFILE:
                    stageFile = value.Replace('\\', '/');
                    break;

                case BmsHeaderCommand.BACKBMP:
                    backBmp = value.Replace('\\', '/');
                    break;

                case BmsHeaderCommand.LNOBJ:
                    if (value.Length >= 2)
                    {
                        int parsedLnObj = parsePair(value, 0, objectRadix);

                        if (parsedLnObj >= 0)
                            lnObj = parsedLnObj;
                    }

                    break;

                case BmsHeaderCommand.DIFFICULTY:
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out difficulty);
                    break;

                case BmsHeaderCommand.BASE:
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedBase))
                    {
                        objectRadix = parsedBase switch
                        {
                            (int)BmsObjectRadix.Base36 => BmsObjectRadix.Base36,
                            (int)BmsObjectRadix.Base62 => BmsObjectRadix.Base62,
                            _ => objectRadix,
                        };
                    }
                    break;

                case BmsHeaderCommand.DEFEXRANK:
                    // Reference parser accepts #DEFEXRANK >= 1. The last accepted #RANK / #DEFEXRANK command wins.
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedDefExRank) && parsedDefExRank >= 1)
                    {
                        defExRank = parsedDefExRank;
                        judgeRankSource = BmsJudgeRankSource.DefExRank;
                    }
                    break;

                // These fields are recognized for compatibility but are not retained by this decoder.
                case BmsHeaderCommand.VOLWAV:
                case BmsHeaderCommand.BANNER:
                case BmsHeaderCommand.COMMENT:
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(command), command, null);
            }
        }
    }
}
