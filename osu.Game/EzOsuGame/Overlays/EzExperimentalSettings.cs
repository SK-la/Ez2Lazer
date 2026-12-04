// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Game.Database;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Screens.Utility;
using osu.Game.EzOsuGame.Skills;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets;
using osu.Game.Screens;

namespace osu.Game.EzOsuGame.Overlays
{
    public partial class EzExperimentalSettings : SettingsSubsection
    {
        protected override LocalisableString Header => EZ_EXPERIMENTAL_SECTION_HEADER;

        private Bindable<bool>? latencyTrackerEnabled;
        private Action<ValueChangedEvent<bool>>? latencyThresholdVisibilityHandler;

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager ezConfig,
                          BackgroundDataStoreProcessor? backgroundDataStoreProcessor,
                          EzChartSkillStore? skillStore,
                          EzPlayerSkillStore? playerSkillStore,
                          IDialogOverlay? dialogOverlay,
                          INotificationOverlay? notifications,
                          EzLocalProfileService? localProfileService,
                          EzLocalProfileOnlinePullService? onlinePullService,
                          RulesetStore? rulesetStore,
                          EzExternalRulesetManagerDialog? externalRulesetManager,
                          EzDataRebuildDialog? rebuildDialog,
                          IPerformFromScreenRunner? performer)
        {
            EzDataRebuildSettingsSection.AddTo(this, backgroundDataStoreProcessor, skillStore, playerSkillStore, localProfileService?.Store, rebuildDialog);

            Add(new EzLocalProfileComputeButton
            {
                Text = EzSettingsProfile.LOCAL_PROFILE_COMPUTE,
                TooltipText = EzSettingsProfile.LOCAL_PROFILE_COMPUTE_TOOLTIP,
                Keywords = new[] { "local", "profile", "stats", "kps", "个人", "本地", "统计", "成绩" },
                Action = () => requestComputeLocalProfile(localProfileService, dialogOverlay, notifications),
            });

            Add(new SettingsButtonV2
            {
                Text = EzSettingsProfile.LOCAL_PROFILE_ONLINE_PULL,
                TooltipText = EzSettingsProfile.LOCAL_PROFILE_ONLINE_PULL_TOOLTIP,
                Keywords = new[] { "online", "bp", "most played", "osr", "下载", "拉取", "线上", "成绩", "谱面", "回放" },
                Action = () => requestOnlinePull(onlinePullService, localProfileService, rulesetStore, dialogOverlay, notifications),
            });

            Add(new SettingsButtonV2
            {
                Text = EzSettingsStrings.EXTERNAL_RULESET_MANAGER,
                TooltipText = EzSettingsStrings.EXTERNAL_RULESET_MANAGER_TOOLTIP,
                Keywords = new[] { "ruleset", "external", "mapping", "onlineid", "第三方", "规则集", "映射", "外部" },
                Action = () => externalRulesetManager?.ShowManager(),
            });

            latencyTrackerEnabled = ezConfig.GetBindable<bool>(Ez2Setting.InputAudioLatencyTracker);

            SettingsItemV2 latencyThresholdItem = new SettingsItemV2(new FormSliderBar<float>
            {
                Current = InputAudioLatencyTracker.AcousticThreshold,
                Caption = INPUT_AUDIO_LATENCY_THRESHOLD,
                HintText = INPUT_AUDIO_LATENCY_THRESHOLD_TOOLTIP,
                KeyboardStep = 1f,
                LabelFormat = value => $"{value:0} dB",
            });

            SettingsItemV2 latencyExitNotifyItem = new SettingsItemV2(new FormCheckBox
            {
                Current = InputAudioLatencyTracker.NotifyOnEarlyExit,
                Caption = INPUT_AUDIO_LATENCY_EXIT_NOTIFY,
                HintText = INPUT_AUDIO_LATENCY_EXIT_NOTIFY_TOOLTIP,
            });

            latencyThresholdVisibilityHandler = enabled =>
            {
                if (enabled.NewValue)
                {
                    latencyThresholdItem.Show();
                    latencyExitNotifyItem.Show();
                }
                else
                {
                    latencyThresholdItem.Hide();
                    latencyExitNotifyItem.Hide();
                }
            };
            latencyTrackerEnabled.BindValueChanged(latencyThresholdVisibilityHandler, true);

            AddRange(new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Current = ezConfig.GetBindable<bool>(Ez2Setting.EzSubFrameCorrectionEnabled),
                    Caption = EZ_SUB_FRAME_CORRECTION_ENABLED,
                    HintText = EZ_SUB_FRAME_CORRECTION_ENABLED_TOOLTIP,
                })
                {
                    Keywords = new[] { "sub", "frame", "correction", "latency", "input" }
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Current = latencyTrackerEnabled,
                    Caption = INPUT_AUDIO_LATENCY_TRACKER,
                    HintText = INPUT_AUDIO_LATENCY_TRACKER_TOOLTIP,
                })
                {
                    Keywords = new[] { "latency", "audio", "input" }
                },
                latencyThresholdItem,
                latencyExitNotifyItem,
                new SettingsItemV2(new FormCheckBox
                {
                    Current = ezConfig.GetBindable<bool>(Ez2Setting.EzJudgmentDiagEnabled),
                    Caption = EZ_JUDGMENT_DIAG_ENABLED,
                    HintText = EZ_JUDGMENT_DIAG_ENABLED_TOOLTIP,
                })
                {
                    Keywords = new[] { "judgment", "diag", "debug", "分析", "诊断" }
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Current = ezConfig.GetBindable<bool>(Ez2Setting.EzTimingTraceEnabled),
                    Caption = EZ_TIMING_TRACE_ENABLED,
                    HintText = EZ_TIMING_TRACE_ENABLED_TOOLTIP,
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Current = ezConfig.GetBindable<bool>(Ez2Setting.EzHudCameraEnabled),
                    Caption = EZ_HUD_CAMERA_ENABLED,
                    HintText = EZ_HUD_CAMERA_ENABLED_TOOLTIP,
                })
                {
                    Keywords = new[] { "camera", "webcam", "hud", "fps", "摄像头", "帧率" }
                },
                new SettingsItemV2(new FormEnumDropdown<EzDisplayOutputMode>
                {
                    Current = ezConfig.GetBindable<EzDisplayOutputMode>(Ez2Setting.DisplayOutputMode),
                    Caption = EZ_DISPLAY_OUTPUT_MODE,
                    HintText = EZ_DISPLAY_OUTPUT_MODE_TOOLTIP,
                })
                {
                    Keywords = new[] { "display", "10bit", "hdr", "d3d11", "色深", "显示", "原生" }
                },
                new SettingsItemV2(new FormSliderBar<double>
                {
                    Current = ezConfig.GetBindable<double>(Ez2Setting.DisplayOutputSdrExposure),
                    Caption = EZ_DISPLAY_OUTPUT_SDR_EXPOSURE,
                    HintText = EZ_DISPLAY_OUTPUT_SDR_EXPOSURE_TOOLTIP,
                    KeyboardStep = 0.05f,
                })
                {
                    Keywords = new[] { "display", "brightness", "sdr", "exposure", "明暗" }
                },
                new SettingsItemV2(new FormSliderBar<double>
                {
                    Current = ezConfig.GetBindable<double>(Ez2Setting.DisplayOutputHdrPaperWhiteNits),
                    Caption = EZ_DISPLAY_OUTPUT_HDR_PAPER_WHITE,
                    HintText = EZ_DISPLAY_OUTPUT_HDR_PAPER_WHITE_TOOLTIP,
                    KeyboardStep = 5f,
                })
                {
                    Keywords = new[] { "display", "hdr", "paper white", "nits", "亮度" }
                },
                new SettingsItemV2(new FormCheckBox
                {
                    Current = ezConfig.GetBindable<bool>(Ez2Setting.EzScoreRaceServiceEnabled),
                    Caption = EZ_SCORE_RACE_SERVICE_ENABLED,
                    HintText = EZ_SCORE_RACE_SERVICE_ENABLED_TOOLTIP,
                })
                {
                    Keywords = new[] { "race", "timeline", "角逐", "时间线", "fps" }
                },
                new SettingsItemV2(new FormEnumDropdown<EzReplayFeedMode>
                {
                    Current = ezConfig.GetBindable<EzReplayFeedMode>(Ez2Setting.EzScoreRaceFeedMode),
                    Caption = EZ_SCORE_RACE_FEED_MODE,
                    HintText = EZ_SCORE_RACE_FEED_MODE_TOOLTIP,
                })
                {
                    Keywords = new[] { "race", "feed", "batch", "stream", "角逐", "预建" }
                },
                new SettingsItemV2(new FormEnumDropdown<EzGcMode>
                {
                    Caption = EZ_GC_MODE,
                    HintText = EZ_GC_MODE_TOOLTIP,
                    Current = ezConfig.GetBindable<EzGcMode>(Ez2Setting.GcMode),
                })
                {
                    Keywords = new[] { "gc", "garbage", "collection", "server", "workstation", "stutter", "frame", "内存", "卡顿", "帧" }
                },
            });

            Add(new SettingsButtonV2
            {
                Text = EzAudioDriverLatencyScreen.BUTTON_TEXT,
                Action = () => performer?.PerformFromScreen(menu => menu.Push(new EzAudioDriverLatencyScreen())),
            });
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && latencyTrackerEnabled != null && latencyThresholdVisibilityHandler != null)
                latencyTrackerEnabled.ValueChanged -= latencyThresholdVisibilityHandler;

            base.Dispose(isDisposing);
        }

        private void requestComputeLocalProfile(
            EzLocalProfileService? localProfileService,
            IDialogOverlay? dialogOverlay,
            INotificationOverlay? notifications)
        {
            if (localProfileService == null || dialogOverlay == null)
            {
                notifications?.Post(new SimpleErrorNotification { Text = EzSettingsProfile.LOCAL_PROFILE_COMPUTE_FAILED });
                return;
            }

            if (localProfileService.IsComputing.Value)
            {
                notifications?.Post(new SimpleNotification { Text = EzSettingsProfile.LOCAL_PROFILE_COMPUTE_STARTED });
                return;
            }

            var counts = localProfileService.ScanUsernameCounts();

            if (counts.Count == 0)
            {
                if (!localProfileService.HasOnlineScoreContributions())
                {
                    notifications?.Post(new SimpleNotification { Text = EzSettingsProfile.LOCAL_PROFILE_NO_SCORES });
                    return;
                }

                runCompute(localProfileService, localProfileService.GetPreviouslyIncludedUsernames(), clearRebuild: false, notifications);
                return;
            }

            dialogOverlay.Push(new EzLocalProfileImportDialog(
                counts,
                localProfileService.GetPreviouslyIncludedUsernames(),
                (selected, clearRebuild) =>
                {
                    if (selected.Count == 0 && !localProfileService.HasOnlineScoreContributions()
                                            && (clearRebuild || localProfileService.GetPreviouslyIncludedUsernames().Count == 0))
                    {
                        notifications?.Post(new SimpleNotification { Text = EzSettingsProfile.LOCAL_PROFILE_NONE_SELECTED });
                        return;
                    }

                    runCompute(localProfileService, selected, clearRebuild, notifications);
                },
                selected => requestDeleteLocalProfile(localProfileService, dialogOverlay, notifications, selected)));
        }

        /// <summary>
        /// Confirm then run the exclusion. The import dialog has already closed by the time this is invoked
        /// (its button hides it), so cancelling the confirmation means reopening the dialog.
        /// </summary>
        private void requestDeleteLocalProfile(
            EzLocalProfileService localProfileService,
            IDialogOverlay dialogOverlay,
            INotificationOverlay? notifications,
            IReadOnlyList<string> selected)
        {
            if (selected.Count == 0)
                return;

            dialogOverlay.Push(new EzLocalProfileDeleteConfirmDialog(selected,
                () =>
                {
                    notifications?.Post(new SimpleNotification { Text = EzSettingsProfile.LOCAL_PROFILE_DELETE_BUSY });

                    localProfileService.ExcludeUsernamesAsync(selected).ContinueWith(t =>
                    {
                        if (t.IsFaulted)
                        {
                            notifications?.Post(new SimpleErrorNotification { Text = EzSettingsProfile.LOCAL_PROFILE_DELETE_FAILED });
                            return;
                        }

                        if (t.IsCanceled)
                            return;

                        var deleted = t.GetResultSafely();

                        notifications?.Post(new SimpleNotification
                        {
                            Text = deleted.Count > 0
                                ? LocalisableString.Format(EzSettingsProfile.LOCAL_PROFILE_DELETE_DONE.ToString(), string.Join(", ", deleted))
                                : EzSettingsProfile.LOCAL_PROFILE_DELETE_NONE,
                        });
                    });
                }));
        }

        private void runCompute(
            EzLocalProfileService localProfileService,
            IReadOnlyCollection<string> selected,
            bool clearRebuild,
            INotificationOverlay? notifications)
        {
            if (notifications == null)
            {
                // Clear & rebuild also prunes unchecked names; the incremental backfill leaves them alone.
                localProfileService.ComputeAsync(selected, clearRebuild, clearRebuild).ContinueWith(t => Schedule(() =>
                {
                    if (!t.IsFaulted && !t.IsCanceled)
                        localProfileService.ReloadFromDisk();
                }));
                return;
            }

            var notification = EzLocalProfileComputeNotification.Create();

            notifications.Post(notification);

            var progress = new EzLocalProfileComputeNotification.Forwarder(notification);

            localProfileService.ComputeAsync(selected, clearRebuild, clearRebuild, progress, notification.CancellationToken)
                               .ContinueWith(t => EzLocalProfileComputeNotification.Finish(t, localProfileService, notification, notifications));
        }

        private void requestOnlinePull(
            EzLocalProfileOnlinePullService? onlinePullService,
            EzLocalProfileService? localProfileService,
            RulesetStore? rulesetStore,
            IDialogOverlay? dialogOverlay,
            INotificationOverlay? notifications)
        {
            if (onlinePullService == null || rulesetStore == null || dialogOverlay == null)
            {
                notifications?.Post(new SimpleErrorNotification { Text = EzSettingsProfile.LOCAL_PROFILE_ONLINE_PULL_FAILED });
                return;
            }

            if (onlinePullService.IsPulling.Value)
            {
                notifications?.Post(new SimpleNotification { Text = EzSettingsProfile.LOCAL_PROFILE_ONLINE_PULL_BUSY });
                return;
            }

            dialogOverlay.Push(new EzLocalProfileOnlinePullDialog(
                rulesetStore,
                onlinePullService.PeekPullOffset,
                request =>
                {
                    if (onlinePullService.IsPulling.Value)
                    {
                        notifications?.Post(new SimpleNotification { Text = EzSettingsProfile.LOCAL_PROFILE_ONLINE_PULL_BUSY });
                        return;
                    }

                    if (notifications == null)
                    {
                        onlinePullService.PullAsync(request);
                        return;
                    }

                    var notification = EzLocalProfileOnlinePullNotification.Create();
                    notifications.Post(notification);

                    var progress = new EzLocalProfileOnlinePullNotification.Forwarder(notification);

                    onlinePullService.PullAsync(request, progress, notification.CancellationToken)
                                     .ContinueWith(t =>
                                     {
                                         var result = EzLocalProfileOnlinePullNotification.Finish(t, notification, notifications);

                                         if (result is { StatsRecorded: > 0 }
                                             && localProfileService is not null
                                             && !localProfileService.IsComputing.Value)
                                         {
                                             runCompute(localProfileService, localProfileService.GetPreviouslyIncludedUsernames(), clearRebuild: false, notifications);
                                         }
                                     });
                }));
        }

        internal static readonly LocalisableString EZ_EXPERIMENTAL_SECTION_HEADER = new EzLocalizationManager.EzLocalisableString(
            "实验性功能", "Experimental Features");

        internal static readonly LocalisableString EZ_DISPLAY_OUTPUT_MODE = new EzLocalizationManager.EzLocalisableString(
            "显示输出（实验性）", "Display output (experimental)");

        internal static readonly LocalisableString EZ_DISPLAY_OUTPUT_MODE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "Standard 与改这项之前相同。原生 10-bit 只提高色深，色域仍是现在的 SDR。HDR10 在 Direct3D 11 上按 BT.2020 + PQ 输出。"
            + "\n不改渲染器选择。改模式需完全重启。下方 SDR 明暗和 HDR 纸白立即生效（纸白 0 = 显示器全屏持续亮度）。",
            "Standard is unchanged. Native 10-bit is extra colour depth on the current SDR picture. HDR10 on Direct3D 11 is BT.2020 + PQ."
            + "\nRenderer choice is left alone. Changing the mode needs a full restart. SDR exposure and HDR paper white apply immediately (paper white 0 = monitor full-frame luminance).");

        internal static readonly LocalisableString EZ_DISPLAY_OUTPUT_SDR_EXPOSURE = new EzLocalizationManager.EzLocalisableString(
            "显示输出 SDR 明暗", "Display output SDR exposure");

        internal static readonly LocalisableString EZ_DISPLAY_OUTPUT_SDR_EXPOSURE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "SDR UI/游戏画面的明暗倍数（1 为不变）。与 Windows「SDR 内容亮度」可叠加。立即生效。",
            "SDR brightness multiplier for UI/gameplay (1 = unchanged). Works alongside Windows SDR content brightness. Applies immediately.");

        internal static readonly LocalisableString EZ_DISPLAY_OUTPUT_HDR_PAPER_WHITE = new EzLocalizationManager.EzLocalisableString(
            "HDR 纸白亮度 (nits)", "HDR paper white (nits)");

        internal static readonly LocalisableString EZ_DISPLAY_OUTPUT_HDR_PAPER_WHITE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "HDR 输出时，画面白色对应的亮度。0 使用当前显示器的全屏持续亮度（FFL）。手动最高 10000 nits。立即生效。",
            "Nits that HDR output assigns to scene white. 0 uses the monitor's full-frame luminance (FFL). Manual values go up to 10000 nits. Applies immediately.");

        internal static readonly LocalisableString EZ_SUB_FRAME_CORRECTION_ENABLED = new EzLocalizationManager.EzLocalisableString(
            "启用 Ez 子帧时序校正", "Enable Ez Sub-frame Timing Correction");

        internal static readonly LocalisableString EZ_SUB_FRAME_CORRECTION_ENABLED_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "子帧时序校正：利用前一帧的时钟值来补偿判断。"
            + "\n按键在上一次 FSC 时钟刷新和现在之间被按下；插值到实际按键时间。"
            + "\n可以理解为改用相对于上一帧的时间进行判定，而不是主时轴绝对时间。",
            "Sub-frame timing correction: compensate for judgment using previous frame's clock value."
            + "\nThe key was pressed between the last FSC clock update and now; interpolate to the actual press time."
            + "\nThis can be understood as using time relative to the previous frame for judgment, rather than the absolute time of the main timeline.");

        internal static readonly LocalisableString EZ_JUDGMENT_DIAG_ENABLED = new EzLocalizationManager.EzLocalisableString(
            "启用 Ez 判定诊断", "Enable Ez Judgment Diagnostics");

        internal static readonly LocalisableString EZ_JUDGMENT_DIAG_ENABLED_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "(研究功能)在游戏结束后，输出本局判定信息到.csv文件（含时钟漂移与 InputToJudgeMs：按键→判定检查耗时）。"
            + "\n默认输出路径：桌面/EzDiag/",
            "(Testing feature) Output judgment diagnostics to a .csv after the game ends "
            + "(clock drift columns + InputToJudgeMs: key → judgment-check latency)."
            + "\nDefault output path: Desktop/EzDiag/");

        internal static readonly LocalisableString EZ_TIMING_TRACE_ENABLED = new EzLocalizationManager.EzLocalisableString(
            "启用 Ez 结算流程时序追踪", "Enable Ez Results-Flow Timing Trace");

        internal static readonly LocalisableString EZ_TIMING_TRACE_ENABLED_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "(研究功能)在游戏结束时，把本局从开局到结算/退出的关键节点时序写入 .csv（列：WallMs / Tag / Extra）。"
            + "\n用于诊断结算界面卡住、HasCompleted 与 HasPassed 来回翻转等状态竞争。"
            + "\n默认输出路径：仓库目录下 diagnostics/；找不到仓库时退回桌面/EzDiag/。",
            "(Testing feature) On gameplay exit, writes the wallclock timeline of key lifecycle nodes"
            + " (gameplay start → results/exit) to a .csv (columns: WallMs / Tag / Extra)."
            + "\nUse it to diagnose a stalled results screen and HasCompleted / HasPassed completion races."
            + "\nDefault output path: <repo>/diagnostics/; falls back to Desktop/EzDiag/.");

        internal static readonly LocalisableString INPUT_AUDIO_LATENCY_TRACKER = new EzLocalizationManager.EzLocalisableString(
            "输入音频延迟追踪器", "Input Audio Latency Tracker");

        internal static readonly LocalisableString INPUT_AUDIO_LATENCY_TRACKER_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "(测试功能) 追踪按键 → Sample.Play → 输出路径 PCM 过阈值的闭环延迟（不含判定）。"
            + "Default / Shared / Exclusive / ASIO 均可用；局末弹统计，明细见 ez_runtime。"
            + "\nIn→Play：软件段；Play→Acou / In→Acou：混音进入当前输出驱动时过阈值（非麦克风）。"
            + "\n阈值用下方滑条，不写入配置。",
            "(Testing feature) Tracks key → Sample.Play → output-path PCM threshold latency (not judgment). "
            + "Works on Default / Shared / Exclusive / ASIO; summary after play, details in ez_runtime."
            + "\nIn→Play: software; Play→Acou / In→Acou: mixer PCM crosses threshold as it enters the active output driver (not a mic)."
            + "\nFor key→judgment latency, enable Ez Judgment Diagnostics CSV. "
            + "Threshold is the slider below; it is not saved.");

        internal static readonly LocalisableString INPUT_AUDIO_LATENCY_THRESHOLD = new EzLocalizationManager.EzLocalisableString(
            "输出路径阈值", "Output-path threshold");

        internal static readonly LocalisableString INPUT_AUDIO_LATENCY_THRESHOLD_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "dBFS。不写入配置，只在本次启动有效，重启回到 -22。"
            + "\n数值越低，越轻的打击音也能过阈值。",
            "dBFS. Not saved; this launch only, back to -22 after restart."
            + "\nLower values let quieter hitsounds cross the threshold.");

        internal static readonly LocalisableString INPUT_AUDIO_LATENCY_EXIT_NOTIFY = new EzLocalizationManager.EzLocalisableString(
            "中途退出也通知", "Also notify when leaving mid-play");

        internal static readonly LocalisableString INPUT_AUDIO_LATENCY_EXIT_NOTIFY_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "不写入配置，重启后关闭。"
            + "\n关闭时只在打完进结算、心流或快速轮换时弹汇总。打开后，中途退出也弹。",
            "Not saved; off again after restart."
            + "\nOff: toast only when a play reaches results, flow, or quick rotation. On: also toast when leaving mid-play.");

        internal static readonly LocalisableString EZ_HUD_CAMERA_ENABLED = new EzLocalizationManager.EzLocalisableString(
            "启用摄像头 HUD", "Enable Camera HUD");

        internal static readonly LocalisableString EZ_GC_MODE = new EzLocalizationManager.EzLocalisableString(
            "GC 类型（需重启）", "GC type (requires restart)");

        internal static readonly LocalisableString EZ_GC_MODE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "决定 .NET 的垃圾回收形态，只在进程启动时生效，改动后需重启客户端。"
            + "\nServer：每核一个堆、后台并行回收。任何大量分配的阶段（启动预加载、进选歌、进局、编辑器载大谱）"
            + "回收次数更少、单次暂停更短，但内存占用更高（默认）。"
            + "\nWorkstation：单堆、内存占用更低，但大量分配时 gen0/gen1 回收更频繁，"
            + "每次都会暂停主线程（含渲染）造成卡顿。"
            + "\n稳态低分配时两者差异很小；两者都会暂停主线程，Server 只是暂停更少、更短。"
            + "\n与官方设置里的「GC 延迟模式」不是同一项：那项改运行期的延迟策略，本项改启动期的 GC 形态。",
            "Selects the .NET garbage collector flavour. Applies only at process start; restart required."
            + "\nServer: a heap per core with background parallel collections. During any heavy-allocation phase"
            + " (startup preload, entering song select, entering play, loading a large map in the editor) it collects"
            + " less often and pauses shorter each time, at the cost of higher memory use (default)."
            + "\nWorkstation: single heap, lower memory, but heavy allocation triggers more frequent gen0/gen1"
            + " collections, each of which pauses the main thread (including rendering) and stutters."
            + "\nAt low steady-state allocation the two are nearly identical; both pause the main thread,"
            + " Server just pauses less often and for less time."
            + "\nThis is not the same as the official \"GC mode\" setting, which adjusts the runtime latency policy rather than the GC flavour.");

        internal static readonly LocalisableString EZ_HUD_CAMERA_ENABLED_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "默认关闭。关闭时不加载摄像头后端，不枚举设备，不打开摄像头，也不上传画面，对帧率没有影响。"
            + "\n皮肤里的摄像头组件只有打开此开关后才会工作。",
            "Off by default. While off, the camera backend is not loaded, devices are not enumerated, and no frames are captured or uploaded, so gameplay frame rate is unaffected."
            + "\nCamera components in a skin do nothing until this is enabled.");

        internal static readonly LocalisableString EZ_SCORE_RACE_SERVICE_ENABLED = new EzLocalizationManager.EzLocalisableString(
            "启用角逐/时间线全局服务", "Enable Score Race / Timeline Global Service");

        internal static readonly LocalisableString EZ_SCORE_RACE_SERVICE_ENABLED_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "关闭后不再进行选歌界面的本地成绩查询，以及进局时的 ghost 时间线构建。"
            + "\n角逐排行榜 / 分数对比 HUD 将不可用。"
            + "\n用于排查启动间全程帧率异常时，可跨多次冷启动做 A/B 对比。",
            "When disabled, skips local score queries on song select and ghost timeline builds when entering play."
            + "\nScore race / compare HUD components will not work."
            + "\nUse for A/B isolation of startup-wide FPS regressions across cold launches.");

        internal static readonly LocalisableString EZ_SCORE_RACE_FEED_MODE = new EzLocalizationManager.EzLocalisableString(
            "角逐时间线喂入模式", "Score Race Timeline Feed Mode");

        internal static readonly LocalisableString EZ_SCORE_RACE_FEED_MODE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "BatchAllEvents：进局前阻塞直至 ghost timeline 预建完成（默认）。"
            + "\nStreamByClock：进局不阻塞；timeline 后台就绪后 HUD 再按时钟插值。"
            + "\n仅在启用角逐服务时生效。",
            "BatchAllEvents: block PlayerLoader until ghost timelines are prebuilt (default)."
            + "\nStreamByClock: do not block entering play; HUD interpolates once timelines arrive."
            + "\nOnly applies when the score-race service is enabled.");
    }

    internal partial class EzLocalProfileComputeButton : SettingsButtonV2
    {
    }
}
