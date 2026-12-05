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
    /// 选歌列表上的官方星和 PP 怎么显示。补全和校验由后台回填负责，列表卡不为此解析整张谱。
    /// </summary>
    internal static class EzSongSelectOfficialReadout
    {
        /// <summary>
        /// NoMod 且就是这张谱的规则集时，列表卡画库存列。有 Mod 或跨规则集时库存的是 NoMod 基线，对不上。
        /// </summary>
        public static bool ShowsStoredBaseline(BeatmapInfo beatmap, IRulesetInfo? selectedRuleset, IReadOnlyList<Mod>? mods)
        {
            if (mods != null && mods.Count > 0)
                return false;

            return beatmap.Ruleset?.Equals(selectedRuleset) == true;
        }

        /// <summary>
        /// 库存星级和 PP 作为同一次官方结果。PP 仍是 -1 时不带性能属性，芯片留空，等回填写回。
        /// </summary>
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
