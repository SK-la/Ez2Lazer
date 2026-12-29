// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;

namespace osu.Game.Rulesets.BMS.UI.BmsSongSelect
{
    /// <summary>
    /// One of the small lamp slots to the right of the DECISION medal: another difficulty of the selected song,
    /// with the best lamp the local lamp store holds for it.
    /// </summary>
    /// <param name="PlayLevel">Play level of that difficulty, used as the plate label when #DIFFICULTY is absent.</param>
    /// <param name="Lr2Lamp">Best LR2 lamp of that difficulty.</param>
    /// <param name="IidxLamp">Best IIDX lamp of that difficulty.</param>
    /// <param name="DifficultyName">BEGINNER/NORMAL/HYPER/ANOTHER/LEGGENDARIA from #DIFFICULTY, or null when the chart has no #DIFFICULTY.</param>
    internal readonly record struct BmsGradeLampSlot(int PlayLevel, BmsClearLamp Lr2Lamp, BmsClearLamp IidxLamp, string? DifficultyName = null, Guid BeatmapId = default)
    {
        /// <summary>Plate text under the small trophy: the #DIFFICULTY name when known, otherwise LV plus the play level.</summary>
        public string Label => !string.IsNullOrEmpty(DifficultyName) ? DifficultyName : (PlayLevel > 0 ? $"LV {PlayLevel}" : "LV -");
    }

    /// <summary>
    /// The #417 step 2 left grade/lamp panel figures, built only from the current list, local BMS scores and the lamp store.
    /// </summary>
    /// <param name="HasChart">Whether a chart is selected.</param>
    /// <param name="SongsCount">Number of song bars in the current list.</param>
    /// <param name="Grade">DJ LEVEL of the selected chart, from the same figures as the SCORE DATA panel; null without a record.</param>
    /// <param name="Lr2Lamp">Best stored LR2 clear lamp of the selected chart.</param>
    /// <param name="IidxLamp">Best stored IIDX clear lamp of the selected chart.</param>
    /// <param name="OtherDifficulties">Up to <see cref="MAX_OTHER_DIFFICULTIES"/> other difficulties of the selected song, in list order.</param>
    internal readonly record struct BmsGradeLampSummary(
        bool HasChart,
        int SongsCount,
        BmsScoreRank? Grade,
        BmsClearLamp Lr2Lamp,
        BmsClearLamp IidxLamp,
        IReadOnlyList<BmsGradeLampSlot> OtherDifficulties)
    {
        public const int MAX_OTHER_DIFFICULTIES = 3;

        public static BmsGradeLampSummary NoChart(int songsCount)
            => new BmsGradeLampSummary(false, songsCount, null, BmsClearLamp.NoPlay, BmsClearLamp.NoPlay, Array.Empty<BmsGradeLampSlot>());

        /// <summary>
        /// Picks the other difficulties of the selected song for the small lamp slots.
        /// When there are more than <see cref="MAX_OTHER_DIFFICULTIES"/>, the ones nearest the selected difficulty are kept, in list order.
        /// </summary>
        /// <param name="difficultyCount">Number of difficulties of the selected song.</param>
        /// <param name="selectedIndex">Index of the selected difficulty.</param>
        public static IReadOnlyList<int> PickOtherDifficultyIndices(int difficultyCount, int selectedIndex)
        {
            var others = new List<int>();

            for (int i = 0; i < difficultyCount; i++)
            {
                if (i != selectedIndex)
                    others.Add(i);
            }

            if (others.Count <= MAX_OTHER_DIFFICULTIES)
                return others;

            others.Sort((a, b) =>
            {
                int byDistance = Math.Abs(a - selectedIndex).CompareTo(Math.Abs(b - selectedIndex));
                return byDistance != 0 ? byDistance : a.CompareTo(b);
            });

            var picked = others.GetRange(0, MAX_OTHER_DIFFICULTIES);
            picked.Sort();
            return picked;
        }

        /// <summary>
        /// Maps BMS #DIFFICULTY to the difficulty name shown under the #417 step 2 trophies.
        /// </summary>
        public static string? DifficultyNameFromHeader(int difficulty) => difficulty switch
        {
            1 => "BEGINNER",
            2 => "NORMAL",
            3 => "HYPER",
            4 => "ANOTHER",
            5 => "LEGGENDARIA",
            _ => null,
        };

        /// <summary>
        /// Display name of a clear lamp, derived from the enum member name (EX HARD, FULL COMBO, NO PLAY, ...).
        /// </summary>
        public static string GetLampDisplayName(BmsClearLamp lamp)
        {
            string name = lamp.ToString();
            var builder = new System.Text.StringBuilder(name.Length + 2);

            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
                    builder.Append(' ');

                builder.Append(char.ToUpperInvariant(name[i]));
            }

            return builder.ToString();
        }
    }
}
