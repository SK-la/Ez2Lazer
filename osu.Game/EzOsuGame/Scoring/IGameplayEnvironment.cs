// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Configuration;

namespace osu.Game.EzOsuGame.Scoring
{
    /// <summary>
    /// 单局游玩环境快照。由 <see cref="Configuration.Ez2ConfigManager.ResolveEnvironment"/> 在 resolve 时刻从 EzConfig 读出；
    /// 下游仿真/判定须使用已解析实例，禁止再读全局 bindable。
    /// </summary>
    public interface IGameplayEnvironment
    {
        /// <summary>
        /// 本局判定轨（通用）。按规则集解析：Mania/BMS 取 Mania 档、Osu 取判定轨，其余规则集默认 <see cref="EzEnumJudgeMode.Lazer"/>。
        /// </summary>
        EzEnumJudgeMode JudgeMode { get; }

        EzEnumHealthMode HealthMode { get; }

        EzEnumJudgePrecedence JudgePrecedence { get; }

        double OffsetPlusMania { get; }

        /// <summary>
        /// 非 Mania（Osu/Taiko/Catch）局内 Drawable 用的输入偏移。
        /// replay Session：ForStored / ignoreOffset 解析为 0；<b>不得</b>再叠进 ResultFor/接盘判窗（帧已是有效时刻，见 REGISTRY §1.7b Offset 原则）。
        /// </summary>
        double OffsetPlusNonMania { get; }

        bool BmsPoorHitResultEnable { get; }

        bool ApplyInputOffsetViaReplayFrameShift { get; }

        /// <summary>
        /// 本局是否启用段位（Dan）扣血表。常规单曲恒为 false，仅 Course / 环境快照路径按预设驱动。
        /// </summary>
        bool DanHealthMode { get; }
    }
}
