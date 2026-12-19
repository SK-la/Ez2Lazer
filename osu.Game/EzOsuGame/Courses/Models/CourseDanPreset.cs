// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// 段位卡组固定游玩环境预设：进入卡组时把「判定档 + 血量档 + Dan 扣血」冻结为固定组合，不再沿用用户全局设置。
    /// </summary>
    public enum CourseDanPreset
    {
        /// <summary>保持基线全局设置（存量卡组兼容默认值，落盘为 null）。</summary>
        FollowGlobal = 0,

        /// <summary>IIDX 段位固定组合：IIDX HitMode + IIDX Dan 血量。</summary>
        IIDX = 1,
    }

    /// <summary>
    /// <see cref="CourseDanPreset"/> → 固定环境组合的唯一映射点；新增段位（LR2 / Raja 等）只需扩枚举值与本处映射。
    /// </summary>
    public static class CourseDanPresetResolver
    {
        /// <summary>
        /// 把预设写入开局基线环境：仅覆盖判定档 / 血量档 / Dan 扣血，保留玩家其余环境字段
        /// （判定优先级、偏移、Poor 路由等）；FollowGlobal / null 保持全局基线且钉死 Dan 扣血关闭。
        /// </summary>
        public static GameplayEnvironment ApplyTo(GameplayEnvironment baseEnv, CourseDanPreset? preset) => preset switch
        {
            CourseDanPreset.IIDX => baseEnv with
            {
                JudgeMode = EzEnumJudgeMode.IIDX_HD,
                HealthMode = EzEnumHealthMode.IIDX_HD,
                DanHealthMode = true,
            },
            _ => baseEnv with { DanHealthMode = false },
        };

        /// <summary>预设短名。</summary>
        public static string GetDisplayName(CourseDanPreset preset) => preset switch
        {
            CourseDanPreset.FollowGlobal => "跟随全局",
            CourseDanPreset.IIDX => "IIDX",
            _ => preset.ToString(),
        };

        /// <summary>预设完整组合名（编组器按钮文本）。</summary>
        public static string GetSummary(CourseDanPreset preset) => preset switch
        {
            CourseDanPreset.FollowGlobal => "跟随全局",
            CourseDanPreset.IIDX => "IIDX（IIDX HitMode + IIDX Dan Health）",
            _ => preset.ToString(),
        };
    }
}
