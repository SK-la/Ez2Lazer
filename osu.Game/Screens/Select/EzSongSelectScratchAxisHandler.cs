// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Platform;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Input;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Input.Bindings;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// 常规选曲界面（<see cref="SoloSongSelect"/>）及独立 BMS 选曲界面用转盘选曲：
    /// 把转动量化成格，逐格注入 <see cref="GlobalAction.SelectNext"/> /
    /// <see cref="GlobalAction.SelectPrevious"/>，与按 ↑/↓ 走完全同一条链路
    /// （<c>Carousel</c> 的 keyboard traversal / BMS 选曲导航）。
    /// </summary>
    /// <remarks>
    /// 启用条件：「使用 Ez2Ac 10k2s1p」（<see cref="Ez2Setting.ManiaSkipEmptyEdgeColumns"/>）、
    /// 「启用转盘轴」（<see cref="Ez2Setting.ScratchAxisEnabled"/>），或 <see cref="ManiaTurntableBindingStore"/>
    /// 中已配置非空转盘轴绑定。
    /// 复用全局缓存的 <see cref="ScratchAxisDeviceTracker"/> 与转盘轴设置／Mania 转盘绑定里的同一份轴绑定，
    /// 但不沿用打击用的单帧死区（原因见 <see cref="ScratchAxisStepDetector"/>）。
    /// 不涉及 Mania/Catch 的打击注入（那是各规则集 InputManager 的职责）。
    /// </remarks>
    public partial class EzSongSelectScratchAxisHandler : Component
    {
        /// <summary>本处理器是否应工作，由所属屏幕给出（例如 <c>() =&gt; this.IsCurrentScreen()</c>）。</summary>
        private readonly Func<bool> isActive;

        private readonly List<ScratchAxisBinding> activeAxes = new List<ScratchAxisBinding>();
        private readonly Dictionary<ScratchAxisBinding, ScratchAxisStepDetector> detectors = new Dictionary<ScratchAxisBinding, ScratchAxisStepDetector>();

        private ScratchAxisDeviceTracker tracker = null!;
        private GlobalActionContainer globalBindings = null!;
        private GameHost host = null!;

        [Resolved(canBeNull: true)]
        private EzConfigStore? ezConfigStore { get; set; }

        private ManiaTurntableBindingStore? turntableBindings;

        /// <summary>
        /// 转盘选曲的启用开关之一：「使用 Ez2Ac 10k2s1p」（<see cref="Ez2Setting.ManiaSkipEmptyEdgeColumns"/>）。
        /// </summary>
        private Bindable<bool> ez2Ac10K2S1P = null!;

        /// <summary>
        /// 转盘选曲的启用开关之一：「启用转盘轴」（<see cref="Ez2Setting.ScratchAxisEnabled"/>）。
        /// </summary>
        private Bindable<bool> scratchAxisEnabled = null!;

        private Bindable<bool> invert = null!;
        private Bindable<string> leftBinding = null!;
        private Bindable<string> rightBinding = null!;

        private ScratchAxisBinding leftAxis = ScratchAxisBinding.Empty;
        private ScratchAxisBinding rightAxis = ScratchAxisBinding.Empty;
        private bool hasTurntableStoreAxes;

        private bool wasPolling;

        public EzSongSelectScratchAxisHandler(Func<bool> isActive)
        {
            this.isActive = isActive;
        }

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager ezConfig, ScratchAxisDeviceTracker scratchTracker, GlobalActionContainer globalActionContainer, GameHost gameHost)
        {
            tracker = scratchTracker;
            globalBindings = globalActionContainer;
            host = gameHost;
            turntableBindings = ezConfigStore?.ManiaTurntableBindings;

            if (turntableBindings != null)
                turntableBindings.BindingsChanged += onTurntableBindingsChanged;

            // 注意：GetBindable 返回的是弱绑定的副本，必须用字段持有强引用，
            // 否则 load 结束后副本被 GC 回收、绑定断开（表现为「设置只在启动时读一次」）。
            ez2Ac10K2S1P = ezConfig.GetBindable<bool>(Ez2Setting.ManiaSkipEmptyEdgeColumns);
            scratchAxisEnabled = ezConfig.GetBindable<bool>(Ez2Setting.ScratchAxisEnabled);
            invert = ezConfig.GetBindable<bool>(Ez2Setting.ScratchAxisInvert);
            leftBinding = ezConfig.GetBindable<string>(Ez2Setting.ScratchAxisL);
            rightBinding = ezConfig.GetBindable<string>(Ez2Setting.ScratchAxisR);

            leftBinding.BindValueChanged(_ =>
            {
                leftAxis = ScratchAxisBinding.Parse(leftBinding.Value);
                rebuildActiveAxes();
            }, true);

            rightBinding.BindValueChanged(_ =>
            {
                rightAxis = ScratchAxisBinding.Parse(rightBinding.Value);
                rebuildActiveAxes();
            }, true);

            // 开关／方向变化时清空累积，避免关掉再打开后补跳。
            ez2Ac10K2S1P.BindValueChanged(_ => resetDetectors());
            scratchAxisEnabled.BindValueChanged(_ => resetDetectors());
            invert.BindValueChanged(_ => resetDetectors());
        }

        private bool shouldPoll
        {
            get
            {
                bool enabled = ez2Ac10K2S1P.Value || scratchAxisEnabled.Value || hasTurntableStoreAxes;
                return enabled && activeAxes.Count > 0 && isActive();
            }
        }

        protected override void Update()
        {
            base.Update();

            if (!shouldPoll)
            {
                if (wasPolling)
                {
                    wasPolling = false;
                    resetDetectors();
                }

                return;
            }

            wasPolling = true;

            double wallTime = host.UpdateThread.Clock.CurrentTime;

            int steps = 0;

            foreach (var axis in activeAxes)
            {
                if (detectors.TryGetValue(axis, out var detector))
                    steps += pollAxis(detector, axis, wallTime);
            }

            if (steps != 0)
                injectSelectionStep(steps);
        }

        private void onTurntableBindingsChanged() => Schedule(rebuildActiveAxes);

        private void rebuildActiveAxes()
        {
            var seen = new HashSet<ScratchAxisBinding>();
            activeAxes.Clear();
            detectors.Clear();
            hasTurntableStoreAxes = false;

            addAxis(leftAxis, seen);
            addAxis(rightAxis, seen);

            if (turntableBindings != null)
            {
                foreach (var axis in turntableBindings.GetAllAxisBindings())
                {
                    if (axis.IsEmpty)
                        continue;

                    hasTurntableStoreAxes = true;
                    addAxis(axis, seen);
                }
            }

            resetDetectors();
        }

        private void addAxis(ScratchAxisBinding axis, HashSet<ScratchAxisBinding> seen)
        {
            if (axis.IsEmpty || !seen.Add(axis))
                return;

            activeAxes.Add(axis);
            detectors[axis] = new ScratchAxisStepDetector();
        }

        private int pollAxis(ScratchAxisStepDetector detector, ScratchAxisBinding binding, double wallTime)
        {
            if (binding.IsEmpty || !tracker.TryGetValue(binding, out float value))
            {
                detector.Reset();
                return 0;
            }

            return detector.Update(value, wallTime);
        }

        /// <summary>
        /// 一格转动 → 一次全局选曲动作（等价于按一次 ↑/↓）。
        /// </summary>
        private void injectSelectionStep(int direction)
        {
            bool forward = direction > 0;

            if (invert.Value)
                forward = !forward;

            var action = forward ? GlobalAction.SelectNext : GlobalAction.SelectPrevious;

            // 按下后立即松开，模拟点按；Carousel 用 Scheduler.AddOnce 处理，同帧合并不会丢。
            globalBindings.TriggerPressed(action);
            globalBindings.TriggerReleased(action);

            // TODO: 转盘切换谱面时改用街机风格音效（目前沿用选曲界面自身的默认表现）。
        }

        private void resetDetectors()
        {
            foreach (var detector in detectors.Values)
                detector.Reset();
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && turntableBindings != null)
                turntableBindings.BindingsChanged -= onTurntableBindingsChanged;

            base.Dispose(isDisposing);
        }
    }
}
