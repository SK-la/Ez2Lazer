// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Objects;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        private string buildFeatureTags(List<BMSHitObject> notes)
        {
            var tags = new List<string> { "bms" };

            if (!string.IsNullOrWhiteSpace(genre))
                tags.Add(genre.Trim());

            if (notes.Exists(static n => n is BMSHoldNote))
                tags.Add("ln");

            if (stopEvents.Count > 0)
                tags.Add("stop");

            if (chartHasScrollDirective || scrollEvents.Count > 0)
                tags.Add("scroll");

            if (bgaEvents.Count > 0)
                tags.Add("bga");

            return string.Join(' ', tags);
        }

        private string getDifficultyName()
        {
            string name = difficulty switch
            {
                1 => "Beginner",
                2 => "Normal",
                3 => "Hyper",
                4 => "Another",
                5 => "Insane",
                _ => $"Level {playLevel}",
            };

            if (!string.IsNullOrEmpty(subtitle))
                name = $"{subtitle} [{name}]";

            return name;
        }

        // OD is written for compatibility only. BMS judgement and song-select windows use the BMS mode windows, not OD.
        private static float mapRankToOD(int bmsRank)
        {
            // BMS RANK: 0=very hard, 1=hard, 2=normal, 3=easy. LR2-compatible rules have no RANK 4 (very easy);
            // RANK 4 and any other out-of-range value fall back to normal, matching BMSBeatmapManager.
            // OD is informational only: gameplay uses the LR2 judgement windows (BmsLr2HitWindows).
            return bmsRank switch
            {
                0 => 9f,
                1 => 8f,
                2 => 7f,
                3 => 5f,
                _ => 7f,
            };
        }
    }
}
