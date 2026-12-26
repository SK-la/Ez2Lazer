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

        // TODO: BMS后续要实现自己的计算方式，不需要OD概念。这里可以照常写OD属性，但实际游玩中不使用OD，而是使用BMS的判定窗口。
        private static float mapRankToOD(int bmsRank)
        {
            // BMS RANK: 0=very hard, 1=hard, 2=normal, 3=easy, 4=very easy
            // Map to OD: higher OD = tighter windows
            return bmsRank switch
            {
                0 => 9f,
                1 => 8f,
                2 => 7f,
                3 => 5f,
                4 => 3f,
                _ => 7f,
            };
        }
    }
}
