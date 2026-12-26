// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private void processDataPositive(string line, Action<double, int> processor)
        {
            BmsObjectRadix dataRadix = objectRadix;
            int colon = line.IndexOf(':');

            if (colon < 0)
                return;

            int findex = colon + 1;
            int split = (line.Length - findex) / 2;

            for (int i = 0; i < split; i++)
            {
                int result = parsePair(line, findex + i * 2, dataRadix);

                if (result > 0)
                    processor(split == 0 ? 0 : (double)i / split, result);
            }
        }

        private static int parsePair(string s, int index, BmsObjectRadix radix)
        {
            if (index < 0 || index + 1 >= s.Length)
                return -1;

            return radix switch
            {
                BmsObjectRadix.Base36 => parseInt36(s[index], s[index + 1]),
                BmsObjectRadix.Base62 => parseInt62(s[index], s[index + 1]),
                _ => -1,
            };
        }

        private static int parseInt36(char c1, char c2)
        {
            int high = parseDigit36(c1);
            int low = parseDigit36(c2);

            if (high < 0 || low < 0)
                return -1;

            return high * (int)BmsObjectRadix.Base36 + low;
        }

        private static int parseDigit36(char c)
        {
            if (c >= '0' && c <= '9')
                return c - '0';

            if (c >= 'a' && c <= 'z')
                return c - 'a' + 10;

            if (c >= 'A' && c <= 'Z')
                return c - 'A' + 10;

            return -1;
        }

        private static int parseInt62(char c1, char c2)
        {
            int high = parseDigit62(c1);
            int low = parseDigit62(c2);

            if (high < 0 || low < 0)
                return -1;

            return high * (int)BmsObjectRadix.Base62 + low;
        }

        private static int parseDigit62(char c)
        {
            if (c >= '0' && c <= '9')
                return c - '0';

            if (c >= 'A' && c <= 'Z')
                return c - 'A' + 10;

            if (c >= 'a' && c <= 'z')
                return c - 'a' + (int)BmsObjectRadix.Base36;

            return -1;
        }

        private static string toBase62(int decimalValue)
        {
            char[] chars = new char[2];

            for (int i = 0; i < 2; i++)
            {
                int mod = decimalValue % (int)BmsObjectRadix.Base62;

                if (mod < 10)
                    chars[i] = (char)('0' + mod);
                else if (mod < (int)BmsObjectRadix.Base36)
                    chars[i] = (char)('A' + (mod - 10));
                else
                    chars[i] = (char)('a' + (mod - (int)BmsObjectRadix.Base36));

                decimalValue /= (int)BmsObjectRadix.Base62;
            }

            Array.Reverse(chars);
            return new string(chars);
        }
    }
}
