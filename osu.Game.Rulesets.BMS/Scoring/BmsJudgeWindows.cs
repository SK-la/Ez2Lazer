// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// A BMS judgement window in milliseconds, with separate early and late boundaries.
    /// </summary>
    public readonly struct BmsJudgeWindow
    {
        /// <summary>Window size before the note time.</summary>
        public double Early { get; }

        /// <summary>Window size after the note time.</summary>
        public double Late { get; }

        public BmsJudgeWindow(double early, double late)
        {
            Early = early;
            Late = late;
        }

        public double ForDirection(bool isEarly) => isEarly ? Early : Late;

        public static BmsJudgeWindow Symmetric(double window) => new BmsJudgeWindow(window, window);
    }

    /// <summary>
    /// The BMS judgement windows for one note type, in milliseconds.
    /// </summary>
    public readonly struct BmsJudgeWindows
    {
        /// <summary>PGREAT window.</summary>
        public BmsJudgeWindow Perfect { get; }

        /// <summary>GREAT window.</summary>
        public BmsJudgeWindow Great { get; }

        /// <summary>GOOD window.</summary>
        public BmsJudgeWindow Good { get; }

        /// <summary>BAD window.</summary>
        public BmsJudgeWindow Bad { get; }

        /// <summary>Missed-note window.</summary>
        public BmsJudgeWindow Miss { get; }

        /// <summary>Empty POOR window.</summary>
        public BmsJudgeWindow EmptyPoor { get; }

        public BmsJudgeWindows(BmsJudgeWindow perfect, BmsJudgeWindow great, BmsJudgeWindow good, BmsJudgeWindow bad, BmsJudgeWindow miss, BmsJudgeWindow emptyPoor)
        {
            Perfect = perfect;
            Great = great;
            Good = good;
            Bad = bad;
            Miss = miss;
            EmptyPoor = emptyPoor;
        }
    }
}
