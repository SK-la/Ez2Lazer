// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Audio;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.IO;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.RankingV2;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

public class BeatmaniaIidxSkin : IScriptedSkin, IScriptedSkinConfigAware, IScriptedSongSelectSkin
{
    public const int LANE_WHITE = 0;
    public const int LANE_BLACK = 1;
    public const int LANE_SCRATCH = 2;

    private const string config_filename = "script-config.ini";

    private static readonly Dictionary<string, int> default_thickness_height = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["normal"] = 24,
        ["long"] = 27,
        ["short"] = 21,
        ["veryshort"] = 18,
    };

    private static readonly Regex lua_int_regex = new Regex(@"\b(?<k>[a-zA-Z_]+)\s*=\s*(?<v>-?\d+)", RegexOptions.Compiled);
    private static readonly Regex laser_part_rect_regex = new Regex(@"(?<part>white|black|turn)\s*=\s*\{\s*rect\s*=\s*\{\s*(?<x>\d+)\s*,\s*(?<y>\d+)\s*,\s*(?<w>\d+)\s*,\s*(?<h>\d+)\s*\}\s*(?:,\s*blend\s*=\s*(?<blend>\d+))?", RegexOptions.Compiled);
    private static readonly Regex starseeker_rect_regex = new Regex(@"\b(?<part>[wbs])\s*=\s*\{\s*x\s*=\s*(?<x>\d+)\s*,\s*y\s*=\s*(?<y>\d+)\s*,\s*w\s*=\s*(?<w>\d+)\s*,\s*h\s*=\s*(?<h>\d+)\s*\}", RegexOptions.Compiled);
    private static readonly Regex laser_oneshot_part_regex = new Regex(@"(?<part>white|black|turn)\s*=\s*\{\s*rects\s*=\s*\{(?<rects>(?:\{\s*\d+\s*,\s*\d+\s*,\s*\d+\s*,\s*\d+\s*\}\s*,?\s*)+)\}\s*,\s*widthRatio\s*=\s*(?<wr>[0-9.]+)", RegexOptions.Compiled);
    private static readonly Regex quad_rect_regex = new Regex(@"\{\s*(?<x>\d+)\s*,\s*(?<y>\d+)\s*,\s*(?<w>\d+)\s*,\s*(?<h>\d+)\s*\}", RegexOptions.Compiled);
    private static readonly Regex cnbomb_entry_regex = new Regex(@"(?<name>[wbs]_push)\s*=\s*\{(?<body>[^}]+)\}", RegexOptions.Compiled);

    private readonly IResourceStore<byte[]>? directoryStore;
    private string? skinDirectory;
    private TextureStore? localTextures;
    private ISampleStore? localSamples;
    private ISkinSource? baseSkin;
    private bool loadingConfig;

    private readonly Dictionary<string, Texture?> rawTextureCache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BombSpec> bombCache = new Dictionary<string, BombSpec>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, HoldBodySpec> holdBodyCache = new Dictionary<int, HoldBodySpec>();
    private readonly Dictionary<string, CnBombSpec?> cnBombCache = new Dictionary<string, CnBombSpec?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LaserOneshotSpec?> laserOneshotCache = new Dictionary<string, LaserOneshotSpec?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> laserBlendCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture?> judgeCropCache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture?> stageAnimCropCache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);
    private string? cachedStageAnimKey;
    private byte[]? cachedStageAnimBin;
    private string? cachedSpStageAnimKey;
    private byte[]? cachedSpStageAnimBin;
    private string? cachedSpGraphAtlasKey;
    private string? cachedSpGraphAtlasText;
    private double? cachedStageExpandMs;
    private string? cachedStageFailedKey;
    private byte[]? cachedStageFailedBin;
    private double? cachedStageFailedDurationMs;
    private string? cachedFcKey;
    private byte[]? cachedFcBin;
    private double? cachedFcDurationMs;
    private readonly Bindable<bool> introAdjustActive = new Bindable<bool>();
    private readonly Bindable<int> introAdjustPulse = new Bindable<int>();

    private static readonly string[] effector_preset_names =
    {
        "OFF", "EFFECT ON", "EQ ONLY",
        "CHORUS 1", "CHORUS 2", "CHORUS 3",
        "COMPRESSOR 1", "COMPRESSOR 2", "COMPRESSOR 3",
        "DISTORTION 1", "DISTORTION 2", "DISTORTION 3",
        "ECHO 1", "ECHO 2", "ECHO 3",
        "FLANGER 1", "FLANGER 2", "FLANGER 3",
        "GARGLE 1", "GARGLE 2", "GARGLE 3",
        "REVERB 1", "REVERB 2", "REVERB 3",
        "REVERB EX 1", "REVERB EX 2", "REVERB EX 3",
    };

    private static readonly Dictionary<string, float> judge_position_dy_map = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
    {
        ["-2"] = -80f,
        ["-1"] = -40f,
        ["0 (Normal)"] = 0f,
        ["0"] = 0f,
        ["+1"] = 50f,
        ["+2"] = 100f,
        ["+3"] = 150f,
        ["+4"] = 200f,
        ["+5"] = 250f,
        ["+6"] = 300f,
        ["+7"] = 350f,
        ["+8"] = 400f,
        ["+9"] = 450f,
        ["+10"] = 500f,
    };

    private static readonly Dictionary<string, float> lane_brightness_map = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
    {
        ["100%"] = 1.0f,
        ["90%"] = 0.9f,
        ["80%"] = 0.8f,
        ["70%"] = 0.7f,
        ["60%"] = 0.6f,
        ["50%"] = 0.5f,
    };

    private static readonly Dictionary<string, float> lane_objects_brightness_map = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
    {
        ["0 (Bright)"] = 1.00f,
        ["1"] = 0.97f,
        ["2"] = 0.94f,
        ["3"] = 0.91f,
        ["4"] = 0.88f,
        ["5 (Dark)"] = 0.85f,
    };

    public string Name => "Beatmania IIDX";
    public string Author => "KazamataNeri (IIBMS Assets)";
    public Version Version => new Version(1, 1, 0);

    // 声明支持上游 SoloSongSelectSource.Script 路由；返回 null 由宿主在 Mania 走 ISongSelectThemeHost、
    // 在 BMS 走 BmsScriptedHierarchySongSelect 复用完整筛选/难度表与 SongSelectBeatmaniaIidx.csx。
    public ScriptedSongSelectScreen? CreateSongSelectScreen(RulesetInfo? ruleset) => null;

    #region [SkinConfig] Options (Aligned with IIBMS options.lua)

    // 1. Frame & Layout
    [SkinConfig("Frame (舞台主题)", OptionsDirectory = "stages", DefaultValue = "34 ZINRAI", Description = "切换 39 套 14K2S 舞台主题（与 IIBMS Frame 一致）")]
    public string Stage { get; set; } = "34 ZINRAI";

    [SkinConfig("Stage Mode (舞台模式)", Options = new[] { "Animated", "Static" }, DefaultValue = "Animated", Description = "Animated=完整原生散图拼装+开局/节拍动画；Static=轻量化静态整图")]
    public string StageMode { get; set; } = "Animated";

    [SkinConfig("Intro Speed (开局动画速率)", Options = new[] { "1.0x", "1.25x", "1.5x", "2.0x", "Instant (跳过进场)" }, DefaultValue = "1.0x", Description = "调节 Animated 模式开局进场动画播放速率（不影响常驻循环、节拍脉冲与转盘转速）")]
    public string IntroSpeed { get; set; } = "1.0x";

    [SkinConfig("Intro Lead-In (开局进场缓冲)", DefaultValue = true, Description = "Animated 模式下按 IIBMS 三段节奏（舞台展开 + 1200ms 空白调参期 + Get Ready 1000ms + 500ms 缓冲）自动预留开局时间（Instant / Static 自动为 0）")]
    public bool IntroLeadIn { get; set; } = true;

    [SkinConfig("Intro Hold On Adjust (开局调帘/调速延后)", DefaultValue = true, Description = "开局展开阶段调整遮罩或流速时，在 Get Ready 前原地等待松手后再给缓冲进曲（对齐 beatoraja；仅在存在开局缓冲时生效）")]
    public bool IntroHoldOnAdjust { get; set; } = true;

    [SkinConfig("Stage Align (舞台垂直补偿)", Options = new[] { "Offset10", "Zero" }, DefaultValue = "Offset10", Description = "Offset10=适配 -10% 垂直位置（舞台上移38.4px居中）；Zero=适配 0% 垂直位置")]
    public string StageAlign { get; set; } = "Offset10";

    [SkinConfig("BGA Mode (BGA 播放模式)", Options = new[] { "BG + Storyboard + Video", "BG + Video", "BG Only", "Black (Pure Dark)", "OFF (Game Default)" }, DefaultValue = "BG + Storyboard + Video", Description = "在舞台 BGA 视口内独立渲染谱面背景/故事板/视频（建议关闭系统故事板/视频并将系统背景暗化拉满）")]
    public string BgaMode { get; set; } = "BG + Storyboard + Video";

    [SkinConfig("BGA Aspect (BGA 视口比例)", Options = new[] { "4:3 (Arcade Default)", "1:1 (Square)", "Full Stage (16:9)" }, DefaultValue = "4:3 (Arcade Default)", Description = "4:3 / 1:1 渲染到各代舞台原生侧翼 BGA 屏（27/28单屏，29~34四屏）；Full Stage 铺满整个舞台底面")]
    public string BgaAspect { get; set; } = "4:3 (Arcade Default)";

    [SkinConfig("BGA Scaling (BGA 缩放方式)", Options = new[] { "Fill & Crop (No Black Bars)", "Fit Inner (Letterbox)", "Stretch to Fill" }, DefaultValue = "Fill & Crop (No Black Bars)", Description = "对齐 IIBMS BGA Scaling（无黑边裁切 / 完整等比留黑 / 拉伸填满）")]
    public string BgaScaling { get; set; } = "Fill & Crop (No Black Bars)";

    [SkinConfig("BGA Darkness (BGA 暗化)", Options = new[] { "0%", "10%", "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%" }, DefaultValue = "0%", Description = "调节舞台内 BGA 视口暗化程度（0%=原亮，100%=全黑）")]
    public string BgaDarkness { get; set; } = "0%";

    [SkinConfig("Lane Brightness (轨道亮度)", Options = new[] { "100%", "90%", "80%", "70%", "60%", "50%" }, DefaultValue = "100%", Description = "调节轨道底面亮度（对齐 IIBMS Lane Brightness，仅 Animated 模式生效）")]
    public string LaneBrightness { get; set; } = "100%";

    [SkinConfig("Lane Objects Brightness (轨道物件亮度)", Options = new[] { "0 (Bright)", "1", "2", "3", "4", "5 (Dark)" }, DefaultValue = "0 (Bright)", Description = "调节音符/键光/炸裂/判定字亮度（街机 6 档 1.00~0.85）")]
    public string LaneObjectsBrightness { get; set; } = "0 (Bright)";

    // 2. Frame Parts & Info
    [SkinConfig("Show Cabinet HUD (显示机台仪表)", DefaultValue = true, Description = "Groove Gauge、%、EX Score、BPM、Hi-Speed、进度游标、14键实体灯")]
    public bool ShowCabinetHud { get; set; } = true;

    [SkinConfig("Groove Gauge Display (血槽显示)", Options = new[] { "Type A", "Type B", "Type C" }, DefaultValue = "Type A", Description = "Type A=血槽+百分比；Type B=仅百分比；Type C=隐藏血槽与数字")]
    public string GrooveGaugeDisplay { get; set; } = "Type A";

    [SkinConfig("Gauge Percentage (血量百分比)", Options = new[] { "Even Only (IIDX)", "Normal" }, DefaultValue = "Even Only (IIDX)", Description = "Even Only=街机偶数步进；Normal=精确整数百分比")]
    public string GaugePercentage { get; set; } = "Even Only (IIDX)";

    [SkinConfig("Effector Display (Effector 灯牌模式)", Options = new[] { "Beat Pulse", "Image", "Off" }, DefaultValue = "Beat Pulse", Description = "Beat Pulse=随BPM节拍闪烁；Image=常亮；Off=隐藏（Animated 模式生效）")]
    public string EffectorMode { get; set; } = "Beat Pulse";

    [SkinConfig("Effector Preset (Effector 灯牌样式)", Options = new[]
    {
        "OFF", "EFFECT ON", "EQ ONLY",
        "CHORUS 1", "CHORUS 2", "CHORUS 3",
        "COMPRESSOR 1", "COMPRESSOR 2", "COMPRESSOR 3",
        "DISTORTION 1", "DISTORTION 2", "DISTORTION 3",
        "ECHO 1", "ECHO 2", "ECHO 3",
        "FLANGER 1", "FLANGER 2", "FLANGER 3",
        "GARGLE 1", "GARGLE 2", "GARGLE 3",
        "REVERB 1", "REVERB 2", "REVERB 3",
        "REVERB EX 1", "REVERB EX 2", "REVERB EX 3",
        "Random",
    }, DefaultValue = "OFF", Description = "对应 IIBMS 原生 effector.png 的 27 档机台灯牌 + Random")]
    public string EffectorPreset { get; set; } = "OFF";

    [SkinConfig("Show Turntable (显示恒速转盘)", DefaultValue = true)]
    public bool ShowTurntable { get; set; } = true;

    [SkinConfig("Turntable Image (转盘贴图)", OptionsDirectory = "customize/turntable", OptionsPattern = "*.png", DefaultValue = "turn00", Description = "单图恒速旋转（自动随暂停停止）")]
    public string Turntable { get; set; } = "turn00";

    [SkinConfig("Turntable RPM (转盘转速)", DefaultValue = "33.3", Description = "输入数字回车生效，范围 -120 ~ 120（正顺负逆，0 静止）")]
    public string TurntableRpm { get; set; } = "33.3";

    [SkinConfig("Turntable Scale (转盘中心圆缩放)", DefaultValue = "1.0", Description = "输入数字回车生效，范围 0.5 ~ 2.0（1.0 为街机 1:1 直径）")]
    public string TurntableScale { get; set; } = "1.0";

    [SkinConfig("Play Info Panel (判定统计面板)", DefaultValue = true, Description = "显示 PG/GR/GD/BD/PR 与 FAST/SLOW 统计面板（独立于机台仪表开关）")]
    public bool ShowJudgeStats { get; set; } = true;

    // 3. Score Graph
    [SkinConfig("Score Graph (分数柱状图)", Options = new[] { "ON - Right", "ON - Left", "OFF" }, DefaultValue = "ON - Right", Description = "对齐 IIBMS Score Graph（DP 默认右侧不遮挡 1P 舞台信息）")]
    public string ScoreGraph { get; set; } = "ON - Right";

    [SkinConfig("Graph BG (分数图底图)", DefaultValue = "off", Description = "输入 customize/lanecover 下的文件名回车生效（如 lane012 / lane012_anim，off=关闭，对齐 IIBMS Graph BG）")]
    public string GraphBg { get; set; } = "off";

    [SkinConfig("Graph BG Transparency (分数图底图透明度)", DefaultValue = "0", Description = "输入数字回车生效，范围 -200 ~ 55（0=IIBMS默认70%亮度，55=原图亮度，-200=隐藏）")]
    public string GraphBgTransparency { get; set; } = "0";

    // 4. Notes & Cover
    [SkinConfig("Notes (音符样式)", OptionsDirectory = "customize/notes", DefaultValue = "Default", Description = "直读 IIBMS customize/notes 图集")]
    public string Notes { get; set; } = "Default";

    [SkinConfig("Note Thickness (音符厚度)", Options = new[] { "normal", "long", "short", "veryshort" }, DefaultValue = "normal")]
    public string NoteThickness { get; set; } = "normal";

    [SkinConfig("CN Notes (长条样式)", OptionsDirectory = "customize/cnnotes", DefaultValue = "Default", Description = "直读 IIBMS customize/cnnotes 图集")]
    public string CnNotes { get; set; } = "Default";

    [SkinConfig("CN Note Thickness (长条厚度)", Options = new[] { "normal", "long", "short", "veryshort" }, DefaultValue = "normal")]
    public string CnThickness { get; set; } = "normal";

    [SkinConfig("Use HCN For Hold (长条改用 HCN)", DefaultValue = false, Description = "开启后长条使用 customize/hcn 图集与 HCN 按住特效")]
    public bool UseHcnForHold { get; set; }

    [SkinConfig("HCN Notes (HCN 样式)", OptionsDirectory = "customize/hcn", DefaultValue = "Default", Description = "直读 IIBMS customize/hcn 图集")]
    public string HcnNotes { get; set; } = "Default";

    [SkinConfig("Section Line (小节线样式)", OptionsDirectory = "customize/line", OptionsPattern = "*.png", DefaultValue = "default", Description = "直读 IIBMS customize/line（default / default_dark50 / default_dark70 / off）")]
    public string SectionLine { get; set; } = "default";

    [SkinConfig("Lanecover (上/下遮罩贴图)", DefaultValue = "lane000", Description = "输入 customize/lanecover 下的文件名回车生效（如 lane000 / lane012 / lane012_anim，支持 .png 与动态 *_anim.mp4）")]
    public string Lanecover { get; set; } = "lane000";

    [SkinConfig("Sudden+ (上遮罩高度 0~900)", DefaultValue = "0", Description = "IIDX 白字口径 0~900（0=关闭；局内热键：PageUp/PageDown 调 SUD+，Insert 开关，Shift+PageUp/PageDown 调 HID+，按住 Ctrl 步进 1）")]
    public string SuddenPlus { get; set; } = "0";

    [SkinConfig("Hidden+ (下遮罩高度 0~900)", DefaultValue = "0", Description = "复用 Lanecover 贴图从判定线向上遮盖 0~900（0=关闭；局内热键：Shift+PageUp/PageDown，按住 Ctrl 步进 1）")]
    public string HiddenPlus { get; set; } = "0";

    [SkinConfig("Lanecover On Song End (曲终合闸拉帘)", DefaultValue = true, Description = "打完最后一颗 Note 后（非 Autoplay 且非失败）在 1000ms 内平滑合闸拉帘，衔接尾场与 500ms 黑幕收口")]
    public bool LanecoverOnSongEnd { get; set; } = true;

    [SkinConfig("Lift (底托贴图)", DefaultValue = "lane000", Description = "输入 customize/lanecover 下的文件名回车生效（如 lane000 / lane012 / lane012_anim，支持 .png 与动态 *_anim.mp4）")]
    public string Lift { get; set; } = "lane000";

    [SkinConfig("Lift Height (判定线抬升 0~500)", DefaultValue = "0", Description = "按千分比 0~500（0%~50% 轨道高度）抬升真 HitPosition 与红线/判定区（关闭宿主全局判定线覆盖时生效；开启全局覆盖时自动对齐宿主判定线）")]
    public string LiftHeight { get; set; } = "0";

    // 5. Judge, Ghost & Timing
    [SkinConfig("Judge (判定字体)", OptionsDirectory = "customize/judge", OptionsPattern = "*.png", DefaultValue = "default", Description = "直读 22 套 IIDX 实机判定图集")]
    public string JudgeTheme { get; set; } = "default";

    [SkinConfig("Judge Position (判定区纵向档位)", Options = new[] { "-2", "-1", "0 (Normal)", "+1", "+2", "+3", "+4", "+5", "+6", "+7", "+8", "+9", "+10" }, DefaultValue = "0 (Normal)", Description = "完全对齐 IIBMS 街机档位（-2=-80px，+1..+10=+50..+500px 上移）")]
    public string JudgePosition { get; set; } = "0 (Normal)";

    [SkinConfig("Judge Font Size (判定字体缩放)", Options = new[]
    {
        "300%", "290%", "280%", "270%", "260%", "250%", "240%", "230%", "220%", "210%",
        "200%", "190%", "180%", "170%", "160%", "150%", "140%", "130%", "120%", "110%",
        "100%", "90%", "80%", "70%", "60%", "50%", "40%", "30%", "20%", "10%",
    }, DefaultValue = "100%", Description = "对齐 IIBMS Judge Font Size（10% ~ 300%）")]
    public string JudgeFontSize { get; set; } = "100%";

    [SkinConfig("Judge Display (判定显示模式)", Options = new[] { "Text + Combo", "Combo Only (Centered)" }, DefaultValue = "Text + Combo", Description = "Text + Combo=判定词+连击；Combo Only=仅居中显示连击数字")]
    public string JudgeDisplay { get; set; } = "Text + Combo";

    [SkinConfig("Judge Flicker (判定闪烁)", DefaultValue = true, Description = "开启=PGREAT 120Hz三色与其余判定闪烁；关闭=静态常亮")]
    public bool JudgeFlicker { get; set; } = true;

    [SkinConfig("FAST / SLOW (快慢显示)", Options = new[] { "Type A", "Type B", "Type C", "OFF" }, DefaultValue = "Type A", Description = "对齐 IIBMS FAST/SLOW 位置（A=判定上方 / B=轨道外侧 / C=中轴）")]
    public string FastSlow { get; set; } = "Type A";

    [SkinConfig("Scratch FAST / SLOW (搓盘独立快慢)", DefaultValue = true, Description = "开启后搓盘显示独立 S-FAST/S-SLOW 图标与错位布局")]
    public bool ScratchFastSlow { get; set; } = true;

    [SkinConfig("Ghost Position (实时分差位置)", Options = new[] { "Type A", "Type B", "Type C", "OFF" }, DefaultValue = "Type A", Description = "对齐 IIBMS Ghost 位置（A=随判定闪烁 / B=外侧常驻 / C=中轴常驻）")]
    public string GhostPosition { get; set; } = "Type A";

    [SkinConfig("Ghost Target (实时分差目标)", Options = new[] { "My Best -> AAA", "AAA", "AA", "A", "Max" }, DefaultValue = "My Best -> AAA", Description = "按 IIDX EX Score (2×PG+GR) 计算实时分差；My Best 无纪录时自动回退 AAA")]
    public string GhostTarget { get; set; } = "My Best -> AAA";

    [SkinConfig("Ghost Color (分差配色)", Options = new[] { "White / Red", "White Only" }, DefaultValue = "White / Red", Description = "White / Red=负分红字；White Only=正负全白")]
    public string GhostColor { get; set; } = "White / Red";

    [SkinConfig("Show Timing Bar (判定上方偏移条)", DefaultValue = false, Description = "可选扩展：在判定区正上方额外显示实时偏移指示条（IIBMS 默认关闭）")]
    public bool ShowTimingBar { get; set; } = false;

    // 6. Bomb, Laser & FX
    [SkinConfig("Bomb (打击炸裂)", OptionsDirectory = "customize/bomb", DefaultValue = "RESIDENT", Description = "直读 IIBMS customize/bomb 图集（Additive 混合）")]
    public string Bomb { get; set; } = "RESIDENT";

    [SkinConfig("Bomb Scale (炸裂缩放)", DefaultValue = "1.0", Description = "输入数字回车生效，范围 0.1 ~ 2.5（对齐 IIBMS Bomb Offset Size）")]
    public string BombScale { get; set; } = "1.0";

    [SkinConfig("Bomb Transparency (炸裂透明度)", DefaultValue = "0", Description = "输入数字回车生效，范围 0 ~ 99（0=完全不透明，对齐 IIBMS Bomb Offset a）")]
    public string BombAlpha { get; set; } = "0";

    [SkinConfig("Bomb Offset Y (炸裂纵向偏移)", DefaultValue = "0", Description = "输入数字回车生效，范围 -200 ~ 200（正值上移，对齐 IIBMS Bomb Offset posY）")]
    public string BombOffsetY { get; set; } = "0";

    [SkinConfig("Bomb Animation Time (炸裂时长ms)", DefaultValue = "0", Description = "输入数字回车生效，0=使用炸裂原生时长，1~5000=自定义毫秒")]
    public string BombAnimTime { get; set; } = "0";

    [SkinConfig("Laser (键光样式)", OptionsDirectory = "customize/laser", DefaultValue = "Default", Description = "直读 IIBMS customize/laser 图集（自动还原各样式原生 blend 模式）")]
    public string Laser { get; set; } = "Default";

    [SkinConfig("Laser Length (键光长度)", Options = new[] { "normal", "long", "short", "veryshort" }, DefaultValue = "normal")]
    public string LaserLength { get; set; } = "normal";

    [SkinConfig("Full Combo (全连特效)", OptionsDirectory = "customize/fullcombo", DefaultValue = "IIDX_34", Description = "直读 26 套 IIDX 历代实机 Full Combo 演出（仅在达成全连时按需加载）")]
    public string FullCombo { get; set; } = "IIDX_34";

    [SkinConfig("Outro Clear Pause (通关尾场与黑幕收口)", DefaultValue = true, Description = "通关后按 IIBMS 保留尾场停顿与 500ms 黑幕收口（普通通关 1500ms；全连按当前 Full Combo 动画时长 + 500ms）；关闭则回退宿主默认 1000ms")]
    public bool OutroPause { get; set; } = true;

    [SkinConfig("Arcade Fail Shutter (街机关门接管失败)", DefaultValue = true, Description = "Animated 且存在 failed.bin 时禁用原生缩放/倾斜/变灰并完整播放 2980ms 街机关门（3000ms 衔接结算）；Static 或缺失 failed.bin 自动回退原生")]
    public bool CustomFailAnimation { get; set; } = true;

    [SkinConfig("Fail Audio Mode (失败音轨行为)", Options = new[] { "stop", "fade", "default" }, DefaultValue = "stop", Description = "街机关门接管失败时的音轨处理：stop=立即停轨静音(IIBMS原版)；fade=快速淡出；default=保留原生减速与音效")]
    public string FailAudioMode { get; set; } = "stop";

    // 1.5 SP Mode (7K+1S)
    [SkinConfig("SP Player Side (SP 游玩侧)", Options = new[] { "1P", "2P" }, DefaultValue = "1P", Description = "SP (7K+1S) play side (1P = left lane & left scratch, 2P = right lane & right scratch). Also drives SP Results when ResultPlayerSide is Follow.")]
    public string SpPlayerSide { get; set; } = "1P";

    [SkinConfig("SP Lane Width (SP 轨道宽度)", Options = new[] { "Arcade", "Wide" }, DefaultValue = "Arcade", Description = "SP lane width: Arcade (432px) or Wide (576px).")]
    public string SpLaneWidth { get; set; } = "Arcade";

    [SkinConfig("SP Lane Centering (SP 轨道居中)", DefaultValue = false, Description = "Center the SP lane toward the middle of the screen (IIBMS Lane Centering).")]
    public bool SpLaneCentering { get; set; } = false;

    [SkinConfig("SP Score Graph (SP 分数曲线位置)", Options = new[] { "OFF", "ON - Lane", "ON - Edge" }, DefaultValue = "ON - Lane", Description = "SP Score Graph panel placement (mirrors automatically between 1P and 2P).")]
    public string SpScoreGraph { get; set; } = "ON - Lane";

    private readonly Bindable<string> spPlayerSideBindable = new Bindable<string>("1P");
    private readonly Bindable<string> spLaneWidthBindable = new Bindable<string>("Arcade");
    private readonly Bindable<bool> spLaneCenteringBindable = new Bindable<bool>(false);
    private readonly Bindable<string> spScoreGraphBindable = new Bindable<string>("ON - Lane");

    // 7. Result Screen (33rd Sparkle Shower DP / SP)
    [SkinConfig("Result Side (结算玩家侧)", Options = new[] { "Follow", "1P", "2P" }, DefaultValue = "Follow", Description = "33rd 结算布局侧：Follow=SP 跟随 SpPlayerSide（DP 默认 1P）；1P/2P=强制指定结算侧别")]
    public string ResultPlayerSide { get; set; } = "Follow";

    [SkinConfig("Result Language (结算语言)", Options = new[] { "A", "J" }, DefaultValue = "A", Description = "33rd DP 结算局部标签语言：A=英文 (result/a)；J=日文 (result/j)")]
    public string ResultLanguage { get; set; } = "A";

    [SkinConfig("Result FAST/SLOW (结算快慢样式)", Options = new[] { "Standard", "EX" }, DefaultValue = "Standard", Description = "Standard=标准 FAST/SLOW + COMBO BREAK；EX=转盘与按键分离")]
    public string ResultFastSlowMode { get; set; } = "Standard";

    private readonly Bindable<string> resultPlayerSideBindable = new Bindable<string>("Follow");
    private readonly Bindable<string> resultLanguageBindable = new Bindable<string>("A");
    private readonly Bindable<string> resultFastSlowModeBindable = new Bindable<string>("Standard");

    // 8. Song Select Screen (33rd Sparkle Shower, loaded via independent SongSelectBeatmaniaIidx.csx on Edge)
    [SkinConfig("Song Select Theme (33rd 选歌界面)", DefaultValue = true, Description = "启用 beatmania IIDX 33rd Sparkle Shower 1:1 选歌主题（须在「设置 → 用户界面 → 主菜单 → 单人选歌界面来源」选择「脚本皮肤选歌界面」方可启用；选「标准选歌界面」或「规则集专用选歌界面」时自动退让不接管；原生 SK-la 自动回退默认选歌）")]
    public bool EnableCustomSongSelect { get; set; } = true;

    [SkinConfig("Song Select Language (选歌语言)", Options = new[] { "A", "J", "K" }, DefaultValue = "A", Description = "33rd 选歌分类图标与排序标签语言：A=英文 / J=日文 / K=韩文")]
    public string SongSelectLanguage { get; set; } = "A";

    [SkinConfig("Theme BGM (33rd 主题背景音乐)", DefaultValue = true, Description = "播放已确认的 IIDX 系统 BGM 分层、选歌前奏与循环段、进图和转场音效、结算 BGM")]
    public bool EnableThemeBgm { get; set; } = true;

    [SkinConfig("System BGM Mode (系统 BGM 曲目)", Options = new[] { "Auto (Original)", "Opening", "Select Standard", "Free", "Hazard", "P-Free", "Dani", "StepUp", "Arena", "BPL Battle", "Off" }, DefaultValue = "Auto (Original)", Description = "自动采用 l0/l1 主界面分层、l2/l3 选歌前奏与循环；也可固定整套使用指定曲目或关闭")]
    public string SystemBgmMode { get; set; } = "Auto (Original)";

    [SkinConfig("Song Preview (选歌曲目试听)", DefaultValue = true, Description = "开启后在选歌移动光标停稳 250ms 时自动播放曲目试听（匹配 IIDX 33 10s 原版 _pre 或谱面试听），结束后淡回系统 BGM")]
    public bool SongPreviewEnabled { get; set; } = true;

    [SkinConfig("Song Preview Loop (循环试听)", DefaultValue = false, Description = "默认关闭（单次播完试听后自动淡回系统 BGM）；开启后持续循环当前试听")]
    public bool SongPreviewLoop { get; set; } = false;

    [SkinConfig("Song Preview Cutoff (试听自定义截断)", Options = new[] { "None (Default)", "10s", "15s", "20s", "30s" }, DefaultValue = "None (Default)", Description = "默认无截断（IIDX _pre 按完整文件时长播放，其余谱面按 10s 播放）；可指定自定义截断秒数")]
    public string SongPreviewCutoff { get; set; } = "None (Default)";

    private readonly Bindable<bool> songSelectEnabledBindable = new Bindable<bool>(true);
    private readonly Bindable<string> songSelectLanguageBindable = new Bindable<string>("A");
    private readonly Bindable<bool> themeBgmEnabledBindable = new Bindable<bool>(true);
    private readonly Bindable<string> menuBgmPathBindable = new Bindable<string>(string.Empty);
    private readonly Bindable<string> menuBgmLayerPathBindable = new Bindable<string>(string.Empty);
    private readonly Bindable<string> selectBgmIntroPathBindable = new Bindable<string>(string.Empty);
    private readonly Bindable<string> selectBgmPathBindable = new Bindable<string>(string.Empty);
    private readonly Bindable<string> resultBgmPathBindable = new Bindable<string>(string.Empty);
    private readonly Bindable<bool> songPreviewEnabledBindable = new Bindable<bool>(true);
    private readonly Bindable<bool> songPreviewLoopBindable = new Bindable<bool>(false);
    private readonly Bindable<double> songPreviewCutoffSecBindable = new Bindable<double>(0.0);
    private readonly Bindable<string> previewsDirBindable = new Bindable<string>(string.Empty);
    private readonly object songSelectScriptLock = new object();
    private SandboxedScriptRunner? songSelectRunner;
    private Type? cachedSongSelectRootType;
    private DateTime cachedSongSelectScriptWriteUtc;
    private bool songSelectLoadFailed;
    private SandboxedScriptRunner? mainMenuScriptRunner;
    private Type? cachedMainMenuRootType;
    private DateTime cachedMainMenuScriptWriteUtc;
    private bool mainMenuLoadFailed;

    public IBindable<string> SpPlayerSideBindable => spPlayerSideBindable;
    public IBindable<string> SpLaneWidthBindable => spLaneWidthBindable;
    public IBindable<bool> SpLaneCenteringBindable => spLaneCenteringBindable;
    public IBindable<string> SpScoreGraphBindable => spScoreGraphBindable;
    public IBindable<string> ResultPlayerSideBindable => resultPlayerSideBindable;
    public IBindable<string> ResultLanguageBindable => resultLanguageBindable;
    public IBindable<string> ResultFastSlowModeBindable => resultFastSlowModeBindable;
    public IBindable<bool> ThemeBgmEnabledBindable => themeBgmEnabledBindable;
    public string ResultBgmPath => resultBgmPathBindable.Value;

    public string ResolveThemeBgmPath(string fileName)
    {
        if (!EnableThemeBgm || string.IsNullOrWhiteSpace(fileName))
            return string.Empty;

        string? dir = !string.IsNullOrEmpty(skinDirectory) ? skinDirectory : resolveFallbackSkinDirectory();
        if (string.IsNullOrEmpty(dir))
            return string.Empty;

        string path = Path.Combine(dir, "select", "sound", fileName);
        return File.Exists(path) ? path : string.Empty;
    }

    private byte[]? cachedResultAnimBin;
    private IidxResultAnimData? cachedResultAnimData;
    private byte[]? cachedSelectAnimBin;
    private byte[]? cachedTransitionAnimBin;

    public Texture? GetResultTexture(string name, string? langOverride = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        string langDir = string.Equals(langOverride ?? ResultLanguage, "J", StringComparison.OrdinalIgnoreCase) ? "j" : "a";
        return LoadLocalTexture($"result/{langDir}/{name}.png")
               ?? LoadLocalTexture($"result/common/{name}.png");
    }

    public byte[]? GetResultAnimBin()
    {
        if (cachedResultAnimBin != null)
            return cachedResultAnimBin;

        try
        {
            if (directoryStore != null)
            {
                byte[]? data = directoryStore.Get("result/result_anim.bin");
                if (data != null && data.Length > 10)
                    return cachedResultAnimBin = data;
            }

            if (!string.IsNullOrEmpty(skinDirectory))
            {
                string path = Path.Combine(skinDirectory, "result", "result_anim.bin");
                if (File.Exists(path))
                    return cachedResultAnimBin = File.ReadAllBytes(path);
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"[BeatmaniaIidxSkin] Failed to read result/result_anim.bin: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
        }

        return null;
    }

    internal IidxResultAnimData? GetResultAnimData()
    {
        if (cachedResultAnimData != null)
            return cachedResultAnimData;

        byte[]? bin = GetResultAnimBin();
        if (bin == null)
            return null;

        cachedResultAnimData = IidxResultAnimData.Parse(bin);
        return cachedResultAnimData;
    }

    public byte[]? GetSelectAnimBin()
    {
        if (cachedSelectAnimBin != null)
            return cachedSelectAnimBin;

        try
        {
            if (directoryStore != null)
            {
                byte[]? data = directoryStore.Get("select/select_anim.bin");
                if (data != null && data.Length > 10)
                    return cachedSelectAnimBin = data;
            }

            if (!string.IsNullOrEmpty(skinDirectory))
            {
                string path = Path.Combine(skinDirectory, "select", "select_anim.bin");
                if (File.Exists(path))
                    return cachedSelectAnimBin = File.ReadAllBytes(path);
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"[BeatmaniaIidxSkin] Failed to read select/select_anim.bin: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
        }

        return null;
    }

    public byte[]? GetTransitionAnimBin()
    {
        if (cachedTransitionAnimBin != null)
            return cachedTransitionAnimBin;

        try
        {
            if (!string.IsNullOrEmpty(skinDirectory))
            {
                string path = Path.Combine(skinDirectory, "transition", "dlbg_native.bin");
                if (File.Exists(path))
                    return cachedTransitionAnimBin = File.ReadAllBytes(path);
            }

            if (directoryStore != null)
            {
                byte[]? data = directoryStore.Get("transition/dlbg_native.bin");
                if (data != null && data.Length > 10)
                    return cachedTransitionAnimBin = data;
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"[BeatmaniaIidxSkin] Failed to read transition/dlbg_native.bin: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
        }

        return null;
    }

    private void syncResultConfigBindables()
    {
        string spSide = string.Equals(SpPlayerSide, "2P", StringComparison.OrdinalIgnoreCase) ? "2P" : "1P";
        string spWidth = string.Equals(SpLaneWidth, "Wide", StringComparison.OrdinalIgnoreCase) ? "Wide" : "Arcade";
        bool spCentered = SpLaneCentering;
        string spGraph = string.Equals(SpScoreGraph, "OFF", StringComparison.OrdinalIgnoreCase)
            ? "OFF"
            : string.Equals(SpScoreGraph, "ON - Edge", StringComparison.OrdinalIgnoreCase)
                ? "ON - Edge"
                : "ON - Lane";

        SpPlayerSide = spSide;
        SpLaneWidth = spWidth;
        SpLaneCentering = spCentered;
        SpScoreGraph = spGraph;

        spPlayerSideBindable.Value = spSide;
        spLaneWidthBindable.Value = spWidth;
        spLaneCenteringBindable.Value = spCentered;
        spScoreGraphBindable.Value = spGraph;

        string side = string.Equals(ResultPlayerSide, "1P", StringComparison.OrdinalIgnoreCase)
            ? "1P"
            : string.Equals(ResultPlayerSide, "2P", StringComparison.OrdinalIgnoreCase)
                ? "2P"
                : "Follow";
        string lang = string.Equals(ResultLanguage, "J", StringComparison.OrdinalIgnoreCase) ? "J" : "A";
        string fs = string.Equals(ResultFastSlowMode, "EX", StringComparison.OrdinalIgnoreCase) ? "EX" : "Standard";

        ResultPlayerSide = side;
        ResultLanguage = lang;
        ResultFastSlowMode = fs;

        resultPlayerSideBindable.Value = side;
        resultLanguageBindable.Value = lang;
        resultFastSlowModeBindable.Value = fs;

        string selectLang = string.Equals(SongSelectLanguage, "J", StringComparison.OrdinalIgnoreCase)
            ? "J"
            : string.Equals(SongSelectLanguage, "K", StringComparison.OrdinalIgnoreCase)
                ? "K"
                : "A";
        SongSelectLanguage = selectLang;
        songSelectLanguageBindable.Value = selectLang;
        songSelectEnabledBindable.Value = EnableCustomSongSelect;
        themeBgmEnabledBindable.Value = EnableThemeBgm;

        string bgmMode = string.IsNullOrWhiteSpace(SystemBgmMode) ? "Auto (Original)" : SystemBgmMode.Trim();
        if (!EnableThemeBgm || bgmMode.Equals("Off", StringComparison.OrdinalIgnoreCase))
        {
            menuBgmPathBindable.Value = string.Empty;
            menuBgmLayerPathBindable.Value = string.Empty;
            selectBgmIntroPathBindable.Value = string.Empty;
            selectBgmPathBindable.Value = string.Empty;
            resultBgmPathBindable.Value = string.Empty;
        }
        else if (bgmMode.Equals("Auto (Original)", StringComparison.OrdinalIgnoreCase))
        {
            menuBgmPathBindable.Value = ResolveThemeBgmPath("native/syssd_bgm_default_l0.wav");
            menuBgmLayerPathBindable.Value = ResolveThemeBgmPath("native/syssd_bgm_default_l1.wav");
            selectBgmIntroPathBindable.Value = ResolveThemeBgmPath("native/syssd_bgm_default_l2.wav");
            selectBgmPathBindable.Value = ResolveThemeBgmPath("native/syssd_bgm_default_l3.wav");
            resultBgmPathBindable.Value = ResolveThemeBgmPath("native/syssd_result_a_gaya.wav");
        }
        else
        {
            string overrideFile = bgmMode switch
            {
                "Opening" => "bgm_opening.mp3",
                "Select Standard" => "bgm_select.mp3",
                "Free" => "bgm_default_free.mp3",
                "Hazard" => "bgm_default_hazard.mp3",
                "P-Free" => "bgm_default_p_free.mp3",
                "Dani" => "bgm_default_dani.mp3",
                "StepUp" => "bgm_default_stepup.mp3",
                "Arena" => "bgm_default_arena.mp3",
                "BPL Battle" => "bgm_default_bpl_battle.mp3",
                _ => "bgm_select.mp3",
            };
            string resolved = ResolveThemeBgmPath(overrideFile);
            if (string.IsNullOrEmpty(resolved))
                resolved = ResolveThemeBgmPath("bgm_select.mp3");
            menuBgmPathBindable.Value = resolved;
            menuBgmLayerPathBindable.Value = string.Empty;
            selectBgmIntroPathBindable.Value = string.Empty;
            selectBgmPathBindable.Value = resolved;
            resultBgmPathBindable.Value = ResolveThemeBgmPath("native/syssd_result_a_gaya.wav");
        }

        songPreviewEnabledBindable.Value = SongPreviewEnabled;
        songPreviewLoopBindable.Value = SongPreviewLoop;
        songPreviewCutoffSecBindable.Value = (SongPreviewCutoff ?? string.Empty).Trim() switch
        {
            "10s" => 10.0,
            "15s" => 15.0,
            "20s" => 20.0,
            "30s" => 30.0,
            _ => 0.0,
        };

        string? dir = !string.IsNullOrEmpty(skinDirectory) ? skinDirectory : resolveFallbackSkinDirectory();
        string previewsDir = !string.IsNullOrEmpty(dir) ? Path.Combine(dir, "select", "sound", "previews") : string.Empty;
        previewsDirBindable.Value = !string.IsNullOrEmpty(previewsDir) && Directory.Exists(previewsDir) ? previewsDir : string.Empty;
    }

    #endregion

    public BeatmaniaIidxSkin()
    {
    }

    public BeatmaniaIidxSkin(IResourceStore<byte[]> directoryStore)
    {
        this.directoryStore = directoryStore;
        skinDirectory = resolveDirectoryFromStore(directoryStore);
    }

    public BeatmaniaIidxSkin(SkinInfo skinInfo, IStorageResourceProvider resources, IResourceStore<byte[]> directoryStore)
        : this(directoryStore)
    {
    }

    private float bombScaleValue = 1.0f;
    private int bombAlphaValue = 0;
    private float bombOffsetYValue = 0f;
    private int bombAnimTimeValue = 0;
    private float turntableRpmValue = 33.3f;
    private float turntableScaleValue = 1.0f;
    private int suddenPlusValue = 0;
    private int hiddenPlusValue = 0;
    private int liftHeightValue = 0;
    private int graphBgTransparencyValue = 0;

    private static float parseAndClampFloat(string? raw, float min, float max, float fallback, out string canonical)
    {
        float val = fallback;

        if (!string.IsNullOrWhiteSpace(raw)
            && float.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
            && float.IsFinite(parsed))
        {
            val = Math.Clamp(parsed, min, max);
        }

        canonical = val.ToString("0.##", CultureInfo.InvariantCulture);
        return val;
    }

    private static int parseAndClampInt(string? raw, int min, int max, int fallback, out string canonical)
    {
        int val = fallback;

        if (!string.IsNullOrWhiteSpace(raw)
            && float.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
            && float.IsFinite(parsed))
        {
            val = Math.Clamp((int)Math.Round(parsed), min, max);
        }

        canonical = val.ToString(CultureInfo.InvariantCulture);
        return val;
    }

    private void normalizeNumericConfigs()
    {
        bombScaleValue = parseAndClampFloat(BombScale, 0.1f, 2.5f, bombScaleValue, out string bs);
        BombScale = bs;

        bombAlphaValue = parseAndClampInt(BombAlpha, 0, 99, bombAlphaValue, out string ba);
        BombAlpha = ba;

        bombOffsetYValue = parseAndClampFloat(BombOffsetY, -200f, 200f, bombOffsetYValue, out string boy);
        BombOffsetY = boy;

        bombAnimTimeValue = parseAndClampInt(BombAnimTime, 0, 5000, bombAnimTimeValue, out string bat);
        BombAnimTime = bat;

        turntableRpmValue = parseAndClampFloat(TurntableRpm, -120f, 120f, turntableRpmValue, out string rpm);
        TurntableRpm = rpm;

        turntableScaleValue = parseAndClampFloat(TurntableScale, 0.5f, 2.0f, turntableScaleValue, out string ts);
        TurntableScale = ts;

        suddenPlusValue = parseAndClampInt(SuddenPlus, 0, 900, suddenPlusValue, out string sp);
        SuddenPlus = sp;

        hiddenPlusValue = parseAndClampInt(HiddenPlus, 0, 900, hiddenPlusValue, out string hp);
        HiddenPlus = hp;

        liftHeightValue = parseAndClampInt(LiftHeight, 0, 500, liftHeightValue, out string lh);
        LiftHeight = lh;

        graphBgTransparencyValue = parseAndClampInt(GraphBgTransparency, -200, 55, graphBgTransparencyValue, out string gbt);
        GraphBgTransparency = gbt;
    }

    private float resolveJudgeScale()
    {
        string raw = (JudgeFontSize ?? "100%").Trim().TrimEnd('%');
        if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float pct) && float.IsFinite(pct))
        {
            float scale = pct > 3.5f ? pct / 100f : pct;
            return Math.Clamp(scale, 0.1f, 3.0f);
        }

        return 1.0f;
    }

    private float resolveJudgePositionDy()
    {
        if (!string.IsNullOrWhiteSpace(JudgePosition) && judge_position_dy_map.TryGetValue(JudgePosition.Trim(), out float dy))
            return dy;

        return 0f;
    }

    private float resolveLaneBrightness()
        => !string.IsNullOrWhiteSpace(LaneBrightness) && lane_brightness_map.TryGetValue(LaneBrightness.Trim(), out float v) ? v : 1.0f;

    private float resolveLaneObjectsBrightness()
        => !string.IsNullOrWhiteSpace(LaneObjectsBrightness) && lane_objects_brightness_map.TryGetValue(LaneObjectsBrightness.Trim(), out float v) ? v : 1.0f;

    private float resolveIntroSpeed()
    {
        string raw = (IntroSpeed ?? "1.0x").Trim();
        if (raw.StartsWith("Instant", StringComparison.OrdinalIgnoreCase))
            return 0f;

        string num = raw.TrimEnd('x', 'X', ' ');
        if (float.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) && float.IsFinite(parsed) && parsed > 0f)
            return Math.Clamp(parsed, 1.0f, 4.0f);

        return 1.0f;
    }

    private float resolveBgaDarkness()
    {
        string raw = (BgaDarkness ?? "0%").Trim().TrimEnd('%', ' ');
        if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float pct) && float.IsFinite(pct))
            return Math.Clamp(pct / 100f, 0f, 1f);

        return 0f;
    }

    public void Initialize(ISkinSource baseSkin, IStorageResourceProvider resources)
    {
        this.baseSkin = baseSkin;

        if (string.IsNullOrEmpty(skinDirectory))
            skinDirectory = resolveFallbackSkinDirectory();

        IResourceStore<byte[]>? store = directoryStore;

        if (store == null && !string.IsNullOrEmpty(skinDirectory) && Directory.Exists(skinDirectory))
            store = new StorageBackedResourceStore(new NativeStorage(skinDirectory));

        if (store != null && resources?.Renderer != null)
        {
            var loader = resources.CreateTextureLoaderStore(store);
            if (loader != null)
                localTextures = new TextureStore(resources.Renderer, loader, scaleAdjust: 1f);
        }

        if (store != null && resources?.AudioManager != null)
            localSamples = resources.AudioManager.GetSampleStore(store);

        loadPersistedConfig();
        normalizeNumericConfigs();
        syncResultConfigBindables();
    }

    public void OnConfigChanged(string propertyName, object? newValue)
    {
        if (loadingConfig)
            return;

        normalizeNumericConfigs();
        syncResultConfigBindables();
        savePersistedConfig();

        if (string.Equals(propertyName, nameof(Bomb), StringComparison.OrdinalIgnoreCase)
            || string.Equals(propertyName, nameof(BombAnimTime), StringComparison.OrdinalIgnoreCase))
            bombCache.Clear();
        else if (string.Equals(propertyName, nameof(CnNotes), StringComparison.OrdinalIgnoreCase)
                 || string.Equals(propertyName, nameof(HcnNotes), StringComparison.OrdinalIgnoreCase)
                 || string.Equals(propertyName, nameof(CnThickness), StringComparison.OrdinalIgnoreCase)
                 || string.Equals(propertyName, nameof(UseHcnForHold), StringComparison.OrdinalIgnoreCase))
        {
            holdBodyCache.Clear();
            cnBombCache.Clear();
        }
        else if (string.Equals(propertyName, nameof(Laser), StringComparison.OrdinalIgnoreCase)
                 || string.Equals(propertyName, nameof(LaserLength), StringComparison.OrdinalIgnoreCase))
        {
            laserOneshotCache.Clear();
            laserBlendCache.Clear();
        }
        else if (string.Equals(propertyName, nameof(JudgeTheme), StringComparison.OrdinalIgnoreCase))
            judgeCropCache.Clear();
        else if (string.Equals(propertyName, nameof(Stage), StringComparison.OrdinalIgnoreCase)
                 || string.Equals(propertyName, nameof(StageMode), StringComparison.OrdinalIgnoreCase))
            clearStageAnimCache();
        else if (string.Equals(propertyName, nameof(EffectorPreset), StringComparison.OrdinalIgnoreCase))
            stageAnimCropCache.Clear();
        else if (string.Equals(propertyName, nameof(FullCombo), StringComparison.OrdinalIgnoreCase))
        {
            clearFcCache();
            clearPrefixTextureCache("customize/fullcombo/");
        }
        else if (string.Equals(propertyName, nameof(Lanecover), StringComparison.OrdinalIgnoreCase)
                 || string.Equals(propertyName, nameof(Lift), StringComparison.OrdinalIgnoreCase)
                 || string.Equals(propertyName, nameof(GraphBg), StringComparison.OrdinalIgnoreCase))
        {
            clearPrefixTextureCache("customize/lanecover/");
        }
    }

    public Drawable? GetDrawableComponent(ISkinComponentLookup lookup)
    {
        if (lookup is GlobalSkinnableContainerLookup globalLookup)
        {
            // 清除全局默认产生的 HUD 组件，舞台与恒速转盘由 ManiaSkinComponents.StageBackground 承载（兼容官版 Ez2Lazer）。
            if (globalLookup.Lookup == GlobalSkinnableContainers.MainHUDComponents)
                return new DefaultSkinComponentsContainer(_ => { });

            // 1:1 IIDX 33rd Sparkle Shower DP 结算画面（SoloResultsScreenV2，零 Ez2Lazer 底栏/工具栏残留）
            if (globalLookup.Ruleset == null && globalLookup.Lookup == GlobalSkinnableContainers.Results)
            {
                var root = new Container { RelativeSizeAxes = Axes.Both };
                root.Add(new Iidx33DPResultsRoot(this));
                return root;
            }

            if (globalLookup.Ruleset == null && globalLookup.Lookup == GlobalSkinnableContainers.MainMenu)
            {
                Drawable? menuRoot = tryCreateMainMenuRoot();
                if (menuRoot != null)
                {
                    var root = new Container { RelativeSizeAxes = Axes.Both };
                    root.Add(menuRoot);
                    return root;
                }
            }

            // 1:1 IIDX 33rd Sparkle Shower 选歌界面（通过独立 SongSelectBeatmaniaIidx.csx 动态加载；
            // 运行时探针仅在支持 ISongSelectThemeHost 的 Edge 宿主启用，原生 SK-la 零错误回退默认选歌）
            if (globalLookup.Ruleset == null && globalLookup.Lookup == GlobalSkinnableContainers.SongSelect)
            {
                Drawable? selectRoot = tryCreateSongSelectRoot();
                if (selectRoot != null)
                {
                    var root = new Container { RelativeSizeAxes = Axes.Both };
                    root.Add(selectRoot);
                    return root;
                }
            }
        }

        return null;
    }

    private static bool hasEdgeSongSelectThemeHost() =>
        Type.GetType("osu.Game.EzOsuGame.Screens.Select.ISongSelectThemeHost, osu.Game", throwOnError: false) != null;

    private static bool hasEdgeMainMenuThemeHost() =>
        Type.GetType("osu.Game.Screens.Menu.IMainMenuThemeHost, osu.Game", throwOnError: false) != null;

    private Drawable? tryCreateMainMenuRoot()
    {
        if (!hasEdgeMainMenuThemeHost())
            return null;

        string? directory = skinDirectory;
        if (string.IsNullOrEmpty(directory))
            directory = resolveFallbackSkinDirectory();

        if (string.IsNullOrEmpty(directory))
            return null;

        string scriptPath = Path.Combine(directory, "MainMenuBeatmaniaIidx.csx");
        if (!File.Exists(scriptPath))
            return null;

        try
        {
            DateTime writeUtc = File.GetLastWriteTimeUtc(scriptPath);

            lock (songSelectScriptLock)
            {
                if (cachedMainMenuRootType != null && cachedMainMenuScriptWriteUtc == writeUtc
                    && Activator.CreateInstance(cachedMainMenuRootType, (IScriptedSkin)this) is Drawable cachedInstance)
                    return cachedInstance;

                if (mainMenuLoadFailed && cachedMainMenuScriptWriteUtc == writeUtc)
                    return null;

                mainMenuScriptRunner ??= new SandboxedScriptRunner();
                mainMenuScriptRunner.ClearCache(scriptPath);
                Drawable instance = mainMenuScriptRunner.LoadScriptAsync<Drawable>(scriptPath, (IScriptedSkin)this)
                                                       .ConfigureAwait(false)
                                                       .GetAwaiter()
                                                       .GetResult();

                cachedMainMenuRootType = instance.GetType();
                cachedMainMenuScriptWriteUtc = writeUtc;
                mainMenuLoadFailed = false;
                return instance;
            }
        }
        catch (Exception ex)
        {
            lock (songSelectScriptLock)
            {
                cachedMainMenuRootType = null;
                cachedMainMenuScriptWriteUtc = File.Exists(scriptPath) ? File.GetLastWriteTimeUtc(scriptPath) : DateTime.MinValue;
                mainMenuLoadFailed = true;
            }

            Logger.Log($"[BeatmaniaIidxSkin] Failed to load MainMenuBeatmaniaIidx.csx: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
            return null;
        }
    }

    private Drawable? tryCreateSongSelectRoot()
    {
        if (!hasEdgeSongSelectThemeHost())
            return null;

        string? dir = skinDirectory;
        if (string.IsNullOrEmpty(dir))
            dir = resolveFallbackSkinDirectory();

        if (string.IsNullOrEmpty(dir))
            return null;

        string scriptPath = Path.Combine(dir, "SongSelectBeatmaniaIidx.csx");
        if (!File.Exists(scriptPath))
            return null;

        try
        {
            DateTime writeUtc = File.GetLastWriteTimeUtc(scriptPath);

            lock (songSelectScriptLock)
            {
                if (cachedSongSelectRootType != null && cachedSongSelectScriptWriteUtc == writeUtc)
                {
                    if (Activator.CreateInstance(cachedSongSelectRootType, (IScriptedSkin)this) is Drawable cachedInstance)
                        return cachedInstance;
                }

                if (songSelectLoadFailed && cachedSongSelectScriptWriteUtc == writeUtc)
                    return null;

                songSelectRunner ??= new SandboxedScriptRunner();
                songSelectRunner.ClearCache(scriptPath);

                Drawable instance = songSelectRunner.LoadScriptAsync<Drawable>(scriptPath, (IScriptedSkin)this)
                                                    .ConfigureAwait(false)
                                                    .GetAwaiter()
                                                    .GetResult();

                cachedSongSelectRootType = instance.GetType();
                cachedSongSelectScriptWriteUtc = writeUtc;
                songSelectLoadFailed = false;
                return instance;
            }
        }
        catch (Exception ex)
        {
            lock (songSelectScriptLock)
            {
                cachedSongSelectRootType = null;
                cachedSongSelectScriptWriteUtc = File.Exists(scriptPath) ? File.GetLastWriteTimeUtc(scriptPath) : DateTime.MinValue;
                songSelectLoadFailed = true;
            }

            Logger.Log($"[BeatmaniaIidxSkin] Failed to load SongSelectBeatmaniaIidx.csx: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
            return null;
        }
    }

    /// <summary>
    /// 通过标准 ISkin 纹理通道向 ManiaTransformer.csx 提供裁切好的 TextureRegion，避免跨 .csx 静态类型耦合。
    /// </summary>
    public Texture? GetTexture(string componentName, WrapMode wrapModeS = default, WrapMode wrapModeT = default)
    {
        if (string.IsNullOrWhiteSpace(componentName))
            return null;

        string norm = componentName.Replace('\\', '/').TrimStart('/');

        if (norm.Equals("stage/stage_dp1p.png", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("stage/stage_dp1p", StringComparison.OrdinalIgnoreCase))
            return GetStageTexture();

        if (norm.StartsWith("iidx/", StringComparison.OrdinalIgnoreCase))
            return resolveLogicalTexture(norm);

        return LoadLocalTexture(norm);
    }

    // 常规游戏音效返回 null 让宿主 SkinManager 自动走回退链（绝不能反向调用 baseSkin.GetSample 引发无限递归）；
    // 仅放行本皮肤私有 select/sound/* 路径，供 SongSelectBeatmaniaIidx.csx 播放 IIDX 33 原生选曲与决定音效。
    public ISample? GetSample(ISampleInfo sampleInfo)
    {
        if (localSamples == null || sampleInfo?.LookupNames == null)
            return null;

        foreach (string rawName in sampleInfo.LookupNames)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                continue;

            string norm = rawName.Replace('\\', '/').TrimStart('/');
            if (!norm.StartsWith("select/sound/", StringComparison.OrdinalIgnoreCase))
                continue;

            ISample? s = localSamples.Get(norm);
            if (s != null)
                return s;

            if (norm.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                s = localSamples.Get(norm.Substring(0, norm.Length - 4));
                if (s != null)
                    return s;
            }
        }

        return null;
    }

    public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
        where TLookup : notnull
        where TValue : notnull
    {
        if (lookup is string key)
        {
            if (key.Equals("iidx/songselect/enabled", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(songSelectEnabledBindable.GetBoundCopy());
            }

            if (key.Equals("iidx/songselect/language", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(songSelectLanguageBindable.GetBoundCopy());
            }

            if (key.Equals("iidx/songselect/anim_bin", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(byte[]))
                {
                    byte[]? bin = GetSelectAnimBin();
                    if (bin != null)
                        return SkinUtils.As<TValue>(new Bindable<byte[]>(bin));
                }
            }

            if (key.Equals("iidx/songselect/transition_anim_bin", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(byte[]))
                {
                    byte[]? bin = GetTransitionAnimBin();
                    if (bin != null)
                        return SkinUtils.As<TValue>(new Bindable<byte[]>(bin));
                }
            }

            if (key.Equals("iidx/songselect/transition_directory", StringComparison.OrdinalIgnoreCase)
                && typeof(TValue) == typeof(string))
            {
                string? directory = skinDirectory ?? resolveFallbackSkinDirectory();
                if (!string.IsNullOrEmpty(directory))
                    return SkinUtils.As<TValue>(new Bindable<string>(Path.Combine(directory, "transition")));
            }

            if (key.Equals("ez/skin/menu_bgm_path", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(menuBgmPathBindable.GetBoundCopy());
            }

            if (key.Equals("ez/skin/menu_bgm_layer_path", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(menuBgmLayerPathBindable.GetBoundCopy());
            }

            if (key.Equals("ez/skin/select_bgm_intro_path", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(selectBgmIntroPathBindable.GetBoundCopy());
            }

            if (key.Equals("ez/skin/select_bgm_path", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(selectBgmPathBindable.GetBoundCopy());
            }

            if (key.Equals("ez/skin/song_preview_enabled", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(songPreviewEnabledBindable.GetBoundCopy());
            }

            if (key.Equals("ez/skin/song_preview_loop", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(songPreviewLoopBindable.GetBoundCopy());
            }

            if (key.Equals("ez/skin/song_preview_cutoff_sec", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(songPreviewCutoffSecBindable.GetBoundCopy());
            }

            if (key.Equals("iidx/bgm/previews_dir", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(previewsDirBindable.GetBoundCopy());
            }

            if (key.Equals("iidx/bgm/enabled", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(themeBgmEnabledBindable.GetBoundCopy());
            }

            if (key.Equals("iidx/bgm/select_path", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(selectBgmPathBindable.GetBoundCopy());
            }

            if (key.Equals("iidx/bgm/result_path", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(resultBgmPathBindable.GetBoundCopy());
            }

            if (key.Equals("ez/gameplay/intro_lead_in_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(resolveIntroLeadInMs()));
            }
            else if (key.Equals("ez/gameplay/intro_hold_on_adjust", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(new Bindable<bool>(resolveIntroHoldOnAdjust()));
            }
            else if (key.Equals("ez/gameplay/intro_hold_ready_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(resolveIntroHoldReadyMs()));
            }
            else if (key.Equals("ez/gameplay/intro_hold_release_grace_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(1000.0));
            }
            else if (key.Equals("ez/gameplay/intro_hold_max_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(20000.0));
            }
            else if (key.Equals("ez/gameplay/intro_adjust_active", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(introAdjustActive);
            }
            else if (key.Equals("ez/gameplay/intro_adjust_pulse", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(int))
                    return SkinUtils.As<TValue>(introAdjustPulse);
            }
            else if (key.Equals("ez/gameplay/outro_delay_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(resolveOutroDelayMs()));
            }
            else if (key.Equals("ez/gameplay/outro_fc_delay_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(resolveOutroFcDelayMs()));
            }
            else if (key.Equals("ez/gameplay/disable_fail_animation", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(new Bindable<bool>(resolveDisableFailAnimation()));
            }
            else if (key.Equals("ez/gameplay/fail_duration_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(resolveFailDurationMs()));
            }
            else if (key.Equals("ez/gameplay/fail_audio_mode", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(new Bindable<string>(resolveEffectiveFailAudioMode()));
            }
            else if (key.Equals("iidx/intro/stage_expand_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(GetStageExpandMs()));
            }
            else if (key.Equals("iidx/intro/ready_start_real_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(resolveIntroLoadEndRealMs()));
            }
            else if (key.Equals("iidx/intro/ready_window_real_ms", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(double))
                    return SkinUtils.As<TValue>(new Bindable<double>(intro_ready_window_real_ms));
            }
            else if (key.Equals("iidx/intro/anchor_before_zero", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(new Bindable<bool>(resolveIntroHoldOnAdjust()));
            }
            else if (key.Equals("iidx/intro/adjust_active/1", StringComparison.OrdinalIgnoreCase))
            {
                introAdjustActive.Value = true;
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(new Bindable<bool>(true));
            }
            else if (key.Equals("iidx/intro/adjust_active/0", StringComparison.OrdinalIgnoreCase))
            {
                introAdjustActive.Value = false;
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(new Bindable<bool>(true));
            }
            else if (key.Equals("iidx/intro/adjust_pulse", StringComparison.OrdinalIgnoreCase))
            {
                introAdjustPulse.Value = unchecked(introAdjustPulse.Value + 1);
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(new Bindable<bool>(true));
            }
            else if (key.Equals("iidx/skin_ini", StringComparison.OrdinalIgnoreCase))
            {
                string? ini = ReadLocalText("skin.ini");
                if (ini != null)
                    return SkinUtils.As<TValue>(new Bindable<string>(ini));
            }
            else if (key.Equals("iidx/stage/name", StringComparison.OrdinalIgnoreCase))
            {
                return SkinUtils.As<TValue>(new Bindable<string>(Stage ?? "34 ZINRAI"));
            }
            else if (key.Equals("iidx/stage/align", StringComparison.OrdinalIgnoreCase))
            {
                return SkinUtils.As<TValue>(new Bindable<string>(StageAlign ?? "Offset10"));
            }
            else if (key.Equals("iidx/stage/mode", StringComparison.OrdinalIgnoreCase))
            {
                string resolved = isAnimatedStageActive() ? "Animated" : "Static";
                return SkinUtils.As<TValue>(new Bindable<string>(resolved));
            }
            else if (key.Equals("iidx/sp/player_side", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(spPlayerSideBindable.GetBoundCopy());
            }
            else if (key.Equals("iidx/sp/lane_width", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(spLaneWidthBindable.GetBoundCopy());
            }
            else if (key.Equals("iidx/sp/lane_centering", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(bool))
                    return SkinUtils.As<TValue>(spLaneCenteringBindable.GetBoundCopy());
            }
            else if (key.Equals("iidx/sp/score_graph", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(spScoreGraphBindable.GetBoundCopy());
            }
            else if (key.StartsWith("ez/gameplay/stage_offset_x_px/", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(float)
                    && int.TryParse(key.Substring("ez/gameplay/stage_offset_x_px/".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int keyCount)
                    && keyCount is 4 or 5 or 6 or 7 or 8)
                    return SkinUtils.As<TValue>(new Bindable<float>(computeSpStageOffsetXPx(keyCount)));
            }
            else if (key.Equals("iidx/stage/anim_bin", StringComparison.OrdinalIgnoreCase))
            {
                byte[]? bin = GetStageAnimBin();
                if (bin != null)
                    return SkinUtils.As<TValue>(new Bindable<byte[]>(bin));
            }
            else if (key.Equals("iidx/stage/sp_anim_bin", StringComparison.OrdinalIgnoreCase))
            {
                byte[]? bin = GetSpStageAnimBin();
                if (bin != null)
                    return SkinUtils.As<TValue>(new Bindable<byte[]>(bin));
            }
            else if (key.Equals("iidx/stage/sp_variant", StringComparison.OrdinalIgnoreCase))
            {
                if (typeof(TValue) == typeof(string))
                    return SkinUtils.As<TValue>(new Bindable<string>(resolveSpStageVariant()));
            }
            else if (key.Equals("iidx/stage/sp_graph_atlas_text", StringComparison.OrdinalIgnoreCase))
            {
                string? atlasText = GetSpGraphAtlasText();
                if (atlasText != null)
                    return SkinUtils.As<TValue>(new Bindable<string>(atlasText));
            }
            else if (key.Equals("iidx/stage/failed_bin", StringComparison.OrdinalIgnoreCase))
            {
                byte[]? bin = GetStageFailedBin();
                if (bin != null)
                    return SkinUtils.As<TValue>(new Bindable<byte[]>(bin));
            }
            else if (key.Equals("iidx/fullcombo/bin", StringComparison.OrdinalIgnoreCase))
            {
                byte[]? bin = GetFullComboBin();
                if (bin != null)
                    return SkinUtils.As<TValue>(new Bindable<byte[]>(bin));
            }
            else if (key.Equals("iidx/effector/meta", StringComparison.OrdinalIgnoreCase))
            {
                int row = resolveEffectorPresetRow(EffectorPreset);
                string meta = string.Join('|', EffectorMode ?? "Beat Pulse", row.ToString(CultureInfo.InvariantCulture));
                return SkinUtils.As<TValue>(new Bindable<string>(meta));
            }
            else if (key.Equals("iidx/stage/layout", StringComparison.OrdinalIgnoreCase))
            {
                string? layoutText = ReadLocalText($"stages/{Stage}/layout.ini")
                                     ?? ReadLocalText("stages/27 HEROIC VERSE/layout.ini");
                if (layoutText != null)
                    return SkinUtils.As<TValue>(new Bindable<string>(layoutText));
            }
            else if (key.Equals("iidx/judge/meta", StringComparison.OrdinalIgnoreCase))
            {
                bool gaugeEven = !string.Equals(GaugePercentage, "Normal", StringComparison.OrdinalIgnoreCase);
                bool comboOnly = string.Equals(JudgeDisplay, "Combo Only (Centered)", StringComparison.OrdinalIgnoreCase);
                bool ghostWhiteOnly = string.Equals(GhostColor, "White Only", StringComparison.OrdinalIgnoreCase);
                string meta = string.Join('|',
                    resolveJudgeScale().ToString("R", CultureInfo.InvariantCulture),
                    resolveJudgePositionDy().ToString("R", CultureInfo.InvariantCulture),
                    FastSlow ?? "Type A",
                    ShowTimingBar ? "1" : "0",
                    GhostTarget ?? "My Best -> AAA",
                    ShowCabinetHud ? "1" : "0",
                    ScoreGraph ?? "ON - Right",
                    ShowJudgeStats ? "1" : "0",
                    resolveLaneBrightness().ToString("R", CultureInfo.InvariantCulture),
                    resolveLaneObjectsBrightness().ToString("R", CultureInfo.InvariantCulture),
                    GrooveGaugeDisplay ?? "Type A",
                    gaugeEven ? "1" : "0",
                    comboOnly ? "1" : "0",
                    JudgeFlicker ? "1" : "0",
                    JudgeTheme ?? "default",
                    ScratchFastSlow ? "1" : "0",
                    GhostPosition ?? "Type A",
                    ghostWhiteOnly ? "1" : "0",
                    resolveIntroSpeed().ToString("R", CultureInfo.InvariantCulture),
                    BgaMode ?? "BG + Storyboard + Video",
                    BgaAspect ?? "4:3 (Arcade Default)",
                    BgaScaling ?? "Fill & Crop (No Black Bars)",
                    resolveBgaDarkness().ToString("R", CultureInfo.InvariantCulture));
                return SkinUtils.As<TValue>(new Bindable<string>(meta));
            }
            else if (key.StartsWith("iidx/cnbomb/meta/", StringComparison.OrdinalIgnoreCase))
            {
                string suffix = key.Substring("iidx/cnbomb/meta/".Length);
                var spec = GetCnBombSpec(suffix);
                if (spec != null && spec.Frames.Length > 0)
                {
                    string meta = string.Join('|',
                        spec.Frames.Length.ToString(CultureInfo.InvariantCulture),
                        spec.FrameWidth.ToString(CultureInfo.InvariantCulture),
                        spec.FrameHeight.ToString(CultureInfo.InvariantCulture),
                        spec.OffsetX.ToString(CultureInfo.InvariantCulture),
                        spec.OffsetY.ToString(CultureInfo.InvariantCulture),
                        spec.StageWidth.ToString(CultureInfo.InvariantCulture),
                        spec.StageHeight.ToString(CultureInfo.InvariantCulture),
                        bombAlphaValue.ToString(CultureInfo.InvariantCulture),
                        bombOffsetYValue.ToString("R", CultureInfo.InvariantCulture));
                    return SkinUtils.As<TValue>(new Bindable<string>(meta));
                }
            }
            else if (key.StartsWith("iidx/laser/meta/", StringComparison.OrdinalIgnoreCase))
            {
                string suffix = key.Substring("iidx/laser/meta/".Length);
                int blend = GetLaserBlend(suffix);
                return SkinUtils.As<TValue>(new Bindable<string>(blend.ToString(CultureInfo.InvariantCulture)));
            }
            else if (key.StartsWith("iidx/laser/oneshot/meta/", StringComparison.OrdinalIgnoreCase))
            {
                string suffix = key.Substring("iidx/laser/oneshot/meta/".Length);
                var spec = GetLaserOneshotSpec(suffix);
                if (spec != null && spec.Frames.Length > 0)
                {
                    string meta = string.Join('|',
                        spec.Frames.Length.ToString(CultureInfo.InvariantCulture),
                        spec.WidthRatio.ToString("R", CultureInfo.InvariantCulture));
                    return SkinUtils.As<TValue>(new Bindable<string>(meta));
                }
            }
            else if (key.Equals("iidx/turntable/meta", StringComparison.OrdinalIgnoreCase))
            {
                var layout = GetTurntableLayout();
                float turnSize = layout.Diameter * turntableScaleValue;
                string meta = string.Join('|',
                    ShowTurntable ? "1" : "0",
                    turntableRpmValue.ToString("R", CultureInfo.InvariantCulture),
                    layout.LeftOffset.X.ToString("R", CultureInfo.InvariantCulture),
                    layout.LeftOffset.Y.ToString("R", CultureInfo.InvariantCulture),
                    layout.RightOffset.X.ToString("R", CultureInfo.InvariantCulture),
                    layout.RightOffset.Y.ToString("R", CultureInfo.InvariantCulture),
                    turnSize.ToString("R", CultureInfo.InvariantCulture));
                return SkinUtils.As<TValue>(new Bindable<string>(meta));
            }
            else if (key.Equals("iidx/cover/meta", StringComparison.OrdinalIgnoreCase))
            {
                var laneMedia = resolveCoverMedia(Lanecover, "lane000", allowOff: false);
                var liftMedia = resolveCoverMedia(Lift, "lane000", allowOff: false);
                var graphMedia = resolveCoverMedia(GraphBg, "off", allowOff: true);
                string meta = string.Join('|',
                    suddenPlusValue.ToString(CultureInfo.InvariantCulture),
                    hiddenPlusValue.ToString(CultureInfo.InvariantCulture),
                    liftHeightValue.ToString(CultureInfo.InvariantCulture),
                    LanecoverOnSongEnd ? "1" : "0",
                    graphBgTransparencyValue.ToString(CultureInfo.InvariantCulture),
                    laneMedia.Mp4FullPath ?? string.Empty,
                    liftMedia.Mp4FullPath ?? string.Empty,
                    graphMedia.Mp4FullPath ?? string.Empty,
                    graphMedia.Enabled ? "1" : "0");
                return SkinUtils.As<TValue>(new Bindable<string>(meta));
            }
            else if (key.StartsWith("iidx/cover/commit/", StringComparison.OrdinalIgnoreCase))
            {
                string rest = key.Substring("iidx/cover/commit/".Length);
                int slash = rest.IndexOf('/');
                if (slash > 0 && slash < rest.Length - 1
                    && int.TryParse(rest.Substring(0, slash), NumberStyles.Integer, CultureInfo.InvariantCulture, out int newSud)
                    && int.TryParse(rest.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int newHid))
                {
                    suddenPlusValue = Math.Clamp(newSud, 0, 900);
                    SuddenPlus = suddenPlusValue.ToString(CultureInfo.InvariantCulture);
                    hiddenPlusValue = Math.Clamp(newHid, 0, 900);
                    HiddenPlus = hiddenPlusValue.ToString(CultureInfo.InvariantCulture);
                    savePersistedConfig();
                    return SkinUtils.As<TValue>(new Bindable<bool>(true));
                }

                return SkinUtils.As<TValue>(new Bindable<bool>(false));
            }
            else if (key.Equals("iidx/bomb/meta", StringComparison.OrdinalIgnoreCase))
            {
                var spec = GetBombSpec();
                if (spec != null)
                {
                    string meta = string.Join('|',
                        spec.Frames.Length.ToString(CultureInfo.InvariantCulture),
                        spec.FrameLengthMs.ToString("R", CultureInfo.InvariantCulture),
                        spec.FrameWidth.ToString(CultureInfo.InvariantCulture),
                        spec.FrameHeight.ToString(CultureInfo.InvariantCulture),
                        bombScaleValue.ToString("R", CultureInfo.InvariantCulture),
                        bombAlphaValue.ToString(CultureInfo.InvariantCulture),
                        bombOffsetYValue.ToString("R", CultureInfo.InvariantCulture));
                    return SkinUtils.As<TValue>(new Bindable<string>(meta));
                }
            }
        }

        return null;
    }

    private Texture? resolveLogicalTexture(string key)
    {
        switch (key.ToLowerInvariant())
        {
            case "iidx/stage": return GetStageTexture();
            case "iidx/turntable": return GetTurntableTexture();

            case "iidx/note/w": return GetNoteTexture(LANE_WHITE);
            case "iidx/note/b": return GetNoteTexture(LANE_BLACK);
            case "iidx/note/s": return GetNoteTexture(LANE_SCRATCH);

            case "iidx/hold/head/w": return GetHoldTextures(LANE_WHITE).Head;
            case "iidx/hold/head/b": return GetHoldTextures(LANE_BLACK).Head;
            case "iidx/hold/head/s": return GetHoldTextures(LANE_SCRATCH).Head;

            case "iidx/hold/body/w": return GetHoldBodySpec(LANE_WHITE)?.Inactive;
            case "iidx/hold/body/b": return GetHoldBodySpec(LANE_BLACK)?.Inactive;
            case "iidx/hold/body/s": return GetHoldBodySpec(LANE_SCRATCH)?.Inactive;

            case "iidx/hold/tail/w": return GetHoldTextures(LANE_WHITE).Tail;
            case "iidx/hold/tail/b": return GetHoldTextures(LANE_BLACK).Tail;
            case "iidx/hold/tail/s": return GetHoldTextures(LANE_SCRATCH).Tail;

            case "iidx/laser/w": return GetLaserTexture(LANE_WHITE);
            case "iidx/laser/b": return GetLaserTexture(LANE_BLACK);
            case "iidx/laser/s": return GetLaserTexture(LANE_SCRATCH);

            case "iidx/line": return GetLineTexture();
            case "iidx/gauge/hard": return LoadLocalTexture("native/gauge/playm_gauge_hard.png");
            case "iidx/keylight/w": return LoadLocalTexture("native/keylight/light_white_key.png");
            case "iidx/keylight/b": return LoadLocalTexture("native/keylight/light_black_key.png");
            case "iidx/ui/music_point": return LoadLocalTexture("native/ui/playm_music_point.png");
            case "iidx/ui/judge_bar": return LoadLocalTexture("native/ui/judge_bar.png");
            case "iidx/ui/judge_auto": return LoadLocalTexture("native/ui/judge_auto.png");
            case "iidx/ui/ready": return LoadLocalTexture("native/ui/ready.png");
            case "iidx/ui/readybar": return LoadLocalTexture("native/ui/readybar.png");
            case "iidx/cover/lanecover": return GetCoverTexture(Lanecover, "lane000", allowOff: false);
            case "iidx/cover/lift": return GetCoverTexture(Lift, "lane000", allowOff: false);
            case "iidx/cover/graphbg": return GetCoverTexture(GraphBg, "off", allowOff: true);
            case "iidx/cover/5key_ac": return LoadLocalTexture("native/cover5key_ac.png");
            case "iidx/cover/5key_wide": return LoadLocalTexture("native/cover5key_wide.png");
        }

        const string graph_prefix = "iidx/graph/";
        if (key.StartsWith(graph_prefix, StringComparison.OrdinalIgnoreCase))
            return resolveGraphTexture(key.Substring(graph_prefix.Length));

        const string stage_atlas_prefix = "iidx/stage/atlas/";
        if (key.StartsWith(stage_atlas_prefix, StringComparison.OrdinalIgnoreCase))
        {
            string page = key.Substring(stage_atlas_prefix.Length);
            return LoadLocalTexture($"stages/{Stage}/anim/{page}")
                   ?? LoadLocalTexture($"stages/33 Sparkle Shower/anim/{page}");
        }

        const string stage_effector_prefix = "iidx/stage/effector/";
        if (key.StartsWith(stage_effector_prefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(key.Substring(stage_effector_prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int efRow))
            return resolveEffectorTexture(efRow);

        const string digit_prefix = "iidx/digit/";
        if (key.StartsWith(digit_prefix, StringComparison.OrdinalIgnoreCase))
            return LoadLocalTexture($"native/digits/{key.Substring(digit_prefix.Length)}.png");

        const string sabun_prefix = "iidx/sabun/";
        if (key.StartsWith(sabun_prefix, StringComparison.OrdinalIgnoreCase))
            return LoadLocalTexture($"native/sabun/{key.Substring(sabun_prefix.Length)}.png");

        const string judge_prefix = "iidx/judge/";
        if (key.StartsWith(judge_prefix, StringComparison.OrdinalIgnoreCase))
            return resolveJudgeTexture(key.Substring(judge_prefix.Length));

        const string cnbomb_prefix = "iidx/cnbomb/frame/";
        if (key.StartsWith(cnbomb_prefix, StringComparison.OrdinalIgnoreCase))
            return resolveCnBombFrame(key.Substring(cnbomb_prefix.Length));

        const string laser_oneshot_prefix = "iidx/laser/oneshot/frame/";
        if (key.StartsWith(laser_oneshot_prefix, StringComparison.OrdinalIgnoreCase))
            return resolveLaserOneshotFrame(key.Substring(laser_oneshot_prefix.Length));

        const string hold_active_prefix = "iidx/hold/body/active/";
        if (key.StartsWith(hold_active_prefix, StringComparison.OrdinalIgnoreCase))
            return resolveHoldBodyFrame(key.Substring(hold_active_prefix.Length), isDamage: false);

        const string hold_damage_prefix = "iidx/hold/body/damage/";
        if (key.StartsWith(hold_damage_prefix, StringComparison.OrdinalIgnoreCase))
            return resolveHoldBodyFrame(key.Substring(hold_damage_prefix.Length), isDamage: true);

        const string bomb_prefix = "iidx/bomb/frame/";
        if (key.StartsWith(bomb_prefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(key.Substring(bomb_prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx))
        {
            var spec = GetBombSpec();
            if (spec != null && idx >= 0 && idx < spec.Frames.Length)
                return spec.Frames[idx];
        }

        return null;
    }

    #region IIBMS Direct Atlas Cropping

    public Texture? GetStageTexture()
        => LoadLocalTexture($"stages/{Stage}/stage_dp1p.png")
           ?? LoadLocalTexture($"stages/{Stage}/stage/stage_dp1p.png")
           ?? LoadLocalTexture("stages/27 HEROIC VERSE/stage_dp1p.png");

    public Texture? GetTurntableTexture()
        => LoadLocalTexture($"customize/turntable/{Turntable}.png")
           ?? LoadLocalTexture("customize/turntable/turn00.png");

    public Texture? GetLineTexture()
    {
        string style = string.IsNullOrWhiteSpace(SectionLine) ? "default" : SectionLine.Trim();
        return LoadLocalTexture($"customize/line/{style}.png")
               ?? LoadLocalTexture("customize/line/default.png");
    }

    private readonly struct CoverMediaInfo
    {
        public readonly bool Enabled;
        public readonly string? StillRelPath;
        public readonly string? Mp4FullPath;

        public CoverMediaInfo(bool enabled, string? stillRelPath, string? mp4FullPath)
        {
            Enabled = enabled;
            StillRelPath = stillRelPath;
            Mp4FullPath = mp4FullPath;
        }
    }

    private CoverMediaInfo resolveCoverMedia(string? rawSelection, string fallbackStem, bool allowOff)
    {
        string stem = string.IsNullOrWhiteSpace(rawSelection) ? fallbackStem : rawSelection.Trim();
        stem = Path.GetFileName(stem.Replace('\\', '/'));
        if (stem.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || stem.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            stem = Path.GetFileNameWithoutExtension(stem);

        if (allowOff && (string.IsNullOrEmpty(stem) || stem.Equals("off", StringComparison.OrdinalIgnoreCase) || stem.Equals("lane000", StringComparison.OrdinalIgnoreCase)))
            return new CoverMediaInfo(false, null, null);

        if (string.IsNullOrEmpty(stem) || stem.Equals("poster", StringComparison.OrdinalIgnoreCase) || stem.Equals("off", StringComparison.OrdinalIgnoreCase))
            stem = fallbackStem;

        if (allowOff && stem.Equals("off", StringComparison.OrdinalIgnoreCase))
            return new CoverMediaInfo(false, null, null);

        string? dir = skinDirectory ?? resolveFallbackSkinDirectory();
        if (!string.IsNullOrEmpty(dir))
        {
            string coverDir = Path.Combine(dir, "customize", "lanecover");
            string mp4Full = Path.Combine(coverDir, stem + ".mp4");
            if (File.Exists(mp4Full))
            {
                string posterRel = $"customize/lanecover/poster/{stem}.png";
                string posterFull = Path.Combine(coverDir, "poster", stem + ".png");
                string? stillRel = File.Exists(posterFull) ? posterRel : (allowOff ? null : "customize/lanecover/lane000.png");
                return new CoverMediaInfo(true, stillRel, mp4Full);
            }

            string pngFull = Path.Combine(coverDir, stem + ".png");
            if (File.Exists(pngFull))
                return new CoverMediaInfo(true, $"customize/lanecover/{stem}.png", null);
        }

        if (allowOff)
            return new CoverMediaInfo(false, null, null);

        return new CoverMediaInfo(true, $"customize/lanecover/{fallbackStem}.png", null);
    }

    public Texture? GetCoverTexture(string? rawSelection, string fallbackStem, bool allowOff)
    {
        var media = resolveCoverMedia(rawSelection, fallbackStem, allowOff);
        if (!media.Enabled || string.IsNullOrEmpty(media.StillRelPath))
            return null;

        return LoadLocalTexture(media.StillRelPath)
               ?? (allowOff ? null : LoadLocalTexture("customize/lanecover/lane000.png"));
    }

    public Texture? GetNoteTexture(int laneKind)
    {
        string thick = normalizeThickness(NoteThickness);
        Texture? sheet = LoadLocalTexture($"customize/notes/{Notes}/{thick}.png")
                         ?? LoadLocalTexture($"customize/notes/Default/{thick}.png");

        if (sheet == null)
            return null;

        int s = default_thickness_height.TryGetValue(thick, out int defH) ? defH : 24;
        var (x, w) = getNoteColumnSlice(laneKind);
        int y = Math.Max(0, 40 - s);
        return cropSafe(sheet, x, y, w, s);
    }

    private Texture? resolveCnBombFrame(string rest)
    {
        int slash = rest.IndexOf('/');
        if (slash <= 0 || slash >= rest.Length - 1)
            return null;

        string suffix = rest.Substring(0, slash);
        if (!int.TryParse(rest.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) || idx < 0)
            return null;

        var spec = GetCnBombSpec(suffix);
        return spec != null && idx < spec.Frames.Length ? spec.Frames[idx] : null;
    }

    public CnBombSpec? GetCnBombSpec(string suffix)
    {
        string lane = suffix.ToLowerInvariant() switch { "s" => "s", "b" => "b", _ => "w" };
        string key = $"{(UseHcnForHold ? "hcn" : "cn")}:{lane}";
        if (cnBombCache.TryGetValue(key, out var cached))
            return cached;

        string pngPath = UseHcnForHold ? "customize/cnbomb/default/hcn.png" : "customize/cnbomb/default/lnote00.png";
        string luaPath = UseHcnForHold ? "customize/cnbomb/default/hcn_atlas.lua" : "customize/cnbomb/default/atlas.lua";

        Texture? sheet = LoadLocalTexture(pngPath);
        string? luaText = ReadLocalText(luaPath);
        if (sheet == null || string.IsNullOrEmpty(luaText))
        {
            cnBombCache[key] = null;
            return null;
        }

        string entryName = $"{lane}_push";
        CnBombSpec? result = null;

        foreach (Match m in cnbomb_entry_regex.Matches(luaText))
        {
            if (!m.Groups["name"].Value.Equals(entryName, StringComparison.OrdinalIgnoreCase))
                continue;

            var vals = parseLuaInts(m.Groups["body"].Value);
            int baseY = vals.TryGetValue("y", out int vy) ? vy : 0;
            int fw = vals.TryGetValue("fw", out int vfw) && vfw > 0 ? vfw : 190;
            int fh = vals.TryGetValue("fh", out int vfh) && vfh > 0 ? vfh : 160;
            int divX = vals.TryGetValue("divx", out int vdx) && vdx > 0 ? vdx : 8;
            int divY = vals.TryGetValue("divy", out int vdy) && vdy > 0 ? vdy : 3;
            int frameCount = vals.TryGetValue("frames", out int vf) && vf > 0 ? vf : divX * divY;
            int ox = vals.TryGetValue("ox", out int vox) ? vox : 0;
            int oy = vals.TryGetValue("oy", out int voy) ? voy : 0;
            int sw = vals.TryGetValue("sw", out int vsw) && vsw > 0 ? vsw : fw;
            int sh = vals.TryGetValue("sh", out int vsh) && vsh > 0 ? vsh : fh;

            var frames = new List<Texture>(frameCount);
            for (int i = 0; i < frameCount; i++)
            {
                int col = i % divX;
                int row = i / divX;
                if (row >= divY)
                    break;

                var reg = cropSafe(sheet, col * fw, baseY + row * fh, fw, fh);
                if (reg != null)
                    frames.Add(reg);
            }

            if (frames.Count > 0)
                result = new CnBombSpec(frames.ToArray(), fw, fh, ox, oy, sw, sh);
            break;
        }

        cnBombCache[key] = result;
        return result;
    }

    private Texture? resolveLaserOneshotFrame(string rest)
    {
        int slash = rest.IndexOf('/');
        if (slash <= 0 || slash >= rest.Length - 1)
            return null;

        string suffix = rest.Substring(0, slash);
        if (!int.TryParse(rest.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) || idx < 0)
            return null;

        var spec = GetLaserOneshotSpec(suffix);
        return spec != null && idx < spec.Frames.Length ? spec.Frames[idx] : null;
    }

    /// <summary>
    /// 特例解析 Lightning (beam04) 的 mode="oneshot" 16 帧闪电光柱图集。
    /// </summary>
    public LaserOneshotSpec? GetLaserOneshotSpec(string suffix)
    {
        string lane = suffix.ToLowerInvariant() switch { "s" => "turn", "b" => "black", _ => "white" };
        string length = normalizeThickness(LaserLength);
        string key = $"{Laser}:{length}:{lane}";
        if (laserOneshotCache.TryGetValue(key, out var cached))
            return cached;

        string? luaText = ReadLocalText($"customize/laser/{Laser}/laser.lua");
        if (string.IsNullOrEmpty(luaText) || !luaText.Contains("mode=\"oneshot\"", StringComparison.OrdinalIgnoreCase))
        {
            laserOneshotCache[key] = null;
            return null;
        }

        Texture? sheet = LoadLocalTexture($"customize/laser/{Laser}/{length}.png")
                         ?? LoadLocalTexture($"customize/laser/{Laser}/normal.png");
        if (sheet == null)
        {
            laserOneshotCache[key] = null;
            return null;
        }

        LaserOneshotSpec? result = null;
        foreach (Match m in laser_oneshot_part_regex.Matches(luaText))
        {
            if (!m.Groups["part"].Value.Equals(lane, StringComparison.OrdinalIgnoreCase))
                continue;

            float widthRatio = float.TryParse(m.Groups["wr"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float wr) && wr > 0 ? wr : 1f;
            var frames = new List<Texture>();
            foreach (Match rm in quad_rect_regex.Matches(m.Groups["rects"].Value))
            {
                int rx = int.Parse(rm.Groups["x"].Value, CultureInfo.InvariantCulture);
                int ry = int.Parse(rm.Groups["y"].Value, CultureInfo.InvariantCulture);
                int rw = int.Parse(rm.Groups["w"].Value, CultureInfo.InvariantCulture);
                int rh = int.Parse(rm.Groups["h"].Value, CultureInfo.InvariantCulture);
                var reg = cropSafe(sheet, rx, ry, rw, rh);
                if (reg != null)
                    frames.Add(reg);
            }

            if (frames.Count > 0)
                result = new LaserOneshotSpec(frames.ToArray(), widthRatio);
            break;
        }

        laserOneshotCache[key] = result;
        return result;
    }

    private Texture? resolveGraphTexture(string subKey)
    {
        string cacheKey = $"graph:{subKey}";
        if (judgeCropCache.TryGetValue(cacheKey, out var cached))
            return cached;

        Texture? sheet = LoadLocalTexture("native/graph/graph_0.png");
        if (sheet == null)
            return null;

        Texture? tex = null;
        string lower = subKey.ToLowerInvariant();

        if (lower.StartsWith("sco/", StringComparison.Ordinal)
            && int.TryParse(lower.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sd)
            && sd >= 0 && sd <= 9)
        {
            tex = cropSafe(sheet, 594 + sd * 40, 1138, 40, 24);
        }
        else
        {
            tex = lower switch
            {
                "panel"      => cropSafe(sheet, 0, 0, 418, 1080),
                "waku"       => cropSafe(sheet, 420, 0, 94, 692),
                "bar_now"    => cropSafe(sheet, 516, 0, 90, 690),
                "bar_best"   => cropSafe(sheet, 608, 0, 90, 690),
                "bar_target" => cropSafe(sheet, 700, 0, 90, 690),
                "line_max"   => cropSafe(sheet, 1414, 1178, 418, 18),
                "line_aaa"   => cropSafe(sheet, 824, 1200, 410, 18),
                "line_aa"    => cropSafe(sheet, 412, 1200, 410, 18),
                "line_a"     => cropSafe(sheet, 0, 1200, 410, 18),
                "line_under" => cropSafe(sheet, 990, 1980, 404, 4),
                "tag_now"    => cropSafe(sheet, 198, 1138, 196, 38),
                "tag_best"   => cropSafe(sheet, 0, 1138, 196, 38),
                "tag_target" => cropSafe(sheet, 396, 1138, 196, 38),
                _            => null,
            };
        }

        judgeCropCache[cacheKey] = tex;
        return tex;
    }

    private Texture? resolveJudgeTexture(string subKey)
    {
        string cacheKey = $"{JudgeTheme}:{subKey}";
        if (judgeCropCache.TryGetValue(cacheKey, out var cached))
            return cached;

        Texture? tex = null;

        if (subKey.StartsWith("fs/", StringComparison.OrdinalIgnoreCase))
        {
            Texture? fsSheet = LoadLocalTexture("native/ui/scratch_fastslow.png");
            if (fsSheet != null)
            {
                string kind = subKey.Substring(3).ToLowerInvariant();
                int y = kind switch { "sfast" => 0, "sslow" => 22, "fast" => 44, "slow" => 66, _ => -1 };
                if (y >= 0)
                    tex = cropSafe(fsSheet, 0, y, 64, 22);
            }
        }
        else
        {
            Texture? sheet = LoadLocalTexture($"customize/judge/{JudgeTheme}.png")
                             ?? LoadLocalTexture("customize/judge/sparkleshower.png")
                             ?? LoadLocalTexture("customize/judge/default.png");

            if (sheet != null)
            {
                if (subKey.StartsWith("word/", StringComparison.OrdinalIgnoreCase))
                {
                    int row = subKey.Substring(5).ToLowerInvariant() switch
                    {
                        "pg_b" => 0,
                        "pg_p" => 1,
                        "pg_w" => 2,
                        "gr" => 3,
                        "gd" => 5,
                        "bd" => 6,
                        "pr" => 7,
                        _ => -1,
                    };
                    if (row >= 0)
                        tex = cropSafe(sheet, 0, row * 112, 256, 112);
                }
                else if (subKey.StartsWith("digit/", StringComparison.OrdinalIgnoreCase))
                {
                    string rest = subKey.Substring(6);
                    int slash = rest.IndexOf('/');
                    if (slash > 0 && slash < rest.Length - 1
                        && int.TryParse(rest.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int d)
                        && d >= 0 && d <= 9)
                    {
                        int block = rest.Substring(0, slash).ToLowerInvariant() switch
                        {
                            "b" => 0,
                            "p" => 1,
                            "w" => 2,
                            "y" => 3,
                            _ => -1,
                        };
                        if (block >= 0)
                            tex = cropSafe(sheet, 258 + block * 112, d * 112, 110, 112);
                    }
                }
            }
        }

        judgeCropCache[cacheKey] = tex;
        return tex;
    }

    private Texture? resolveHoldBodyFrame(string rest, bool isDamage)
    {
        int slash = rest.IndexOf('/');
        if (slash <= 0 || slash >= rest.Length - 1)
            return null;

        string laneStr = rest.Substring(0, slash);
        if (!int.TryParse(rest.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) || idx < 0)
            return null;

        int laneKind = laneStr.Equals("s", StringComparison.OrdinalIgnoreCase) ? LANE_SCRATCH
            : laneStr.Equals("b", StringComparison.OrdinalIgnoreCase) ? LANE_BLACK
            : LANE_WHITE;

        var spec = GetHoldBodySpec(laneKind);
        Texture[]? frames = isDamage ? spec?.DamageFrames : spec?.ActiveFrames;
        return frames != null && idx < frames.Length ? frames[idx] : null;
    }

    public (Texture? Head, Texture? Body, Texture? Tail) GetHoldTextures(int laneKind)
    {
        string folder = UseHcnForHold ? "hcn" : "cnnotes";
        string style = UseHcnForHold ? HcnNotes : CnNotes;
        string thick = normalizeThickness(CnThickness);

        Texture? sheet = LoadLocalTexture($"customize/{folder}/{style}/{thick}.png")
                         ?? LoadLocalTexture($"customize/{folder}/Default/{thick}.png");

        if (sheet == null)
            return (null, null, null);

        int s = resolveNoteHeight(folder, style, thick);
        var (x, w) = getNoteColumnSlice(laneKind);

        Texture? tail = cropSafe(sheet, x, 0, w, s);
        Texture? head = cropSafe(sheet, x, s, w, s);
        Texture? body = GetHoldBodySpec(laneKind)?.Inactive;
        return (head, body, tail);
    }

    /// <summary>
    /// 按 IIBMS options.lua / notes.lua 精确裁切 CN/HCN 长条身：
    /// lna/hcna = (y = 2*s, h = 1) 未按住态；
    /// lnb/hcnb = (y = 2*s + 1 .. 2*s + 26, 每帧 h = 1, 共 26 帧, 周期 260ms) 按住闪烁态；
    /// hcnr = (y = 2*s + 27 .. 2*s + 52, 共 26 帧, 周期 260ms) HCN 松手红闪态。
    /// 全部使用 ClampToEdge 防止 1px 行纵向拉伸时渗入相邻行产生渐变伪影。
    /// </summary>
    public HoldBodySpec? GetHoldBodySpec(int laneKind)
    {
        if (holdBodyCache.TryGetValue(laneKind, out var cached))
            return cached;

        string folder = UseHcnForHold ? "hcn" : "cnnotes";
        string style = UseHcnForHold ? HcnNotes : CnNotes;
        string thick = normalizeThickness(CnThickness);

        Texture? sheet = LoadLocalTexture($"customize/{folder}/{style}/{thick}.png")
                         ?? LoadLocalTexture($"customize/{folder}/Default/{thick}.png");

        if (sheet == null)
            return null;

        int s = resolveNoteHeight(folder, style, thick);
        var (x, w) = getNoteColumnSlice(laneKind);

        Texture? inactive = cropSafe(sheet, x, 2 * s, w, 1, WrapMode.ClampToEdge, WrapMode.ClampToEdge);

        var activeList = new List<Texture>(26);
        for (int i = 0; i < 26; i++)
        {
            int rowY = 2 * s + 1 + i;
            if (rowY >= sheet.Height)
                break;

            var rowTex = cropSafe(sheet, x, rowY, w, 1, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            if (rowTex != null)
                activeList.Add(rowTex);
        }

        Texture[]? damageFrames = null;
        if (UseHcnForHold)
        {
            var damageList = new List<Texture>(26);
            for (int i = 0; i < 26; i++)
            {
                int rowY = 2 * s + 27 + i;
                if (rowY >= sheet.Height)
                    break;

                var rowTex = cropSafe(sheet, x, rowY, w, 1, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
                if (rowTex != null)
                    damageList.Add(rowTex);
            }

            if (damageList.Count > 0)
                damageFrames = damageList.ToArray();
        }

        var spec = new HoldBodySpec(inactive, activeList.ToArray(), damageFrames);
        holdBodyCache[laneKind] = spec;
        return spec;
    }

    public BombSpec? GetBombSpec()
    {
        string key = Bomb;
        if (bombCache.TryGetValue(key, out var cached))
            return cached;

        Texture? sheet = LoadLocalTexture($"customize/bomb/{Bomb}/bomb.png")
                         ?? LoadLocalTexture("customize/bomb/RESIDENT/bomb.png");

        if (sheet == null)
            return null;

        int framesCount = 16;
        int w = 400;
        int h = 400;
        int divX = Math.Max(1, sheet.Width / w);
        int divY = Math.Max(1, sheet.Height / h);
        int defaultTimeMs = 267;

        string? luaText = ReadLocalText($"customize/bomb/{Bomb}/bomb.lua");
        if (!string.IsNullOrEmpty(luaText))
        {
            var map = parseLuaInts(luaText);
            if (map.TryGetValue("w", out int lw) && lw > 0) w = lw;
            if (map.TryGetValue("h", out int lh) && lh > 0) h = lh;
            if (map.TryGetValue("divx", out int ldx) && ldx > 0) divX = ldx;
            if (map.TryGetValue("divy", out int ldy) && ldy > 0) divY = ldy;
            if (map.TryGetValue("frames", out int lf) && lf > 0) framesCount = lf;
            if (map.TryGetValue("default_time", out int lt) && lt > 0) defaultTimeMs = lt;
        }
        else
        {
            framesCount = Math.Max(1, divX * divY);
        }

        var frames = new List<Texture>(framesCount);

        for (int i = 0; i < framesCount; i++)
        {
            int col = i % divX;
            int row = i / divX;
            if (row >= divY)
                break;

            var region = cropSafe(sheet, col * w, row * h, w, h);
            if (region != null)
                frames.Add(region);
        }

        if (frames.Count == 0)
            return null;

        int totalMs = bombAnimTimeValue > 0 ? bombAnimTimeValue : defaultTimeMs;
        double frameLength = Math.Max(4.0, (double)totalMs / frames.Count);
        var spec = new BombSpec(frames.ToArray(), frameLength, w, h);
        bombCache[key] = spec;
        return spec;
    }

    private static string sliceLaserLengthBlock(string luaText, string length)
    {
        int start = luaText.IndexOf($"{length}=", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
            start = luaText.IndexOf($"{length} =", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
            return luaText;

        string[] others = { "normal=", "normal =", "long=", "long =", "short=", "short =", "veryshort=", "veryshort =" };
        int end = luaText.Length;
        foreach (string marker in others)
        {
            if (marker.StartsWith(length, StringComparison.OrdinalIgnoreCase))
                continue;

            int idx = luaText.IndexOf(marker, start + length.Length + 1, StringComparison.OrdinalIgnoreCase);
            if (idx > start && idx < end)
                end = idx;
        }

        return luaText.Substring(start, end - start);
    }

    public int GetLaserBlend(string suffix)
    {
        string lane = suffix.ToLowerInvariant() switch { "s" => "turn", "b" => "black", _ => "white" };
        string length = normalizeThickness(LaserLength);
        string key = $"{Laser}:{length}:{lane}";
        if (laserBlendCache.TryGetValue(key, out int cached))
            return cached;

        int blend = 1; // IIBMS laser.lua: starseeker & standard default blend=1 (Normal); oneshot & 3 beam styles use blend=2 (Additive)
        string? luaText = ReadLocalText($"customize/laser/{Laser}/laser.lua");
        if (!string.IsNullOrEmpty(luaText))
        {
            if (luaText.Contains("mode=\"oneshot\"", StringComparison.OrdinalIgnoreCase)
                || luaText.Contains("mode = \"oneshot\"", StringComparison.OrdinalIgnoreCase))
            {
                blend = 2;
            }
            else
            {
                string block = sliceLaserLengthBlock(luaText, length);
                foreach (Match m in laser_part_rect_regex.Matches(block))
                {
                    if (!m.Groups["part"].Value.Equals(lane, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (m.Groups["blend"].Success && int.TryParse(m.Groups["blend"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int b))
                        blend = b;
                    break;
                }
            }
        }

        laserBlendCache[key] = blend;
        return blend;
    }

    public Texture? GetLaserTexture(int laneKind)
    {
        string length = normalizeThickness(LaserLength);
        Texture? sheet = LoadLocalTexture($"customize/laser/{Laser}/{length}.png")
                         ?? LoadLocalTexture($"customize/laser/Default/{length}.png");

        if (sheet == null)
            return null;

        int x = laneKind == LANE_WHITE ? 0 : laneKind == LANE_BLACK ? 54 : 96;
        int y = 0;
        int w = laneKind == LANE_WHITE ? 52 : laneKind == LANE_BLACK ? 40 : 90;
        int h = Math.Min(723, sheet.Height);

        string? luaText = ReadLocalText($"customize/laser/{Laser}/laser.lua");
        if (!string.IsNullOrEmpty(luaText))
        {
            string block = sliceLaserLengthBlock(luaText, length);
            string targetPart = laneKind == LANE_WHITE ? "white" : laneKind == LANE_BLACK ? "black" : "turn";
            bool matched = false;

            foreach (Match m in laser_part_rect_regex.Matches(block))
            {
                if (!m.Groups["part"].Value.Equals(targetPart, StringComparison.OrdinalIgnoreCase))
                    continue;

                x = int.Parse(m.Groups["x"].Value, CultureInfo.InvariantCulture);
                y = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
                w = int.Parse(m.Groups["w"].Value, CultureInfo.InvariantCulture);
                h = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture);
                matched = true;
                break;
            }

            if (!matched)
            {
                string shortPart = laneKind == LANE_WHITE ? "w" : laneKind == LANE_BLACK ? "b" : "s";
                foreach (Match m in starseeker_rect_regex.Matches(luaText))
                {
                    if (!m.Groups["part"].Value.Equals(shortPart, StringComparison.OrdinalIgnoreCase))
                        continue;

                    x = int.Parse(m.Groups["x"].Value, CultureInfo.InvariantCulture);
                    y = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
                    w = int.Parse(m.Groups["w"].Value, CultureInfo.InvariantCulture);
                    h = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture);
                    break;
                }
            }
        }

        // 左右内缩 1px，避免图集线性采样渗入列间 2px 白色分隔线。
        if (w > 4)
        {
            x += 1;
            w -= 2;
        }

        return cropSafe(sheet, x, y, w, h);
    }

    public byte[]? GetStageAnimBin()
    {
        string stageKey = Stage ?? string.Empty;
        if (string.Equals(cachedStageAnimKey, stageKey, StringComparison.OrdinalIgnoreCase))
            return cachedStageAnimBin;

        cachedStageAnimKey = stageKey;
        cachedStageAnimBin = ReadLocalBytes($"stages/{stageKey}/anim/anim_dp1p.bin");
        cachedStageExpandMs = null;
        return cachedStageAnimBin;
    }

    private static readonly float[] sp_ac_1p_width = { 90f, 52f, 40f, 52f, 40f, 52f, 40f, 52f };
    private static readonly float[] sp_ac_1p_left = { 0f, 92f, 146f, 188f, 242f, 284f, 338f, 380f };
    private static readonly float[] sp_ac_2p_width = { 52f, 40f, 52f, 40f, 52f, 40f, 52f, 90f };
    private static readonly float[] sp_ac_2p_left = { 0f, 54f, 96f, 150f, 192f, 246f, 288f, 342f };
    private static readonly float[] sp_wide_1p_width = { 120f, 68f, 52f, 68f, 52f, 68f, 52f, 68f };
    private static readonly float[] sp_wide_1p_left = { 0f, 124f, 196f, 252f, 324f, 380f, 452f, 508f };
    private static readonly float[] sp_wide_2p_width = { 68f, 52f, 68f, 52f, 68f, 52f, 68f, 120f };
    private static readonly float[] sp_wide_2p_left = { 0f, 72f, 128f, 200f, 256f, 328f, 384f, 456f };

    private static readonly int[] sp_4k_1p_slots = { 1, 3, 5, 7 };
    private static readonly int[] sp_4k_2p_slots = { 0, 2, 4, 6 };
    private static readonly int[] sp_5k_1p_slots = { 1, 2, 3, 4, 5 };
    private static readonly int[] sp_5k_2p_slots = { 2, 3, 4, 5, 6 };
    private static readonly int[] sp_6k_1p_slots = { 0, 1, 2, 3, 4, 5 };
    private static readonly int[] sp_6k_2p_slots = { 2, 3, 4, 5, 6, 7 };
    private static readonly int[] sp_7k_1p_slots = { 1, 2, 3, 4, 5, 6, 7 };
    private static readonly int[] sp_7k_2p_slots = { 0, 1, 2, 3, 4, 5, 6 };
    private static readonly int[] sp_8k_slots = { 0, 1, 2, 3, 4, 5, 6, 7 };

    private static readonly int[] dp_10k_slots = { 1, 2, 3, 4, 5, 10, 11, 12, 13, 14 };
    private static readonly int[] dp_12k_slots = { 0, 1, 2, 3, 4, 5, 10, 11, 12, 13, 14, 15 };
    private static readonly int[] dp_14k_slots = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 };
    private static readonly int[] dp_16k_slots = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

    public static int[]? GetSpPhysicalSlots(int keyCount, bool is2P) => keyCount switch
    {
        4 => is2P ? sp_4k_2p_slots : sp_4k_1p_slots,
        5 => is2P ? sp_5k_2p_slots : sp_5k_1p_slots,
        6 => is2P ? sp_6k_2p_slots : sp_6k_1p_slots,
        7 => is2P ? sp_7k_2p_slots : sp_7k_1p_slots,
        8 => sp_8k_slots,
        _ => null,
    };

    public static int[]? GetDpPhysicalSlots(int keyCount) => keyCount switch
    {
        10 => dp_10k_slots,
        12 => dp_12k_slots,
        14 => dp_14k_slots,
        16 => dp_16k_slots,
        _ => null,
    };

    private float computeSpStageOffsetXPx(int keyCount)
    {
        bool isWide = string.Equals(SpLaneWidth, "Wide", StringComparison.OrdinalIgnoreCase);
        bool is2P = string.Equals(SpPlayerSide, "2P", StringComparison.OrdinalIgnoreCase);
        bool centered = SpLaneCentering;

        float laneX = !isWide
            ? (!is2P ? (centered ? 461f : 75f) : (centered ? 1027f : 1413f))
            : (!is2P ? (centered ? 460f : 75f) : (centered ? 885f : 1270f));

        float[] slotLeft = !isWide
            ? (is2P ? sp_ac_2p_left : sp_ac_1p_left)
            : (is2P ? sp_wide_2p_left : sp_wide_1p_left);
        float[] slotWidth = !isWide
            ? (is2P ? sp_ac_2p_width : sp_ac_1p_width)
            : (is2P ? sp_wide_2p_width : sp_wide_1p_width);

        int[] slots = GetSpPhysicalSlots(keyCount, is2P) ?? sp_8k_slots;
        float activeCenter = laneX + (slotLeft[slots[0]] + slotLeft[slots[^1]] + slotWidth[slots[^1]]) * 0.5f;
        return (activeCenter - 960f) * 0.64f;
    }

    private string resolveSpStageVariant()
    {
        bool is2P = string.Equals(SpPlayerSide, "2P", StringComparison.OrdinalIgnoreCase);
        if (!SpLaneCentering && string.Equals(SpScoreGraph, "OFF", StringComparison.OrdinalIgnoreCase))
            return is2P ? "sp2p" : "sp1p";

        if (!SpLaneCentering && string.Equals(SpScoreGraph, "ON - Edge", StringComparison.OrdinalIgnoreCase))
            return is2P ? "sp2pg_edge" : "sp1pg_edge";

        return is2P ? "sp2pg_lane" : "sp1pg_lane";
    }

    public byte[]? GetSpStageAnimBin()
    {
        string stageKey = Stage ?? string.Empty;
        string variant = resolveSpStageVariant();
        string cacheKey = $"{stageKey}|{variant}";
        if (string.Equals(cachedSpStageAnimKey, cacheKey, StringComparison.OrdinalIgnoreCase))
            return cachedSpStageAnimBin;

        cachedSpStageAnimKey = cacheKey;
        cachedSpStageAnimBin = ReadLocalBytes($"stages/{stageKey}/anim/anim_{variant}.bin")
                               ?? ReadLocalBytes($"stages/33 Sparkle Shower/anim/anim_{variant}.bin");
        return cachedSpStageAnimBin;
    }

    public string? GetSpGraphAtlasText()
    {
        string stageKey = Stage ?? string.Empty;
        if (string.Equals(cachedSpGraphAtlasKey, stageKey, StringComparison.OrdinalIgnoreCase))
            return cachedSpGraphAtlasText;

        cachedSpGraphAtlasKey = stageKey;
        cachedSpGraphAtlasText = ReadLocalText($"stages/{stageKey}/anim/graph_atlas.ini")
                                 ?? ReadLocalText("stages/33 Sparkle Shower/anim/graph_atlas.ini");
        return cachedSpGraphAtlasText;
    }

    public byte[]? GetStageFailedBin()
    {
        string stageKey = Stage ?? string.Empty;
        if (string.Equals(cachedStageFailedKey, stageKey, StringComparison.OrdinalIgnoreCase))
            return cachedStageFailedBin;

        cachedStageFailedKey = stageKey;
        cachedStageFailedBin = ReadLocalBytes($"stages/{stageKey}/anim/failed.bin");
        cachedStageFailedDurationMs = null;
        return cachedStageFailedBin;
    }

    public byte[]? GetFullComboBin()
    {
        string fcStyle = string.IsNullOrWhiteSpace(FullCombo) ? "IIDX_34" : FullCombo.Trim();
        if (string.Equals(cachedFcKey, fcStyle, StringComparison.OrdinalIgnoreCase))
            return cachedFcBin;

        cachedFcKey = fcStyle;
        cachedFcBin = ReadLocalBytes($"customize/fullcombo/{fcStyle}/fc_dp.bin")
                      ?? ReadLocalBytes("customize/fullcombo/IIDX_34/fc_dp.bin");
        cachedFcDurationMs = null;
        return cachedFcBin;
    }

    private bool isAnimatedStageActive()
        => !string.Equals(StageMode, "Static", StringComparison.OrdinalIgnoreCase) && GetStageAnimBin() != null;

    /// <summary>
    /// 按当前舞台 anim_dp1p.bin 计算第一段舞台展开时长（对齐 IIBMS 1800ms 基准与 33/34/BPL5 1883ms 红线展开；BPL S2 压缩至 1250ms）。
    /// </summary>
    public double GetStageExpandMs()
    {
        byte[]? bin = GetStageAnimBin();
        if (cachedStageExpandMs.HasValue)
            return cachedStageExpandMs.Value;

        double expandMs = 1800.0;
        if (parseAnimBinDurations(bin, out float headerMaxIntro, out _, out double coreAnchorMaxMs))
        {
            double headerClamped = double.IsFinite(headerMaxIntro) && headerMaxIntro > 0f
                ? Math.Min(headerMaxIntro, 1800.0)
                : 1800.0;
            expandMs = Math.Clamp(Math.Max(headerClamped, coreAnchorMaxMs), 1250.0, 2100.0);
        }

        cachedStageExpandMs = expandMs;
        return expandMs;
    }

    public double GetStageFailedDurationMs()
    {
        byte[]? bin = GetStageFailedBin();
        if (cachedStageFailedDurationMs.HasValue)
            return cachedStageFailedDurationMs.Value;

        double maxMs = 0.0;
        if (parseAnimBinDurations(bin, out float headerMaxIntro, out double maxTrackKfMs, out _))
        {
            if (double.IsFinite(headerMaxIntro) && headerMaxIntro > maxMs)
                maxMs = headerMaxIntro;
            if (double.IsFinite(maxTrackKfMs) && maxTrackKfMs > maxMs)
                maxMs = maxTrackKfMs;
        }

        cachedStageFailedDurationMs = maxMs;
        return maxMs;
    }

    public double GetFullComboDurationMs()
    {
        byte[]? bin = GetFullComboBin();
        if (cachedFcDurationMs.HasValue)
            return cachedFcDurationMs.Value;

        double maxMs = 0.0;
        if (parseAnimBinDurations(bin, out float headerMaxIntro, out double maxTrackKfMs, out _))
        {
            if (double.IsFinite(headerMaxIntro) && headerMaxIntro > maxMs)
                maxMs = headerMaxIntro;
            if (double.IsFinite(maxTrackKfMs) && maxTrackKfMs > maxMs)
                maxMs = maxTrackKfMs;
        }

        // 读取失败或异常时按 IIBMS 默认 3000ms 全连演出时长回退
        double resolved = maxMs > 100.0 ? Math.Clamp(maxMs, 1000.0, 29500.0) : 3000.0;
        cachedFcDurationMs = resolved;
        return resolved;
    }

    private const double intro_ready_window_real_ms = 1500.0;

    private double resolveIntroLoadEndRealMs()
    {
        if (!isAnimatedStageActive())
            return 0.0;

        float speed = resolveIntroSpeed();
        if (speed <= 0f)
            return 0.0;

        // 对齐 IIBMS options.lua (loadend = 3000):
        // 第 1 段：开局舞台展开（随 IntroSpeed 缩放）
        // 第 2 段：空白等待/调参期（对标准 1800ms 舞台精确等于 1200ms 真实时间，不被 IntroSpeed 压扁）
        double stageExpandMs = GetStageExpandMs();
        double stageExpandRealMs = stageExpandMs / speed;
        double blankWaitRealMs = Math.Max(1200.0, 3000.0 - stageExpandMs);
        return stageExpandRealMs + blankWaitRealMs;
    }

    private double resolveIntroLeadInMs()
    {
        if (!IntroLeadIn)
            return 0.0;

        double loadEndRealMs = resolveIntroLoadEndRealMs();
        if (loadEndRealMs <= 0.0)
            return 0.0;

        // 对齐 IIBMS options.lua (loadend = 3000, playstart = 1500):
        // 第 3 段：Get Ready (1000ms) + 缓冲 (500ms) = 1500ms 真实时间
        return Math.Clamp(loadEndRealMs + intro_ready_window_real_ms, 0.0, 15000.0);
    }

    private bool resolveIntroHoldOnAdjust()
        => IntroHoldOnAdjust && IntroLeadIn && resolveIntroLeadInMs() > 0.0;

    private double resolveIntroHoldReadyMs()
        => intro_ready_window_real_ms;

    private double resolveOutroDelayMs()
        => OutroPause ? 1500.0 : 1000.0;

    private double resolveOutroFcDelayMs()
    {
        double normalOutro = resolveOutroDelayMs();
        if (!OutroPause || !isAnimatedStageActive())
            return normalOutro;

        // 动态读取当前所选 FullCombo 的 fc_dp.bin 动画最大时长（回退 3000ms），再叠加 500ms 黑幕淡出
        double fcTotal = GetFullComboDurationMs() + 500.0;
        return Math.Clamp(Math.Max(normalOutro, fcTotal), 1000.0, 30000.0);
    }

    private bool resolveDisableFailAnimation()
        => CustomFailAnimation && isAnimatedStageActive() && GetStageFailedBin() != null;

    private double resolveFailDurationMs()
    {
        if (!resolveDisableFailAnimation())
            return 2500.0;

        // 对齐 IIBMS close = 3000；若自定义 failed.bin 超过 3000ms 则取两者最大值
        double binMax = GetStageFailedDurationMs();
        return Math.Clamp(Math.Max(3000.0, binMax), 0.0, 15000.0);
    }

    private string resolveEffectiveFailAudioMode()
    {
        if (!resolveDisableFailAnimation())
            return "default";

        string raw = (FailAudioMode ?? "stop").Trim().ToLowerInvariant();
        if (raw.StartsWith("stop", StringComparison.Ordinal))
            return "stop";
        if (raw.StartsWith("fade", StringComparison.Ordinal))
            return "fade";
        return "default";
    }

    /// <summary>
    /// 轻量只读扫描 IIDX v1 动画二进制（零贴图分配），提取头部 maxIntroMs、全轨道最大关键帧时长与核心进场锚点最大时长。
    /// </summary>
    private static bool parseAnimBinDurations(byte[]? bin, out float headerMaxIntro, out double maxTrackKeyframeMs, out double coreAnchorMaxMs)
    {
        headerMaxIntro = 0f;
        maxTrackKeyframeMs = 0.0;
        coreAnchorMaxMs = 0.0;

        if (bin == null || bin.Length < 22)
            return false;

        try
        {
            using var ms = new MemoryStream(bin, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);

            byte[] magic = br.ReadBytes(4);
            if (magic.Length < 4 || magic[0] != (byte)'I' || magic[1] != (byte)'I' || magic[2] != (byte)'D' || magic[3] != (byte)'X')
                return false;

            ushort version = br.ReadUInt16();
            if (version != 1)
                return false;

            br.ReadUInt16(); // flags
            br.ReadInt32();  // bgTrackCount
            br.ReadInt32();  // efInsertIdx
            headerMaxIntro = br.ReadSingle();

            int pageCount = br.ReadUInt16();
            for (int i = 0; i < pageCount; i++)
            {
                if (!skipBinStr(ms, br))
                    return false;
            }

            int regionCount = br.ReadUInt16();
            for (int i = 0; i < regionCount; i++)
            {
                if (!skipBinStr(ms, br) || !skipBinBytes(ms, 9))
                    return false;
            }

            if (!skipBinBytes(ms, 4)) // gnCell + gnStride
                return false;

            int trackCount = br.ReadUInt16();
            for (int i = 0; i < trackCount; i++)
            {
                if (!skipBinBytes(ms, 8)) // regIdx(2) + loopMs(4) + blend(1) + flags(1)
                    return false;

                int kfCount = br.ReadUInt16();
                for (int k = 0; k < kfCount; k++)
                {
                    if (ms.Position + 28 > ms.Length)
                        return false;

                    float t = br.ReadSingle();
                    if (float.IsFinite(t) && t > maxTrackKeyframeMs)
                        maxTrackKeyframeMs = t;

                    ms.Seek(24, SeekOrigin.Current);
                }
            }

            if (ms.Position + 2 <= ms.Length)
            {
                int anchorCount = br.ReadUInt16();
                for (int i = 0; i < anchorCount; i++)
                {
                    string name = readBinStr(ms, br);
                    if (!skipBinBytes(ms, 21)) // tw(4)+th(4)+loop(4)+range(4)+z(4)+blend(1)
                        return false;

                    bool isCoreAnchor = name.Equals("redline_1p", StringComparison.OrdinalIgnoreCase)
                                        || name.Equals("redline_2p", StringComparison.OrdinalIgnoreCase)
                                        || name.Equals("turn_1p", StringComparison.OrdinalIgnoreCase)
                                        || name.Equals("turn_2p", StringComparison.OrdinalIgnoreCase)
                                        || name.Equals("gg_bar_1p", StringComparison.OrdinalIgnoreCase)
                                        || name.Equals("effect", StringComparison.OrdinalIgnoreCase);

                    int kfCount = br.ReadUInt16();
                    for (int k = 0; k < kfCount; k++)
                    {
                        if (ms.Position + 28 > ms.Length)
                            return false;

                        float t = br.ReadSingle();
                        if (isCoreAnchor && float.IsFinite(t) && t > coreAnchorMaxMs)
                            coreAnchorMaxMs = t;

                        ms.Seek(24, SeekOrigin.Current);
                    }
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool skipBinBytes(MemoryStream ms, int count)
    {
        if (count < 0 || ms.Position + count > ms.Length)
            return false;
        ms.Seek(count, SeekOrigin.Current);
        return true;
    }

    private static bool skipBinStr(MemoryStream ms, BinaryReader br)
    {
        if (ms.Position + 2 > ms.Length)
            return false;
        int len = br.ReadUInt16();
        return skipBinBytes(ms, len);
    }

    private static string readBinStr(MemoryStream ms, BinaryReader br)
    {
        if (ms.Position + 2 > ms.Length)
            return string.Empty;
        int len = br.ReadUInt16();
        if (len <= 0 || ms.Position + len > ms.Length)
            return string.Empty;
        return Encoding.UTF8.GetString(br.ReadBytes(len));
    }

    private Texture? resolveEffectorTexture(int row)
    {
        int clampedRow = Math.Clamp(row, 0, effector_preset_names.Length - 1);
        string cacheKey = $"{Stage}:ef:{clampedRow}";
        if (stageAnimCropCache.TryGetValue(cacheKey, out var cached))
            return cached;

        Texture? sheet = LoadLocalTexture($"stages/{Stage}/anim/effector.png");
        if (sheet == null)
        {
            stageAnimCropCache[cacheKey] = null;
            return null;
        }

        // 全 39 套舞台的 effector.png 均为 27 档等高纵排（27=435x90, 28=333x78, 29/BPL2/INF=302x50, 30/BPL3=246x54, 31..34/BPL4..5=240x50）
        int efW = Math.Max(1, sheet.Width);
        int efH = Math.Max(1, sheet.Height / effector_preset_names.Length);
        int y = clampedRow * efH;
        if (y + efH > sheet.Height)
            y = 0;

        Texture? cropped = cropSafe(sheet, 0, y, efW, Math.Min(efH, sheet.Height - y), WrapMode.ClampToEdge, WrapMode.ClampToEdge);
        stageAnimCropCache[cacheKey] = cropped;
        return cropped;
    }

    private static int resolveEffectorPresetRow(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset))
            return 0;

        string trimmed = preset.Trim();
        if (string.Equals(trimmed, "Random", StringComparison.OrdinalIgnoreCase))
            return Random.Shared.Next(1, effector_preset_names.Length);

        for (int i = 0; i < effector_preset_names.Length; i++)
        {
            if (string.Equals(effector_preset_names[i], trimmed, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return 0;
    }

    private void clearStageAnimCache()
    {
        cachedStageAnimKey = null;
        cachedStageAnimBin = null;
        cachedSpStageAnimKey = null;
        cachedSpStageAnimBin = null;
        cachedSpGraphAtlasKey = null;
        cachedSpGraphAtlasText = null;
        cachedStageExpandMs = null;
        cachedStageFailedKey = null;
        cachedStageFailedBin = null;
        cachedStageFailedDurationMs = null;
        stageAnimCropCache.Clear();
        clearPrefixTextureCache("stages/");
    }

    private void clearFcCache()
    {
        cachedFcKey = null;
        cachedFcBin = null;
        cachedFcDurationMs = null;
    }

    private void clearPrefixTextureCache(string prefix)
    {
        var staleKeys = rawTextureCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (string k in staleKeys)
            rawTextureCache.Remove(k);
    }

    public byte[]? ReadLocalBytes(string relativePath)
    {
        string norm = relativePath.Replace('\\', '/').TrimStart('/');

        if (!string.IsNullOrEmpty(skinDirectory))
        {
            string full = Path.Combine(skinDirectory, norm.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full))
            {
                try { return File.ReadAllBytes(full); }
                catch { }
            }
        }

        try
        {
            using var stream = directoryStore?.GetStream(norm);
            if (stream != null)
            {
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }
        catch { }

        return null;
    }

    public string? ReadLocalText(string relativePath)
    {
        string norm = relativePath.Replace('\\', '/').TrimStart('/');

        if (!string.IsNullOrEmpty(skinDirectory))
        {
            string full = Path.Combine(skinDirectory, norm.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full))
            {
                try { return File.ReadAllText(full); }
                catch { }
            }
        }

        try
        {
            using var stream = directoryStore?.GetStream(norm);
            if (stream != null)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8);
                return reader.ReadToEnd();
            }
        }
        catch { }

        return null;
    }

    public Texture? LoadLocalTexture(string relativePath)
    {
        if (localTextures == null || string.IsNullOrWhiteSpace(relativePath))
            return null;

        string key = relativePath.Replace('\\', '/').TrimStart('/');

        lock (rawTextureCache)
        {
            if (rawTextureCache.TryGetValue(key, out var cached))
                return cached;
        }

        Texture? tex = localTextures.Get(key, WrapMode.None, WrapMode.None);

        if (tex == null && key.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            tex = localTextures.Get(key.Substring(0, key.Length - 4), WrapMode.None, WrapMode.None);

        lock (rawTextureCache)
            rawTextureCache[key] = tex;

        return tex;
    }

    private int resolveNoteHeight(string folder, string style, string thick)
    {
        string? specLua = ReadLocalText($"customize/{folder}/{style}/spec.lua");
        if (!string.IsNullOrEmpty(specLua))
        {
            var ints = parseLuaInts(specLua);
            if (ints.TryGetValue(thick, out int customH) && customH > 0)
                return customH;
        }

        return default_thickness_height.TryGetValue(thick, out int fallback) ? fallback : 24;
    }

    private static (int X, int W) getNoteColumnSlice(int laneKind) => laneKind switch
    {
        LANE_SCRATCH => (94, 90),
        LANE_BLACK => (241, 40),
        _ => (187, 52),
    };

    private static string normalizeThickness(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value) && default_thickness_height.ContainsKey(value.Trim()))
            return value.Trim().ToLowerInvariant();

        return "normal";
    }

    private static Dictionary<string, int> parseLuaInts(string lua)
    {
        var dict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in lua_int_regex.Matches(lua))
        {
            if (int.TryParse(m.Groups["v"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
                dict[m.Groups["k"].Value] = val;
        }

        return dict;
    }

    private static Texture? cropSafe(Texture sheet, int x, int y, int w, int h, WrapMode wrapS = WrapMode.None, WrapMode wrapT = WrapMode.None)
    {
        if (sheet.Width <= 0 || sheet.Height <= 0 || w <= 0 || h <= 0)
            return null;

        int cx = Math.Clamp(x, 0, sheet.Width - 1);
        int cy = Math.Clamp(y, 0, sheet.Height - 1);
        int cw = Math.Min(w, sheet.Width - cx);
        int ch = Math.Min(h, sheet.Height - cy);

        if (cw <= 0 || ch <= 0)
            return null;

        return sheet.Crop(new RectangleF(cx, cy, cw, ch), Axes.None, wrapS, wrapT);
    }

    #endregion

    #region Self-Managed script-config.ini Persistence (Zero External Dependencies)

    private string? getConfigFilePath()
        => string.IsNullOrEmpty(skinDirectory) ? null : Path.Combine(skinDirectory, config_filename);

    private void loadPersistedConfig()
    {
        string? path = getConfigFilePath();
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return;

        loadingConfig = true;

        try
        {
            var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                int eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;

                kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }

            foreach (var prop in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanWrite || prop.GetCustomAttribute<SkinConfigAttribute>() == null)
                    continue;

                if (!kv.TryGetValue(prop.Name, out string? raw))
                    continue;

                if (prop.PropertyType == typeof(string))
                    prop.SetValue(this, raw);
                else if (prop.PropertyType == typeof(bool) && bool.TryParse(raw, out bool bVal))
                    prop.SetValue(this, bVal);
                else if (prop.PropertyType == typeof(float) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float fVal))
                    prop.SetValue(this, fVal);
                else if (prop.PropertyType == typeof(int) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iVal))
                    prop.SetValue(this, iVal);
            }

            // 平滑迁移旧版 script-config.ini 键名到 IIBMS 对齐键名（仅在新键未显式保存时生效）
            if (!kv.ContainsKey(nameof(ScoreGraph)) && kv.TryGetValue("ShowScoreGraph", out string? oldGraph) && bool.TryParse(oldGraph, out bool og))
                ScoreGraph = og ? "ON - Right" : "OFF";

            if (!kv.ContainsKey(nameof(FastSlow)) && kv.TryGetValue("ShowFastSlow", out string? oldFs) && bool.TryParse(oldFs, out bool ofs))
                FastSlow = ofs ? "Type A" : "OFF";

            if (!kv.ContainsKey(nameof(JudgeFontSize)) && kv.TryGetValue("JudgeScale", out string? oldJs)
                && float.TryParse(oldJs, NumberStyles.Float, CultureInfo.InvariantCulture, out float jsVal) && float.IsFinite(jsVal))
            {
                int pct = Math.Clamp((int)Math.Round(jsVal * 10f) * 10, 10, 300);
                JudgeFontSize = $"{pct}%";
            }

            if (!kv.ContainsKey(nameof(JudgePosition)) && kv.TryGetValue("JudgeOffsetY", out string? oldJoy)
                && float.TryParse(oldJoy, NumberStyles.Float, CultureInfo.InvariantCulture, out float joyVal) && float.IsFinite(joyVal))
            {
                float dy = -joyVal; // 旧定义负上移、新定义正上移
                string bestKey = "0 (Normal)";
                float bestDiff = float.MaxValue;
                foreach (var pair in judge_position_dy_map)
                {
                    if (pair.Key == "0") continue;
                    float diff = Math.Abs(pair.Value - dy);
                    if (diff < bestDiff)
                    {
                        bestDiff = diff;
                        bestKey = pair.Key;
                    }
                }
                JudgePosition = bestKey;
            }

            if (string.Equals(GhostTarget, "Off", StringComparison.OrdinalIgnoreCase))
            {
                if (!kv.ContainsKey(nameof(GhostPosition)))
                    GhostPosition = "OFF";
                GhostTarget = "My Best -> AAA";
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"[BeatmaniaIidxSkin] Failed to load {config_filename}: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
        }
        finally
        {
            loadingConfig = false;
        }
    }

    private void savePersistedConfig()
    {
        string? path = getConfigFilePath();
        if (string.IsNullOrEmpty(path))
            return;

        try
        {
            var sb = new StringBuilder();

            foreach (var prop in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                if (!prop.CanRead || prop.GetCustomAttribute<SkinConfigAttribute>() == null)
                    continue;

                object? val = prop.GetValue(this);
                string formatted = val is IFormattable formattable
                    ? formattable.ToString(null, CultureInfo.InvariantCulture)
                    : val?.ToString() ?? string.Empty;

                sb.Append(prop.Name).Append('=').AppendLine(formatted);
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex)
        {
            Logger.Log($"[BeatmaniaIidxSkin] Failed to save {config_filename}: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
        }
    }

    private static string? resolveDirectoryFromStore(IResourceStore<byte[]> store)
    {
        try
        {
            var field = store.GetType().GetField("storage", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field?.GetValue(store) is Storage storage)
                return storage.GetFullPath(string.Empty);
        }
        catch
        {
        }

        return null;
    }

    private static string? resolveFallbackSkinDirectory()
    {
        string candidate = Path.Combine(AppContext.BaseDirectory, "EzResources", "ScriptedSkin", "Beatmania IIDX");
        if (Directory.Exists(candidate))
            return candidate;

        string cwdCandidate = Path.Combine(Environment.CurrentDirectory, "EzResources", "ScriptedSkin", "Beatmania IIDX");
        return Directory.Exists(cwdCandidate) ? cwdCandidate : null;
    }

    #endregion

    public void Dispose()
    {
        lock (rawTextureCache)
            rawTextureCache.Clear();
        cachedResultAnimBin = null;
        cachedResultAnimData = null;
        bombCache.Clear();
        holdBodyCache.Clear();
        cnBombCache.Clear();
        laserOneshotCache.Clear();
        laserBlendCache.Clear();
        judgeCropCache.Clear();
        stageAnimCropCache.Clear();
        cachedStageAnimBin = null;
        cachedStageAnimKey = null;
        cachedSpStageAnimBin = null;
        cachedSpStageAnimKey = null;
        cachedSpGraphAtlasText = null;
        cachedSpGraphAtlasKey = null;
        cachedStageExpandMs = null;
        cachedStageFailedBin = null;
        cachedStageFailedKey = null;
        cachedStageFailedDurationMs = null;
        cachedFcBin = null;
        cachedFcKey = null;
        cachedFcDurationMs = null;
        introAdjustActive.Value = false;
        introAdjustActive.UnbindAll();
        introAdjustPulse.UnbindAll();
        spPlayerSideBindable.UnbindAll();
        spLaneWidthBindable.UnbindAll();
        spLaneCenteringBindable.UnbindAll();
        spScoreGraphBindable.UnbindAll();
        resultPlayerSideBindable.UnbindAll();
        resultLanguageBindable.UnbindAll();
        resultFastSlowModeBindable.UnbindAll();
        songSelectEnabledBindable.UnbindAll();
        songSelectLanguageBindable.UnbindAll();
        lock (songSelectScriptLock)
        {
            songSelectRunner?.ClearAllCache();
            songSelectRunner = null;
            cachedSongSelectRootType = null;
            songSelectLoadFailed = false;
        }
        localTextures?.Dispose();
        localSamples?.Dispose();
        localSamples = null;
    }

    public sealed class CnBombSpec
    {
        public Texture[] Frames { get; }
        public int FrameWidth { get; }
        public int FrameHeight { get; }
        public int OffsetX { get; }
        public int OffsetY { get; }
        public int StageWidth { get; }
        public int StageHeight { get; }

        public CnBombSpec(Texture[] frames, int frameWidth, int frameHeight, int offsetX, int offsetY, int stageWidth, int stageHeight)
        {
            Frames = frames;
            FrameWidth = frameWidth;
            FrameHeight = frameHeight;
            OffsetX = offsetX;
            OffsetY = offsetY;
            StageWidth = stageWidth;
            StageHeight = stageHeight;
        }
    }

    public sealed class LaserOneshotSpec
    {
        public Texture[] Frames { get; }
        public float WidthRatio { get; }

        public LaserOneshotSpec(Texture[] frames, float widthRatio)
        {
            Frames = frames;
            WidthRatio = widthRatio;
        }
    }

    public sealed class HoldBodySpec
    {
        public Texture? Inactive { get; }
        public Texture[] ActiveFrames { get; }
        public Texture[]? DamageFrames { get; }

        public HoldBodySpec(Texture? inactive, Texture[] activeFrames, Texture[]? damageFrames)
        {
            Inactive = inactive;
            ActiveFrames = activeFrames;
            DamageFrames = damageFrames;
        }
    }

    public sealed class BombSpec
    {
        public Texture[] Frames { get; }
        public double FrameLengthMs { get; }
        public int FrameWidth { get; }
        public int FrameHeight { get; }

        public BombSpec(Texture[] frames, double frameLengthMs, int frameWidth, int frameHeight)
        {
            Frames = frames;
            FrameLengthMs = frameLengthMs;
            FrameWidth = frameWidth;
            FrameHeight = frameHeight;
        }
    }

    /// <summary>
    /// 承载 16:10 (Scale=0.64) 静态舞台背景与左右双恒速旋转转盘（自动跟随游戏时钟暂停）。
    /// 继承 Container 以满足 SkinnableContainer 的 as Container 宿主契约。
    /// </summary>
    /// <summary>
    /// 按当前舞台返回 1920×1200 stage_dp1p.png 下 1P/2P 转盘中心相对图心 (960,600) 的偏移与街机原生直径。
    /// 数值源自 IIBMS 各代 frames/&lt;Stage&gt;/data_dp1p.lua（BPL S2 沿用 29 CastHour）并经实图像素十字核验。
    /// </summary>
    public (Vector2 LeftOffset, Vector2 RightOffset, float Diameter) GetTurntableLayout()
    {
        string s = Stage ?? string.Empty;

        if (s.StartsWith("27 ", StringComparison.OrdinalIgnoreCase))
            return (new Vector2(-474.76f, 246.74f), new Vector2(474.74f, 246.74f), 37.29f);

        if (s.StartsWith("28 ", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("29 ", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("BPL S2", StringComparison.OrdinalIgnoreCase))
            return (new Vector2(-479.26f, 251.24f), new Vector2(477.74f, 251.24f), 37.29f);

        if (s.StartsWith("30 ", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("BPL S3", StringComparison.OrdinalIgnoreCase))
            return (new Vector2(-487.05f, 256.95f), new Vector2(486.95f, 256.95f), 47.0f);

        if (s.StartsWith("31 ", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("BPL S4", StringComparison.OrdinalIgnoreCase))
            return (new Vector2(-487.07f, 255.93f), new Vector2(486.93f, 255.93f), 46.06f);

        if (s.StartsWith("32 ", StringComparison.OrdinalIgnoreCase))
            return (new Vector2(-488.97f, 254.03f), new Vector2(485.03f, 254.03f), 46.06f);

        if (s.StartsWith("33 ", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("34 ", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("BPL S5", StringComparison.OrdinalIgnoreCase))
            return (new Vector2(-487.50f, 255.50f), new Vector2(484.50f, 255.50f), 47.0f);

        if (s.Equals("INFINITAS", StringComparison.OrdinalIgnoreCase))
            return (new Vector2(-484.07f, 258.93f), new Vector2(483.93f, 258.93f), 46.06f);

        return (new Vector2(-474.76f, 246.74f), new Vector2(474.74f, 246.74f), 37.29f);
    }
}

// ═══════════════════════════════════════════════════════════════════════════════
// 1:1 Beatmania IIDX 33rd Sparkle Shower — DP 结算界面模块（AFP 时间轴引擎 + 零 Ez2Lazer 残留）
// ═══════════════════════════════════════════════════════════════════════════════

internal readonly struct IidxResultKeyframe
{
    public readonly float TimeMs;
    public readonly float Tx;
    public readonly float Ty;
    public readonly float Sx;
    public readonly float Sy;
    public readonly float RotDeg;
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;
    public readonly byte A;

    public IidxResultKeyframe(float timeMs, float tx, float ty, float sx, float sy, float rotDeg, byte r, byte g, byte b, byte a)
    {
        TimeMs = timeMs;
        Tx = tx;
        Ty = ty;
        Sx = sx;
        Sy = sy;
        RotDeg = rotDeg;
        R = r;
        G = g;
        B = b;
        A = a;
    }
}

internal sealed class IidxResultTextureEntry
{
    public readonly string Name;
    public readonly int Width;
    public readonly int Height;

    public IidxResultTextureEntry(string name, int width, int height)
    {
        Name = name;
        Width = width;
        Height = height;
    }
}

internal sealed class IidxResultTrack
{
    public readonly int TexIdx;
    public readonly byte Blend;
    public readonly IidxResultKeyframe[] Keyframes;

    public IidxResultTrack(int texIdx, byte blend, IidxResultKeyframe[] keyframes)
    {
        TexIdx = texIdx;
        Blend = blend;
        Keyframes = keyframes;
    }
}

internal sealed class IidxResultClip
{
    public readonly string Name;
    public readonly float DurationMs;
    public readonly float LoopMs;
    public readonly IidxResultTrack[] Tracks;

    public IidxResultClip(string name, float durationMs, float loopMs, IidxResultTrack[] tracks)
    {
        Name = name;
        DurationMs = durationMs;
        LoopMs = loopMs;
        Tracks = tracks;
    }
}

internal sealed class IidxResultAnimData
{
    public readonly IidxResultTextureEntry[] Textures;
    public readonly Dictionary<string, IidxResultClip> Clips;

    private IidxResultAnimData(IidxResultTextureEntry[] textures, Dictionary<string, IidxResultClip> clips)
    {
        Textures = textures;
        Clips = clips;
    }

    public static IidxResultAnimData? Parse(byte[] bin)
    {
        try
        {
            using var ms = new MemoryStream(bin, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);

            byte[] magic = br.ReadBytes(4);
            if (magic.Length < 4 || magic[0] != (byte)'I' || magic[1] != (byte)'R' || magic[2] != (byte)'S' || magic[3] != (byte)'A')
                return null;

            ushort version = br.ReadUInt16();
            if (version != 1)
                return null;

            int texCount = br.ReadUInt16();
            int clipCount = br.ReadUInt16();

            var textures = new IidxResultTextureEntry[texCount];
            for (int i = 0; i < texCount; i++)
            {
                int nameLen = br.ReadUInt16();
                string name = nameLen > 0 ? Encoding.UTF8.GetString(br.ReadBytes(nameLen)) : string.Empty;
                int w = br.ReadUInt16();
                int h = br.ReadUInt16();
                textures[i] = new IidxResultTextureEntry(name, w, h);
            }

            var clips = new Dictionary<string, IidxResultClip>(clipCount, StringComparer.OrdinalIgnoreCase);
            for (int c = 0; c < clipCount; c++)
            {
                int nameLen = br.ReadUInt16();
                string clipName = nameLen > 0 ? Encoding.UTF8.GetString(br.ReadBytes(nameLen)) : string.Empty;
                float durationMs = br.ReadSingle();
                float loopMs = br.ReadSingle();
                int trackCount = br.ReadUInt16();

                var tracks = new IidxResultTrack[trackCount];
                for (int t = 0; t < trackCount; t++)
                {
                    int texIdx = br.ReadUInt16();
                    byte blend = br.ReadByte();
                    int kfCount = br.ReadUInt16();
                    var kfs = new IidxResultKeyframe[kfCount];

                    for (int k = 0; k < kfCount; k++)
                    {
                        float timeMs = br.ReadSingle();
                        float tx = br.ReadSingle();
                        float ty = br.ReadSingle();
                        float sx = br.ReadSingle();
                        float sy = br.ReadSingle();
                        float rot = br.ReadSingle();
                        byte r = br.ReadByte();
                        byte g = br.ReadByte();
                        byte b = br.ReadByte();
                        byte a = br.ReadByte();
                        kfs[k] = new IidxResultKeyframe(timeMs, tx, ty, sx, sy, rot, r, g, b, a);
                    }

                    tracks[t] = new IidxResultTrack(texIdx, blend, kfs);
                }

                clips[clipName] = new IidxResultClip(clipName, durationMs, loopMs, tracks);
            }

            return new IidxResultAnimData(textures, clips);
        }
        catch (Exception ex)
        {
            Logger.Log($"[BeatmaniaIidxSkin] Failed to parse result_anim.bin: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
            return null;
        }
    }

    public bool TryGetClip(string name, out IidxResultClip clip) => Clips.TryGetValue(name, out clip!);

    /// <summary>
    /// 与游玩端 IidxAnimData.Evaluate 同源的 O(1) 游标线性插值求值器（支持 60/120/240Hz 无极子帧平滑）。
    /// </summary>
    public static bool Evaluate(IidxResultKeyframe[] kfs, float durationMs, float loopMs, double timeMs, ref int cursor, out IidxResultKeyframe result, out bool settled)
    {
        settled = false;
        int n = kfs.Length;
        if (n == 0)
        {
            result = default;
            settled = true;
            return false;
        }

        if (timeMs < 0.0)
        {
            result = default;
            return false;
        }

        double evalT = timeMs;
        float endT = Math.Max(durationMs, kfs[n - 1].TimeMs);

        if (evalT >= endT)
        {
            if (loopMs < 0f)
            {
                result = default;
                settled = true;
                return false;
            }

            if (loopMs >= endT - 0.5f)
            {
                result = kfs[n - 1];
                settled = true;
                return result.A > 0;
            }

            double period = Math.Max(1.0, endT - loopMs);
            evalT = loopMs + ((evalT - loopMs) % period);
            cursor = 0;
        }

        if (evalT < kfs[0].TimeMs)
        {
            result = default;
            return false;
        }

        if (evalT >= kfs[n - 1].TimeMs)
        {
            result = kfs[n - 1];
            return result.A > 0;
        }

        if (cursor < 0 || cursor >= n - 1 || evalT < kfs[cursor].TimeMs)
            cursor = 0;

        while (cursor < n - 2 && kfs[cursor + 1].TimeMs <= evalT)
            cursor++;

        var k0 = kfs[cursor];
        var k1 = kfs[cursor + 1];
        float dt = k1.TimeMs - k0.TimeMs;
        if (dt <= 0.0001f)
        {
            result = k1;
            return result.A > 0;
        }

        float u = Math.Clamp((float)((evalT - k0.TimeMs) / dt), 0f, 1f);
        result = new IidxResultKeyframe(
            (float)evalT,
            k0.Tx + (k1.Tx - k0.Tx) * u,
            k0.Ty + (k1.Ty - k0.Ty) * u,
            k0.Sx + (k1.Sx - k0.Sx) * u,
            k0.Sy + (k1.Sy - k0.Sy) * u,
            k0.RotDeg + (k1.RotDeg - k0.RotDeg) * u,
            (byte)Math.Clamp((int)Math.Round(k0.R + (k1.R - k0.R) * u), 0, 255),
            (byte)Math.Clamp((int)Math.Round(k0.G + (k1.G - k0.G) * u), 0, 255),
            (byte)Math.Clamp((int)Math.Round(k0.B + (k1.B - k0.B) * u), 0, 255),
            (byte)Math.Clamp((int)Math.Round(k0.A + (k1.A - k0.A) * u), 0, 255));

        return result.A > 0;
    }
}

/// <summary>
/// 与游玩端 IidxTimelineTrackLayer 同源的零 GC 高刷新率 AFP 结算时间轴播放器。
/// 全部 Sprite 仅在构造时建立一次，Update() 内零分配、单帧步进钳位 ≤50ms 抗首帧上传抖动。
/// </summary>
internal partial class IidxResultClipPlayer : CompositeDrawable
{
    private readonly IidxResultClip clip;
    private readonly Node[] nodes;
    private double delayMs;
    private double elapsedMs;
    private bool clockPrimed;
    private bool playing;
    private int activeCount;

    private struct Node
    {
        public readonly IidxResultTrack Track;
        public readonly Sprite Sprite;
        public int Cursor;
        public bool Settled;

        public Node(IidxResultTrack track, Sprite sprite)
        {
            Track = track;
            Sprite = sprite;
            Cursor = 0;
            Settled = false;
        }
    }

    public IidxResultClipPlayer(BeatmaniaIidxSkin skin, IidxResultAnimData data, IidxResultClip clip, string? langOverride = null, float offsetX = 0f, float offsetY = 0f, IReadOnlyDictionary<string, string>? textureOverrides = null)
    {
        this.clip = clip;
        Position = new Vector2(offsetX, offsetY);
        Size = new Vector2(1920f, 1080f);

        var list = new List<Node>(clip.Tracks.Length);
        for (int i = 0; i < clip.Tracks.Length; i++)
        {
            var tr = clip.Tracks[i];
            if (tr.TexIdx < 0 || tr.TexIdx >= data.Textures.Length || tr.Keyframes.Length == 0)
                continue;

            var texEntry = data.Textures[tr.TexIdx];
            string texName = textureOverrides != null && textureOverrides.TryGetValue(texEntry.Name, out var mappedName)
                ? mappedName
                : texEntry.Name;
            Texture? tex = skin.GetResultTexture(texName, langOverride);
            if (tex == null)
                continue;

            var sp = new Sprite
            {
                Texture = tex,
                Origin = Anchor.TopLeft,
                Size = new Vector2(texEntry.Width, texEntry.Height),
                Blending = tr.Blend == 8 ? BlendingParameters.Additive : BlendingParameters.Inherit,
                Alpha = 0f,
            };

            AddInternal(sp);
            list.Add(new Node(tr, sp));
        }

        nodes = list.ToArray();
        activeCount = nodes.Length;
    }

    public void Restart(double startDelayMs = 0.0, double initialElapsedMs = 0.0)
    {
        delayMs = Math.Max(0.0, startDelayMs);
        elapsedMs = initialElapsedMs;
        clockPrimed = false;
        playing = true;
        activeCount = nodes.Length;

        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].Cursor = 0;
            nodes[i].Settled = false;
        }

        EvaluateAt(elapsedMs - delayMs);
    }

    public void SkipToSettled()
    {
        delayMs = 0.0;
        double settleT = clip.LoopMs >= 0f && clip.LoopMs < clip.DurationMs - 0.5f
            ? clip.LoopMs
            : clip.DurationMs + 1.0;

        elapsedMs = settleT;
        clockPrimed = true;
        playing = clip.LoopMs >= 0f && clip.LoopMs < clip.DurationMs - 0.5f;
        activeCount = nodes.Length;

        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].Cursor = 0;
            nodes[i].Settled = false;
        }

        EvaluateAt(elapsedMs);
    }

    protected override void Update()
    {
        base.Update();

        if (!playing || activeCount <= 0)
            return;

        if (!clockPrimed)
        {
            clockPrimed = true;
            EvaluateAt(elapsedMs - delayMs);
            return;
        }

        double dt = Time.Elapsed;
        if (dt <= 0.0)
            return;

        // 抗首帧纹理上传抖动（与游玩端 IidxIntroClock 一致钳位 50ms）
        elapsedMs += Math.Min(dt, 50.0);
        EvaluateAt(elapsedMs - delayMs);
    }

    private void EvaluateAt(double evalTimeMs)
    {
        for (int i = 0; i < nodes.Length; i++)
        {
            ref var node = ref nodes[i];
            if (node.Settled)
                continue;

            bool vis = IidxResultAnimData.Evaluate(node.Track.Keyframes, clip.DurationMs, clip.LoopMs, evalTimeMs, ref node.Cursor, out var kf, out bool settled);
            if (settled)
            {
                node.Settled = true;
                activeCount--;
            }

            if (!vis || MathF.Abs(kf.Sx) < 0.0001f || MathF.Abs(kf.Sy) < 0.0001f)
            {
                node.Sprite.Alpha = 0f;
                continue;
            }

            node.Sprite.Position = new Vector2(kf.Tx, kf.Ty);
            node.Sprite.Scale = new Vector2(kf.Sx, kf.Sy);
            node.Sprite.Rotation = kf.RotDeg;
            node.Sprite.Colour = new Color4(kf.R, kf.G, kf.B, 255);
            node.Sprite.Alpha = kf.A / 255f;
        }
    }
}

internal static class Iidx33ScoreHelper
{
    public static int GetStat(IReadOnlyDictionary<HitResult, int> stats, HitResult key) =>
        stats.TryGetValue(key, out int val) ? val : 0;

    public static int GetPgreat(IScoreInfo score) => GetStat(score.Statistics, HitResult.Perfect);

    public static int GetGreat(IScoreInfo score) => GetStat(score.Statistics, HitResult.Great);

    public static int GetGood(IScoreInfo score) =>
        GetStat(score.Statistics, HitResult.Good) + GetStat(score.Statistics, HitResult.Ok);

    public static int GetBad(IScoreInfo score) => GetStat(score.Statistics, HitResult.Meh);

    public static int GetPoor(IScoreInfo score) =>
        GetStat(score.Statistics, HitResult.Miss) + GetStat(score.Statistics, HitResult.Poor);

    /// <summary>EX Score = 2 * PGREAT + GREAT</summary>
    public static int GetExScore(IScoreInfo score) => (GetPgreat(score) * 2) + GetGreat(score);

    public static int GetTotalNotes(IScoreInfo score)
    {
        int sum = GetPgreat(score) + GetGreat(score) + GetGood(score) + GetBad(score) + GetStat(score.Statistics, HitResult.Miss);
        if (sum > 0)
            return sum;

        int maxSum = 0;
        foreach (var pair in score.MaximumStatistics)
            maxSum += pair.Value;

        return maxSum;
    }

    public static int GetMaxEx(IScoreInfo score)
    {
        int total = GetTotalNotes(score);
        return total > 0 ? total * 2 : 0;
    }

    public static int GetMissCount(IScoreInfo score) => GetBad(score) + GetPoor(score);

    public static int GetComboBreakCount(IScoreInfo score) => GetBad(score) + GetStat(score.Statistics, HitResult.Miss);

    public static bool IsPassed(IScoreInfo score) => score.Rank != ScoreRank.F;

    public static bool IsFullCombo(IScoreInfo score)
    {
        if (!IsPassed(score) || GetTotalNotes(score) <= 0)
            return false;

        foreach (var (hitResult, count) in score.Statistics)
        {
            if (count > 0 && hitResult.BreaksCombo())
                return false;
        }

        return true;
    }

    public static string GetDjLevel(double exRate)
    {
        if (exRate >= 8.0 / 9.0) return "AAA";
        if (exRate >= 7.0 / 9.0) return "AA";
        if (exRate >= 6.0 / 9.0) return "A";
        if (exRate >= 5.0 / 9.0) return "B";
        if (exRate >= 4.0 / 9.0) return "C";
        if (exRate >= 3.0 / 9.0) return "D";
        if (exRate >= 2.0 / 9.0) return "E";
        return "F";
    }

    public static string GetDjLevel(IScoreInfo score)
    {
        int maxEx = GetMaxEx(score);
        if (maxEx <= 0)
            return GetDjLevel(score.Accuracy);

        return GetDjLevel((double)GetExScore(score) / maxEx);
    }

    public static int GetDjLevelRank(string djLevel) => djLevel.ToUpperInvariant() switch
    {
        "AAA" => 8,
        "AA" => 7,
        "A" => 6,
        "B" => 5,
        "C" => 4,
        "D" => 3,
        "E" => 2,
        _ => 1,
    };

    public static (string TargetKey, int Diff) GetLevelSabun(IScoreInfo score)
    {
        int ex = GetExScore(score);
        int maxEx = GetMaxEx(score);
        if (maxEx <= 0)
            return ("f", 0);

        double[] ratios = { 1.0, 8.0 / 9.0, 7.0 / 9.0, 6.0 / 9.0, 5.0 / 9.0, 4.0 / 9.0, 3.0 / 9.0, 2.0 / 9.0, 0.0 };
        string[] keys = { "max", "aaa", "aa", "a", "b", "c", "d", "e", "f" };

        for (int i = 0; i < ratios.Length; i++)
        {
            int threshold = (int)Math.Ceiling(maxEx * ratios[i]);
            if (ex >= threshold)
            {
                if (i == 0)
                    return ("max", ex - maxEx);

                int upperThreshold = (int)Math.Ceiling(maxEx * ratios[i - 1]);
                int distToUpper = upperThreshold - ex;
                int distToCurrent = ex - threshold;

                return distToUpper <= distToCurrent
                    ? (keys[i - 1], ex - upperThreshold)
                    : (keys[i], ex - threshold);
            }
        }

        return ("f", ex);
    }

    public static int GetLampRank(IScoreInfo? score)
    {
        if (score == null) return 0;
        if (!IsPassed(score)) return 1;
        if (IsFullCombo(score)) return 7;

        var mods = GetModAcronyms(score);
        if (mods.Contains("HR") || mods.Contains("EXH")) return 6;
        if (mods.Contains("SD") || mods.Contains("PF")) return 5;
        if (mods.Contains("EZ")) return 3;
        if (mods.Contains("NF")) return 2;
        return 4;
    }

    public static string GetLampTexture(IScoreInfo? score) => GetLampRank(score) switch
    {
        7 => "l_full",
        6 => "l_exclear",
        5 => "l_hclear",
        4 => "l_clear",
        3 => "l_eclear",
        2 => "l_asclear",
        1 => "l_failed",
        _ => "l_noplay",
    };

    public static string GetSmallLampTexture(IScoreInfo? score) => GetLampRank(score) switch
    {
        7 => "pl_clear2",
        6 => "pl_exclear",
        5 => "pl_hard",
        4 => "pl_clear",
        3 => "pl_eclear",
        2 => "pl_asclear",
        _ => "pl_noplay",
    };

    public static string GetGaugeBackgroundTexture(IScoreInfo score)
    {
        var mods = GetModAcronyms(score);
        if (mods.Contains("HR") || mods.Contains("EXH"))
            return "graph_exhard";
        if (mods.Contains("SD") || mods.Contains("PF"))
            return "graph_hard";
        if (mods.Contains("NF") || mods.Contains("EZ"))
            return "graph_aeasy";
        return "graph_normal";
    }

    public static string GetIidxOptionsText(IScoreInfo score)
    {
        var mods = GetModAcronyms(score);
        var parts = new List<string>();

        if (mods.Contains("HR") || mods.Contains("EXH"))
            parts.Add("EX-HARD");
        else if (mods.Contains("SD") || mods.Contains("PF"))
            parts.Add("HARD");
        else if (mods.Contains("EZ"))
            parts.Add("EASY");
        else if (mods.Contains("NF"))
            parts.Add("ASSIST EASY");

        if (mods.Contains("MR"))
            parts.Add("MIRROR");
        if (mods.Contains("RD"))
            parts.Add("RANDOM");
        if (mods.Contains("HD"))
            parts.Add("HIDDEN+");
        if (mods.Contains("FI"))
            parts.Add("SUDDEN+");
        if (mods.Contains("FL"))
            parts.Add("FLASH");
        if (mods.Contains("AT") || mods.Contains("CN"))
            parts.Add("AUTOPLAY");

        return parts.Count == 0 ? "NORMAL" : string.Join(" / ", parts);
    }

    public static HashSet<string> GetModAcronyms(IScoreInfo score)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var mod in score.Mods)
        {
            if (!string.IsNullOrWhiteSpace(mod.Acronym))
                set.Add(mod.Acronym);
        }

        return set;
    }

    public static int GetKeyCount(IScoreInfo score)
    {
        if (score.Beatmap is BeatmapInfo bi)
            return (int)Math.Round(bi.Difficulty.CircleSize);

        return 14;
    }

    public static string GetDifficultyLabel(IBeatmapInfo? beatmap)
    {
        if (beatmap == null)
            return "ANOTHER";

        string diff = beatmap.DifficultyName?.ToUpperInvariant() ?? string.Empty;

        if (diff.Contains("LEGEND") || diff.Contains("LEGGEND"))
            return "LEGGENDARIA";
        if (diff.Contains("ANOTHER") || diff.Contains("SPA") || diff.Contains("DPA"))
            return "ANOTHER";
        if (diff.Contains("HYPER") || diff.Contains("SPH") || diff.Contains("DPH"))
            return "HYPER";
        if (diff.Contains("NORMAL") || diff.Contains("SPN") || diff.Contains("DPN"))
            return "NORMAL";
        if (diff.Contains("BEGIN"))
            return "BEGINNER";

        double sr = beatmap.StarRating;
        if (sr >= 6.5) return "LEGGENDARIA";
        if (sr >= 5.0) return "ANOTHER";
        if (sr >= 3.5) return "HYPER";
        if (sr >= 2.0) return "NORMAL";
        return "BEGINNER";
    }

    public static int GetIidxLevel(IBeatmapInfo? beatmap)
    {
        if (beatmap == null)
            return 1;

        double sr = beatmap.StarRating;
        return Math.Clamp((int)Math.Round(sr * 1.65), 1, 12);
    }

    public sealed class TimingBreakdown
    {
        public int FastTotal;
        public int SlowTotal;
        public int FastKeys;
        public int SlowKeys;
        public int FastScratch;
        public int SlowScratch;
        public int DeathNoteIndex;
        public int DeathMeasureIndex;
        public readonly int[] ColumnEx = new int[16];
        public readonly int[] ColumnMaxEx = new int[16];
        public readonly List<int> CumulativeEx = new List<int>();
        public int DetectedKeyCount;
    }

    public static bool IsSupportedKeyCount(int keyCount) => keyCount is 4 or 5 or 6 or 7 or 8 or 10 or 12 or 14 or 16;

    public static bool IsSinglePlay(int keyCount) => keyCount is 4 or 5 or 6 or 7 or 8;

    public static TimingBreakdown AnalyzeScore(IScoreInfo score, bool isSp2P = false)
    {
        int kc = GetKeyCount(score);
        var result = new TimingBreakdown
        {
            DetectedKeyCount = kc,
        };

        if (score is not IScoreWithReplayData replay)
            return result;

        var events = replay.HitEvents;
        int runningEx = 0;
        bool isSp = IsSinglePlay(kc);
        int[]? slotMap = isSp
            ? BeatmaniaIidxSkin.GetSpPhysicalSlots(kc, isSp2P)
            : BeatmaniaIidxSkin.GetDpPhysicalSlots(kc);
        int spScratchSlot = isSp2P ? 7 : 0;

        for (int i = 0; i < events.Count; i++)
        {
            var ev = events[i];

            bool isValidJudge = ev.Result != HitResult.None && ev.Result != HitResult.IgnoreHit && ev.Result != HitResult.IgnoreMiss;
            bool isNonPerfect = isValidJudge && ev.Result != HitResult.Perfect;

            int col = ev.HitObject is ManiaHitObject mho ? mho.Column : -1;
            int physSlot = (slotMap != null && col >= 0 && col < slotMap.Length) ? slotMap[col] : -1;

            if (isValidJudge)
            {
                int gain = ev.Result == HitResult.Perfect ? 2 : ev.Result == HitResult.Great ? 1 : 0;
                runningEx += gain;
                result.CumulativeEx.Add(runningEx);

                if (physSlot >= 0 && physSlot < 16)
                {
                    result.ColumnMaxEx[physSlot] += 2;
                    result.ColumnEx[physSlot] += gain;
                }
            }

            if (isNonPerfect && Math.Abs(ev.TimeOffset) > 0.001)
            {
                bool isFast = ev.TimeOffset < 0;
                if (isFast) result.FastTotal++;
                else result.SlowTotal++;

                bool isScratch = isSp
                    ? ((kc == 6 || kc == 8) && physSlot == spScratchSlot)
                    : ((kc == 12 || kc == 16) && (physSlot == 0 || physSlot == 15));
                if (isScratch)
                {
                    if (isFast) result.FastScratch++;
                    else result.SlowScratch++;
                }
                else
                {
                    if (isFast) result.FastKeys++;
                    else result.SlowKeys++;
                }
            }
        }

        if (!IsPassed(score) && replay.HealthGraph.Count > 1)
        {
            double minT = replay.HealthGraph[0].Time;
            double maxT = replay.HealthGraph[replay.HealthGraph.Count - 1].Time;
            double range = Math.Max(1, maxT - minT);

            double deadRatio = 1.0;
            for (int i = 0; i < replay.HealthGraph.Count; i++)
            {
                if (replay.HealthGraph[i].Health <= 0.001)
                {
                    deadRatio = (replay.HealthGraph[i].Time - minT) / range;
                    break;
                }
            }

            int total = Math.Max(1, GetTotalNotes(score));
            result.DeathNoteIndex = Math.Clamp((int)Math.Round(deadRatio * total), 1, total);
            result.DeathMeasureIndex = Math.Max(1, (int)Math.Round(deadRatio * 96.0));
        }

        return result;
    }

    public static (double ThisPlay, double RatePct, double PlayerRadar, double NextRank) ComputeNotesRadar(IScoreInfo score, TimingBreakdown timing, string category)
    {
        int ex = GetExScore(score);
        int maxEx = Math.Max(1, GetMaxEx(score));
        double exRate = Math.Clamp((double)ex / maxEx, 0.0, 1.0);
        int totalNotes = Math.Max(1, GetTotalNotes(score));
        double sr = Math.Max(0.5, score.Beatmap?.StarRating ?? 1.0);

        double baseCap = category switch
        {
            "NOTES" => Math.Clamp(totalNotes / 14.0, 15.0, 200.0),
            "PEAK" => Math.Clamp(sr * 24.0, 15.0, 200.0),
            "SCRATCH" => Math.Clamp(((timing.ColumnMaxEx[0] + timing.ColumnMaxEx[15]) / 2.0) * 0.65 + sr * 8.0, 10.0, 200.0),
            "SOF_LAN" => Math.Clamp(sr * 16.0, 10.0, 200.0),
            "CHARGE" => Math.Clamp(sr * 18.0, 10.0, 200.0),
            "CHORD" => Math.Clamp(sr * 21.0, 12.0, 200.0),
            _ => Math.Clamp(sr * 20.0, 15.0, 200.0),
        };

        double thisPlay = Math.Round(baseCap * exRate, 2);
        double ratePct = Math.Round(exRate * 100.0, 2);
        double playerRadar = Math.Round(thisPlay * 0.85, 2);
        double nextMilestone = Math.Ceiling((playerRadar + 0.01) / 10.0) * 10.0;
        double nextRank = Math.Round(Math.Max(0.0, nextMilestone - playerRadar), 2);
        return (thisPlay, ratePct, playerRadar, nextRank);
    }
}

// ═══════════════════════════════════════════════════════════════════════════════
// 零 GC 位图数字渲染器（预建 Sprite 槽位，数值滚动时零分配更新 Texture/Alpha）
// ═══════════════════════════════════════════════════════════════════════════════

public partial class Iidx33BitmapNumber : CompositeDrawable
{
    private readonly Texture?[] digitTextures = new Texture?[10];
    private readonly Sprite[] slots;
    private readonly int fixedDigits;
    private readonly bool padLeadingZeros;
    private readonly bool hideLeadingZeros;
    private int lastRenderedValue = int.MinValue;

    public Iidx33BitmapNumber(
        BeatmaniaIidxSkin skin,
        string prefix,
        int fixedDigits,
        float glyphWidth,
        float glyphHeight,
        float? stepWidth = null,
        string suffix = "",
        bool padLeadingZeros = false,
        bool hideLeadingZeros = false,
        Colour4? tint = null,
        string? langOverride = null)
    {
        this.fixedDigits = Math.Max(1, fixedDigits);
        this.padLeadingZeros = padLeadingZeros;
        this.hideLeadingZeros = hideLeadingZeros;

        float step = stepWidth ?? glyphWidth;
        Colour4 col = tint ?? Colour4.White;

        for (int d = 0; d < 10; d++)
            digitTextures[d] = skin.GetResultTexture($"{prefix}{d}{suffix}", langOverride);

        Size = new Vector2((this.fixedDigits - 1) * step + glyphWidth, glyphHeight);
        slots = new Sprite[this.fixedDigits];

        for (int i = 0; i < this.fixedDigits; i++)
        {
            var sp = new Sprite
            {
                Texture = digitTextures[0],
                Position = new Vector2(i * step, 0f),
                Size = new Vector2(glyphWidth, glyphHeight),
                Colour = col,
                Alpha = 0f,
            };
            slots[i] = sp;
            AddInternal(sp);
        }
    }

    public void SetValue(int value, string? langOverride = null)
    {
        value = Math.Max(0, value);
        if (value == lastRenderedValue)
            return;

        lastRenderedValue = value;

        int tmp = value;
        for (int i = fixedDigits - 1; i >= 0; i--)
        {
            bool isLeadingZero = (tmp == 0 && i < fixedDigits - 1);
            int digit = tmp % 10;
            tmp /= 10;

            var sp = slots[i];
            if (isLeadingZero)
            {
                if (hideLeadingZeros)
                {
                    sp.Alpha = 0f;
                }
                else
                {
                    sp.Texture = digitTextures[0];
                    sp.Alpha = digitTextures[0] != null ? (padLeadingZeros ? 1f : 0.18f) : 0f;
                }
            }
            else
            {
                sp.Texture = digitTextures[digit];
                sp.Alpha = digitTextures[digit] != null ? 1f : 0f;
            }
        }
    }
}

/// <summary>原生 IIDX 有符号分差位图数字（使用 ranking_sabun_plus_w / ranking_sabun_minus 等原版贴图）</summary>
public partial class Iidx33SabunNumber : CompositeDrawable
{
    private readonly BeatmaniaIidxSkin skin;
    private readonly float glyphWidth;
    private readonly float glyphHeight;
    private readonly float stepWidth;
    private readonly int maxDigits;
    private readonly bool invertGoodBad;

    public Iidx33SabunNumber(
        BeatmaniaIidxSkin skin,
        float glyphWidth = 18f,
        float glyphHeight = 16f,
        float stepWidth = 16f,
        int maxDigits = 4,
        bool invertGoodBad = false)
    {
        this.skin = skin;
        this.glyphWidth = glyphWidth;
        this.glyphHeight = glyphHeight;
        this.stepWidth = stepWidth;
        this.maxDigits = maxDigits;
        this.invertGoodBad = invertGoodBad;

        Size = new Vector2((maxDigits + 1) * stepWidth + (glyphWidth - stepWidth), glyphHeight);
    }

    public void SetSignedValue(int diff, string? langOverride = null, bool rightAlign = false)
    {
        ClearInternal();

        bool isPositive = diff > 0;
        bool isGood = invertGoodBad ? diff <= 0 : diff >= 0;

        string signTexName;
        string digitPrefix;
        Colour4 colour;

        if (diff == 0)
        {
            signTexName = "ranking_sabun_plus_w";
            digitPrefix = "ranking_sabun_w";
            colour = new Color4(215, 225, 235, 255);
        }
        else if (isGood)
        {
            signTexName = isPositive ? "ranking_sabun_plus_w" : "ranking_sabun_minus_w";
            digitPrefix = "ranking_sabun_w";
            colour = new Color4(90, 215, 255, 255);
        }
        else
        {
            signTexName = isPositive ? "ranking_sabun_plus" : "ranking_sabun_minus";
            digitPrefix = "ranking_sabun";
            colour = Colour4.White;
        }

        string absStr = Math.Abs(diff).ToString(CultureInfo.InvariantCulture);
        if (absStr.Length > maxDigits)
            absStr = absStr.Substring(absStr.Length - maxDigits);

        int count = 1 + absStr.Length;
        float startX = rightAlign ? Math.Max(0f, Width - ((count - 1) * stepWidth + glyphWidth)) : 0f;

        Texture? signTex = skin.GetResultTexture(signTexName, langOverride);
        if (signTex != null)
        {
            AddInternal(new Sprite
            {
                Texture = signTex,
                Position = new Vector2(startX, 0),
                Size = new Vector2(glyphWidth, glyphHeight),
                Colour = colour,
            });
        }

        for (int i = 0; i < absStr.Length; i++)
        {
            Texture? dTex = skin.GetResultTexture($"{digitPrefix}{absStr[i]}", langOverride);
            if (dTex == null)
                continue;

            AddInternal(new Sprite
            {
                Texture = dTex,
                Position = new Vector2(startX + (i + 1) * stepWidth, 0),
                Size = new Vector2(glyphWidth, glyphHeight),
                Colour = colour,
            });
        }
    }
}

/// <summary>透明交互热区（纯点击响应，不叠加非原版样式）</summary>
public partial class Iidx33ClickZone : ClickableContainer
{
    private readonly Box hoverBox;

    public Iidx33ClickZone(float width, float height, Action onClick)
    {
        Size = new Vector2(width, height);
        Action = onClick;

        InternalChild = hoverBox = new Box
        {
            RelativeSizeAxes = Axes.Both,
            Colour = Colour4.White,
            Alpha = 0,
        };
    }

    protected override bool OnHover(HoverEvent e)
    {
        hoverBox.FadeTo(0.08f, 80);
        return base.OnHover(e);
    }

    protected override void OnHoverLost(HoverLostEvent e)
    {
        hoverBox.FadeOut(120);
        base.OnHoverLost(e);
    }
}

// ═══════════════════════════════════════════════════════════════════════════════
// 主画布组件：Iidx33DPResultsRoot（1:1 1920×1080 beatmania IIDX 33rd DP 结算）
// ═══════════════════════════════════════════════════════════════════════════════

public partial class Iidx33DPResultsRoot : CompositeDrawable, ISerialisableDrawable, IAnimatableSkinnable
{
    public bool UsesFixedAnchor { get; set; } = true;
    public int GroupNumber => 0;

    private static readonly string[] radar_categories = { "NOTES", "PEAK", "SCRATCH", "SOF_LAN", "CHARGE", "CHORD" };
    private static readonly string[] radar_type_textures =
    {
        "radar_type_notes",
        "radar_type_peak",
        "radar_type_scratch",
        "radar_type_sof_lan",
        "radar_type_charge",
        "radar_type_chord",
    };

    private readonly BeatmaniaIidxSkin skin;

    [Resolved]
    private IBindable<IScoreInfo> score { get; set; } = null!;

    [Resolved(canBeNull: true)]
    private IResultsScreenV2? resultsScreen { get; set; }

    [Resolved(canBeNull: true)]
    private OsuGame? osuGame { get; set; }

    [Resolved(canBeNull: true)]
    private EzLayoutLayer? ezLayoutLayer { get; set; }

    [Resolved(canBeNull: true)]
    private SkinEditor? skinEditor { get; set; }

    [Resolved(canBeNull: true)]
    private LeaderboardManager? leaderboardManager { get; set; }

    [Resolved(canBeNull: true)]
    private RealmAccess? realm { get; set; }

    [Resolved(canBeNull: true)]
    private AudioManager? audioManager { get; set; }

    [Resolved(canBeNull: true)]
    private MusicController? musicController { get; set; }

    private LeasedBindable<ScreenFooterContent?>? leasedFooterContent;
    private IBindable<IScoreInfo>? scoreBound;
    private IBindable<LeaderboardScores?>? leaderboardScoresBound;
    private IBindable<string>? sideBound;
    private IBindable<string>? spSideBound;
    private IBindable<string>? langBound;
    private IBindable<string>? fsModeBound;
    private IBindable<bool>? bgmEnabledBound;
    private DrawableTrack? resultBgmTrack;
    private ITrackStore? resultBgmStore;

    private IidxResultAnimData? animData;
    private Sprite backdropFill = null!;
    private Container canvas = null!;
    private Container bgLayer = null!;
    private Container stageLayer = null!;
    private Container playerLayer = null!;
    private Container? topScoreLeadLayer;
    private Container? bestComparisonLayer;
    private Container? rivalRowLayer;
    private Container deadPointLayer = null!;
    private Container rankingLayer = null!;
    private Container musicLayer = null!;
    private Container headerLayer = null!;

    private Iidx33ScoreHelper.TimingBreakdown? cachedTiming;

    private IidxResultClipPlayer? bgClipPlayer;
    private IidxResultClipPlayer? stageClipPlayer;
    private IidxResultClipPlayer? headerClipPlayer;
    private IidxResultClipPlayer? levelClipPlayer;
    private IidxResultClipPlayer? deadPointClipPlayer;

    // 数值滚动计数动画目标（零分配驱动）
    private readonly List<(Iidx33BitmapNumber Num, int Target)> rollUpNumbers = new List<(Iidx33BitmapNumber, int)>();
    private readonly List<Drawable> shimmerSprites = new List<Drawable>();

    // 与游玩端同源的抗首帧抖动进场时钟
    private double introElapsedMs;
    private bool introClockPrimed;
    private bool introActive;
    private bool introSettled;

    private int topBoxMode; // 0 = 血量曲线 + 大字评级, 1 = 14K/16K 分列评级, 2 = Score Lead 分差图
    private string activeTab = "RIVAL"; // RIVAL | RADAR | INFORMATION（SHOP 不可点）
    private int activeRadarCategoryIndex;
    private bool hasRequestedLeaderboard;
    private bool suppressedEzResultsContainer;
    private string lastRankingSignature = string.Empty;

    private Vector2 lastDrawSize = new Vector2(-1, -1);

    public Iidx33DPResultsRoot(BeatmaniaIidxSkin skin)
    {
        this.skin = skin;
        RelativeSizeAxes = Axes.Both;
    }

    [BackgroundDependencyLoader]
    private void load()
    {
        // 在 LoadComponentAsync 后台线程完成 result_anim.bin 解析与全部结算贴图预热解码，消除主线程首帧卡顿
        animData = skin.GetResultAnimData();
        PreloadAllResultTextures(skin.ResultLanguage);

        InternalChild = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            Children = new Drawable[]
            {
                backdropFill = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    FillMode = FillMode.Fill,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                },
                canvas = new Container
                {
                    Size = new Vector2(1920f, 1080f),
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Masking = true,
                    Children = new Drawable[]
                    {
                        bgLayer = new Container { Size = new Vector2(1920f, 1080f) },
                        stageLayer = new Container { Size = new Vector2(1920f, 1080f) },
                        playerLayer = new Container { Size = new Vector2(1920f, 1080f) },
                        deadPointLayer = new Container { Size = new Vector2(1920f, 1080f) },
                        rankingLayer = new Container { Size = new Vector2(1920f, 1080f) },
                        musicLayer = new Container { Size = new Vector2(1920f, 1080f) },
                        headerLayer = new Container { Size = new Vector2(1920f, 1080f) },
                    },
                },
            },
        };
    }

    private void PreloadAllResultTextures(string lang)
    {
        if (animData != null)
        {
            for (int i = 0; i < animData.Textures.Length; i++)
                skin.GetResultTexture(animData.Textures[i].Name, lang);
        }

        string[] staticNames =
        {
            "33re_bg_clear", "33re_bg_failed", "stage_extra_c", "stage_under_line",
            "waku_graph_bg", "txt_player01", "txt_player02", "graph_change", "n_retry_on", "n_retry_off",
            "graph_bg2", "graph_normal", "graph_aeasy", "graph_hard", "graph_exhard",
            "waku_use_option", "txt_use_option",
            "score_bn_green", "best_score", "score_bn_blue", "this_score",
            "waku_score_1p", "waku_target_1p", "score_panel_ct", "score_panel_dl", "score_panel_s", "score_panel_mc",
            "sg_rndp", "newrecord_ef",
            "circle_graph_bg", "circle_graph_dot", "circle_graph_base", "circle_graph_ref", "circle_graph_waku", "usr_circle_graph",
            "judge_line", "judge", "judge_under_line",
            "score_panel_gre01", "score_panel_gre02", "score_panel_gre03", "score_panel_gre", "score_panel_gd", "score_panel_bad", "score_panel_por",
            "waku_fast_slow", "waku_fast_slow_ex", "tx_glow_fast", "tx_glow_slow", "bar_fast", "bar_slow", "waku_combobreak",
            "tab_shadow", "tab_rival", "tab_rival_on", "tab_rival_off", "tab_shop_notsel",
            "tab_radar", "tab_radar_on", "tab_radar_off", "tab_info", "tab_info_on", "tab_info_off",
            "ef_glow_burst", "ef_glow_light_blue", "ef_glow_light_blue2",
            "tx_your_rank", "arrow_rank", "your_rank_kurai",
            "usr_rival_penel", "penel_shop", "sco_data_max_bar", "aaa_to_f",
            "rival_waku2", "tsujigiri_window",
            "waku_style_diff", "diff_dp", "diff_sp", "notes_bg",
            "lane_judge_dp", "lane_judge_1p", "lane_judge_2p", "txt_play_assist", "result_score_lead", "score_lead_line_0_graph", "score_lead_line_dot_graph", "score_lead_numplus", "sabun_minus_w",
            "ranking_sabun_plus", "ranking_sabun_minus", "ranking_sabun_plus_w", "ranking_sabun_minus_w",
            "l_full", "l_exclear", "l_hclear", "l_clear", "l_eclear", "l_asclear", "l_failed", "l_noplay",
            "pl_clear2", "pl_exclear", "pl_hard", "pl_clear", "pl_eclear", "pl_asclear", "pl_noplay",
            "rader_type_change", "usr_radarrank_1", "radar_nextrank", "radar_dot", "radar_rank_numdot_color",
            "bn_your_radar_ranking", "bn_radar_music_list", "bn_radar_music_list_nodata",
        };

        for (int i = 0; i < staticNames.Length; i++)
            skin.GetResultTexture(staticNames[i], lang);

        for (int d = 0; d < 10; d++)
        {
            skin.GetResultTexture($"score{d}", lang);
            skin.GetResultTexture($"score{d}_color", lang);
            skin.GetResultTexture($"score{d}_target", lang);
            skin.GetResultTexture($"result_judge_num{d}", lang);
            skin.GetResultTexture($"fs_num_{d}", lang);
            skin.GetResultTexture($"ranking_sabun{d}", lang);
            skin.GetResultTexture($"ranking_sabun_w{d}", lang);
            skin.GetResultTexture($"rival_score_num{d}", lang);
            skin.GetResultTexture($"yrank_{d}", lang);
            skin.GetResultTexture($"notes_n0{d}", lang);
            skin.GetResultTexture($"dead_{d}", lang);
            skin.GetResultTexture($"score_lead_num{d}", lang);
            skin.GetResultTexture($"radar_rank_num{d}", lang);
            skin.GetResultTexture($"radar_rank_num{d}_color", lang);
            skin.GetResultTexture($"radar_rank_num{d}s", lang);
        }

        for (int r = 1; r <= 7; r++)
            skin.GetResultTexture($"rank_{r}", lang);

        string[] lvKeys = { "aaa", "aa", "a", "b", "c", "d", "e", "f" };
        for (int i = 0; i < lvKeys.Length; i++)
        {
            skin.GetResultTexture($"level_s_{lvKeys[i]}", lang);
            skin.GetResultTexture($"level_s_{lvKeys[i]}_color", lang);
            skin.GetResultTexture($"sabun_{lvKeys[i]}", lang);
            skin.GetResultTexture($"sabun_{lvKeys[i]}_white", lang);
            skin.GetResultTexture($"key_level_{lvKeys[i]}", lang);
        }

        skin.GetResultTexture("sabun_max", lang);
        skin.GetResultTexture("sabun_max_white", lang);
        skin.GetResultTexture("key_level_none", lang);

        for (int i = 0; i < radar_type_textures.Length; i++)
            skin.GetResultTexture(radar_type_textures[i], lang);
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();

        scoreBound = score.GetBoundCopy();
        scoreBound.BindValueChanged(_ =>
        {
            hasRequestedLeaderboard = false;
            lastRankingSignature = string.Empty;
            cachedTiming = null;

            if (IsUnsupportedKeyMode)
            {
                ReleaseUiTakeoverForUnsupportedMode();
                RebuildAll(playIntro: false, autoStart: false);
                return;
            }

            EnsureUiTakeoverForSupportedMode();
            RequestLeaderboardIfNeeded();
            RebuildAll(playIntro: true, autoStart: false);
            if (skinEditor == null)
                syncResultBgmPlayback();
        }, true);

        if (leaderboardManager != null)
        {
            leaderboardScoresBound = leaderboardManager.Scores.GetBoundCopy();
            leaderboardScoresBound.BindValueChanged(_ => UpdateLeaderboardIncremental());
        }

        sideBound = skin.ResultPlayerSideBindable.GetBoundCopy();
        sideBound.BindValueChanged(_ =>
        {
            cachedTiming = null;
            RebuildAll(playIntro: false);
        });

        spSideBound = skin.SpPlayerSideBindable.GetBoundCopy();
        spSideBound.BindValueChanged(_ =>
        {
            if (IsSpMode && string.Equals(skin.ResultPlayerSide, "Follow", StringComparison.OrdinalIgnoreCase))
            {
                cachedTiming = null;
                RebuildAll(playIntro: false);
            }
        });

        langBound = skin.ResultLanguageBindable.GetBoundCopy();
        langBound.BindValueChanged(_ => RebuildAll(playIntro: false));

        fsModeBound = skin.ResultFastSlowModeBindable.GetBoundCopy();
        fsModeBound.BindValueChanged(_ =>
        {
            if (!IsUnsupportedKeyMode)
                RebuildPlayerPanel(snapNumbers: introSettled);
        });

        if (skinEditor == null)
        {
            bgmEnabledBound = skin.ThemeBgmEnabledBindable.GetBoundCopy();
            bgmEnabledBound.BindValueChanged(_ => syncResultBgmPlayback(), true);
        }
    }

    private void EnsureUiTakeoverForSupportedMode()
    {
        Alpha = 1f;

        if (resultsScreen != null && leasedFooterContent == null)
        {
            leasedFooterContent = resultsScreen.FooterContent.BeginLease(true);
            leasedFooterContent.Value = ScreenFooterContent.None;
        }

        if (skinEditor == null && osuGame != null)
        {
            osuGame.Toolbar.Hide();
            Schedule(() =>
            {
                if (!IsDisposed && skinEditor == null && !IsUnsupportedKeyMode)
                    osuGame?.Toolbar.Hide();
            });
        }

        SuppressEzResultsLayoutIfNeeded();
    }

    private void ReleaseUiTakeoverForUnsupportedMode()
    {
        Alpha = 0f;
        leasedFooterContent?.Return();
        leasedFooterContent = null;

        if (suppressedEzResultsContainer && ezLayoutLayer?.ResultsContainer != null)
        {
            ezLayoutLayer.ResultsContainer.Alpha = 1;
            suppressedEzResultsContainer = false;
        }

        stopResultBgm();
    }

    private void syncResultBgmPlayback()
    {
        if (IsDisposed || skinEditor != null)
            return;

        if (IsUnsupportedKeyMode)
        {
            stopResultBgm();
            return;
        }

        string path = (bgmEnabledBound?.Value ?? true) ? skin.ResultBgmPath : string.Empty;
        if (string.IsNullOrEmpty(path) || !File.Exists(path) || audioManager == null)
        {
            stopResultBgm();
            return;
        }

        if (musicController?.CurrentTrack?.IsRunning == true)
            musicController.CurrentTrack.Stop();

        if (resultBgmTrack != null)
        {
            if (!resultBgmTrack.IsRunning)
                resultBgmTrack.Start();
            return;
        }

        try
        {
            string? dir = Path.GetDirectoryName(path);
            string? file = Path.GetFileName(path);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file))
                return;

            var store = new StorageBackedResourceStore(new NativeStorage(dir));
            var trackStore = audioManager.GetTrackStore(store);
            var track = trackStore.Get(file);
            if (track != null && track.Length == 0)
                track.Seek(0);

            if (track == null || track.Length <= 0)
            {
                track?.Dispose();
                trackStore.Dispose();
                return;
            }

            track.Looping = true;
            resultBgmStore = trackStore;
            resultBgmTrack = new DrawableTrack(track);
            AddInternal(resultBgmTrack);
            resultBgmTrack.Start();
        }
        catch
        {
            stopResultBgm();
        }
    }

    private void stopResultBgm()
    {
        if (resultBgmTrack != null)
        {
            resultBgmTrack.Stop();
            RemoveInternal(resultBgmTrack, true);
            resultBgmTrack = null;
        }

        resultBgmStore?.Dispose();
        resultBgmStore = null;
    }

    private void SuppressEzResultsLayoutIfNeeded()
    {
        if (skinEditor != null || ezLayoutLayer?.ResultsContainer == null || IsUnsupportedKeyMode)
            return;

        if (ezLayoutLayer.ResultsContainer.Alpha > 0)
        {
            ezLayoutLayer.ResultsContainer.Alpha = 0;
            suppressedEzResultsContainer = true;
        }
    }

    private static float easeOutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float inv = 1f - t;
        return 1f - inv * inv * inv;
    }

    private static float easeOutQuint(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float inv = 1f - t;
        return 1f - inv * inv * inv * inv * inv;
    }

    protected override void Update()
    {
        base.Update();

        SuppressEzResultsLayoutIfNeeded();

        if (DrawSize != lastDrawSize && DrawWidth > 0 && DrawHeight > 0)
        {
            lastDrawSize = DrawSize;
            float scale = Math.Min(DrawWidth / 1920f, DrawHeight / 1080f);
            canvas.Scale = new Vector2(scale);
        }

        // 抗首帧抖动时钟推进面板进场滑入与数字滚动计数（60/120/240Hz 无极平滑）
        if (introActive && !introSettled)
        {
            if (!introClockPrimed)
            {
                introClockPrimed = true;
            }
            else if (Time.Elapsed > 0.0)
            {
                introElapsedMs += Math.Min(Time.Elapsed, 50.0);
            }

            ApplyIntroChoreography(introElapsedMs);

            if (introElapsedMs >= 1360.0)
            {
                introSettled = true;
                ApplyIntroChoreography(1500.0);
            }
        }

        // PGREAT 三色高速闪烁（与街机 60Hz 3 帧循环一致）
        if (shimmerSprites.Count == 3)
        {
            double t = Time.Current / 1000.0;
            int active = ((int)(t * 20.0)) % 3;
            for (int i = 0; i < 3; i++)
                shimmerSprites[i].Alpha = i == active ? 1f : 0f;
        }
    }

    private void ApplyIntroChoreography(double ms)
    {
        float sideSign = Is2P ? 1f : -1f;

        // 对齐 33rd 街机节奏：先让中央 CLEAR/FULL COMBO/FAILED 横幅完整爆发，再在横幅退场期丝滑展开面板
        // 玩家侧面板：680ms..1040ms 从屏幕外侧滑入
        float pT = easeOutQuint((float)((ms - 680.0) / 360.0));
        playerLayer.Alpha = pT;
        playerLayer.X = sideSign * 64f * (1f - pT);

        // 对侧排名面板：760ms..1120ms 从另一侧交错滑入
        float rT = easeOutQuint((float)((ms - 760.0) / 360.0));
        rankingLayer.Alpha = rT;
        rankingLayer.X = -sideSign * 64f * (1f - rT);

        // 底部曲目栏：800ms..1120ms 轻柔上浮
        float mT = easeOutQuint((float)((ms - 800.0) / 320.0));
        musicLayer.Alpha = mT;
        musicLayer.Y = 26f * (1f - mT);

        // EX Score / Miss Count / 判定计数平滑滚动（760ms..1320ms）
        float nT = easeOutCubic((float)((ms - 760.0) / 560.0));
        for (int i = 0; i < rollUpNumbers.Count; i++)
        {
            var (num, target) = rollUpNumbers[i];
            int display = nT >= 0.999f ? target : (int)Math.Round(target * nT);
            num.SetValue(display, CurrentLang);
        }
    }

    protected override bool OnScroll(ScrollEvent e) => !IsUnsupportedKeyMode;

    protected override bool OnDragStart(DragStartEvent e) => !IsUnsupportedKeyMode;

    protected override bool OnClick(ClickEvent e)
    {
        if (IsUnsupportedKeyMode)
            return false;

        return base.OnClick(e);
    }

    protected override bool OnKeyDown(KeyDownEvent e)
    {
        if (IsUnsupportedKeyMode)
            return false;

        if (e.Key == Key.Number5 || e.Key == Key.Keypad5)
        {
            CycleTopBoxMode();
            return true;
        }

        return base.OnKeyDown(e);
    }

    protected override void Dispose(bool isDisposing)
    {
        leasedFooterContent?.Return();
        leasedFooterContent = null;

        if (suppressedEzResultsContainer && ezLayoutLayer?.ResultsContainer != null)
            ezLayoutLayer.ResultsContainer.Alpha = 1;

        scoreBound?.UnbindAll();
        leaderboardScoresBound?.UnbindAll();
        sideBound?.UnbindAll();
        spSideBound?.UnbindAll();
        langBound?.UnbindAll();
        fsModeBound?.UnbindAll();
        bgmEnabledBound?.UnbindAll();

        if (resultBgmTrack != null)
        {
            resultBgmTrack.Stop();
            resultBgmTrack = null;
        }

        resultBgmStore?.Dispose();
        resultBgmStore = null;

        base.Dispose(isDisposing);
    }

    private void BeginIntroSequence()
    {
        introElapsedMs = 0.0;
        introClockPrimed = false;
        introActive = true;
        introSettled = false;

        ApplyIntroChoreography(0.0);

        bgClipPlayer?.Restart(0.0);
        stageClipPlayer?.Restart(0.0);
        // 延迟 120ms 避开 SoloResultsScreenV2.OnEntering 起始淡入，让 FULL COMBO / CLEAR 飞入碰撞完整呈现
        headerClipPlayer?.Restart(120.0);
        levelClipPlayer?.Restart(900.0);
        deadPointClipPlayer?.Restart(980.0);
    }

    public double StartAnimating(double startTime)
    {
        // SoloResultsScreenV2.StartAnimating() -> StartAnimationSequence() 会先调用 FinishAnimating() 再调用 StartAnimating()；
        // 这里必须无条件启动进场动画，不能被 FinishAnimating() 置过的标记拦住，否则真人游玩进结算会完全跳过 FULL COMBO / CLEAR / FAILED 横幅动画。
        BeginIntroSequence();
        return startTime + 1360.0;
    }

    public void FinishAnimating()
    {
        introElapsedMs = 1500.0;
        introClockPrimed = true;
        introActive = false;
        introSettled = true;

        ApplyIntroChoreography(1500.0);

        bgClipPlayer?.SkipToSettled();
        stageClipPlayer?.SkipToSettled();
        headerClipPlayer?.SkipToSettled();
        levelClipPlayer?.SkipToSettled();
        deadPointClipPlayer?.SkipToSettled();
    }

    private void CycleTopBoxMode()
    {
        topBoxMode = (topBoxMode + 1) % 3;
        RebuildPlayerPanel(snapNumbers: true);
    }

    private void RequestLeaderboardIfNeeded()
    {
        if (hasRequestedLeaderboard || leaderboardManager == null)
            return;

        var current = score.Value;
        if (current?.Beatmap is not BeatmapInfo beatmapInfo || current.Ruleset is not RulesetInfo rulesetInfo)
            return;

        hasRequestedLeaderboard = true;

        try
        {
            var prevCriteria = leaderboardManager.CurrentCriteria;
            var existingScores = leaderboardManager.Scores.Value;

            bool beatmapHasOnlineLeaderboard = beatmapInfo.OnlineID > 0 && beatmapInfo.Status > BeatmapOnlineStatus.Pending;
            var scope = prevCriteria?.Scope ?? BeatmapLeaderboardScope.Local;
            if (scope != BeatmapLeaderboardScope.Local && !beatmapHasOnlineLeaderboard)
                scope = BeatmapLeaderboardScope.Local;

            bool prevHasAutoplayFilter = HasAutoplayOrCinemaExactMods(prevCriteria?.ExactMods);
            osu.Game.Rulesets.Mods.Mod[]? exactMods = prevCriteria?.ExactMods;
            var modFilter = prevCriteria?.ModFilter ?? LeaderboardModFilter.None;
            var ezJudgeMode = prevCriteria?.EzJudgeMode;

            if (prevHasAutoplayFilter || (HasAutoplayOrCinemaMod(current) && exactMods != null))
            {
                exactMods = StripAutoplayAndCinemaMods(exactMods);
                if (exactMods == null)
                    modFilter = LeaderboardModFilter.None;
            }

            bool alreadyMatching = IsCriteriaMatchingCurrent(prevCriteria, beatmapInfo, rulesetInfo);
            bool criteriaNeedsAdjustment = prevCriteria == null
                                           || prevCriteria.Scope != scope
                                           || prevHasAutoplayFilter
                                           || (HasAutoplayOrCinemaMod(current) && prevCriteria.ExactMods != null && exactMods == null);
            bool hasNonEmptyValidScores = existingScores != null
                                          && existingScores.FailState == null
                                          && (existingScores.TopScores.Count > 0 || existingScores.UserScore != null);
            bool isRealLocalPlay = resultsScreen?.IsLocalPlay == true && !HasAutoplayOrCinemaMod(current);

            // 当前榜单已匹配且有效非空，且非新打出的本地成绩时直接复用，避免 forceRefresh 先清空 Scores.Value 导致闪空
            if (alreadyMatching && !criteriaNeedsAdjustment && hasNonEmptyValidScores && !isRealLocalPlay)
                return;

            var criteria = new LeaderboardCriteria(
                beatmapInfo,
                rulesetInfo,
                scope,
                exactMods,
                ModFilter: modFilter,
                EzJudgeMode: ezJudgeMode
            );

            bool forceRefresh = isRealLocalPlay || existingScores?.FailState != null || criteriaNeedsAdjustment;
            Schedule(() => leaderboardManager.FetchWithCriteria(criteria, forceRefresh: forceRefresh));
        }
        catch
        {
            // 忽略排行榜刷新异常，保留本地 Realm 兜底
        }
    }

    private bool IsUnsupportedKeyMode
    {
        get
        {
            var current = score.Value;
            return current != null && !Iidx33ScoreHelper.IsSupportedKeyCount(Iidx33ScoreHelper.GetKeyCount(current));
        }
    }

    private bool IsSpMode
    {
        get
        {
            int kc = cachedTiming?.DetectedKeyCount ?? (score.Value != null ? Iidx33ScoreHelper.GetKeyCount(score.Value) : 14);
            return Iidx33ScoreHelper.IsSinglePlay(kc);
        }
    }

    private bool Is2P =>
        string.Equals(skin.ResultPlayerSide, "2P", StringComparison.OrdinalIgnoreCase)
        || (string.Equals(skin.ResultPlayerSide, "Follow", StringComparison.OrdinalIgnoreCase)
            && IsSpMode
            && string.Equals(skin.SpPlayerSide, "2P", StringComparison.OrdinalIgnoreCase));
    private string CurrentLang => skin.ResultLanguage;
    private bool IsExFastSlow => string.Equals(skin.ResultFastSlowMode, "EX", StringComparison.OrdinalIgnoreCase);

    private Sprite? AddTex(Container parent, string name, float x, float y, float w, float h, float alpha = 1f, bool additive = false, bool flipX = false, Colour4? tint = null)
    {
        Texture? tex = skin.GetResultTexture(name, CurrentLang);
        if (tex == null)
            return null;

        var sprite = new Sprite
        {
            Texture = tex,
            Position = new Vector2(flipX ? x + w : x, y),
            Size = new Vector2(w, h),
            Scale = flipX ? new Vector2(-1, 1) : Vector2.One,
            Alpha = alpha,
            Blending = additive ? BlendingParameters.Additive : BlendingParameters.Inherit,
            Colour = tint ?? Colour4.White,
        };

        parent.Add(sprite);
        return sprite;
    }

    private Sprite? AddTexAffine(Container parent, string name, float tx, float ty, float texW, float texH, float a, float b, float c, float d, float alpha = 1f, bool additive = false, Colour4? tint = null)
    {
        Texture? tex = skin.GetResultTexture(name, CurrentLang);
        if (tex == null)
            return null;

        float sx = MathF.Sqrt(a * a + b * b);
        float sy = MathF.Sqrt(c * c + d * d);
        float det = a * d - b * c;
        if (det < 0f)
            sy = -sy;

        float rotDeg = MathF.Atan2(b, a) * (180f / MathF.PI);

        var sprite = new Sprite
        {
            Texture = tex,
            Origin = Anchor.TopLeft,
            Position = new Vector2(tx, ty),
            Size = new Vector2(texW, texH),
            Scale = new Vector2(sx, sy),
            Rotation = rotDeg,
            Alpha = alpha,
            Blending = additive ? BlendingParameters.Additive : BlendingParameters.Inherit,
            Colour = tint ?? Colour4.White,
        };

        parent.Add(sprite);
        return sprite;
    }

    private void RebuildAll(bool playIntro, bool autoStart = true)
    {
        if (IsUnsupportedKeyMode)
        {
            bgLayer.Clear();
            stageLayer.Clear();
            playerLayer.Clear();
            deadPointLayer.Clear();
            rankingLayer.Clear();
            musicLayer.Clear();
            headerLayer.Clear();
            shimmerSprites.Clear();
            rollUpNumbers.Clear();
            bgClipPlayer = null;
            stageClipPlayer = null;
            headerClipPlayer = null;
            levelClipPlayer = null;
            deadPointClipPlayer = null;
            topScoreLeadLayer = null;
            bestComparisonLayer = null;
            rivalRowLayer = null;
            introActive = false;
            introSettled = true;
            Alpha = 0f;
            return;
        }

        var current = score.Value;
        if (current == null)
            return;

        var ranked = GetRankedScores(current);
        var (bestScore, rivalScore) = ResolveBestAndRival(current, ranked);
        lastRankingSignature = ComputeRankingSignature(current, ranked, bestScore, rivalScore);

        bool startImmediately = playIntro && autoStart;
        RebuildBackground(playIntro, startImmediately);
        RebuildStageHeader(playIntro, startImmediately);
        RebuildPlayerPanel(
            snapNumbers: !playIntro,
            startLevelImmediately: startImmediately,
            precomputedRanked: ranked,
            precomputedBest: bestScore,
            precomputedRival: rivalScore,
            hasPrecomputed: true);
        RebuildDeadPoint(playIntro, startImmediately);
        RebuildRankingPanel(ranked, rivalScore, hasPrecomputedRival: true);
        RebuildMusicInfo();
        RebuildHeaderBanner(playIntro, startImmediately);

        if (playIntro)
        {
            introElapsedMs = 0.0;
            introClockPrimed = false;
            introActive = startImmediately;
            introSettled = false;
            ApplyIntroChoreography(0.0);
        }
        else
        {
            introElapsedMs = 1500.0;
            introClockPrimed = true;
            introActive = false;
            introSettled = true;
            ApplyIntroChoreography(1500.0);
        }
    }

    /// <summary>排行榜/本地成绩异步返回时增量更新左侧 BEST/Rival、Score Lead 与侧边排名，不拆建整块玩家面板与动画轨道。</summary>
    private void UpdateLeaderboardIncremental()
    {
        if (IsUnsupportedKeyMode)
            return;

        var current = score.Value;
        if (current == null)
            return;

        var ranked = GetRankedScores(current);
        var (bestScore, rivalScore) = ResolveBestAndRival(current, ranked);
        string sig = ComputeRankingSignature(current, ranked, bestScore, rivalScore);
        if (sig == lastRankingSignature)
            return;

        lastRankingSignature = sig;
        RebuildBestComparisonOnly(current, bestScore);
        RebuildRivalRowOnly(current, rivalScore);

        if (topBoxMode == 2 && topScoreLeadLayer != null)
        {
            var timing = cachedTiming ??= Iidx33ScoreHelper.AnalyzeScore(current, isSp2P: IsSpMode && Is2P);
            int bestEx = bestScore != null ? Iidx33ScoreHelper.GetExScore(bestScore) : 0;
            RebuildTopScoreLeadOnly(current, timing, bestEx, rivalScore);
        }

        RebuildRankingPanel(ranked, rivalScore, hasPrecomputedRival: true);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 背景层（原生 360 帧 60fps AFP 时间轴 + 永续循环）
    // ═══════════════════════════════════════════════════════════════════════════

    private void RebuildBackground(bool playIntro, bool startImmediately)
    {
        bgLayer.Clear();
        bgClipPlayer = null;

        bool passed = Iidx33ScoreHelper.IsPassed(score.Value);
        backdropFill.Texture = skin.GetResultTexture(passed ? "33re_bg_clear" : "33re_bg_failed", CurrentLang);

        string clipName = passed ? "bg1_clear" : "bg1_failed";
        if (animData != null && animData.TryGetClip(clipName, out var clip))
        {
            bgClipPlayer = new IidxResultClipPlayer(skin, animData, clip, CurrentLang);
            bgLayer.Add(bgClipPlayer);
            if (!playIntro)
                bgClipPlayer.SkipToSettled();
            else if (startImmediately)
                bgClipPlayer.Restart(0.0);
            return;
        }

        // 无 result_anim.bin 时的静态降级兜底
        AddTex(bgLayer, passed ? "33re_bg_clear" : "33re_bg_failed", 0, 0, 1920, 1080);
        AddTex(bgLayer, "33re_bg_shadow_outer", 0, 0, 1920, 1080);
    }

    private static readonly IReadOnlyDictionary<string, string> extra_stage_header_overrides = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["stage_1st_c"] = "stage_extra_c",
    };

    // ═══════════════════════════════════════════════════════════════════════════
    // 顶部阶段标题（原生 360 帧 AFP 时间轴：stage_under_line + stage_extra_c 呼吸光）
    // ═══════════════════════════════════════════════════════════════════════════

    private void RebuildStageHeader(bool playIntro, bool startImmediately)
    {
        stageLayer.Clear();
        stageClipPlayer = null;

        if (animData != null && animData.TryGetClip("stage_header", out var clip))
        {
            stageClipPlayer = new IidxResultClipPlayer(skin, animData, clip, CurrentLang, textureOverrides: extra_stage_header_overrides);
            stageLayer.Add(stageClipPlayer);
            if (!playIntro)
                stageClipPlayer.SkipToSettled();
            else if (startImmediately)
                stageClipPlayer.Restart(0.0);
            return;
        }

        AddTexAffine(stageLayer, "stage_under_line", 431.3f, 51f, 1114f, 2f, 0.9492f, 0f, 0f, 1f);
        AddTex(stageLayer, "stage_extra_c", 570, -2, 780, 70);
        AddTex(stageLayer, "stage_extra_c", 570, -2, 780, 70, 0.26f, additive: true);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 玩家侧 DP 面板（PLAYER 01 左 / PLAYER 02 右）
    // ═══════════════════════════════════════════════════════════════════════════

    private void RebuildPlayerPanel(
        bool snapNumbers,
        bool startLevelImmediately = true,
        List<IScoreInfo>? precomputedRanked = null,
        IScoreInfo? precomputedBest = null,
        IScoreInfo? precomputedRival = null,
        bool hasPrecomputed = false)
    {
        playerLayer.Clear();
        shimmerSprites.Clear();
        rollUpNumbers.Clear();
        levelClipPlayer = null;
        topScoreLeadLayer = null;
        bestComparisonLayer = null;
        rivalRowLayer = null;

        var current = score.Value;
        float ox = Is2P ? 1350f : 0f;
        float graphX = Is2P ? 1372f : 48f;
        float graphBg2X = Is2P ? 1370f : 46f;
        float graph14Ox = Is2P ? 1324f : 0f;

        var timing = cachedTiming ??= Iidx33ScoreHelper.AnalyzeScore(current, isSp2P: IsSpMode && Is2P);
        var (bestScore, rivalScore) = hasPrecomputed
            ? (precomputedBest, precomputedRival)
            : ResolveBestAndRival(current, precomputedRanked);

        int ex = Iidx33ScoreHelper.GetExScore(current);
        int bestEx = bestScore != null ? Iidx33ScoreHelper.GetExScore(bestScore) : 0;
        int miss = Iidx33ScoreHelper.GetMissCount(current);

        // ── 顶部玩家框真机框架 ──
        if (Is2P)
            AddTexAffine(playerLayer, "waku_graph_bg", 1914f, 51f, 560f, 340f, -1f, 0f, 0f, 1f);
        else
            AddTex(playerLayer, "waku_graph_bg", 6f, 51f, 560f, 340f);

        AddTex(playerLayer, Is2P ? "txt_player02" : "txt_player01", Is2P ? 1877f : 28f, 124f, 14f, 140f);
        AddTex(playerLayer, "graph_change", Is2P ? 1855f : 15f, 23f, 50f, 44f);

        bool canRetry = resultsScreen?.CanRetry == true;
        float retryX = Is2P ? 1863f : 25f;
        AddTex(playerLayer, canRetry ? "n_retry_on" : "n_retry_off", retryX, 357f, 50f, 44f);

        if (canRetry)
        {
            playerLayer.Add(new Iidx33ClickZone(50f, 44f, () => resultsScreen?.PerformRetry(false))
            {
                Position = new Vector2(retryX, 357f),
            });
        }

        // ── 顶部玩家框 3 态内容 ──
        if (topBoxMode == 0)
        {
            BuildTopGaugeAndRank(graphX, graphBg2X, current, playLevelIntro: !snapNumbers, startLevelImmediately: startLevelImmediately);
        }
        else if (topBoxMode == 1)
        {
            AddTex(playerLayer, "graph_bg2", graphBg2X, 69.1f, 504f, 260f, 0.50f, additive: true);
            AddTex(playerLayer, Iidx33ScoreHelper.GetGaugeBackgroundTexture(current), graphX, 71f, 500f, 256f);
            if (IsSpMode)
                BuildTop7KColumnRating(timing);
            else
                BuildTop14KColumnRating(graph14Ox, timing);
        }
        else
        {
            topScoreLeadLayer = new Container { Size = new Vector2(1920f, 1080f) };
            playerLayer.Add(topScoreLeadLayer);
            RebuildTopScoreLeadOnly(current, timing, bestEx, rivalScore);
        }

        playerLayer.Add(new Iidx33ClickZone(500f, 256f, CycleTopBoxMode)
        {
            Position = new Vector2(graphX, 71f),
        });
        playerLayer.Add(new Iidx33ClickZone(50f, 44f, CycleTopBoxMode)
        {
            Position = new Vector2(Is2P ? 1855f : 15f, 23f),
        });

        // ── USE OPTION 条 ──
        float optX = Is2P ? 1369f : 45f;
        AddTex(playerLayer, "waku_use_option", optX, 330f, 506f, 28f);
        AddTex(playerLayer, "txt_use_option", optX + 11f, 335f, 110f, 18f);

        playerLayer.Add(new OsuSpriteText
        {
            Text = Iidx33ScoreHelper.GetIidxOptionsText(current),
            Position = new Vector2(optX + 132f, 335f),
            Font = OsuFont.GetFont(size: 16, weight: FontWeight.Bold),
            Colour = Colour4.White,
            MaxWidth = 360f,
        });

        // ── 5 行核心成绩区列头与底框 ──
        AddTex(playerLayer, "score_bn_green", ox + 200f, 379f, 154f, 22f);
        AddTex(playerLayer, "best_score", ox + 228f, 382f, 94f, 18f);
        AddTex(playerLayer, "score_bn_blue", ox + 362f, 379f, 154f, 22f);
        AddTex(playerLayer, "this_score", ox + 391f, 382f, 94f, 18f);

        AddTex(playerLayer, "waku_score_1p", ox + 6f, 391f, 548f, 74f);
        AddTex(playerLayer, "waku_score_1p", ox + 6f, 459f, 548f, 74f);
        AddTex(playerLayer, "waku_score_1p", ox + 6f, 527f, 548f, 74f);
        AddTex(playerLayer, "waku_score_1p", ox + 6f, 595f, 548f, 74f);
        AddTex(playerLayer, "waku_target_1p", ox + 6f, 663f, 548f, 74f);

        // 行 1~4 的行标与本次成绩（rollUpNumbers 保持绑定不因异步榜单刷新而重置）
        // 行 1: CLEAR TYPE
        AddTex(playerLayer, "score_panel_ct", ox + 28f, 407f, 220f, 40f);
        AddTex(playerLayer, Iidx33ScoreHelper.GetLampTexture(current), ox + 365f, 416f, 150f, 22f);

        // 行 2: DJ LEVEL
        AddTex(playerLayer, "score_panel_dl", ox + 28f, 475f, 220f, 40f);
        string curRankKey = Iidx33ScoreHelper.GetDjLevel(current).ToLowerInvariant();
        if (AddTex(playerLayer, $"level_s_{curRankKey}_color", ox + 368f, 475f, 142f, 40f) == null)
            AddTex(playerLayer, $"level_s_{curRankKey}", ox + 368f, 475f, 142f, 40f);

        var (sabunTarget, sabunDiff) = Iidx33ScoreHelper.GetLevelSabun(current);
        AddTex(playerLayer, sabunDiff >= 0 ? $"sabun_{sabunTarget}_white" : $"sabun_{sabunTarget}", ox + 373f, 512f, 52f, 16f, tint: sabunDiff >= 0 ? new Color4(90, 215, 255, 255) : Colour4.White);
        var levelSabun = new Iidx33SabunNumber(skin, 18f, 16f, 16f, 4) { Position = new Vector2(ox + 428f, 512f) };
        levelSabun.SetSignedValue(sabunDiff, CurrentLang);
        playerLayer.Add(levelSabun);

        // 行 3: EX SCORE
        AddTex(playerLayer, "score_panel_s", ox + 28f, 543f, 220f, 40f);
        var curExNum = new Iidx33BitmapNumber(skin, "score", 4, 34f, 24f, 36f, suffix: "_color", langOverride: CurrentLang) { Position = new Vector2(ox + 368f, 551f) };
        curExNum.SetValue(snapNumbers ? ex : 0, CurrentLang);
        playerLayer.Add(curExNum);
        rollUpNumbers.Add((curExNum, ex));

        // 行 4: MISS COUNT
        AddTex(playerLayer, "score_panel_mc", ox + 28f, 611f, 220f, 40f);
        var curMissNum = new Iidx33BitmapNumber(skin, "score", 4, 34f, 24f, 36f, suffix: "_color", langOverride: CurrentLang) { Position = new Vector2(ox + 368f, 619f) };
        curMissNum.SetValue(snapNumbers ? miss : 0, CurrentLang);
        playerLayer.Add(curMissNum);
        rollUpNumbers.Add((curMissNum, miss));

        // 行 1~4 的 BEST SCORE / 分差 / NEW RECORD 独立子层（支持排行榜异步返回时零中断局部刷新）
        bestComparisonLayer = new Container { Size = new Vector2(1920f, 1080f) };
        playerLayer.Add(bestComparisonLayer);
        RebuildBestComparisonOnly(current, bestScore);

        // 行 5: Rival Player（独立子层，支持排行榜异步返回时零拆建局部刷新）
        rivalRowLayer = new Container { Size = new Vector2(1920f, 1080f) };
        playerLayer.Add(rivalRowLayer);
        RebuildRivalRowOnly(current, rivalScore);

        // ── 判定明细区 ──
        BuildJudgementPanel(current, snapNumbers);

        // ── FAST/SLOW 与 COMBO BREAK ──
        BuildTimingAndComboBreak(ox, current, timing, snapNumbers);
    }

    private void RebuildBestComparisonOnly(IScoreInfo current, IScoreInfo? bestScore)
    {
        if (bestComparisonLayer == null)
            return;

        bestComparisonLayer.Clear();

        float ox = Is2P ? 1350f : 0f;
        int ex = Iidx33ScoreHelper.GetExScore(current);
        int bestEx = bestScore != null ? Iidx33ScoreHelper.GetExScore(bestScore) : 0;
        int miss = Iidx33ScoreHelper.GetMissCount(current);
        int bestMiss = bestScore != null ? Iidx33ScoreHelper.GetMissCount(bestScore) : 0;

        bool lampUp = bestScore != null && Iidx33ScoreHelper.GetLampRank(current) > Iidx33ScoreHelper.GetLampRank(bestScore);
        bool levelUp = bestScore != null && Iidx33ScoreHelper.GetDjLevelRank(Iidx33ScoreHelper.GetDjLevel(current)) > Iidx33ScoreHelper.GetDjLevelRank(Iidx33ScoreHelper.GetDjLevel(bestScore));
        bool scoreUp = bestScore != null && ex > bestEx;
        bool missDown = bestScore != null && miss < bestMiss;

        // 行 1: CLEAR TYPE BEST + NEW RECORD
        AddTex(bestComparisonLayer, Iidx33ScoreHelper.GetLampTexture(bestScore), ox + 203f, 416f, 150f, 22f);
        if (lampUp)
            AddTex(bestComparisonLayer, "newrecord_ef", ox + 508f, 397f, 60f, 60f);

        // 行 2: DJ LEVEL BEST + NEW RECORD
        string bestRankKey = (bestScore != null ? Iidx33ScoreHelper.GetDjLevel(bestScore) : "f").ToLowerInvariant();
        AddTex(bestComparisonLayer, $"level_s_{bestRankKey}", ox + 206f, 475f, 142f, 40f);
        if (levelUp)
            AddTex(bestComparisonLayer, "newrecord_ef", ox + 508f, 465f, 60f, 60f);

        // 行 3: EX SCORE BEST + 分差 + NEW RECORD
        var bestExNum = new Iidx33BitmapNumber(skin, "score", 4, 34f, 24f, 36f, langOverride: CurrentLang) { Position = new Vector2(ox + 206f, 551f) };
        bestExNum.SetValue(bestEx, CurrentLang);
        bestComparisonLayer.Add(bestExNum);

        var scoreSabun = new Iidx33SabunNumber(skin, 18f, 16f, 16f, 4) { Position = new Vector2(ox + 412f, 580f) };
        scoreSabun.SetSignedValue(ex - bestEx, CurrentLang);
        bestComparisonLayer.Add(scoreSabun);

        if (scoreUp)
            AddTex(bestComparisonLayer, "newrecord_ef", ox + 508f, 533f, 60f, 60f);

        // 行 4: MISS COUNT BEST + Miss 差 + NEW RECORD
        var bestMissNum = new Iidx33BitmapNumber(skin, "score", 4, 34f, 24f, 36f, langOverride: CurrentLang) { Position = new Vector2(ox + 206f, 619f) };
        bestMissNum.SetValue(bestMiss, CurrentLang);
        bestComparisonLayer.Add(bestMissNum);

        var missSabun = new Iidx33SabunNumber(skin, 18f, 16f, 16f, 4, invertGoodBad: true) { Position = new Vector2(ox + 412f, 648f) };
        missSabun.SetSignedValue(miss - bestMiss, CurrentLang);
        bestComparisonLayer.Add(missSabun);

        if (missDown)
            AddTex(bestComparisonLayer, "newrecord_ef", ox + 508f, 601f, 60f, 60f);
    }

    private void RebuildRivalRowOnly(IScoreInfo current, IScoreInfo? rivalScore)
    {
        if (rivalRowLayer == null)
            return;

        rivalRowLayer.Clear();

        float ox = Is2P ? 1350f : 0f;
        int ex = Iidx33ScoreHelper.GetExScore(current);
        string rivalName = rivalScore?.User?.Username ?? "-------";
        int rivalEx = rivalScore != null ? Iidx33ScoreHelper.GetExScore(rivalScore) : 0;

        AddTex(rivalRowLayer, "sg_rndp", ox + 39f, 685f, 180f, 28f);

        rivalRowLayer.Add(new OsuSpriteText
        {
            Text = rivalName,
            Position = new Vector2(ox + 228f, 689f),
            Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
            Colour = Colour4.White,
            MaxWidth = 128f,
        });

        var rivalExNum = new Iidx33BitmapNumber(skin, "score", 4, 34f, 24f, 36f, suffix: "_target", langOverride: CurrentLang) { Position = new Vector2(ox + 368f, 687f) };
        rivalExNum.SetValue(rivalEx, CurrentLang);
        rivalRowLayer.Add(rivalExNum);

        if (rivalScore != null)
        {
            var rivalSabun = new Iidx33SabunNumber(skin, 18f, 16f, 16f, 4) { Position = new Vector2(ox + 412f, 716f) };
            rivalSabun.SetSignedValue(ex - rivalEx, CurrentLang);
            rivalRowLayer.Add(rivalSabun);
        }
    }

    private void RebuildTopScoreLeadOnly(IScoreInfo current, Iidx33ScoreHelper.TimingBreakdown timing, int bestEx, IScoreInfo? rival)
    {
        if (topScoreLeadLayer == null)
            return;

        topScoreLeadLayer.Clear();
        float graphBg2X = Is2P ? 1370f : 46f;
        BuildTopScoreLead(topScoreLeadLayer, graphBg2X, current, timing, bestEx, rival);
    }

    private void BuildTopGaugeAndRank(float graphX, float graphBg2X, IScoreInfo current, bool playLevelIntro, bool startLevelImmediately)
    {
        AddTex(playerLayer, "graph_bg2", graphBg2X, 69.1f, 504f, 260f, 0.50f, additive: true);
        AddTex(playerLayer, Iidx33ScoreHelper.GetGaugeBackgroundTexture(current), graphX, 71f, 500f, 256f);

        if (current is IScoreWithReplayData replay && replay.HealthGraph.Count > 1)
        {
            var gaugeContainer = new Container
            {
                Position = new Vector2(graphX + 4f, 75f),
                Size = new Vector2(492f, 248f),
                Masking = true,
            };

            double minT = replay.HealthGraph[0].Time;
            double maxT = replay.HealthGraph[replay.HealthGraph.Count - 1].Time;
            double range = Math.Max(1.0, maxT - minT);
            bool passed = Iidx33ScoreHelper.IsPassed(current);

            const int segments = 64;
            float segW = 492f / segments;
            int prevIdx = 0;

            for (int s = 0; s < segments; s++)
            {
                double targetT = minT + (range * (s + 0.5) / segments);
                while (prevIdx + 1 < replay.HealthGraph.Count && replay.HealthGraph[prevIdx + 1].Time <= targetT)
                    prevIdx++;

                double hp = Math.Clamp(replay.HealthGraph[prevIdx].Health, 0.0, 1.0);
                double quantHp = Math.Floor(hp * 50.0) / 50.0;
                float yTop = (1f - (float)quantHp) * 244f;

                Color4 barCol = !passed
                    ? new Color4(255, 85, 95, 235)
                    : quantHp >= 0.80
                        ? new Color4(255, 72, 82, 245)
                        : new Color4(72, 230, 255, 235);

                gaugeContainer.Add(new Box
                {
                    Position = new Vector2(s * segW, yTop),
                    Size = new Vector2(segW + 0.5f, 248f - yTop),
                    Colour = new Color4(barCol.R, barCol.G, barCol.B, 0.24f),
                });
                gaugeContainer.Add(new Box
                {
                    Position = new Vector2(s * segW, yTop),
                    Size = new Vector2(segW + 0.5f, 4f),
                    Colour = barCol,
                });
            }

            playerLayer.Add(gaugeContainer);
        }

        // 原生 60fps AFP 大字评级揭晓与呼吸发光（x_level_aaa .. x_level_f）
        string dj = Iidx33ScoreHelper.GetDjLevel(current);
        string djLower = dj.ToLowerInvariant();
        string levelClipName = $"x_level_{djLower}";

        if (animData != null && animData.TryGetClip(levelClipName, out var lvClip))
        {
            float baseOffX = Is2P ? 1323f : -3f;
            if (djLower == "aa")
                baseOffX += 67.5f;

            var levelMask = new Container
            {
                Position = new Vector2(graphX, 71f),
                Size = new Vector2(500f, 256f),
                Masking = true,
            };

            levelClipPlayer = new IidxResultClipPlayer(skin, animData, lvClip, CurrentLang, baseOffX - graphX, -4f - 71f);
            levelMask.Add(levelClipPlayer);
            playerLayer.Add(levelMask);

            if (!playLevelIntro)
                levelClipPlayer.SkipToSettled();
            else if (startLevelImmediately)
                levelClipPlayer.Restart(900.0);
            return;
        }

        // 无 result_anim.bin 时的静态降级兜底
        float letterW = 132f;
        float letterH = 134f;
        float letterStep = 135f;
        float totalW = (dj.Length - 1) * letterStep + letterW;
        float startX = graphX + (500f - totalW) / 2f;
        float letterY = 158.2f;

        for (int i = 0; i < dj.Length; i++)
        {
            string ch = dj[i].ToString().ToLowerInvariant();
            float lx = startX + (i * letterStep);
            AddTex(playerLayer, $"level_b_{ch}_glow", lx - 59f, letterY - 53.2f, 250f, 250f, 0.64f, additive: true);
            AddTexAffine(playerLayer, $"level_b_{ch}", lx, letterY, letterW, letterH, 1f, 0f, 0f, 1.036f);
        }
    }

    private void BuildTop14KColumnRating(float graph14Ox, Iidx33ScoreHelper.TimingBreakdown timing)
    {
        AddTex(playerLayer, "lane_judge_dp", graph14Ox + 48f, 98f, 500f, 200f);

        Vector2[] slotCoords =
        {
            new Vector2(54, 169),
            new Vector2(67, 268),
            new Vector2(95, 133),
            new Vector2(125, 268),
            new Vector2(153, 133),
            new Vector2(183, 268),
            new Vector2(211, 133),
            new Vector2(241, 268),
            new Vector2(492, 169),
            new Vector2(305, 268),
            new Vector2(333, 133),
            new Vector2(363, 268),
            new Vector2(391, 133),
            new Vector2(421, 268),
            new Vector2(449, 133),
            new Vector2(479, 268),
        };

        for (int s = 0; s < 16; s++)
        {
            int dataIdx = s switch
            {
                0 => 0,
                >= 1 and <= 7 => s,
                8 => 15,
                _ => s - 1,
            };

            if (timing.ColumnMaxEx[dataIdx] <= 0)
                continue;

            double rate = (double)timing.ColumnEx[dataIdx] / timing.ColumnMaxEx[dataIdx];
            string keyTex = $"key_level_{Iidx33ScoreHelper.GetDjLevel(rate).ToLowerInvariant()}";
            AddTex(playerLayer, keyTex, graph14Ox + slotCoords[s].X, slotCoords[s].Y, 50f, 20f);
        }
    }

    private void BuildTop7KColumnRating(Iidx33ScoreHelper.TimingBreakdown timing)
    {
        bool is2P = Is2P;

        if (is2P)
            AddTex(playerLayer, "lane_judge_2p", 1372f, 98f, 502f, 202f);
        else
            AddTex(playerLayer, "lane_judge_1p", 48f, 98f, 502f, 202f);

        Vector2[] slotCoords = is2P
            ? new[]
            {
                new Vector2(1468, 268),
                new Vector2(1496, 133),
                new Vector2(1526, 268),
                new Vector2(1554, 133),
                new Vector2(1584, 268),
                new Vector2(1612, 133),
                new Vector2(1642, 268),
                new Vector2(1694, 133),
            }
            : new[]
            {
                new Vector2(175, 133),
                new Vector2(229, 268),
                new Vector2(257, 133),
                new Vector2(287, 268),
                new Vector2(315, 133),
                new Vector2(345, 268),
                new Vector2(373, 133),
                new Vector2(403, 268),
            };

        for (int physSlot = 0; physSlot < 8; physSlot++)
        {
            if (timing.ColumnMaxEx[physSlot] <= 0)
                continue;

            double rate = (double)timing.ColumnEx[physSlot] / timing.ColumnMaxEx[physSlot];
            string keyTex = $"key_level_{Iidx33ScoreHelper.GetDjLevel(rate).ToLowerInvariant()}";
            AddTex(playerLayer, keyTex, slotCoords[physSlot].X, slotCoords[physSlot].Y, 52f, 22f);
        }
    }

    private void BuildTopScoreLead(Container targetLayer, float graphBg2X, IScoreInfo current, Iidx33ScoreHelper.TimingBreakdown timing, int bestEx, IScoreInfo? rival)
    {
        float leadX = graphBg2X;
        AddTex(targetLayer, "result_score_lead", leadX, 69f, 500f, 260f);

        float lineX = leadX + 62f;
        float[] gridYs = { 103f, 127f, 151f, 175f, 199f, 223f, 247f, 271f, 295f };
        for (int i = 0; i < gridYs.Length; i++)
            AddTex(targetLayer, i == 4 ? "score_lead_line_0_graph" : "score_lead_line_dot_graph", lineX, gridYs[i], 432f, 1f);

        int targetEx = rival != null ? Iidx33ScoreHelper.GetExScore(rival) : bestEx;
        int ex = Iidx33ScoreHelper.GetExScore(current);
        int finalDiff = ex - targetEx;
        int maxScale = Math.Max(40, ((Math.Abs(finalDiff) / 40) + 1) * 40);
        int stepVal = Math.Max(10, maxScale / 4);

        int[] tickMultipliers = { 4, 3, 2, 1, -1, -2, -3, -4 };
        float[] tickYs = { 97f, 121f, 145f, 169f, 217f, 241f, 265f, 289f };

        for (int t = 0; t < tickMultipliers.Length; t++)
        {
            int val = Math.Abs(tickMultipliers[t] * stepVal);
            float ty = tickYs[t];

            if (tickMultipliers[t] > 0)
                AddTex(targetLayer, "score_lead_numplus", leadX + 3f, ty, 16f, 14f);
            else
                AddTex(targetLayer, "sabun_minus_w", leadX + 3f, ty, 16f, 14f, tint: new Color4(255, 130, 130, 255));

            var tickNum = new Iidx33BitmapNumber(skin, "score_lead_num", 3, 16f, 14f, 13f, hideLeadingZeros: true, langOverride: CurrentLang)
            {
                Position = new Vector2(leadX + 16f, ty),
            };
            tickNum.SetValue(val, CurrentLang);
            targetLayer.Add(tickNum);
        }

        const int buckets = 48;
        float bucketW = 432f / buckets;
        int cumCount = timing.CumulativeEx.Count;

        for (int b = 0; b < buckets; b++)
        {
            double frac = (double)(b + 1) / buckets;
            int curAtB = cumCount > 0
                ? timing.CumulativeEx[Math.Clamp((int)Math.Floor(frac * (cumCount - 1)), 0, cumCount - 1)]
                : (int)Math.Round(ex * frac);

            int targetAtB = (int)Math.Round(targetEx * frac);
            int diffAtB = curAtB - targetAtB;
            float norm = Math.Clamp((float)diffAtB / maxScale, -1f, 1f);
            float py = 199f - (norm * 96f);

            Color4 col = diffAtB >= 0 ? new Color4(90, 225, 255, 240) : new Color4(255, 95, 105, 240);
            float barTop = Math.Min(py, 199f);
            float barH = Math.Max(2f, Math.Abs(py - 199f));

            targetLayer.Add(new Box
            {
                Position = new Vector2(lineX + b * bucketW, barTop),
                Size = new Vector2(bucketW + 0.4f, barH),
                Colour = new Color4(col.R, col.G, col.B, 0.35f),
            });
            targetLayer.Add(new Box
            {
                Position = new Vector2(lineX + b * bucketW, py - 1.5f),
                Size = new Vector2(bucketW + 0.4f, 3f),
                Colour = col,
            });
        }
    }

    private void BuildJudgementPanel(IScoreInfo current, bool snapNumbers)
    {
        float bgX = Is2P ? 1595f : 247f;
        float labelX = Is2P ? 1644f : 295f;
        float numX = Is2P ? 1739f : 390f;
        float underLineX = Is2P ? 1638f : 289f;
        float dotX = Is2P ? 1386f : 43f;
        float circleX = Is2P ? 1395f : 52f;
        float judgeLineX = Is2P ? 1491f : 148f;
        float judgeTxtX = Is2P ? 1635f : 292f;

        int pg = Iidx33ScoreHelper.GetPgreat(current);
        int gr = Iidx33ScoreHelper.GetGreat(current);
        int gd = Iidx33ScoreHelper.GetGood(current);
        int bd = Iidx33ScoreHelper.GetBad(current);
        int pr = Iidx33ScoreHelper.GetPoor(current);
        int total = pg + gr + gd + bd + pr;

        AddTex(playerLayer, "circle_graph_bg", bgX, 744f, 300f, 220f, 0.70f);
        AddTex(playerLayer, "circle_graph_dot", dotX, 736.1f, 220f, 220f, 0.30f);

        if (total <= 0)
        {
            AddTex(playerLayer, "usr_circle_graph", circleX, 744f, 202f, 202f);
        }
        else
        {
            AddTex(playerLayer, "circle_graph_base", circleX, 744f, 202f, 202f, tint: new Color4(38, 42, 52, 255));

            var pieContainer = new Container
            {
                Position = new Vector2(circleX + 6f, 750f),
                Size = new Vector2(190f, 190f),
            };

            (int count, Color4 colour)[] slices =
            {
                (pg, new Color4(82, 214, 255, 255)),
                (gr, new Color4(255, 210, 62, 255)),
                (gd, new Color4(255, 134, 48, 255)),
                (bd, new Color4(235, 58, 72, 255)),
                (pr, new Color4(122, 52, 145, 255)),
            };

            float rotAcc = 0f;
            foreach (var (count, colour) in slices)
            {
                if (count <= 0)
                    continue;

                float frac = (float)count / total;
                pieContainer.Add(new CircularProgress
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    InnerRadius = 1f,
                    Progress = frac,
                    Rotation = rotAcc,
                    Colour = colour,
                });
                rotAcc += frac * 360f;
            }

            playerLayer.Add(pieContainer);
        }

        AddTex(playerLayer, "circle_graph_ref", circleX, 744f, 202f, 202f);
        AddTex(playerLayer, "circle_graph_waku", circleX, 744f, 202f, 202f);
        AddTex(playerLayer, "judge_line", judgeLineX, 757f, 144f, 94f);
        AddTex(playerLayer, "judge", judgeTxtX, 753f, 60f, 12f);
        AddTex(playerLayer, "judge_under_line", underLineX, 804f, 218f, 120f);

        for (int i = 1; i <= 3; i++)
        {
            var s = AddTex(playerLayer, $"score_panel_gre0{i}", labelX, 789f, 80f, 18f, i == 1 ? 1f : 0f);
            if (s != null)
                shimmerSprites.Add(s);
        }

        AddTex(playerLayer, "score_panel_gre", labelX, 817f, 80f, 18f);
        AddTex(playerLayer, "score_panel_gd", labelX, 845f, 80f, 18f);
        AddTex(playerLayer, "score_panel_bad", labelX, 873f, 80f, 18f);
        AddTex(playerLayer, "score_panel_por", labelX, 901f, 80f, 18f);

        int[] counts = { pg, gr, gd, bd, pr };
        float[] ys = { 786f, 814f, 842f, 870f, 898f };

        for (int i = 0; i < 5; i++)
        {
            var num = new Iidx33BitmapNumber(skin, "result_judge_num", 4, 28f, 20f, 28f, langOverride: CurrentLang)
            {
                Position = new Vector2(numX, ys[i]),
            };
            num.SetValue(snapNumbers ? counts[i] : 0, CurrentLang);
            playerLayer.Add(num);
            rollUpNumbers.Add((num, counts[i]));
        }
    }

    private void BuildTimingAndComboBreak(float ox, IScoreInfo current, Iidx33ScoreHelper.TimingBreakdown timing, bool snapNumbers)
    {
        if (!IsExFastSlow)
        {
            float fsX = Is2P ? 1367f : 23f;
            AddTex(playerLayer, "waku_fast_slow", fsX, 952f, 278f, 68f);
            AddTex(playerLayer, "tx_glow_fast", fsX + 21f, 976f, 50f, 18f, 0.72f);
            AddTex(playerLayer, "tx_glow_slow", fsX + 21f, 992f, 50f, 18f, 0.72f);

            int fsSum = Math.Max(1, timing.FastTotal + timing.SlowTotal);
            float fastW = 100f * ((float)timing.FastTotal / fsSum);
            float slowW = 100f * ((float)timing.SlowTotal / fsSum);

            var fastNum = new Iidx33BitmapNumber(skin, "fs_num_", 4, 18f, 16f, 17f, langOverride: CurrentLang) { Position = new Vector2(fsX + 81f, 977f) };
            fastNum.SetValue(snapNumbers ? timing.FastTotal : 0, CurrentLang);
            playerLayer.Add(fastNum);
            rollUpNumbers.Add((fastNum, timing.FastTotal));

            var slowNum = new Iidx33BitmapNumber(skin, "fs_num_", 4, 18f, 16f, 17f, langOverride: CurrentLang) { Position = new Vector2(fsX + 81f, 993f) };
            slowNum.SetValue(snapNumbers ? timing.SlowTotal : 0, CurrentLang);
            playerLayer.Add(slowNum);
            rollUpNumbers.Add((slowNum, timing.SlowTotal));

            AddTex(playerLayer, "bar_fast", fsX + 153f, 979f, Math.Max(2f, fastW), 12f);
            AddTex(playerLayer, "bar_slow", fsX + 153f, 995f, Math.Max(2f, slowW), 12f);

            AddTex(playerLayer, "waku_combobreak", ox + 315f, 971f, 230f, 40f);
            int cb = Iidx33ScoreHelper.GetComboBreakCount(current);
            var cbNum = new Iidx33BitmapNumber(skin, "result_judge_num", 4, 28f, 20f, 28f, langOverride: CurrentLang)
            {
                Position = new Vector2(ox + 421f, 979f),
            };
            cbNum.SetValue(snapNumbers ? cb : 0, CurrentLang);
            playerLayer.Add(cbNum);
            rollUpNumbers.Add((cbNum, cb));
        }
        else
        {
            float exX = Is2P ? 1369f : 11f;
            AddTex(playerLayer, "waku_fast_slow_ex", exX, 952f, 540f, 68f);

            int sSum = Math.Max(1, timing.FastScratch + timing.SlowScratch);
            var sFast = new Iidx33BitmapNumber(skin, "fs_num_", 4, 18f, 16f, 17f, langOverride: CurrentLang) { Position = new Vector2(exX + 91f, 977f) };
            sFast.SetValue(timing.FastScratch, CurrentLang);
            playerLayer.Add(sFast);
            AddTex(playerLayer, "bar_fast", exX + 163f, 979f, Math.Max(2f, 100f * timing.FastScratch / sSum), 12f);

            var sSlow = new Iidx33BitmapNumber(skin, "fs_num_", 4, 18f, 16f, 17f, langOverride: CurrentLang) { Position = new Vector2(exX + 91f, 993f) };
            sSlow.SetValue(timing.SlowScratch, CurrentLang);
            playerLayer.Add(sSlow);
            AddTex(playerLayer, "bar_slow", exX + 163f, 995f, Math.Max(2f, 100f * timing.SlowScratch / sSum), 12f);

            int kSum = Math.Max(1, timing.FastKeys + timing.SlowKeys);
            var kFast = new Iidx33BitmapNumber(skin, "fs_num_", 4, 18f, 16f, 17f, langOverride: CurrentLang) { Position = new Vector2(exX + 353f, 977f) };
            kFast.SetValue(timing.FastKeys, CurrentLang);
            playerLayer.Add(kFast);
            AddTex(playerLayer, "bar_fast", exX + 425f, 979f, Math.Max(2f, 100f * timing.FastKeys / kSum), 12f);

            var kSlow = new Iidx33BitmapNumber(skin, "fs_num_", 4, 18f, 16f, 17f, langOverride: CurrentLang) { Position = new Vector2(exX + 353f, 993f) };
            kSlow.SetValue(timing.SlowKeys, CurrentLang);
            playerLayer.Add(kSlow);
            AddTex(playerLayer, "bar_slow", exX + 425f, 995f, Math.Max(2f, 100f * timing.SlowKeys / kSum), 12f);
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // FAILED DEAD POINT（原生 150 帧 AFP 时间轴 + 永续侧光/眨眼循环）
    // ═══════════════════════════════════════════════════════════════════════════

    private void RebuildDeadPoint(bool playIntro, bool startImmediately)
    {
        deadPointLayer.Clear();
        deadPointClipPlayer = null;

        var current = score.Value;
        if (Iidx33ScoreHelper.IsPassed(current))
            return;

        float bx = Is2P ? 1131f : 559f;
        var timing = cachedTiming ??= Iidx33ScoreHelper.AnalyzeScore(current, isSp2P: IsSpMode && Is2P);
        string dpClipName = Is2P ? "deadpoint_2p" : "deadpoint_1p";

        if (animData != null && animData.TryGetClip(dpClipName, out var dpClip))
        {
            deadPointClipPlayer = new IidxResultClipPlayer(skin, animData, dpClip, CurrentLang);
            deadPointLayer.Add(deadPointClipPlayer);
            if (!playIntro)
                deadPointClipPlayer.SkipToSettled();
            else if (startImmediately)
                deadPointClipPlayer.Restart(980.0);
        }
        else
        {
            AddTex(deadPointLayer, "dead_bg", bx, 272f, 230f, 90f);
            AddTex(deadPointLayer, "dead_bg_side_glow", bx - 16f, 287f, 52f, 60f, 1f, additive: true);
            AddTex(deadPointLayer, "dead_bg_side_glow", bx + 195f, 287f, 52f, 60f, 1f, additive: true);
            AddTex(deadPointLayer, "dead_icon", bx - 7f, 268f, 60f, 68f);
            AddTex(deadPointLayer, "eye_flash", bx + 15f, 292f, 16f, 4f);
            AddTex(deadPointLayer, "dead_txt", bx + 46f, 287f, 138f, 20f);
            AddTex(deadPointLayer, "dead_txt_notes", bx + 30f, 309f, 60f, 20f);
            AddTex(deadPointLayer, "dead_txt_point", bx + 30f, 327f, 100f, 20f);
        }

        var deadNoteNum = new Iidx33BitmapNumber(skin, "dead_", 4, 18f, 16f, 18f, hideLeadingZeros: true, langOverride: CurrentLang)
        {
            Position = new Vector2(bx + 133f, 311f),
        };
        deadNoteNum.SetValue(timing.DeathNoteIndex, CurrentLang);
        deadPointLayer.Add(deadNoteNum);

        var deadMeasureNum = new Iidx33BitmapNumber(skin, "dead_", 3, 18f, 16f, 18f, hideLeadingZeros: true, langOverride: CurrentLang)
        {
            Position = new Vector2(bx + 133f, 329f),
        };
        deadMeasureNum.SetValue(timing.DeathMeasureIndex, CurrentLang);
        deadPointLayer.Add(deadMeasureNum);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 对侧排名面板（1P 在右 dx=+668，2P 在左 dx=-668）
    // ═══════════════════════════════════════════════════════════════════════════

    private void RebuildRankingPanel(List<IScoreInfo>? precomputedRanked = null, IScoreInfo? precomputedRival = null, bool hasPrecomputedRival = false)
    {
        rankingLayer.Clear();

        var current = score.Value;
        var ranked = precomputedRanked ?? GetRankedScores(current);

        float dx = Is2P ? -668f : 668f;
        float baseX = 688f + dx;

        for (int i = 0; i < 4; i++)
            AddTex(rankingLayer, "tab_shadow", baseX + (i * 136f), 61f, 136f, 28f);

        if (activeTab == "RIVAL")
            BuildRivalTab(baseX, dx, ranked);
        else if (activeTab == "RADAR")
            BuildRadarTab(baseX, dx, ranked);
        else
        {
            var rival = hasPrecomputedRival ? precomputedRival : ResolveBestAndRival(current, ranked).Rival;
            BuildInformationTab(baseX, ranked, rival);
        }

        string[] tabs = { "RIVAL", "SHOP", "RADAR", "INFORMATION" };
        string[] onTex = { "tab_rival_on", "tab_shop_on", "tab_radar_on", "tab_info_on" };
        string[] offTex = { "tab_rival_off", "tab_shop_notsel", "tab_radar_off", "tab_info_off" };

        for (int i = 0; i < 4; i++)
        {
            float tx = baseX + (i * 136f);
            bool isSelected = activeTab == tabs[i];
            bool isDisabled = tabs[i] == "SHOP";

            AddTex(rankingLayer, isDisabled ? offTex[i] : (isSelected ? onTex[i] : offTex[i]), tx, 61f, 136f, 28f);

            if (!isDisabled)
            {
                string tabName = tabs[i];
                rankingLayer.Add(new Iidx33ClickZone(136f, 28f, () =>
                {
                    if (activeTab == tabName)
                        return;

                    activeTab = tabName;
                    RebuildRankingPanel();
                })
                {
                    Position = new Vector2(tx, 61f),
                });
            }
        }
    }

    private void BuildRivalTab(float baseX, float dx, List<IScoreInfo> ranked)
    {
        var current = score.Value;
        int curEx = Iidx33ScoreHelper.GetExScore(current);
        int maxEx = Math.Max(1, Iidx33ScoreHelper.GetMaxEx(current));

        int myRank = Math.Max(1, ranked.FindIndex(s => IsSameScore(s, current)) + 1);
        int prevRank = ResolvePreviousRank(ranked, current, myRank);

        AddTexAffine(rankingLayer, "ef_glow_burst", 670.8f + dx, -202.7f, 1280f, 1252f, 0.517f, 0.052f, -0.052f, 0.517f, 0.70f, additive: true);
        AddTexAffine(rankingLayer, "ef_glow_light_blue", 614.7f + dx, 144.2f, 606f, 236f, 1.14f, 0f, 0f, 0.10f, 1f, additive: true);
        AddTexAffine(rankingLayer, "ef_glow_light_blue2", 585.5f + dx, 49.0f, 214f, 214f, 3.50f, 0f, 0f, 1f, 0.85f, additive: true);
        AddTex(rankingLayer, "tab_rival", baseX - 1f, 60f, 546f, 168f);
        AddTex(rankingLayer, "tx_your_rank", 851f + dx, 122f, 220f, 28f);

        var oldRankNum = new Iidx33BitmapNumber(skin, "yrank_", 4, 46f, 32f, 46f, hideLeadingZeros: true, langOverride: CurrentLang) { Position = new Vector2(720f + dx, 158f) };
        oldRankNum.SetValue(prevRank, CurrentLang);
        rankingLayer.Add(oldRankNum);

        AddTex(rankingLayer, "arrow_rank", 948f + dx, 158f, 24f, 32f);

        var newRankNum = new Iidx33BitmapNumber(skin, "yrank_", 4, 46f, 32f, 46f, hideLeadingZeros: true, langOverride: CurrentLang) { Position = new Vector2(994f + dx, 158f) };
        newRankNum.SetValue(myRank, CurrentLang);
        rankingLayer.Add(newRankNum);

        if (string.Equals(CurrentLang, "J", StringComparison.OrdinalIgnoreCase))
        {
            AddTex(rankingLayer, "your_rank_kurai", 904f + dx, 166f, 38f, 24f);
            AddTex(rankingLayer, "your_rank_kurai", 1178f + dx, 166f, 38f, 24f);
        }

        int maxRows = Math.Min(7, ranked.Count);
        for (int i = 0; i < 7; i++)
        {
            float rowY = 223f + (i * 106f);
            float panelX = 675f + dx;

            if (i >= maxRows)
            {
                AddTex(rankingLayer, "usr_rival_penel", panelX, rowY, 580f, 180f, 0.45f);
                continue;
            }

            var entry = ranked[i];
            bool isSelf = IsSameScore(entry, current);
            int entryEx = Iidx33ScoreHelper.GetExScore(entry);
            int diff = entryEx - curEx;
            float barRatio = Math.Clamp((float)entryEx / maxEx, 0f, 1f);

            AddTex(rankingLayer, "usr_rival_penel", panelX, rowY, 580f, 180f);

            if (isSelf)
                AddTex(rankingLayer, "penel_shop", panelX + 10f, rowY + 26f, 560f, 128f, 0.70f, additive: true);

            AddTex(rankingLayer, $"rank_{i + 1}", panelX + 34f, rowY + 56f, 64f, 30f);

            rankingLayer.Add(new OsuSpriteText
            {
                Text = entry.User?.Username ?? "DJ",
                Position = new Vector2(panelX + 106f, rowY + 61f),
                Font = OsuFont.GetFont(size: 21, weight: FontWeight.Bold),
                Colour = isSelf ? new Color4(255, 244, 150, 255) : Colour4.White,
                MaxWidth = 170f,
            });

            var exNum = new Iidx33BitmapNumber(skin, "rival_score_num", 4, 28f, 20f, 28f, hideLeadingZeros: true, langOverride: CurrentLang)
            {
                Position = new Vector2(panelX + 281f, rowY + 65f),
            };
            exNum.SetValue(entryEx, CurrentLang);
            rankingLayer.Add(exNum);

            if (!isSelf)
            {
                var diffNum = new Iidx33SabunNumber(skin, 18f, 16f, 16f, 4)
                {
                    Position = new Vector2(panelX + 402f, rowY + 70f),
                };
                diffNum.SetSignedValue(diff, CurrentLang);
                rankingLayer.Add(diffNum);
            }

            AddTex(rankingLayer, Iidx33ScoreHelper.GetSmallLampTexture(entry), panelX + 41f, rowY + 99f, 16f, 24f);

            if (barRatio > 0.001f)
            {
                var barClip = new Container
                {
                    Position = new Vector2(panelX + 61f, rowY + 103f),
                    Size = new Vector2(410f * barRatio, 16f),
                    Masking = true,
                };
                AddTex(barClip, "sco_data_max_bar", 0f, 0f, 410f, 16f, tint: isSelf ? new Color4(95, 225, 255, 255) : new Color4(255, 195, 75, 255));
                rankingLayer.Add(barClip);
            }

            AddTex(rankingLayer, "aaa_to_f", panelX + 98f, rowY + 104f, 372f, 14f);
        }
    }

    private void BuildRadarTab(float baseX, float dx, List<IScoreInfo> ranked)
    {
        var current = score.Value;
        var timing = cachedTiming ??= Iidx33ScoreHelper.AnalyzeScore(current, isSp2P: IsSpMode && Is2P);
        string category = radar_categories[activeRadarCategoryIndex];
        var (thisPlay, ratePct, playerRadar, nextRank) = Iidx33ScoreHelper.ComputeNotesRadar(current, timing, category);

        AddTex(rankingLayer, "tab_radar", baseX - 1f, 60f, 546f, 210f);
        AddTex(rankingLayer, radar_type_textures[activeRadarCategoryIndex], 697f + dx, 103f, 526f, 38f, 1f, additive: true);
        AddTex(rankingLayer, "rader_type_change", 947f + dx, 100f, 270f, 32f);

        rankingLayer.Add(new Iidx33ClickZone(526f, 38f, () =>
        {
            activeRadarCategoryIndex = (activeRadarCategoryIndex + 1) % radar_categories.Length;
            RebuildRankingPanel();
        })
        {
            Position = new Vector2(697f + dx, 100f),
        });

        AddTexAffine(rankingLayer, "usr_radarrank_1", 713f + dx, 162f, 180f, 180f, 0.5f, 0f, 0f, 0.5f);

        DrawRadarDecimal(817f + dx, 162f, thisPlay, colored: false);
        DrawRadarSmallDecimal(1016f + dx, 164f, ratePct, 3);
        DrawRadarDecimal(817f + dx, 224f, playerRadar, colored: true);
        AddTexAffine(rankingLayer, "newrecord_ef", 991f + dx, 217f, 60f, 60f, 0.7f, 0f, 0f, 0.7f);

        AddTex(rankingLayer, "radar_nextrank", 1043f + dx, 233f, 84f, 16f);
        DrawRadarSmallDecimal(1129f + dx, 226f, nextRank, 3, dotX: 1176f + dx, dotY: 240f);

        AddTex(rankingLayer, "bn_your_radar_ranking", 683f + dx, 284f, 554f, 28f);

        for (int i = 0; i < 10; i++)
        {
            float rowY = 299f + (i * 44f);
            bool hasEntry = i < ranked.Count;
            AddTex(rankingLayer, hasEntry ? "bn_radar_music_list" : "bn_radar_music_list_nodata", 679f + dx, rowY, 562f, 72f);

            if (hasEntry)
            {
                var entry = ranked[i];
                var (entryVal, _, _, _) = Iidx33ScoreHelper.ComputeNotesRadar(entry, timing, category);

                rankingLayer.Add(new OsuSpriteText
                {
                    Text = $"{i + 1}. {entry.User?.Username ?? "DJ"}",
                    Position = new Vector2(710f + dx, rowY + 25f),
                    Font = OsuFont.GetFont(size: 17, weight: FontWeight.Bold),
                    Colour = IsSameScore(entry, current) ? new Color4(120, 225, 255, 255) : Colour4.White,
                    MaxWidth = 340f,
                });

                rankingLayer.Add(new OsuSpriteText
                {
                    Text = entryVal.ToString("0.00", CultureInfo.InvariantCulture),
                    Position = new Vector2(1208f + dx, rowY + 25f),
                    Origin = Anchor.TopRight,
                    Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                    Colour = new Color4(255, 230, 120, 255),
                });
            }
        }
    }

    private void DrawRadarDecimal(float x, float y, double value, bool colored)
    {
        int scaled = Math.Clamp((int)Math.Round(value * 100.0), 0, 99999);
        int intPart = scaled / 100;
        int fracPart = scaled % 100;
        string suf = colored ? "_color" : string.Empty;

        string intStr = intPart.ToString(CultureInfo.InvariantCulture).PadLeft(3, ' ');
        for (int i = 0; i < 3; i++)
        {
            if (intStr[i] == ' ')
                continue;
            AddTex(rankingLayer, $"radar_rank_num{intStr[i]}{suf}", x + (i * 34f), y, 34f, 24f);
        }

        if (colored)
            AddTex(rankingLayer, "radar_rank_numdot_color", x + 100f, y + 15f, 10f, 10f);

        string fracStr = fracPart.ToString("00", CultureInfo.InvariantCulture);
        AddTex(rankingLayer, $"radar_rank_num{fracStr[0]}{suf}", x + 108f, y, 34f, 24f);
        AddTex(rankingLayer, $"radar_rank_num{fracStr[1]}{suf}", x + 142f, y, 34f, 24f);
    }

    private void DrawRadarSmallDecimal(float x, float y, double value, int intDigits, float? dotX = null, float? dotY = null)
    {
        int scaled = Math.Clamp((int)Math.Round(value * 100.0), 0, 99999);
        int intPart = scaled / 100;
        int fracPart = scaled % 100;

        string intStr = intPart.ToString(CultureInfo.InvariantCulture).PadLeft(intDigits, ' ');
        for (int i = 0; i < intDigits; i++)
        {
            if (intStr[i] == ' ')
                continue;
            AddTex(rankingLayer, $"radar_rank_num{intStr[i]}s", x + (i * 16f), y, 18f, 22f);
        }

        if (dotX.HasValue && dotY.HasValue)
            AddTex(rankingLayer, "radar_dot", dotX.Value, dotY.Value, 10f, 10f);

        string fracStr = fracPart.ToString("00", CultureInfo.InvariantCulture);
        float fracX = x + (intDigits * 16f) + 6f;
        AddTex(rankingLayer, $"radar_rank_num{fracStr[0]}s", fracX, y, 18f, 22f);
        AddTex(rankingLayer, $"radar_rank_num{fracStr[1]}s", fracX + 16f, y, 18f, 22f);
    }

    private void BuildInformationTab(float baseX, List<IScoreInfo> ranked, IScoreInfo? rival)
    {
        var current = score.Value;

        AddTex(rankingLayer, "tab_info", baseX - 1f, 60f, 546f, 240f);
        AddTex(rankingLayer, "rival_waku2", baseX - 1f, 98f, 546f, 214f);
        AddTex(rankingLayer, "tsujigiri_window", baseX - 1f, 313f, 546f, 214f);

        rankingLayer.Add(new OsuSpriteText
        {
            Text = rival?.User?.Username ?? "NO DATA",
            Position = new Vector2(baseX + 24f, 174f),
            Font = OsuFont.GetFont(size: 20, weight: FontWeight.Bold),
            Colour = Colour4.White,
            MaxWidth = 490f,
        });

        rankingLayer.Add(new OsuSpriteText
        {
            Text = rival != null ? Iidx33ScoreHelper.GetExScore(rival).ToString(CultureInfo.InvariantCulture) : "----",
            Position = new Vector2(baseX + 24f, 222f),
            Font = OsuFont.GetFont(size: 20, weight: FontWeight.Bold),
            Colour = new Color4(255, 220, 120, 255),
        });

        rankingLayer.Add(new OsuSpriteText
        {
            Text = rival != null ? rival.Date.LocalDateTime.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture) : "----/--/--",
            Position = new Vector2(baseX + 24f, 272f),
            Font = OsuFont.GetFont(size: 18, weight: FontWeight.SemiBold),
            Colour = new Color4(220, 228, 240, 255),
        });

        int curEx = Iidx33ScoreHelper.GetExScore(current);
        int totalPlayers = ranked.Count;
        int defeated = ranked.Count(s => !IsSameScore(s, current) && Iidx33ScoreHelper.GetExScore(s) < curEx);

        rankingLayer.Add(new OsuSpriteText
        {
            Text = $"{defeated} / {totalPlayers}",
            Position = new Vector2(baseX + 272f, 424f),
            Origin = Anchor.Centre,
            Font = OsuFont.GetFont(size: 28, weight: FontWeight.Bold),
            Colour = new Color4(255, 220, 95, 255),
        });
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 正中底部曲目与 DP 标牌（diff_sp_f80 + musicinfo_dp_f80）
    // ═══════════════════════════════════════════════════════════════════════════

    private void RebuildMusicInfo()
    {
        musicLayer.Clear();
        var current = score.Value;

        musicLayer.Add(new OsuSpriteText
        {
            Text = current.Beatmap?.Metadata.Title ?? "UNKNOWN TITLE",
            Position = new Vector2(960f, 976f),
            Origin = Anchor.Centre,
            Font = OsuFont.GetFont(size: 24, weight: FontWeight.Bold),
            Colour = Colour4.White,
            MaxWidth = 740f,
        });

        musicLayer.Add(new OsuSpriteText
        {
            Text = $"[ {current.Beatmap?.Metadata.Artist ?? "UNKNOWN ARTIST"} ]",
            Position = new Vector2(960f, 1009f),
            Origin = Anchor.Centre,
            Font = OsuFont.GetFont(size: 18, weight: FontWeight.SemiBold),
            Colour = new Color4(228, 234, 244, 255),
            MaxWidth = 660f,
        });

        string diffLabel = Iidx33ScoreHelper.GetDifficultyLabel(current.Beatmap);
        int iidxLv = Iidx33ScoreHelper.GetIidxLevel(current.Beatmap);
        string diffPrefix = diffLabel switch
        {
            "BEGINNER" => "b",
            "NORMAL" => "n",
            "HYPER" => "h",
            "ANOTHER" => "a",
            _ => "l",
        };

        AddTex(musicLayer, "waku_style_diff", 694f, 1031f, 250f, 32f);
        if (AddTex(musicLayer, $"diff_{diffPrefix}{iidxLv:00}", 719f, 1036f, 200f, 22f) == null)
            AddTex(musicLayer, $"diff_{diffLabel.ToLowerInvariant()}", 739f, 1037f, 160f, 20f);

        AddTex(musicLayer, IsSpMode ? "diff_sp" : "diff_dp", 920f, 1030f, 80f, 50f);

        AddTexAffine(musicLayer, "waku_style_diff", 1226f, 1031f, 250f, 32f, -1f, 0f, 0f, 1f);
        AddTex(musicLayer, "notes_bg", 1106f, 1037f, 94f, 20f);

        var notesNum = new Iidx33BitmapNumber(skin, "notes_n0", 4, 22f, 20f, 22f, hideLeadingZeros: true, langOverride: CurrentLang)
        {
            Position = new Vector2(1001f, 1037f),
        };
        notesNum.SetValue(Iidx33ScoreHelper.GetTotalNotes(current), CurrentLang);
        musicLayer.Add(notesNum);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 入场横幅（原生 80~100 帧 60fps AFP 爆发与淡出）
    // ═══════════════════════════════════════════════════════════════════════════

    private void RebuildHeaderBanner(bool playIntro, bool startImmediately)
    {
        headerLayer.Clear();
        headerClipPlayer = null;

        var current = score.Value;
        bool passed = Iidx33ScoreHelper.IsPassed(current);
        bool fc = Iidx33ScoreHelper.IsFullCombo(current);

        string clipName = fc ? "header_fullcombo" : passed ? "header_clear" : "header_failed";

        if (animData != null && animData.TryGetClip(clipName, out var clip))
        {
            headerClipPlayer = new IidxResultClipPlayer(skin, animData, clip, CurrentLang);
            headerLayer.Add(headerClipPlayer);
            if (!playIntro)
                headerClipPlayer.SkipToSettled();
            else if (startImmediately)
                headerClipPlayer.Restart(120.0);
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 排行榜与本地 MY BEST 兜底读取
    // ═══════════════════════════════════════════════════════════════════════════

    private static bool IsSameScore(IScoreInfo? a, IScoreInfo? b)
    {
        if (a == null || b == null)
            return false;

        if (ReferenceEquals(a, b))
            return true;

        if (a.OnlineID > 0 && a.OnlineID == b.OnlineID)
            return true;

        if (a.LegacyOnlineID > 0 && a.LegacyOnlineID == b.LegacyOnlineID)
            return true;

        if (a is ScoreInfo sa && b is ScoreInfo sb)
        {
            if (sa.ID != Guid.Empty && sa.ID == sb.ID)
                return true;

            if (!string.IsNullOrEmpty(sa.Hash) && string.Equals(sa.Hash, sb.Hash, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsAutoplayOrCinemaMod(string? acronym)
        => string.Equals(acronym, "AT", StringComparison.OrdinalIgnoreCase)
           || string.Equals(acronym, "CN", StringComparison.OrdinalIgnoreCase);

    private static bool HasAutoplayOrCinemaMod(IScoreInfo? scoreInfo)
    {
        if (scoreInfo?.Mods == null)
            return false;

        foreach (var m in scoreInfo.Mods)
        {
            if (IsAutoplayOrCinemaMod(m?.Acronym))
                return true;
        }

        return false;
    }

    private static bool HasAutoplayOrCinemaExactMods(osu.Game.Rulesets.Mods.Mod[]? exactMods)
    {
        if (exactMods == null || exactMods.Length == 0)
            return false;

        for (int i = 0; i < exactMods.Length; i++)
        {
            var m = exactMods[i];
            if (m is osu.Game.Rulesets.Mods.ModAutoplay
                || m is osu.Game.Rulesets.Mods.ModCinema
                || IsAutoplayOrCinemaMod(m?.Acronym))
            {
                return true;
            }
        }

        return false;
    }

    private static osu.Game.Rulesets.Mods.Mod[]? StripAutoplayAndCinemaMods(osu.Game.Rulesets.Mods.Mod[]? exactMods)
    {
        if (exactMods == null || exactMods.Length == 0)
            return null;

        var filtered = exactMods
            .Where(m => m != null
                        && m is not osu.Game.Rulesets.Mods.ModAutoplay
                        && m is not osu.Game.Rulesets.Mods.ModCinema
                        && !IsAutoplayOrCinemaMod(m.Acronym))
            .ToArray();

        return filtered.Length > 0 ? filtered : null;
    }

    private static bool IsBotOrAutoplayScore(IScoreInfo? scoreInfo)
    {
        if (scoreInfo == null)
            return false;

        if (HasAutoplayOrCinemaMod(scoreInfo))
            return true;

        string? username = scoreInfo.User?.Username;
        return string.Equals(username, "osu!topus", StringComparison.OrdinalIgnoreCase)
               || string.Equals(username, "Autoplay", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsCriteriaMatchingCurrent(LeaderboardCriteria? criteria, BeatmapInfo beatmapInfo, RulesetInfo rulesetInfo)
    {
        if (criteria?.Beatmap == null || criteria.Ruleset == null)
            return false;

        if (!string.Equals(criteria.Ruleset.ShortName, rulesetInfo.ShortName, StringComparison.Ordinal))
            return false;

        if (criteria.Beatmap.ID == beatmapInfo.ID)
            return true;

        return !string.IsNullOrEmpty(beatmapInfo.Hash)
               && string.Equals(criteria.Beatmap.Hash, beatmapInfo.Hash, StringComparison.Ordinal);
    }

    private bool IsLeaderboardMatchingCurrent(IScoreInfo current)
    {
        var criteria = leaderboardManager?.CurrentCriteria;
        if (criteria?.Beatmap == null || criteria.Ruleset == null || current.Ruleset == null)
            return false;

        if (!string.Equals(criteria.Ruleset.ShortName, current.Ruleset.ShortName, StringComparison.Ordinal))
            return false;

        if (current.Beatmap is BeatmapInfo bi)
        {
            if (criteria.Beatmap.ID == bi.ID)
                return true;

            return !string.IsNullOrEmpty(bi.Hash)
                   && string.Equals(criteria.Beatmap.Hash, bi.Hash, StringComparison.Ordinal);
        }

        return current.Beatmap != null
               && current.Beatmap.OnlineID > 0
               && criteria.Beatmap.OnlineID == current.Beatmap.OnlineID;
    }

    private static string GetScoreKey(IScoreInfo? s)
    {
        if (s == null)
            return "null";

        if (s.OnlineID > 0)
            return $"O:{s.OnlineID}";

        if (s.LegacyOnlineID > 0)
            return $"L:{s.LegacyOnlineID}";

        if (s is ScoreInfo si)
        {
            if (si.ID != Guid.Empty)
                return $"G:{si.ID:N}";

            if (!string.IsNullOrEmpty(si.Hash))
                return $"H:{si.Hash}";
        }

        return $"U:{s.User?.Username ?? string.Empty}:{s.TotalScore}:{s.Date.UtcTicks}";
    }

    private static string ComputeRankingSignature(IScoreInfo current, List<IScoreInfo> ranked, IScoreInfo? best, IScoreInfo? rival)
    {
        var sb = new StringBuilder();
        sb.Append("B=")
          .Append(best == null
              ? "NONE"
              : $"{GetScoreKey(best)}:{Iidx33ScoreHelper.GetExScore(best)}:{Iidx33ScoreHelper.GetLampRank(best)}:{Iidx33ScoreHelper.GetMissCount(best)}")
          .Append("|R=")
          .Append(rival == null
              ? "NONE"
              : $"{GetScoreKey(rival)}:{Iidx33ScoreHelper.GetExScore(rival)}")
          .Append("|N=").Append(ranked.Count)
          .Append("|I=").Append(ranked.FindIndex(s => IsSameScore(s, current)))
          .Append('|');

        int cap = Math.Min(10, ranked.Count);
        for (int i = 0; i < cap; i++)
        {
            var entry = ranked[i];
            sb.Append(GetScoreKey(entry)).Append(':')
              .Append(entry.User?.Username ?? string.Empty).Append(':')
              .Append(Iidx33ScoreHelper.GetExScore(entry)).Append(':')
              .Append(Iidx33ScoreHelper.GetLampRank(entry)).Append('|');
        }

        return sb.ToString();
    }

    private List<ScoreInfo> GetLocalRealmScores(IScoreInfo current)
    {
        var result = new List<ScoreInfo>();
        if (realm == null || current.Beatmap is not BeatmapInfo bi || current.Ruleset == null)
            return result;

        string rulesetShortName = current.Ruleset.ShortName;
        if (string.IsNullOrEmpty(rulesetShortName))
            return result;

        try
        {
            realm.Run(r =>
            {
                var liveBeatmap = r.Find<BeatmapInfo>(bi.ID);
                if (liveBeatmap != null)
                {
                    foreach (var s in liveBeatmap.Scores.AsEnumerable())
                    {
                        if (!s.DeletePending && s.Ruleset != null && string.Equals(s.Ruleset.ShortName, rulesetShortName, StringComparison.Ordinal))
                            result.Add(s.Detach());
                    }
                }
                else if (!string.IsNullOrEmpty(bi.Hash))
                {
                    // 单层持久化属性查询，Realm 原生支持；找回同 Hash 谱面下全部本地成绩
                    var matchingBeatmaps = r.All<BeatmapInfo>().Where(b => b.Hash == bi.Hash).ToList();
                    foreach (var b in matchingBeatmaps)
                    {
                        foreach (var s in b.Scores.AsEnumerable())
                        {
                            if (!s.DeletePending && s.Ruleset != null && string.Equals(s.Ruleset.ShortName, rulesetShortName, StringComparison.Ordinal))
                                result.Add(s.Detach());
                        }
                    }
                }
            });
        }
        catch
        {
            // 忽略 Realm 读取异常
        }

        return result;
    }

    private List<IScoreInfo> GetRankedScores(IScoreInfo current)
    {
        var list = new List<IScoreInfo>();
        bool hasCurrent = false;

        void addOrKeepCurrent(IScoreInfo? candidate)
        {
            if (candidate == null)
                return;

            if (IsSameScore(candidate, current))
            {
                if (!hasCurrent)
                {
                    list.Add(current);
                    hasCurrent = true;
                }

                return;
            }

            if (!list.Any(existing => IsSameScore(existing, candidate)))
                list.Add(candidate);
        }

        int leaderboardCount = 0;
        if (IsLeaderboardMatchingCurrent(current) && leaderboardManager?.Scores.Value is { FailState: null } lbScores)
        {
            foreach (var s in lbScores.AllScores)
            {
                if (s == null)
                    continue;

                leaderboardCount++;
                addOrKeepCurrent(s);
            }
        }

        // 在线榜失败、尚未就绪或过滤返回 0 条（如 Mod 过滤/Autoplay/未登录）时，无缝回落本地 Realm 全部有效成绩
        if (leaderboardCount == 0)
        {
            foreach (var s in GetLocalRealmScores(current))
                addOrKeepCurrent(s);
        }

        if (!hasCurrent)
            list.Add(current);

        return list.OrderByDescending(Iidx33ScoreHelper.GetExScore)
                   .ThenByDescending(s => s.TotalScore)
                   .ToList();
    }

    private static int ResolvePreviousRank(List<IScoreInfo> ranked, IScoreInfo current, int currentRank)
    {
        int prevEx = 0;
        bool hasPrev = false;
        string? currentUsername = current.User?.Username;

        if (!string.IsNullOrWhiteSpace(currentUsername))
        {
            foreach (var s in ranked)
            {
                if (IsSameScore(s, current))
                    continue;

                if (string.Equals(s.User?.Username, currentUsername, StringComparison.OrdinalIgnoreCase))
                {
                    int ex = Iidx33ScoreHelper.GetExScore(s);
                    if (!hasPrev || ex > prevEx)
                    {
                        prevEx = ex;
                        hasPrev = true;
                    }
                }
            }
        }

        if (!hasPrev)
            return currentRank;

        int rank = 1;
        foreach (var s in ranked)
        {
            if (IsSameScore(s, current))
                continue;

            if (Iidx33ScoreHelper.GetExScore(s) > prevEx)
                rank++;
        }

        return rank;
    }

    private (IScoreInfo? Best, IScoreInfo? Rival) ResolveBestAndRival(IScoreInfo current, List<IScoreInfo>? precomputedRanked = null)
    {
        var ranked = precomputedRanked ?? GetRankedScores(current);

        // 左侧 MY BEST：固定代表本机/当前玩家的历史个人最佳（排除 current 本身与机器人/Autoplay）
        var bestCandidates = new List<IScoreInfo>();

        void addBestCandidate(IScoreInfo? candidate)
        {
            if (candidate == null || IsSameScore(candidate, current) || IsBotOrAutoplayScore(candidate))
                return;

            if (!bestCandidates.Any(existing => IsSameScore(existing, candidate)))
                bestCandidates.Add(candidate);
        }

        foreach (var localScore in GetLocalRealmScores(current))
            addBestCandidate(localScore);

        if (IsLeaderboardMatchingCurrent(current) && leaderboardManager?.Scores.Value is { FailState: null, UserScore: not null } lbScores)
            addBestCandidate(lbScores.UserScore);

        string? currentUsername = current.User?.Username;
        if (bestCandidates.Count == 0 && !IsBotOrAutoplayScore(current) && !string.IsNullOrWhiteSpace(currentUsername))
        {
            foreach (var entry in ranked)
            {
                if (string.Equals(entry.User?.Username, currentUsername, StringComparison.OrdinalIgnoreCase))
                    addBestCandidate(entry);
            }
        }

        IScoreInfo? best = bestCandidates
            .OrderByDescending(Iidx33ScoreHelper.GetExScore)
            .ThenByDescending(s => s.TotalScore)
            .FirstOrDefault();

        // 第 5 行 Rival Player：优先取榜单中紧邻 current 上一位的非自身成绩；若 current 已是第 1 名，取紧随其后的最高分非自身成绩
        int myIdx = ranked.FindIndex(s => IsSameScore(s, current));
        IScoreInfo? rival = null;

        if (myIdx > 0)
        {
            for (int i = myIdx - 1; i >= 0; i--)
            {
                if (!IsSameScore(ranked[i], current))
                {
                    rival = ranked[i];
                    break;
                }
            }
        }

        if (rival == null)
            rival = ranked.FirstOrDefault(s => !IsSameScore(s, current));

        return (best, rival);
    }
}
