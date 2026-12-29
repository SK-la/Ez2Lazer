// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects.EzCurrentHitObject;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Mania.Scoring
{
    public readonly record struct ManiaModifyHitRange(double Perfect, double Great, double Good, double Ok, double Meh, double Miss);

    /// <summary>
    /// 提供给Mod，实现自定义判定区间后刷新显示
    /// but does not go through <c>IApplicableToDifficulty</c>.
    /// </summary>
    public interface IManiaHitRangeProvider
    {
        ManiaModifyHitRange? GetDisplayHitRange(IBeatmapInfo beatmapInfo);
    }

    public class ManiaHitWindows : HitWindows
    {
        public static readonly DifficultyRange PERFECT_WINDOW_RANGE = new DifficultyRange(22.4D, 19.4D, 13.9D);
        private static readonly DifficultyRange great_window_range = new DifficultyRange(64, 49, 34);
        private static readonly DifficultyRange good_window_range = new DifficultyRange(97, 82, 67);
        private static readonly DifficultyRange ok_window_range = new DifficultyRange(127, 112, 97);
        private static readonly DifficultyRange meh_window_range = new DifficultyRange(151, 136, 121);
        private static readonly DifficultyRange miss_window_range = new DifficultyRange(188, 173, 158);

        private double speedMultiplier = 1;

        private double perfectRange;
        private double greatRange;
        private double goodRange;
        private double okRange;
        private double mehRange;
        private double missRange;

        /// <summary>
        /// Multiplier used to compensate for the playback speed of the track speeding up or slowing down.
        /// The goal of this multiplier is to keep hit windows independent of track speed.
        /// <list type="bullet">
        /// <item>When the track speed is above 1, the hit window ranges are multiplied by <see cref="SpeedMultiplier"/>, because the time elapses faster.</item>
        /// <item>When the track speed is below 1, the hit window ranges are also multiplied by <see cref="SpeedMultiplier"/>, because the time elapses slower.</item>
        /// </list>
        /// </summary>
        public double SpeedMultiplier
        {
            get => speedMultiplier;
            set
            {
                speedMultiplier = value;
                updateWindows();
            }
        }

        private double difficultyMultiplier = 1;

        /// <summary>
        /// Multiplier used to make the gameplay more or less difficult.
        /// <list type="bullet">
        /// <item>When the <see cref="DifficultyMultiplier"/> is above 1, the hit windows decrease to make the gameplay harder.</item>
        /// <item>When the <see cref="DifficultyMultiplier"/> is below 1, the hit windows increase to make the gameplay easier.</item>
        /// </list>
        /// </summary>
        public double DifficultyMultiplier
        {
            get => difficultyMultiplier;
            set
            {
                difficultyMultiplier = value;
                updateWindows();
            }
        }

        private double totalMultiplier => speedMultiplier / difficultyMultiplier;

        /// <summary>
        /// Speed / difficulty 合成乘数（O2 press-time 判定用）。
        /// </summary>
        public double TotalMultiplier => totalMultiplier;

        private double overallDifficulty;

        private bool classicModActive;

        public bool ClassicModActive
        {
            get => classicModActive;
            set
            {
                classicModActive = value;
                updateWindows();
            }
        }

        private bool scoreV2Active;

        public bool ScoreV2Active
        {
            get => scoreV2Active;
            set
            {
                scoreV2Active = value;
                updateWindows();
            }
        }

        private bool isConvert;

        public bool IsConvert
        {
            get => isConvert;
            set
            {
                isConvert = value;
                updateWindows();
            }
        }

        public bool HasReset { get; private set; }

        /// <summary>
        /// 用于静态Mod覆写，设置后切换自定义判定区间
        /// </summary>
        private static ManiaModifyHitRange? modOverride;

        public static void SetModOverride(ManiaModifyHitRange range) => modOverride = range;
        public static void ClearModOverride() => modOverride = null;

        private double perfect;
        private double great;
        private double good;
        private double ok;
        private double meh;
        private double miss;

        private double bpm;

        public double BPM
        {
            get => bpm;
            set
            {
                bpm = value;
                setJudgeMode();
                updateWindows();
            }
        }

        private bool? poorEnabled;

        /// <summary>
        /// KPoor / <see cref="HitResult.Poor"/> 是否可用。与判定同源：BMS 系列血量模式 + BmsPoor 开关
        /// （<see cref="HealthModeHelper.ComputeKPoorEnabled"/>）。只看开关会让选歌 wedge 等展示在任意模式下都列出 KPoor。
        /// </summary>
        /// <remarks>
        /// 默认惰性取本机当前设置，供没有当局环境的展示路径消费（选歌 wedge、局内误差条）。
        /// 当局 gameplay 由 <c>ManiaWindowBaker</c> 按冻结环境写入，之后不再跟随设置变更（回放取成绩里嵌入的血量模式）。
        /// </remarks>
        public bool PoorEnabled
        {
            get => poorEnabled ??= HealthModeHelper.ComputeKPoorEnabled(
                GlobalConfigStore.EzConfig.Get<EzEnumHealthMode>(Ez2Setting.ManiaHealthMode),
                GlobalConfigStore.EzConfig.Get<bool>(Ez2Setting.BmsPoorHitResultEnable));
            set => poorEnabled = value;
        }

        /// <summary>
        /// 当前 Mania 判定模式（统计与窗口逻辑会依赖此值）。
        /// </summary>
        public EzEnumJudgeMode ActiveJudgeMode { get; private set; }

        private BmsJudgeWindows? bmsWindows;

        /// <summary>
        /// Supplies unscaled chart rules without changing the selected JM. Existing mania
        /// presets remain unchanged until a caller explicitly supplies these rules.
        /// </summary>
        public void SetBmsWindows(BmsJudgeWindows? windows)
        {
            bmsWindows = windows;
            HasReset = false;
            updateWindows();
        }

        public bool TryGetBmsWindows(out BmsJudgeWindows windows)
        {
            ensureWindows();

            if (bmsWindows is { } && helper.BmsWindows is { } configured && configured.IsForJudgeMode(ActiveJudgeMode))
            {
                windows = configured;
                return true;
            }

            windows = default;
            return false;
        }

        // 模式的唯一来源是本对象的 ActiveJudgeMode（构造参数 / SetJudgeMode）。默认用 Lazer 起步只为满足字段初始化，
        // 构造体随后立刻用 ActiveJudgeMode 覆盖；不要让默认值再去回读全局配置。
        private readonly JudgeModeHelper helper = new JudgeModeHelper(EzEnumJudgeMode.Lazer);

        public ManiaHitWindows()
            : this(null)
        {
        }

        public ManiaHitWindows(EzEnumJudgeMode? judgeModeOverride)
        {
            ActiveJudgeMode = judgeModeOverride ?? GlobalConfigStore.EzConfig.Get<EzEnumJudgeMode>(Ez2Setting.ManiaJudgeMode);
            helper.JudgeMode = ActiveJudgeMode;
        }

        /// <summary>
        /// 仅冷路径消费（<see cref="osu.Game.Rulesets.Scoring.HitWindows.GetAllAvailableWindows"/> 展示、选歌 wedge、局内误差条）。
        /// 判定热路径不经过这里：非 Lazer 走 helper.ResultFor 直接比区间；Lazer 下六个标准判定恒有效。
        /// </summary>
        public override bool IsHitResultAllowed(HitResult result)
        {
            switch (result)
            {
                case HitResult.Perfect:
                case HitResult.Great:
                case HitResult.Good:
                case HitResult.Ok:
                case HitResult.Meh:
                case HitResult.Miss:
                    // 直接查静态有效判定表（单一数据源），无需额外的 per-result switch 副本。
                    var valid = JudgeModeHelper.GetJudgeModeValidHitResults(ActiveJudgeMode);

                    for (int i = 0; i < valid.Count; i++)
                    {
                        if (valid[i] == result)
                            return true;
                    }

                    return false;

                case HitResult.Poor:
                    return PoorEnabled;

                default:
                    return false;
            }
        }

        public override void SetDifficulty(double difficulty)
        {
            overallDifficulty = difficulty;
            updateWindows();
        }

        private void modifyManiaHitRange(double[] difficultyRangeArray)
        {
            perfectRange = difficultyRangeArray[0];
            greatRange = difficultyRangeArray[1];
            goodRange = difficultyRangeArray[2];
            okRange = difficultyRangeArray[3];
            mehRange = difficultyRangeArray[4];
            missRange = difficultyRangeArray[5];
        }

        public void ResetRange()
        {
            HasReset = true;
            updateWindows();
        }

        private bool setJudgeMode()
        {
            // 需要先更新属性，保证数值同步
            helper.IsConvert = isConvert;
            helper.JudgeMode = ActiveJudgeMode;
            helper.OverallDifficulty = overallDifficulty;
            helper.TotalMultiplier = totalMultiplier;
            helper.BmsWindows = bmsWindows?.WithMultiplier(totalMultiplier);

            if (ActiveJudgeMode == EzEnumJudgeMode.O2Jam)
                helper.BPM = BPM;

            if (ActiveJudgeMode == EzEnumJudgeMode.Lazer)
                return false;

            modifyManiaHitRange(helper.GetHitRangeList);

            return true;
        }

        /// <summary>不对称 miss 早窗（ms）；AutoMissGate / ShouldDefer 热路径用，勿每帧调 helper。</summary>
        public virtual double MissEarlyWindow
        {
            get
            {
                ensureWindows();
                return missEarlyWindow;
            }
        }

        /// <summary>不对称 miss 晚窗（ms）。</summary>
        public virtual double MissLateWindow
        {
            get
            {
                ensureWindows();
                return missLateWindow;
            }
        }

        private double missEarlyWindow;
        private double missLateWindow;

        /// <summary>
        /// Whether the windows still have to be derived from the settings they currently read.
        /// </summary>
        /// <remarks>
        /// Conversion creates one of these per hit object and applies the difficulty immediately afterwards, so
        /// deriving on construction made every hit object derive its windows twice. Deriving on first read keeps that
        /// to once without any caller having to know.
        /// </remarks>
        private bool windowsPending = true;

        private void ensureWindows()
        {
            if (windowsPending)
                updateWindows();
        }

        private void updateWindows()
        {
            windowsPending = false;

            bool usesJudgeModeWindows = setJudgeMode();

            if (usesJudgeModeWindows && bmsWindows.HasValue && helper.BmsWindows is { } configured && configured.IsForJudgeMode(ActiveJudgeMode))
            {
                perfect = helper.WindowFor(HitResult.Perfect, false);
                great = helper.WindowFor(HitResult.Great, false);
                good = helper.WindowFor(HitResult.Good, false);
                ok = good;
                meh = helper.WindowFor(HitResult.Meh, false);
                miss = helper.WindowFor(HitResult.Miss, false);
                refreshMissDirectionWindows();
                return;
            }

            if (usesJudgeModeWindows && !HasReset)
            {
                perfect = perfectRange;
                great = greatRange;
                good = goodRange;
                ok = okRange;
                meh = mehRange;
                miss = missRange;
                refreshMissDirectionWindows();
                return;
            }

            if (!usesJudgeModeWindows && ClassicModActive && !ScoreV2Active)
            {
                if (IsConvert)
                {
                    perfect = Math.Floor(16 * totalMultiplier) + 0.5;
                    great = Math.Floor((Math.Round(overallDifficulty) > 4 ? 34 : 47) * totalMultiplier) + 0.5;
                    good = Math.Floor((Math.Round(overallDifficulty) > 4 ? 67 : 77) * totalMultiplier) + 0.5;
                    ok = Math.Floor(97 * totalMultiplier) + 0.5;
                    meh = Math.Floor(121 * totalMultiplier) + 0.5;
                    miss = Math.Floor(158 * totalMultiplier) + 0.5;
                }
                else
                {
                    double invertedOd = Math.Clamp(10 - overallDifficulty, 0, 10);

                    perfect = Math.Floor(16 * totalMultiplier) + 0.5;
                    great = Math.Floor((34 + 3 * invertedOd) * totalMultiplier) + 0.5;
                    good = Math.Floor((67 + 3 * invertedOd) * totalMultiplier) + 0.5;
                    ok = Math.Floor((97 + 3 * invertedOd) * totalMultiplier) + 0.5;
                    meh = Math.Floor((121 + 3 * invertedOd) * totalMultiplier) + 0.5;
                    miss = Math.Floor((158 + 3 * invertedOd) * totalMultiplier) + 0.5;
                }
            }
            else
            {
                perfect = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(overallDifficulty, PERFECT_WINDOW_RANGE) * totalMultiplier) + 0.5;
                great = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(overallDifficulty, great_window_range) * totalMultiplier) + 0.5;
                good = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(overallDifficulty, good_window_range) * totalMultiplier) + 0.5;
                ok = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(overallDifficulty, ok_window_range) * totalMultiplier) + 0.5;
                meh = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(overallDifficulty, meh_window_range) * totalMultiplier) + 0.5;
                miss = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(overallDifficulty, miss_window_range) * totalMultiplier) + 0.5;
            }

            refreshMissDirectionWindows();
        }

        private void refreshMissDirectionWindows()
        {
            // 与 WindowFor(Miss, isEarly) 语义一致，但在 update 时烘焙，避免每帧进 helper。
            missEarlyWindow = helper.WindowFor(HitResult.Miss, true);
            missLateWindow = helper.WindowFor(HitResult.Miss, false);
        }

        public override double WindowFor(HitResult result)
        {
            ensureWindows();

            if (bmsWindows.HasValue && helper.BmsWindows is { } configured && configured.IsForJudgeMode(ActiveJudgeMode) && modOverride == null)
                return helper.WindowFor(result, false);

            if (modOverride is { } mo)
            {
                return result switch
                {
                    HitResult.Perfect => mo.Perfect,
                    HitResult.Great => mo.Great,
                    HitResult.Good => mo.Good,
                    HitResult.Ok => mo.Ok,
                    HitResult.Meh => mo.Meh,
                    HitResult.Miss => mo.Miss,
                    HitResult.Poor => helper.WindowFor(HitResult.Poor),
                    _ => throw new ArgumentOutOfRangeException(nameof(result), result, null)
                };
            }

            switch (result)
            {
                case HitResult.Perfect:
                    return perfect;

                case HitResult.Great:
                    return great;

                case HitResult.Good:
                    return good;

                case HitResult.Ok:
                    return ok;

                case HitResult.Meh:
                    return meh;

                case HitResult.Miss:
                    return miss;

                case HitResult.Poor:
                    return helper.WindowFor(HitResult.Poor);

                default:
                    throw new ArgumentOutOfRangeException(nameof(result), result, null);
            }
        }

        /// <summary>
        /// Get window for a specific result and direction (early/late) for asymmetric windows
        /// </summary>
        public double WindowFor(HitResult result, bool isEarly) => WindowForDirection(result, isEarly);

        /// <summary>
        /// Directional window lookup. Overridden by rulesets that supply their own windows (BMS LR2 windows).
        /// </summary>
        protected virtual double WindowForDirection(HitResult result, bool isEarly)
        {
            ensureWindows();

            if (result == HitResult.Miss)
            {
                if (bmsWindows.HasValue && helper.BmsWindows is { } configured && configured.IsForJudgeMode(ActiveJudgeMode) && modOverride == null)
                    return helper.WindowFor(result, isEarly);

                return isEarly ? MissEarlyWindow : MissLateWindow;
            }

            return helper.WindowFor(result, isEarly);
        }

        public override HitResult ResultFor(double timeOffset) => ResultFor(timeOffset, null);

        public virtual HitResult ResultFor(double timeOffset, bool? useHelper = null)
        {
            ensureWindows();
            // A supplied BMS profile is only active for the JM it targets. Other JM presets
            // must continue through the normal Mania implementation unchanged.
            bool shouldUseHelper = useHelper ?? (ActiveJudgeMode != EzEnumJudgeMode.Lazer || TryGetBmsWindows(out _));
            return shouldUseHelper ? helper.ResultFor(timeOffset) : base.ResultFor(timeOffset);
        }

        public void SetJudgeMode(EzEnumJudgeMode mode)
        {
            if (ActiveJudgeMode == mode)
                return;

            ActiveJudgeMode = mode;
            updateWindows();
        }

        public void UpdateO2JamBpmFromTime(double time)
        {
            if (ActiveJudgeMode != EzEnumJudgeMode.O2Jam)
                return;

            BPM = O2JudgeModeExtension.GetBPMAtTime(time);
        }
    }
}
