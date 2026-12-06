// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Threading;
using JetBrains.Annotations;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Development;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Online;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Scoring.Bonus;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.Configuration
{
    public class Ez2ConfigManager : IniConfigManager<Ez2Setting>, IGameplaySettings
    {
        public static readonly string LOGGER_NAME = "ez_runtime";
        protected override string Filename => "EzSkinSettings.ini";
        private readonly int[] commonKeyModes = { 4, 5, 6, 7, 8, 9, 10, 12, 14, 16, 18 };
        public float DefaultHitPosition = 180f;

        private static readonly ConcurrentDictionary<int, KeyModeColumnData> runtime_column_data = new ConcurrentDictionary<int, KeyModeColumnData>();

        private static readonly Dictionary<int, Ez2Setting> key_mode_to_column_color_setting = new Dictionary<int, Ez2Setting>
        {
            { 4, Ez2Setting.ColumnTypeOf4K },
            { 5, Ez2Setting.ColumnTypeOf5K },
            { 6, Ez2Setting.ColumnTypeOf6K },
            { 7, Ez2Setting.ColumnTypeOf7K },
            { 8, Ez2Setting.ColumnTypeOf8K },
            { 9, Ez2Setting.ColumnTypeOf9K },
            { 10, Ez2Setting.ColumnTypeOf10K },
            { 12, Ez2Setting.ColumnTypeOf12K },
            { 14, Ez2Setting.ColumnTypeOf14K },
            { 16, Ez2Setting.ColumnTypeOf16K },
            { 18, Ez2Setting.ColumnTypeOf18K },
        };

        private static readonly Dictionary<EzColumnType, Ez2Setting> column_type_to_setting = new Dictionary<EzColumnType, Ez2Setting>
        {
            [EzColumnType.A] = Ez2Setting.ColumnTypeA,
            [EzColumnType.B] = Ez2Setting.ColumnTypeB,
            [EzColumnType.S] = Ez2Setting.ColumnTypeS,
            [EzColumnType.E] = Ez2Setting.ColumnTypeE,
            [EzColumnType.P] = Ez2Setting.ColumnTypeP,
        };

        private static readonly string[] column_type_names =
        {
            nameof(EzColumnType.A),
            nameof(EzColumnType.B),
            nameof(EzColumnType.S),
            nameof(EzColumnType.E),
            nameof(EzColumnType.P),
        };

        private readonly Dictionary<EzColumnType, Bindable<Colour4>> columnColorBindables = new Dictionary<EzColumnType, Bindable<Colour4>>();
        private readonly Dictionary<(int keyMode, int columnIndex), ColumnBindings> columnBindings = new Dictionary<(int keyMode, int columnIndex), ColumnBindings>();
        private readonly Lock columnBindingsLock = new Lock();

        public event Action<int, int, EzColumnType>? ColumnTypeChanged;

        public Ez2ConfigManager(Storage storage)
            : base(storage)
        {
        }

        protected override void PerformLoad()
        {
            if (DebugUtils.IsNUnitRunning)
                return;

            base.PerformLoad();
        }

        protected override void InitialiseDefaults()
        {
            #region 全局游戏与界面设置

            SetDefault(Ez2Setting.ScalingGameMode, ScalingGameMode.Mania);
            SetDefault(Ez2Setting.GameplayObjectAntialiasing, false);
            SetDefault(Ez2Setting.PlayfieldWeatherEffect, WeatherEffect.None);
            SetDefault(Ez2Setting.PlayfieldWeatherIntensity, 1.0, 0.0, 1.0, 0.05);
            SetDefault(Ez2Setting.ScaleSkinElements, false);
            SetDefault(Ez2Setting.GameplayDisableCmdSpace, true);

            SetDefault(Ez2Setting.AccuracyCutoffS, 0.95, 0.95, 1, 0.005);
            SetDefault(Ez2Setting.AccuracyCutoffA, 0.9, 0.9, 1, 0.005);

            // 0 = 尚未设置，首次启动时用显示器刷新率写入
            SetDefault(Ez2Setting.FrameLimiterBase, EzFrameLimiter.UNINITIALISED_BASE, 60.0, 720.0, 1.0);
            SetDefault(Ez2Setting.UpdateFrameLimiter, FrameSync.Unlimited);
            SetDefault(Ez2Setting.EzAnalysisRecEnabled, true);
            SetDefault(Ez2Setting.EzAnalysisSqliteEnabled, true);
            SetDefault(Ez2Setting.AnalysisSystemSelection, string.Empty);
            SetDefault(Ez2Setting.SongSelectSkillSortAxis, string.Empty);
            SetDefault(Ez2Setting.SongSelectSkillGroupAxis, string.Empty);
            SetDefault(Ez2Setting.SongSelectSortDirection, SortDirection.Ascending);
            SetDefault(Ez2Setting.BeatmapDetailScoreModFilter, LeaderboardModFilter.None);
            SetDefault(Ez2Setting.HideMainMenuOnlineBanner, false);
            SetDefault(Ez2Setting.BackgroundWeatherEffect, WeatherEffect.None);
            SetDefault(Ez2Setting.BackgroundWeatherIntensity, 1.0, 0.0, 1.0, 0.05);
            SetDefault(Ez2Setting.MainMenuWeatherEnabled, true);
            SetDefault(Ez2Setting.MenuLogoPath, @"Menu/logo");
            SetDefault(Ez2Setting.MenuLogoText, "(´・ω・｀),120");
            SetDefault(Ez2Setting.MenuLogoVisualisationStyle, EzLogoVisualisationStyle.RadialBars);
            SetDefault(Ez2Setting.ToolbarMusicPlayerStyle, EzToolbarMusicPlayerStyle.B);
            SetDefault(Ez2Setting.MenuLogoBackdropStyle, EzLogoBackdropStyle.Acrylic);
            SetDefault(Ez2Setting.MenuLogoBackdropColour, Colour4.FromHex("ff66ab"));
            SetDefault(Ez2Setting.MenuLogoBackdropBlur, 10.0, 0.0, 40.0, 1.0);
            SetDefault(Ez2Setting.MenuLogoBackdropOpacity, 1.0, 0.0, 1.0, 0.01);
            SetDefault(Ez2Setting.SongSelectUseEzBackground, false);
            SetDefault(Ez2Setting.BackgroundWeatherAnimationSpeed, 1.0, 0.0, 10.0, 0.1);
            SetDefault(Ez2Setting.NotificationBehaviour, EzNotificationBehaviour.Normal);
            SetDefault(Ez2Setting.ScreenshotAction, EzScreenshotAction.SaveAndCopy);
            SetDefault(Ez2Setting.HitObjectLifetimeUsesOwnTime, !DebugUtils.IsNUnitRunning);
            SetDefault(Ez2Setting.ManiaSkipEmptyEdgeColumns, false);
            SetDefault(Ez2Setting.ScratchAxisEnabled, false);
            SetDefault(Ez2Setting.CatchScratchEz2Enabled, false);
            // 格式：guid|axisIndex（多设备）；兼容旧版纯数字轴下标
            SetDefault(Ez2Setting.ScratchAxisL, string.Empty);
            SetDefault(Ez2Setting.ScratchAxisR, string.Empty);
            SetDefault(Ez2Setting.ScratchAxisDeadzone, 0.005, 0.001, 0.01, 0.001);
            SetDefault(Ez2Setting.ScratchAxisStopThreshold, 30, 10, 150);
            SetDefault(Ez2Setting.CatchScratchDashEnterAcceleration, 0.0005, 0.0001, 0.0010, 0.00005);
            SetDefault(Ez2Setting.CatchScratchDashExitVelocity, 0.00010, 0.00010, 0.00020, 0.00001);
            SetDefault(Ez2Setting.ScratchAxisInvert, false);
            SetDefault(Ez2Setting.SkipWithGameplayKeys, true);
            SetDefault(Ez2Setting.PlayfieldWeatherAnimationSpeed, 1.0, 0.0, 10.0, 0.1);

            SetDefault(Ez2Setting.WeatherDesertHeatAmplitude, 4.0, 0.0, 32.0, 0.1);
            SetDefault(Ez2Setting.WeatherDesertHeatScale, 0.5, 0.1, 8.0, 0.1);
            SetDefault(Ez2Setting.WeatherDesertHeatTint, 0.15, 0.0, 1.0, 0.01);

            SetDefault(Ez2Setting.WeatherUnderwaterScale, 0.1, 0.1, 1.0, 0.01);
            SetDefault(Ez2Setting.WeatherUnderwaterBrightness, 0.65, 0.0, 2.0, 0.05);
            SetDefault(Ez2Setting.WeatherUnderwaterTint, 0.2, 0.0, 1.0, 0.01);

            SetDefault(Ez2Setting.WeatherOvercastRainDensity, 0.2, 0.0, 1.0, 0.01);
            SetDefault(Ez2Setting.WeatherOvercastRainWind, 4.5, -10.0, 10.0, 0.05);
            SetDefault(Ez2Setting.WeatherOvercastRainCloudiness, 0.4, 0.0, 1.0, 0.01);

            SetDefault(Ez2Setting.WeatherLightCurtainScale, 1.0, 0.1, 8.0, 0.1);
            SetDefault(Ez2Setting.WeatherLightCurtainBrightness, 0.5, 0.0, 2.0, 0.05);
            SetDefault(Ez2Setting.WeatherLightCurtainFalloff, 2.0, 0.1, 8.0, 0.1);
            SetDefault(Ez2Setting.WeatherLightCurtainSway, 1, 0.0, 1.0, 0.01);

            SetDefault(Ez2Setting.TurboMode, false);
            SetDefault(Ez2Setting.TurboModeSnapshot, string.Empty);
            SetDefault(Ez2Setting.FlowMode, false);

            SetDefault(Ez2Setting.QuickRotationEnabled, false);
            SetDefault(Ez2Setting.QuickRotationDifficultyTolerance, 0.5, 0.1, 2.0, 0.1);
            SetDefault(Ez2Setting.QuickRotationCrossKeyMode, false);
            SetDefault(Ez2Setting.QuickRotationCandidateCount, 5, 3, 6);

            SetDefault(Ez2Setting.StoryboardAutoVideoSize, false);
            SetDefault(Ez2Setting.MaterialUiMode, EzMaterialUiMode.LiquidGlass);

            // 以下默认值的液态玻璃：轻磨砂、窄而强的边缘透镜、极轻色散、明亮窄镜面、
            // 低染色高通透。模糊核半径约为 2.15σ，σ=6 时核半径 ~13px，折射强度 14 的位移
            // 比值约 1.1，边缘弯折才看得见；σ 再大就会把可折射的细节抹平。
            SetDefault(Ez2Setting.MaterialUiBlur, 8.0, 0.0, 40.0, 1.0);
            SetDefault(Ez2Setting.MaterialGlassRefractionDepth, 20.0, 0.0, 60.0, 1.0);
            SetDefault(Ez2Setting.MaterialGlassRefractionStrength, 10.0, 0.0, 24.0, 0.5);
            SetDefault(Ez2Setting.MaterialGlassChromatic, 0.25, 0.0, 1.0, 0.01);
            SetDefault(Ez2Setting.MaterialGlassEdgeHighlight, 0.2, 0.0, 1.0, 0.01);
            SetDefault(Ez2Setting.MaterialGlassInnerShadow, 0.2, 0.0, 1.0, 0.01);
            SetDefault(Ez2Setting.MaterialGlassTintStrength, 0.25, 0.0, 1.0, 0.01);
            SetDefault(Ez2Setting.MaterialGlassEdgeSaturation, 0.5, 0.0, 1.0, 0.01);
            SetDefault(Ez2Setting.UiFontDefault, string.Empty);
            SetDefault(Ez2Setting.UiFontDefaultBold, false);
            SetDefault(Ez2Setting.UiFontDefaultItalic, false);
            SetDefault(Ez2Setting.UiFontDefaultLocalized, string.Empty);
            SetDefault(Ez2Setting.UiFontTitleAlternate, string.Empty);
            SetDefault(Ez2Setting.UiFontTitleAlternateBold, false);
            SetDefault(Ez2Setting.UiFontTitleAlternateItalic, false);
            SetDefault(Ez2Setting.UiFontTitleAlternateLocalized, string.Empty);
            SetDefault(Ez2Setting.UiFontNumeric, string.Empty);
            SetDefault(Ez2Setting.UiFontNumericBold, false);
            SetDefault(Ez2Setting.UiFontNumericItalic, false);
            SetDefault(Ez2Setting.UiFontGameplay, string.Empty);
            SetDefault(Ez2Setting.UiFontGameplayBold, false);
            SetDefault(Ez2Setting.UiFontGameplayItalic, false);
            SetDefault(Ez2Setting.UiFontEmoji, string.Empty);
            SetDefault(Ez2Setting.DesktopPetEnabled, false);
            SetDefault(Ez2Setting.DesktopPetPack, "Default");
            SetDefault(Ez2Setting.DesktopPetScale, 0.4, 0.25, 3.0, 0.05);
            SetDefault(Ez2Setting.DesktopPetPositionX, 0.90f);
            SetDefault(Ez2Setting.DesktopPetPositionY, 0.82f);
            SetDefault(Ez2Setting.DesktopPetShowOnMenu, true);
            SetDefault(Ez2Setting.DesktopPetShowOnSongSelect, true);
            SetDefault(Ez2Setting.DesktopPetShowOnGameplay, true);
            SetDefault(Ez2Setting.DesktopPetShowOnResults, true);
            SetDefault(Ez2Setting.DesktopPetLive2DLipSync, false);
            SetDefault(Ez2Setting.KeySoundPreviewMode, KeySoundPreviewMode.Off);
            SetDefault(Ez2Setting.BeatmapPreviewMode, EzBeatmapPreviewMode.Static);
            SetDefault(Ez2Setting.BeatmapPreviewModeMania, EzBeatmapPreviewMode.StaticFullMap);
            SetDefault(Ez2Setting.BeatmapPreviewDensity, 1.0, 0.1, 5.0, 0.05);
            // 宽或高 <= 0 表示对应轴未手动调整，打开时使用默认宽度 / 最大高度。
            SetDefault(Ez2Setting.BeatmapPreviewPanelSize, new Size(-1, -1), null);
            SetDefault(Ez2Setting.EditorSyncTimelineSpacing, true);
            SetDefault(Ez2Setting.GameplayDivisorNoteColouring, false);
            SetDefault(Ez2Setting.EditorDivisorNoteColouring, false);
            SetDefault(Ez2Setting.SkinEditorHudSnapEnabled, false);
            SetDefault(Ez2Setting.SkinEditorHudSnapDistance, 20, 10, 50, 5);
            SetDefault(Ez2Setting.SkinEditorHudSnapPixelFlush, false);
            SetDefault(Ez2Setting.SkinEditorComponentPickerX, 0.5f);
            SetDefault(Ez2Setting.SkinEditorColouringPreviewerX, 0f);

            SetDefault(Ez2Setting.EzAnalysisFilter, false);
            SetDefault(Ez2Setting.EzSelectCsMode, string.Empty);
            SetDefault(Ez2Setting.ColumnTypeListSelect, 4);

            // Ez 技能：默认与 EzDanAlgorithm.LN_CHART_MIN_HOLD_OBJECTS 一致。
            SetDefault(Ez2Setting.SkillLnChartMinHoldObjects, 150, 0, 1000);
            SetDefault(Ez2Setting.SkillDanFanatic, false);

            // SunnySR 计算的两个系数。默认值就是落库所用的值；改动属于用户对算法的永久修订，不触发版本换代。
            SetDefault(Ez2Setting.SsrRescaleThreshold, 8.0, 6.0, 10.0, 1.0);
            SetDefault(Ez2Setting.SsrLnMultiplier, 5.5, 2.0, 8.0, 0.5);

            // 落库所用的那组系数。默认等于上一行的默认值，所以已有库不会被判成待重算。
            SetDefault(Ez2Setting.SsrAppliedRescaleThreshold, 8.0, 6.0, 10.0, 1.0);
            SetDefault(Ez2Setting.SsrAppliedLnMultiplier, 5.5, 2.0, 8.0, 0.5);

            #endregion

            #region 音频与输入

            SetDefault(Ez2Setting.AsioSampleRate, AudioOutputDefaults.DEFAULT_SAMPLE_RATE);
            SetDefault(Ez2Setting.AsioBitDepth, 24);
            SetDefault(Ez2Setting.AsioBufferSize, AudioOutputDefaults.DEFAULT_ASIO_BUFFER_SIZE);
            SetDefault(Ez2Setting.AsioUseExternalPCM, true);
            SetDefault(Ez2Setting.WasapiExclusiveBufferMs, AudioOutputDefaults.WASAPI_EXCLUSIVE_AUTO);

            SetDefault(Ez2Setting.OffsetPlusMania, 0.0, -200.0, 200.0, 1.0);
            SetDefault(Ez2Setting.OffsetPlusNonMania, 0.0, -200.0, 200.0, 1.0);
            SetDefault(Ez2Setting.StdJudgeMode, EzEnumJudgeMode.Lazer);

            #endregion

            #region 皮肤与舞台资源

            SetDefault(Ez2Setting.GlobalTextureName, 4);
            SetDefault(Ez2Setting.GameThemeName, EzGameThemeNames.DEFAULT);
            SetDefault(Ez2Setting.LayoutSetName, EzModifyPath.LAYOUT_SET_DEFAULT);
            SetDefault(Ez2Setting.NoteSetName, "lucenteclat");
            SetDefault(Ez2Setting.StageName, "Celeste_Lumiere");
            SetDefault(Ez2Setting.StagePanelEnabled, true);
            SetDefault(Ez2Setting.StageBackground, string.Empty);
            SetDefault(Ez2Setting.StageBackgroundColour, Colour4.White);
            SetDefault(Ez2Setting.ColumnLightName, "EzColumnLight");

            // 默认不覆盖：各 stage layout 里的 judgementLine 决定画哪张，这里留空。
            SetDefault(Ez2Setting.JudgementLineName, string.Empty);

            SetDefault(Ez2Setting.ColumnWidthStyle, ColumnWidthStyle.EzSkinOnly);
            SetDefault(Ez2Setting.ColumnWidth, 76, 5, 400.0, 1.0);
            SetDefault(Ez2Setting.SpecialFactor, 1.2, 0.5, 2.0, 0.1);

            SetDefault(Ez2Setting.HitPositionGlobalEnable, false);
            SetDefault(Ez2Setting.EzSkinJsonAutoApplyOnSkinChange, false);

            // 启动时读取一次（见 SkinManager.ScriptedSkinsEnabled），改动需重启生效。
            SetDefault(Ez2Setting.EnableScriptedSkins, false);
            SetDefault(Ez2Setting.HitPosition, DefaultHitPosition, 0, 500, 1.0);
            SetDefault(Ez2Setting.HitTargetFloatFixed, 6, 0, 10, 0.1);
            SetDefault(Ez2Setting.HitTargetAlpha, 0.6, 0, 1, 0.01);
            SetDefault(Ez2Setting.HitTargetColouringEnabled, false);
            SetDefault(Ez2Setting.NoteHeightScaleToWidth, 1, 0.1, 10, 0.1);
            SetDefault(Ez2Setting.NoteCornerRadius, 5, 0.0, 80, 1);
            SetDefault(Ez2Setting.NoteTrackLineHeight, 300, 0, 1000, 5.0);

            #endregion

            #region 列着色与配色系统

            SetDefault(Ez2Setting.ColumnDim, 0.5, 0.0, 1, 0.01);
            SetDefault(Ez2Setting.ColumnBlur, 0.3, 0.0, 1, 0.01);

            SetDefault(Ez2Setting.ColorSettingsEnabled, true);
            SetDefault(Ez2Setting.ColouringMode, EzColouringMode.True);
            SetDefault(Ez2Setting.ColouringRange, EzColouringRange.Gray);
            SetDefault(Ez2Setting.ColouringStrength, 0.0, 0.0, 255.0, 1.0);
            SetDefault(Ez2Setting.ColumnTypeA, Colour4.FromHex("#F5F5F5"));
            SetDefault(Ez2Setting.ColumnTypeB, Colour4.FromHex("#648FFF"));
            SetDefault(Ez2Setting.ColumnTypeS, Colour4.FromHex("#FF4A4A"));
            SetDefault(Ez2Setting.ColumnTypeE, Colour4.FromHex("#FF4A4A"));
            SetDefault(Ez2Setting.ColumnTypeP, Colour4.FromHex("#72FF72"));

            initializeColumnTypeDefaults();

            // Pre-populate caches for all common key modes to avoid lazy loading delays
            foreach (int keyMode in commonKeyModes)
            {
                GetColumnTypes(keyMode);
                GetSpecialColumnsBoolList(keyMode);
            }

            #endregion

            #region Mania 专属行为

            initializeManiaDefaults();

            #endregion

            #region 服务器与账号

            SetDefault(Ez2Setting.ServerPreset, ServerPreset.g0v0);
            SetDefault(Ez2Setting.CustomApiUrl, string.Empty);
            SetDefault(Ez2Setting.CustomWebsiteUrl, string.Empty);
            SetDefault(Ez2Setting.CustomClientId, string.Empty);
            SetDefault(Ez2Setting.CustomClientSecret, string.Empty);
            SetDefault(Ez2Setting.CustomSpectatorUrl, string.Empty);
            SetDefault(Ez2Setting.CustomMultiplayerUrl, string.Empty);
            SetDefault(Ez2Setting.CustomMetadataUrl, string.Empty);

            // 每个服务器对应的登录账号
            SetDefault(Ez2Setting.ServerOfficialUsername, string.Empty);
            SetDefault(Ez2Setting.ServerOfficialToken, string.Empty);
            SetDefault(Ez2Setting.ServerGuUsername, string.Empty);
            SetDefault(Ez2Setting.ServerGuToken, string.Empty);
            SetDefault(Ez2Setting.ServerManualUsername, string.Empty);
            SetDefault(Ez2Setting.ServerManualToken, string.Empty);
            SetDefault(Ez2Setting.PixivAllowR18, false);
            SetDefault(Ez2Setting.PixivLandscapeOnly, true);
            SetDefault(Ez2Setting.PixivAccountWhitelist, string.Empty);
            SetDefault(Ez2Setting.PixivAccountBlacklist, string.Empty);
            SetDefault(Ez2Setting.PixivTagInclude, string.Empty);
            SetDefault(Ez2Setting.PixivTagExclude, string.Empty);
            SetDefault(Ez2Setting.PixivAutoDownloadEnabled, false);
            SetDefault(Ez2Setting.PixivApiProxyBaseUrl, string.Empty);

            #endregion

            #region 实验性功能

            SetDefault(Ez2Setting.GcMode, EzGcMode.Server);
            SetDefault(Ez2Setting.InputAudioLatencyTracker, false);
            SetDefault(Ez2Setting.ExperimentalLocalAccount, false);

            SetDefault(Ez2Setting.EzJudgmentDiagEnabled, false);
            SetDefault(Ez2Setting.EzSubFrameCorrectionEnabled, false);
            SetDefault(Ez2Setting.EzTimingTraceEnabled, false);
            SetDefault(Ez2Setting.EzScoreRaceServiceEnabled, true);
            SetDefault(Ez2Setting.EzScoreRaceFeedMode, EzReplayFeedMode.BatchAllEvents);
            SetDefault(Ez2Setting.EzHudCameraEnabled, false);
            SetDefault(Ez2Setting.DisplayOutputMode, EzDisplayOutputMode.Standard);
            SetDefault(Ez2Setting.DisplayOutputSdrExposure, 1.0, 0.5, 2.0, 0.01);
            SetDefault(Ez2Setting.DisplayOutputHdrPaperWhiteNits, 0.0, 0.0, 10000.0, 1.0);

            #endregion
        }

        private void initializeManiaDefaults()
        {
            SetDefault(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.Lazer);
            SetDefault(Ez2Setting.ManiaHealthMode, EzEnumHealthMode.Lazer);
            SetDefault(Ez2Setting.BmsPoorHitResultEnable, !DebugUtils.IsNUnitRunning);
            SetDefault(Ez2Setting.JudgePrecedence, EzEnumJudgePrecedence.Earliest);
            SetDefault(Ez2Setting.ScoreBonusTendency, EzScoreBonusTendency.LowErrorRate);
            SetDefault(Ez2Setting.ScoreBonusCrossMs, EzScoreBonusFormula.OFFSET_CROSS_MS, 11, 64, 1.0);
            SetDefault(Ez2Setting.ManiaBarLinesBool, true);

            SetDefault(Ez2Setting.ManiaPseudo3DRotation, 0.0, 0.0, 75.0, 1.0);
            SetDefault(Ez2Setting.ManiaHoldTailAlpha, 1.0, 0.0, 1.0, 0.01);
            // UI 0-8，除 32 得到节拍；0 关闭投皮额外负担，默认 4 = 4/32 = 2/16。旧存档 >8 的像素值钳回默认 4。
            SetDefault(Ez2Setting.ManiaHoldTailMaskGradientHeight, 0.0, 0.0, 8.0, 1.0);
            SetDefault(Ez2Setting.ManiaLNGradientEnable, true);
            SetDefault(Ez2Setting.ManiaHoldTailMaskDynamicEnable, false);
        }

        #region 列类型管理

        private void initializeColumnTypeDefaults()
        {
            foreach (int keyMode in commonKeyModes)
            {
                if (key_mode_to_column_color_setting.TryGetValue(keyMode, out var setting))
                {
                    EzColumnType[] defaultTypes = getDefaultColumnTypes(keyMode);
                    SetDefault(setting, string.Join(",", defaultTypes));
                }
            }
        }

        private static EzColumnType[] getDefaultColumnTypes(int keyMode)
        {
            var defaults = new EzColumnType[keyMode];

            for (int i = 0; i < keyMode; i++)
                defaults[i] = EzColumnTypeManager.GetColumnType(keyMode, i);

            return defaults;
        }

        public void SetColumnType(int keyMode, int columnIndex, EzColumnType colorType)
        {
            setColumnTypeInternal(keyMode, columnIndex, colorType, syncBindable: true);
        }

        private static Ez2Setting getColumnTypeListSetting(int keyMode)
        {
            if (key_mode_to_column_color_setting.TryGetValue(keyMode, out var setting))
                return setting;

            throw new NotSupportedException($"不支持 {keyMode} 键位模式");
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 从当前配置读取实时游玩环境快照（等同 <see cref="ResolveEnvironment"/> + <see cref="ReplayRunPurpose.ForLive"/>）。
        /// </summary>
        public GameplayEnvironment GetGameplayEnvironment(RulesetInfo? ruleset = null) => ResolveEnvironment(ReplayRunPurpose.ForLive, ruleset: ruleset);

        /// <summary>
        /// 统一环境解析：Purpose 决定 JudgeMode/HealthMode 来源；score 可选。
        /// </summary>
        /// <param name="purpose">
        /// <see cref="ReplayRunPurpose.ForStored"/>：读 score 嵌入 JudgeMode/HealthMode（无嵌入时 Mania 回退 Lazer）。
        /// <see cref="ReplayRunPurpose.ForLive"/>：读当前全局配置，判定轨按规则集取。
        /// </param>
        /// <param name="score">可选；ForStored 时用于嵌入模式查询，并作为规则集来源。</param>
        /// <param name="ignoreOffset">
        /// 为 true 时强制 offset = 0（Session / 分析的 <see cref="ReplayRunPurpose.ForLive"/>）。
        /// 省略时：<see cref="ReplayRunPurpose.ForStored"/> 恒为 0；<see cref="ReplayRunPurpose.ForLive"/> 读全局设置。
        /// </param>
        /// <param name="ruleset">可选；score 为 null 时用于解析 live 判定轨的规则集（如无成绩的本地 Mania 局）。</param>
        public GameplayEnvironment ResolveEnvironment(ReplayRunPurpose purpose, ScoreInfo? score = null, bool ignoreOffset = false, RulesetInfo? ruleset = null)
        {
            int rulesetId = score?.Ruleset.OnlineID ?? ruleset?.OnlineID ?? -1;
            var live = readLiveGameplayEnvironment(rulesetId);

            GameplayEnvironment resolved = purpose switch
            {
                ReplayRunPurpose.ForStored => resolveStoredModes(live, score, rulesetId),
                _ => live,
            };

            double offsetMania = purpose == ReplayRunPurpose.ForStored || ignoreOffset ? 0 : live.OffsetPlusMania;
            double offsetNonMania = purpose == ReplayRunPurpose.ForStored || ignoreOffset ? 0 : live.OffsetPlusNonMania;

            return resolved with
            {
                OffsetPlusMania = offsetMania,
                OffsetPlusNonMania = offsetNonMania,
            };
        }

        private GameplayEnvironment readLiveGameplayEnvironment(int rulesetId) => new GameplayEnvironment
        {
            JudgeMode = resolveLiveJudgeMode(rulesetId),
            HealthMode = Get<EzEnumHealthMode>(Ez2Setting.ManiaHealthMode),
            JudgePrecedence = Get<EzEnumJudgePrecedence>(Ez2Setting.JudgePrecedence),
            OffsetPlusMania = Get<double>(Ez2Setting.OffsetPlusMania),
            OffsetPlusNonMania = Get<double>(Ez2Setting.OffsetPlusNonMania),
            BmsPoorHitResultEnable = Get<bool>(Ez2Setting.BmsPoorHitResultEnable),
        };

        /// <summary>
        /// live 判定轨按规则集取：Mania/BMS 读 Mania 档，Osu 读 std 判定轨，其余默认 Lazer。
        /// </summary>
        private EzEnumJudgeMode resolveLiveJudgeMode(int rulesetId) => normalizeJudgeMode(rulesetId switch
        {
            3 => Get<EzEnumJudgeMode>(Ez2Setting.ManiaJudgeMode),
            0 => Get<EzEnumJudgeMode>(Ez2Setting.StdJudgeMode),
            _ => EzEnumJudgeMode.Lazer,
        });

        /// <summary>
        /// 已保存配置里可能残留已淘汰的枚举值（例如 Mania Classic 的 38）。未定义值回退 StableClassic：
        /// 留到下游会让窗口表落空、全判 Miss。只做内存回退，不改写已保存配置。
        /// </summary>
        private static EzEnumJudgeMode normalizeJudgeMode(EzEnumJudgeMode mode) => Enum.IsDefined(mode) ? mode : EzEnumJudgeMode.StableClassic;

        private static GameplayEnvironment resolveStoredModes(GameplayEnvironment live, ScoreInfo? score, int rulesetId)
        {
            if (score?.GameplayEnvironmentSnapshot is { } snapshot)
            {
                return snapshot with
                {
                    OffsetPlusMania = 0,
                    OffsetPlusNonMania = 0,
                    ApplyInputOffsetViaReplayFrameShift = false,
                };
            }

            if (score != null && score.TryGetManiaGameplayModes(out int judgeMode, out int healthMode))
            {
                return live with
                {
                    JudgeMode = (EzEnumJudgeMode)judgeMode,
                    HealthMode = (EzEnumHealthMode)healthMode,
                };
            }

            if (score != null && score.TryGetStdGameplayMode(out int stdMode))
            {
                return live with
                {
                    JudgeMode = (EzEnumJudgeMode)stdMode,
                };
            }

            if (rulesetId == 3)
            {
                return live with
                {
                    JudgeMode = EzEnumJudgeMode.Lazer,
                    HealthMode = EzEnumHealthMode.Lazer,
                };
            }

            if (rulesetId == 0)
            {
                // 无成绩但已知按 osu 解析：ForStored 不得回读实时判定轨。
                return live with
                {
                    JudgeMode = EzEnumJudgeMode.Lazer,
                };
            }

            return live;
        }

        /// <summary>
        /// 列宽风格换算到单列宽度时的系数：全局总宽度按 <c>10 / keyMode</c> 摊到每列，其余风格为 1。
        /// </summary>
        /// <remarks>
        /// 实际列宽由 <c>ManiaPlayfieldLayoutHelper.CalculateColumnSize</c> 应用该系数；note 尺寸等按同一条规则换算，
        /// 否则宽度随风格变化而高度不变，note 会被压扁。
        /// </remarks>
        public float GetColumnWidthStyleScale(int keyMode)
        {
            if (keyMode <= 0)
                return 1;

            return Get<ColumnWidthStyle>(Ez2Setting.ColumnWidthStyle) == ColumnWidthStyle.GlobalTotalWidth
                ? 10f / keyMode
                : 1f;
        }

        /// <summary>
        /// 获取列宽
        /// </summary>
        /// <param name="keyMode">总key数</param>
        /// <param name="index">第N列的列号，从0开始。如果留空，则直接返回面板的总列宽</param>
        /// <param name="isEzSpaceMixMode">可选项。供Space Mix的13k模式专用，忽略最后一列宽度。</param>
        /// <returns></returns>
        [UsedImplicitly]
        public float GetColumnWidth(int keyMode, int? index = null, bool isEzSpaceMixMode = false)
        {
            // Hot path: read runtime compact data once and operate on locals only.
            double baseWidth = Get<double>(Ez2Setting.ColumnWidth);
            double specialFactor = Get<double>(Ez2Setting.SpecialFactor);

            int forMode = isEzSpaceMixMode && keyMode == 14
                ? keyMode - 1
                : keyMode;

            var data = getOrBuildKeyModeColumnData(keyMode);
            byte[] types = data.Types;
            ulong mask = data.SpecialMask;

            if (index != null)
            {
                int i = index.Value;

                if (i < types.Length)
                {
                    bool isSpecial = i < 64
                        ? ((mask >> i) & 1UL) != 0UL
                        : types[i] == (byte)EzColumnType.S;

                    return (float)(baseWidth * (isSpecial ? specialFactor : 1.0));
                }
            }

            // Use double accumulator for precision then cast once.
            double total = 0.0;

            int upto = Math.Min(forMode, types.Length);
            int uptoMask = Math.Min(upto, 64);

            // Handle indices < 64 using mask (very fast bit ops).
            for (int i = 0; i < uptoMask; i++)
            {
                bool isSpecial = ((mask >> i) & 1UL) != 0UL;
                total += baseWidth * (isSpecial ? specialFactor : 1.0);
            }

            // Handle remaining indices (if any) by checking the types array.
            for (int i = uptoMask; i < upto; i++)
            {
                bool isSpecial = types[i] == (byte)EzColumnType.S;
                total += baseWidth * (isSpecial ? specialFactor : 1.0);
            }

            return (float)total;
        }

        [UsedImplicitly]
        public Colour4 GetColumnColorByType(EzColumnType colorType)
        {
            return Get<Colour4>(getColorSetting(colorType));
        }

        [UsedImplicitly]
        public Colour4 GetColumnColor(int keyMode, int columnIndex)
        {
            EzColumnType colorType = GetColumnType(keyMode, columnIndex);
            return Get<Colour4>(getColorSetting(colorType));
        }

        [UsedImplicitly]
        public Bindable<EzColumnType> GetColumnTypeBindable(int keyMode, int columnIndex)
        {
            lock (columnBindingsLock)
                return getOrCreateColumnBindings(keyMode, columnIndex).TypeBindable;
        }

        [UsedImplicitly]
        public Bindable<bool> GetSpecialColumnBindable(int keyMode, int columnIndex)
        {
            lock (columnBindingsLock)
                return getOrCreateColumnBindings(keyMode, columnIndex).SpecialBindable;
        }

        [UsedImplicitly]
        public Bindable<Colour4> GetColumnColorBindableByType(EzColumnType colorType)
        {
            lock (columnBindingsLock)
                return getOrCreateColumnColorBindableByType(colorType);
        }

        [UsedImplicitly]
        public Bindable<Colour4> GetColumnColorBindable(int keyMode, int columnIndex)
        {
            lock (columnBindingsLock)
                return getOrCreateColumnBindings(keyMode, columnIndex).ColourBindable;
        }

        [UsedImplicitly]
        public bool IsSpecialColumn(int keyMode, int columnIndex)
        {
            return GetColumnType(keyMode, columnIndex) == EzColumnType.S;
        }

        public bool IsSpecialColumnFast(int keyMode, int columnIndex)
        {
            if (runtime_column_data.TryGetValue(keyMode, out var data))
            {
                if (columnIndex < data.Length)
                {
                    if (columnIndex < 64)
                    {
                        return ((data.SpecialMask >> columnIndex) & 1UL) != 0UL;
                    }

                    return data.Types[columnIndex] == (byte)EzColumnType.S;
                }
            }

            return EzColumnTypeManager.GetColumnType(keyMode, columnIndex) == EzColumnType.S;
        }

        public bool[] GetSpecialColumnsBoolList(int keyMode)
        {
            KeyModeColumnData data = getOrBuildKeyModeColumnData(keyMode);

            bool[] result = new bool[data.Length];
            int uptoMask = Math.Min(data.Length, 64);

            for (int i = 0; i < uptoMask; i++)
                result[i] = ((data.SpecialMask >> i) & 1UL) != 0UL;

            for (int i = uptoMask; i < data.Length; i++)
                result[i] = data.Types[i] == (byte)EzColumnType.S;

            return result;
        }

        // Fast accessors for hot paths: read runtime data only and avoid parsing/allocations.
        // These do NOT attempt to read settings from disk — they only consult already-built runtime data.
        public EzColumnType GetColumnTypeFast(int keyMode, int columnIndex)
        {
            if (runtime_column_data.TryGetValue(keyMode, out var data))
            {
                if (columnIndex < data.Length)
                    return (EzColumnType)data.Types[columnIndex];
            }

            return EzColumnTypeManager.GetColumnType(keyMode, columnIndex);
        }

        public EzColumnType GetColumnType(int keyMode, int columnIndex)
        {
            KeyModeColumnData data = getOrBuildKeyModeColumnData(keyMode);

            if (columnIndex < data.Length)
                return (EzColumnType)data.Types[columnIndex];

            return EzColumnTypeManager.GetColumnType(keyMode, columnIndex);
        }

        public EzColumnType[] GetColumnTypes(int keyMode)
        {
            KeyModeColumnData data = getOrBuildKeyModeColumnData(keyMode);
            var arr = new EzColumnType[data.Length];

            for (int i = 0; i < data.Length; i++)
                arr[i] = (EzColumnType)data.Types[i];

            return arr;
        }

        // New helper: build runtime compact data from the stored setting string and populate public caches.
        private KeyModeColumnData buildKeyModeColumnDataFromSetting(int keyMode)
        {
            var setting = getColumnTypeListSetting(keyMode);
            string? columnColors = Get<string>(setting);

            byte[] typesBytes = new byte[keyMode];
            int parsedCount = 0;

            if (!string.IsNullOrEmpty(columnColors))
            {
                int start = 0;
                int index = 0;

                for (int i = 0; i <= columnColors.Length && index < keyMode; i++)
                {
                    if (i == columnColors.Length || columnColors[i] == ',')
                    {
                        string part = columnColors.Substring(start, i - start).Trim();
                        if (tryParseColumnType(part, out var t))
                            typesBytes[index] = (byte)t;
                        else
                            typesBytes[index] = getDefaultColumnTypeByte(keyMode, index);

                        index++;
                        start = i + 1;
                    }
                }

                parsedCount = index;
            }

            for (int i = parsedCount; i < keyMode; i++)
                typesBytes[i] = getDefaultColumnTypeByte(keyMode, i);

            var data = createRuntimeData(typesBytes);
            runtime_column_data[keyMode] = data;

            return data;
        }

        private KeyModeColumnData getOrBuildKeyModeColumnData(int keyMode)
        {
            if (runtime_column_data.TryGetValue(keyMode, out var data))
                return data;

            if (!key_mode_to_column_color_setting.ContainsKey(keyMode))
            {
                byte[] typesBytes = new byte[keyMode];

                for (int i = 0; i < keyMode; i++)
                    typesBytes[i] = getDefaultColumnTypeByte(keyMode, i);

                data = createRuntimeData(typesBytes);
                runtime_column_data[keyMode] = data;
                return data;
            }

            return buildKeyModeColumnDataFromSetting(keyMode);
        }

        private static KeyModeColumnData createRuntimeData(byte[] types)
        {
            ulong mask = 0;
            int upto = Math.Min(types.Length, 64);

            for (int i = 0; i < upto; i++)
            {
                if (types[i] == (byte)EzColumnType.S)
                    mask |= 1UL << i;
            }

            return new KeyModeColumnData(types, mask);
        }

        private static Ez2Setting getColorSetting(EzColumnType colorType) => column_type_to_setting.GetValueOrDefault(colorType, Ez2Setting.ColumnTypeA);

        private static byte getDefaultColumnTypeByte(int keyMode, int index) => (byte)EzColumnTypeManager.GetColumnType(keyMode, index);

        private static bool tryParseColumnType(string? raw, out EzColumnType columnType)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                columnType = default;
                return false;
            }

            return Enum.TryParse(raw.Trim(), out columnType);
        }

        private void applyColumnTypesAndPersist(int keyMode, Ez2Setting setting, byte[] updatedTypes)
        {
            var updatedData = createRuntimeData(updatedTypes);
            runtime_column_data[keyMode] = updatedData;

            string serialized = serializeColumnTypes(updatedTypes);
            if (!string.Equals(Get<string>(setting), serialized, StringComparison.Ordinal))
                SetValue(setting, serialized);
        }

        private void setColumnTypeInternal(int keyMode, int columnIndex, EzColumnType colorType, bool syncBindable)
        {
            try
            {
                var setting = getColumnTypeListSetting(keyMode);
                KeyModeColumnData current = getOrBuildKeyModeColumnData(keyMode);
                byte newValue = (byte)colorType;

                ColumnBindings? bindings;

                lock (columnBindingsLock)
                {
                    columnBindings.TryGetValue((keyMode, columnIndex), out bindings);
                }

                if (columnIndex < current.Length && current.Types[columnIndex] == newValue)
                {
                    if (bindings != null)
                    {
                        if (syncBindable)
                            bindings.SyncFromOwner(colorType);
                        else
                            bindings.SyncDerivedFromType(colorType);
                    }

                    ColumnTypeChanged?.Invoke(keyMode, columnIndex, colorType);

                    return;
                }

                int targetLength = Math.Max(current.Length, Math.Max(keyMode, columnIndex + 1));
                byte[] updatedTypes;

                if (targetLength == current.Length)
                {
                    updatedTypes = (byte[])current.Types.Clone();
                }
                else
                {
                    updatedTypes = new byte[targetLength];
                    Array.Copy(current.Types, updatedTypes, current.Length);

                    for (int i = current.Length; i < targetLength; i++)
                        updatedTypes[i] = getDefaultColumnTypeByte(keyMode, i);
                }

                updatedTypes[columnIndex] = newValue;
                applyColumnTypesAndPersist(keyMode, setting, updatedTypes);

                if (bindings != null)
                {
                    if (syncBindable)
                        bindings.SyncFromOwner(colorType);
                    else
                        bindings.SyncDerivedFromType(colorType);
                }

                ColumnTypeChanged?.Invoke(keyMode, columnIndex, colorType);
            }
            catch (NotSupportedException)
            {
            }
        }

        private ColumnBindings getOrCreateColumnBindings(int keyMode, int columnIndex)
        {
            var key = (keyMode, columnIndex);

            if (!columnBindings.TryGetValue(key, out var bindings))
            {
                bindings = new ColumnBindings(this, keyMode, columnIndex);
                columnBindings[key] = bindings;
            }

            return bindings;
        }

        private Bindable<Colour4> getOrCreateColumnColorBindableByType(EzColumnType colorType)
        {
            if (!columnColorBindables.TryGetValue(colorType, out var bindable))
            {
                var colorSetting = getColorSetting(colorType);
                bindable = new Bindable<Colour4>();
                BindWith(colorSetting, bindable);
                columnColorBindables[colorType] = bindable;
            }

            return bindable;
        }

        private sealed class ColumnBindings
        {
            private readonly Ez2ConfigManager owner;
            private readonly int keyMode;
            private readonly int columnIndex;
            private bool applyingFromOwner;
            private Bindable<Colour4>? currentColourSource;

            public Bindable<EzColumnType> TypeBindable { get; }
            public Bindable<bool> SpecialBindable { get; }
            public Bindable<Colour4> ColourBindable { get; }

            public ColumnBindings(Ez2ConfigManager owner, int keyMode, int columnIndex)
            {
                this.owner = owner;
                this.keyMode = keyMode;
                this.columnIndex = columnIndex;

                TypeBindable = new Bindable<EzColumnType>(owner.GetColumnTypeFast(keyMode, columnIndex));
                SpecialBindable = new Bindable<bool>(TypeBindable.Value == EzColumnType.S);
                ColourBindable = new Bindable<Colour4>();

                TypeBindable.BindValueChanged(onTypeChanged);
                syncDerived(TypeBindable.Value);
            }

            private void onTypeChanged(ValueChangedEvent<EzColumnType> e)
            {
                if (applyingFromOwner)
                    return;

                owner.setColumnTypeInternal(keyMode, columnIndex, e.NewValue, syncBindable: false);
            }

            public void SyncFromOwner(EzColumnType type)
            {
                applyingFromOwner = true;

                try
                {
                    if (TypeBindable.Value != type)
                        TypeBindable.Value = type;
                }
                finally
                {
                    applyingFromOwner = false;
                }

                syncDerived(type);
            }

            public void SyncDerivedFromType(EzColumnType type) => syncDerived(type);

            private void syncDerived(EzColumnType type)
            {
                bool isSpecial = type == EzColumnType.S;

                if (SpecialBindable.Value != isSpecial)
                    SpecialBindable.Value = isSpecial;

                var colourSource = owner.getOrCreateColumnColorBindableByType(type);

                if (currentColourSource == null)
                {
                    currentColourSource = colourSource;
                    ColourBindable.BindTo(colourSource);
                }
                else if (!ReferenceEquals(currentColourSource, colourSource))
                {
                    ColourBindable.UnbindFrom(currentColourSource);
                    currentColourSource = colourSource;
                    ColourBindable.BindTo(colourSource);
                }
            }
        }

        private static bool areTypesEqual(byte[] left, byte[] right)
        {
            if (left.Length != right.Length)
                return false;

            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                    return false;
            }

            return true;
        }

        private static string serializeColumnTypes(byte[] types)
        {
            if (types.Length == 0)
                return string.Empty;

            var builder = new StringBuilder(types.Length * 2);

            for (int i = 0; i < types.Length; i++)
            {
                if (i > 0)
                    builder.Append(',');

                int typeIndex = types[i];
                if (typeIndex < column_type_names.Length)
                    builder.Append(column_type_names[typeIndex]);
                else
                    builder.Append(EzColumnTypeManager.GetColumnType(types.Length, i));
            }

            return builder.ToString();
        }

        #endregion

        IBindable<float> IGameplaySettings.ComboColourNormalisationAmount => null!;
        IBindable<float> IGameplaySettings.PositionalHitsoundsLevel => null!;

        // New compact struct placed inside the class for clarity and correct accessibility.
        // This stores compact runtime representation: a byte[] of EzColumnType values and a 64-bit mask for 'S' columns.
        private readonly struct KeyModeColumnData
        {
            public readonly byte[] Types;
            public readonly ulong SpecialMask;

            public KeyModeColumnData(byte[] types, ulong specialMask)
            {
                Types = types;
                SpecialMask = specialMask;
            }

            public int Length => Types.Length;
        }
    }

    public enum Ez2Setting
    {
        // 游戏设置
        ScalingGameMode,
        GameplayObjectAntialiasing,
        PlayfieldWeatherEffect,
        PlayfieldWeatherIntensity,
        ScaleSkinElements,
        GameplayDisableCmdSpace,
        AccuracyCutoffS,
        AccuracyCutoffA,

        FrameLimiterBase,
        UpdateFrameLimiter,

        /// <summary>
        /// 选歌时是否对 Ez SQLite 体系内指标（主库 kps/KPC、有 Mod 时的 kps/ssr等）做即时计算；关闭则只读已落盘数据。
        /// 分支库快照仍只读；PP 显示应对齐官方 Star 缓存，不由本开关控制。
        /// </summary>
        EzAnalysisRecEnabled,

        /// <summary>
        /// Ez 分析 SQLite 主库与分支曲库读写总开关；与 <see cref="EzAnalysisRecEnabled"/> 分工（存储 vs 即时计算）。
        /// </summary>
        EzAnalysisSqliteEnabled,

        /// <summary>
        /// SunnySR（ssr难度）计算里超过多少星后开始压缩膨胀。原项目默认为 9，Ez 一直用 8。
        /// <para>
        /// 这是用户对算法的永久修订，不是一次性试验：改它不触发任何版本换代，只影响此后算出的值与落库结果。
        /// </para>
        /// </summary>
        SsrRescaleThreshold,

        /// <summary>
        /// SunnySR 计算里的 LN 积分倍率，决定长条的难度权重。原项目默认为 6，Ez 一直用 5.5。
        /// <para>
        /// 与 <see cref="SsrRescaleThreshold"/> 同样是永久修订：改动不换代，只影响此后的计算与落库。
        /// </para>
        /// </summary>
        SsrLnMultiplier,

        /// <summary>
        /// 落库的 SunnySR 所用的 <see cref="SsrRescaleThreshold"/>。由完成的一轮 Sunny 评级写入，
        /// 与当前设置不一致即视为该系统的算法已变，下次启动全库重算。
        /// </summary>
        /// <remarks>
        /// 记录「已应用的参数」而不是一个脏标记：用户把参数改回原值后两者重新相等，一次放弃的试验不会排队重算。
        /// </remarks>
        SsrAppliedRescaleThreshold,

        /// <summary>落库的 SunnySR 所用的 <see cref="SsrLnMultiplier"/>，规则同 <see cref="SsrAppliedRescaleThreshold"/>。</summary>
        SsrAppliedLnMultiplier,

        /// <summary>
        /// 每个规则集选用的分析系统，格式 <c>规则集=系统;规则集=系统</c>；缺失则用该规则集的第一个系统。
        /// 选歌界面的难度、PP、显示与雷达都按这里的选择读取同一套基线。
        /// </summary>
        AnalysisSystemSelection,

        /// <summary>选歌「技能轴」排序所选轴，格式 <c>mina:stream</c> / <c>ppp:strain</c>；空表示未选。</summary>
        SongSelectSkillSortAxis,

        /// <summary>选歌「技能轴」分组所选轴，格式同 <see cref="SongSelectSkillSortAxis"/>。</summary>
        SongSelectSkillGroupAxis,

        /// <summary>选歌界面排序方向；分组与排序字段相同时也同步调整分组顺序。</summary>
        SongSelectSortDirection,

        /// <summary>选歌排行榜和难度卡模组匹配中参与比较的高差异 Mod 类别。</summary>
        BeatmapDetailScoreModFilter,

        HideMainMenuOnlineBanner,

        /// <summary>选歌与主界面背景的视觉天气效果。</summary>
        BackgroundWeatherEffect,

        /// <summary>选歌与主界面背景天气效果强度。</summary>
        BackgroundWeatherIntensity,

        /// <summary>是否在主界面背景应用天气效果。</summary>
        MainMenuWeatherEnabled,

        /// <summary>
        /// 主菜单 logo 贴图路径，默认 Menu/logo，可切换到 Menu/logo2 等同级资源。
        /// </summary>
        MenuLogoPath,

        /// <summary>
        /// 主菜单 logo 中心文字。格式：文本,字号（如 123,12）；支持颜文字；留空则不显示。
        /// </summary>
        MenuLogoText,

        /// <summary>
        /// 主菜单/选歌 logo 外圈音频可视化样式。
        /// </summary>
        MenuLogoVisualisationStyle,

        /// <summary>
        /// 主界面大 logo 圆圈底色：单色、亚克力、联动背景或透明。
        /// </summary>
        MenuLogoBackdropStyle,

        /// <summary>
        /// <see cref="MenuLogoBackdropStyle"/> 为单色时的颜色，含透明度。
        /// </summary>
        MenuLogoBackdropColour,

        /// <summary>
        /// <see cref="MenuLogoBackdropStyle"/> 为亚克力时的虚化强度。
        /// </summary>
        MenuLogoBackdropBlur,

        /// <summary>
        /// <see cref="MenuLogoBackdropStyle"/> 为联动背景时的不透明度。
        /// </summary>
        MenuLogoBackdropOpacity,

        /// <summary>
        /// 开启后选歌界面沿用主页背景，不单独加载当前谱面背景。
        /// </summary>
        SongSelectUseEzBackground,
        NotificationBehaviour,
        ScreenshotAction,
        ManiaSkipEmptyEdgeColumns,

        /// <summary>
        /// 开启后 L/R 转盘轴可用于 Mania 首尾列与 Catch 左右移动（不改写 Realm 键位）。
        /// </summary>
        ScratchAxisEnabled,

        /// <summary>
        /// Catch 转盘 Ez2 增强：半死区、1 帧激活、转速变速（最高 1.5× Dash）。
        /// </summary>
        CatchScratchEz2Enabled,

        /// <summary>
        /// L 转盘绑定（<c>guid|axisIndex</c>）。规则集无关。
        /// </summary>
        ScratchAxisL,

        /// <summary>
        /// R 转盘绑定（<c>guid|axisIndex</c>）。
        /// </summary>
        ScratchAxisR,

        /// <summary>
        /// 转盘轴位移死区：|Δ| 低于此值视为抖动，不触发按下。
        /// </summary>
        ScratchAxisDeadzone,

        /// <summary>
        /// 停转判定：距上次有效转动超过多少毫秒后松开。
        /// </summary>
        ScratchAxisStopThreshold,

        /// <summary>
        /// Ez2Catch 转盘进入 Dash 的角加速度阈值（轴单位/ms²）。
        /// </summary>
        CatchScratchDashEnterAcceleration,

        /// <summary>
        /// Ez2Catch 转盘退出 Dash 的平滑角速度阈值（轴单位/ms）。
        /// </summary>
        CatchScratchDashExitVelocity,

        /// <summary>
        /// 反转转盘方向：交换顺/逆时针的含义（Catch 左右移动，以及选歌界面的上一首/下一首）。
        /// 与「使用 Ez2Ac 10k2s1p」无关；Mania 顺逆均视为按下，不受影响。
        /// </summary>
        ScratchAxisInvert,

        SkipWithGameplayKeys,

        /// <summary>
        /// 极速模式总开关：压制非皮肤相关的每帧开销（背景、故事板、模糊、HUD 特效等）以提高帧数。
        /// 开启时把一组官方与 Ez 设置改写为低开销值，关闭时按 <see cref="TurboModeSnapshot"/> 还原。
        /// </summary>
        TurboMode,

        /// <summary>
        /// 极速模式生效前的原始设置快照（JSON）。非空表示压制正在生效，
        /// 启动时若发现它非空即为上次异常退出，需立即还原。不面向用户。
        /// </summary>
        TurboModeSnapshot,

        /// <summary>
        /// 心流（Zen Flow）：从选歌进入的单人游玩结束后跳过结算直接回选歌；选歌界面禁用 Ranking 标签。
        /// </summary>
        FlowMode,

        /// <summary>
        /// 快速轮换总开关：从选歌进入的单人局结束后在专用界面连续抽卡开下一首。
        /// </summary>
        QuickRotationEnabled,

        /// <summary>
        /// 快速轮换难度平衡容差（相对首次进入时的基准难度）。
        /// </summary>
        QuickRotationDifficultyTolerance,

        /// <summary>
        /// Mania 快速轮换是否允许跨键数（4–10K）；关闭则锁定首轮键数。
        /// </summary>
        QuickRotationCrossKeyMode,

        /// <summary>
        /// 每轮抽卡展示的候选谱面数量（3–6）。
        /// </summary>
        QuickRotationCandidateCount,

        StoryboardAutoVideoSize,

        /// <summary>
        /// 穿透容器的材质：关闭 / 毛玻璃 / 液态玻璃。
        /// </summary>
        MaterialUiMode,
        MaterialUiBlur,

        /// <summary>
        /// 液态玻璃边缘折射带宽度（屏幕像素）。越小越像薄玻璃，过渡越硬。
        /// </summary>
        MaterialGlassRefractionDepth,

        /// <summary>
        /// 液态玻璃边缘折射的最大位移（屏幕像素）。
        /// </summary>
        MaterialGlassRefractionStrength,

        /// <summary>
        /// 液态玻璃 R/G/B 三通道折射位移差，产生色散。
        /// </summary>
        MaterialGlassChromatic,

        /// <summary>
        /// 液态玻璃朝光侧边缘高光强度。
        /// </summary>
        MaterialGlassEdgeHighlight,

        /// <summary>
        /// 液态玻璃背光侧内阴影强度。
        /// </summary>
        MaterialGlassInnerShadow,

        /// <summary>
        /// 液态玻璃染色混合权重。
        /// </summary>
        MaterialGlassTintStrength,

        /// <summary>
        /// 液态玻璃边缘带饱和度提升量，制造厚玻璃的体积感。
        /// </summary>
        MaterialGlassEdgeSaturation,

        /// <summary>English / Latin system font for default UI (empty = bundled HarmonyOS Sans outline).</summary>
        UiFontDefault,

        UiFontDefaultBold,
        UiFontDefaultItalic,

        /// <summary>Localized (CJK etc.) system font for default UI empty-name fallback (empty = bundled HarmonyOS Sans when present).</summary>
        UiFontDefaultLocalized,

        /// <summary>English system font for title/alternate (empty = bundled title alternate outline).</summary>
        UiFontTitleAlternate,

        UiFontTitleAlternateBold,
        UiFontTitleAlternateItalic,

        /// <summary>Localized system font for title/alternate empty-name fallback.</summary>
        UiFontTitleAlternateLocalized,

        /// <summary>System font family for numeric display (empty = bundled HarmonyOS Sans numeric lookup).</summary>
        UiFontNumeric,

        UiFontNumericBold,
        UiFontNumericItalic,

        /// <summary>System font family for plain-text gameplay display (empty = bundled title alternate outline).</summary>
        UiFontGameplay,

        UiFontGameplayBold,
        UiFontGameplayItalic,

        /// <summary>System colour emoji font (empty = auto-detect platform emoji face).</summary>
        UiFontEmoji,

        /// <summary>Independent desktop pet overlay (not a skin component).</summary>
        DesktopPetEnabled,

        /// <summary>Folder name under EzResources/Pets.</summary>
        DesktopPetPack,

        DesktopPetScale,

        /// <summary>Normalised pet centre X in [0, 1].</summary>
        DesktopPetPositionX,

        /// <summary>Normalised pet centre Y in [0, 1].</summary>
        DesktopPetPositionY,

        DesktopPetShowOnMenu,

        DesktopPetShowOnSongSelect,

        DesktopPetShowOnGameplay,

        DesktopPetShowOnResults,

        /// <summary>Drive Live2D mouth open from track amplitude (min open &gt; 0).</summary>
        DesktopPetLive2DLipSync,

        // 界面功能
        KeySoundPreviewMode,
        BeatmapPreviewMode,
        BeatmapPreviewModeMania,
        BeatmapPreviewDensity,

        /// <summary>已手动调整的谱面预览面板尺寸（像素，分量 &lt;= 0 = 该轴未调整）。</summary>
        BeatmapPreviewPanelSize,

        EditorSyncTimelineSpacing,

        /// <summary>
        /// Colour mania notes by beat divisor during gameplay.
        /// </summary>
        GameplayDivisorNoteColouring,

        /// <summary>
        /// Colour mania notes by beat divisor in the beatmap editor compose view.
        /// </summary>
        EditorDivisorNoteColouring,

        /// <summary>
        /// Skin editor HUD magnetic snap (overlay layout editor).
        /// </summary>
        SkinEditorHudSnapEnabled,

        /// <summary>
        /// First-stage HUD snap gap in SkinnableContainer parent pixels (10/15/20/25/50).
        /// </summary>
        SkinEditorHudSnapDistance,

        /// <summary>
        /// When enabled, snap uses rendered pixel bounds. When disabled (default), snap uses each HUD component's layout/container box.
        /// </summary>
        SkinEditorHudSnapPixelFlush,

        /// <summary>
        /// Remembered horizontal position of the component picker as a fraction of its free travel
        /// (0 = left edge, 1 = right edge). Resolution-independent so it survives window resizes.
        /// </summary>
        SkinEditorComponentPickerX,

        /// <summary>
        /// Remembered horizontal position of the colouring previewer as a fraction of its free travel
        /// (0 = left edge, 1 = right edge). Resolution-independent so it survives window resizes.
        /// </summary>
        SkinEditorColouringPreviewerX,

        EzAnalysisFilter,

        EzSelectCsMode,
        ColumnTypeListSelect,

        // 音频与输入
        AsioSampleRate,
        AsioBitDepth,
        AsioBufferSize,
        AsioUseExternalPCM,
        WasapiExclusiveBufferMs,
        OffsetPlusMania,
        OffsetPlusNonMania,
        StdJudgeMode,
        HitObjectLifetimeUsesOwnTime,

        // 皮肤与舞台资源
        ColumnWidthStyle,
        HitPositionGlobalEnable,

        /// <summary>
        /// When enabled, switching skins applies per-skin EzSkin.json to in-memory Ez config only.
        /// </summary>
        EzSkinJsonAutoApplyOnSkinChange,

        /// <summary>
        /// 脚本皮肤总开关。关闭时不扫描 <c>EzResources/ScriptedSkin</c>、不监视脚本文件、不做任何脚本编译。
        /// 开启后脚本以当前用户权限在游戏进程内执行，没有沙箱。
        /// 属启动期一次性读取的开关（不参与响应式绑定），改动后需重启生效。
        /// </summary>
        EnableScriptedSkins,
        GlobalTextureName,
        GameThemeName,

        /// <summary>
        /// Active theme layout pack under <c>EzResources/Config/</c> (<c>layout</c> or <c>layout-*</c>).
        /// </summary>
        LayoutSetName,

        NoteSetName,
        StageName,
        StagePanelEnabled,

        /// <summary>
        /// 文件名（不含扩展名），对应 <c>EzResources/Panel</c>。空字符串表示不显示。
        /// </summary>
        StageBackground,

        /// <summary>
        /// Panel 图的乘色，含透明度。默认不透明白。
        /// </summary>
        StageBackgroundColour,

        /// <summary>
        /// 子文件夹名，对应 <c>EzResources/ColumnLight</c>。在选中目录内先按列类型取图，没有再按 S、E、P、B、A 向下降级，最后用 ColumnLight 兜底。
        /// 整段都没有则不加载。内置资源只在 <c>EzColumnLight</c> 仍找不到时使用。
        /// </summary>
        ColumnLightName,

        /// <summary>
        /// 判定线贴图名（不含 <c>JudgementLine_</c> 前缀与后缀），对应 <c>EzResources/JudgementLine</c>。
        /// 空字符串表示不额外覆盖，只用 stage layout 里各自定义的那张。
        /// </summary>
        JudgementLineName,

        ColumnWidth,
        SpecialFactor,
        HitPosition,

        // Mania 专属行为
        ManiaJudgeMode,
        ManiaHealthMode,
        BmsPoorHitResultEnable,
        JudgePrecedence,

        // 判定附加分
        ScoreBonusTendency,
        ScoreBonusCrossMs,

        HitTargetFloatFixed,
        HitTargetAlpha,

        /// <summary>
        /// 命中靶是否套用列色。关闭时靶固定白色贴图原色；只影响 EzPro / Ez2 这类有浮动靶的内置皮肤。
        /// </summary>
        HitTargetColouringEnabled,

        NoteHeightScaleToWidth,
        NoteTrackLineHeight,

        ManiaBarLinesBool,
        ManiaPseudo3DRotation,

        ManiaHoldTailAlpha,

        /// <summary>
        /// LN 投皮距离档位。UI 0-8，除 32 得到节拍；0 关闭投皮额外负担，默认 4 = 4/32 = 2/16。进局 Get 一次快照。
        /// </summary>
        ManiaHoldTailMaskGradientHeight,
        ManiaLNGradientEnable,

        /// <summary>
        /// 动态投皮。进局时 Get 一次快照，局内不跟随设置变更；开启后按 tracker 当前拍长调整投皮距离。
        /// </summary>
        ManiaHoldTailMaskDynamicEnable,
        NoteCornerRadius,

        // 列着色与配色系统
        ColorSettingsEnabled,

        /// <summary>
        /// 着色算法。所有走列色 / 节拍线色的着色点共用；只改颜色计算，不改贴图选择。
        /// </summary>
        ColouringMode,

        /// <summary>
        /// 着色范围。与 <see cref="ColouringMode"/> 正交：全体 / 仅灰度 / 保白 / 仅白色。
        /// </summary>
        ColouringRange,

        /// <summary>
        /// 仅白色：离纯白的 8-bit 软衰减。0 只染纯白；255 按白量满范围混色。
        /// </summary>
        ColouringStrength,

        ColumnDim,
        ColumnBlur,

        ColumnTypeOf4K,
        ColumnTypeOf5K,
        ColumnTypeOf6K,
        ColumnTypeOf7K,
        ColumnTypeOf8K,
        ColumnTypeOf9K,
        ColumnTypeOf10K,
        ColumnTypeOf12K,
        ColumnTypeOf14K,
        ColumnTypeOf16K,
        ColumnTypeOf18K,

        // 列类型
        ColumnTypeA,
        ColumnTypeB,
        ColumnTypeS,
        ColumnTypeE,
        ColumnTypeP,

        // 服务器与账号
        ServerPreset,

        CustomApiUrl,
        CustomWebsiteUrl,
        CustomClientId,
        CustomClientSecret,
        CustomSpectatorUrl,
        CustomMultiplayerUrl,
        CustomMetadataUrl,

        // 各服务器对应的登录凭证
        ServerOfficialUsername,
        ServerOfficialToken,
        ServerGuUsername,
        ServerGuToken,
        ServerManualUsername,
        ServerManualToken,

        PixivAllowR18,
        PixivLandscapeOnly,
        PixivAccountWhitelist,
        PixivAccountBlacklist,
        PixivTagInclude,
        PixivTagExclude,
        PixivAutoDownloadEnabled,
        PixivApiProxyBaseUrl,

        // 实验性功能
        InputAudioLatencyTracker,
        ExperimentalLocalAccount,

        /// <summary>
        /// GC 模式（<see cref="EzGcMode"/>）。仅在进程启动时生效，改动需重启客户端。
        /// 启动引导见 <c>osu.Desktop/EzGcModeBootstrap</c>：读取本项并通过环境变量重入进程。
        /// </summary>
        GcMode,

        // 判定时序诊断与校正
        EzJudgmentDiagEnabled,
        EzSubFrameCorrectionEnabled,
        EzTimingTraceEnabled,

        /// <summary>全局角逐/时间线服务；关闭后不做选歌查询与 PlayerLoader timeline 构建。</summary>
        EzScoreRaceServiceEnabled,

        /// <summary>角逐 timeline 喂入：BatchAllEvents=进局前预建；StreamByClock=进局不阻塞，后台按时钟就绪。</summary>
        EzScoreRaceFeedMode,

        /// <summary>摄像头 HUD 总开关。关闭时不加载采集后端、不枚举设备、不打开摄像头、不上传纹理。</summary>
        EzHudCameraEnabled,

        /// <summary>显示输出（10-bit / HDR）。交换链在进程启动时确定，见 <c>osu.Desktop/EzDisplayOutputBootstrap</c>。</summary>
        DisplayOutputMode,

        /// <summary>SDR 明暗度倍数；present 立即使用。</summary>
        DisplayOutputSdrExposure,

        /// <summary>HDR 纸白亮度（nits）；0 表示显示器全屏持续亮度。present 立即使用。</summary>
        DisplayOutputHdrPaperWhiteNits,

        // Ez 技能
        /// <summary>
        /// ChartDan「LN 半」判定的绝对门槛（hold 物件数）：大于此值即认定 LN，无需达到比例线。
        /// 与 <c>EzDanAlgorithm.LnPrimaryMinRatioFor</c> 为「或」关系。
        /// </summary>
        SkillLnChartMinHoldObjects,

        /// <summary>选歌界面背景叠 chart-dan 段位图（「段位痴」）。</summary>
        SkillDanFanatic,

        BackgroundWeatherAnimationSpeed,
        PlayfieldWeatherAnimationSpeed,
        WeatherDesertHeatAmplitude,
        WeatherDesertHeatScale,
        WeatherDesertHeatTint,
        WeatherUnderwaterScale,
        WeatherUnderwaterBrightness,
        WeatherUnderwaterTint,
        WeatherOvercastRainDensity,
        WeatherOvercastRainWind,
        WeatherOvercastRainCloudiness,
        WeatherLightCurtainScale,
        WeatherLightCurtainBrightness,
        WeatherLightCurtainFalloff,
        WeatherLightCurtainSway,
        ToolbarMusicPlayerStyle,
    }

    public enum EzColumnType : byte
    {
        A,
        B,
        S,
        E,
        P
    }

    /// <summary>
    /// 显示输出模式（进程启动期确定，改动需重启）。见 <c>osu.Desktop/EzDisplayOutputBootstrap</c>。
    /// </summary>
    public enum EzDisplayOutputMode
    {
        Standard,
        Native10Bit,
        Hdr10,
    }

    /// <summary>
    /// GC 形态（进程启动期确定，改动需重启）。见 <c>osu.Desktop/EzGcModeBootstrap</c>。
    /// </summary>
    public enum EzGcMode
    {
        /// <summary>Server GC：每核一堆、后台回收。启动期高分配下的回收暂停更短，内存占用更高。</summary>
        Server,

        /// <summary>Workstation GC：单堆。内存占用更低，但高分配时 gen0/gen1 回收会暂停主线程。</summary>
        Workstation,
    }

    public static class EzConstants
    {
        public const string COLUMN_TYPE_A = nameof(EzColumnType.A);
        public const string COLUMN_TYPE_B = nameof(EzColumnType.B);
        public const string COLUMN_TYPE_S = nameof(EzColumnType.S);
        public const string COLUMN_TYPE_E = nameof(EzColumnType.E);
        public const string COLUMN_TYPE_P = nameof(EzColumnType.P);
    }
}
