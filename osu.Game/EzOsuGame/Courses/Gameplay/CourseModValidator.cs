// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Mods;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    /// <summary>
    /// Course 开局前的禁用 Mod 拦截：血量系 / 自动化系 Mod 会破坏跨曲血量继承与人工通关语义。
    /// </summary>
    public static class CourseModValidator
    {
        /// <summary>
        /// ManiaModO2Health 位于 osu.Game.Rulesets.Mania 项目（osu.Game 不能反向引用），
        /// 只能按类型名比对；该 Mod 已 [Obsolete] 且未注册进模组列表，此处属防御性拦截。
        /// </summary>
        private const string mania_o2_health_mod_type_name = "ManiaModO2Health";

        /// <summary>找出请求 Mod 中第一个被 Course 禁用的项；<see langword="null"/> 表示全部放行。</summary>
        public static Mod? FindDisabled(IReadOnlyList<Mod> mods)
        {
            foreach (var mod in mods)
            {
                if (IsDisabled(mod))
                    return mod;
            }

            return null;
        }

        /// <summary>判定单个 Mod 是否被 Course 禁用。</summary>
        public static bool IsDisabled(Mod mod) =>
            mod is ModNoFail                  // 覆盖各规则集的 NF 子类（免伤直接绕过血量继承）
            || mod is ModEasyWithExtraLives   // 易 + 命（额外余血与跨曲继承语义冲突）
            || mod is ModAutoplay             // 覆盖 AT 系与 ModCinema（CN 的基类即 ModAutoplay）
            || mod is ModRelax                // 覆盖各规则集的 RX 子类（自动化代打）
            || mod.GetType().Name == mania_o2_health_mod_type_name;
    }
}
