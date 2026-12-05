// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// 选歌列表的官方星/PP 读出：用库存列，不为此解析整张谱。
    /// </summary>
    internal static class EzSongSelectOfficialReadout
    {
        /// <summary>NoMod 且规则集一致时可用库存官方基线。</summary>
        public static bool ShowsStoredBaseline(BeatmapInfo beatmap, IRulesetInfo? selectedRuleset, IReadOnlyList<Mod>? mods)
        {
            if (mods != null && mods.Count > 0)
                return false;

            return beatmap.Ruleset.Equals(selectedRuleset) == true;
        }

        /// <summary>库存星与 PP 合成一次官方结果；PP 为 <c>-1</c> 时不附带性能属性。</summary>
        public static StarDifficulty FromColumns(double star, double pp)
        {
            if (pp >= 0)
            {
                return new StarDifficulty(
                    new DifficultyAttributes { StarRating = star },
                    new PerformanceAttributes { Total = pp });
            }

            return new StarDifficulty(double.IsFinite(star) && star > 0 ? star : 0, 0);
        }
    }
}
