// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Audio;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Graphics.Video;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Framework.Threading;
using osu.Framework.Timing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Online.API;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

/// <summary>
/// 1:1 beatmania IIDX 33rd Sparkle Shower 选歌主界面独立脚本（由 BeatmaniaIidxSkin.csx 在 Edge 宿主动态加载）。
/// 100% 采用 IIDX 33 原生 PNG 贴图构建：黑底白波点 + 橄榄青绿斜块 + 明黄底斜带 + 33rd 主角立绘 +
/// 顶部 Premium Free TIME LIMIT / EXTRA STAGE / 青柠倒计时环 + 五只 33rd 果汁杯 + 无黑盒实心六维雷达 +
/// 原版 SCORE DATA / RIVAL SCORE DATA + 黑金表头 / 蓝金属文件夹条 / 歌曲列表 / CLEAR VISUALIZATION +
/// 1P 原版 sousa 硬件底栏与 10-key 原版按键。顶栏按原生 1920×1080（y=0）全画面对齐。
/// </summary>
public partial class SongSelectBeatmaniaIidx : CompositeDrawable, ISerialisableDrawable, IKeyBindingHandler<GlobalAction>
{
    public bool UsesFixedAnchor { get; set; } = true;

    private const float design_width = 1920f;
    private const float design_height = 1080f;
    private const string global_dlbg_overlay_tag = "iidx-dlbg";
    private const double curtain_reveal_timeout_ms = 8000.0;

    // 右栏 14 行歌曲/文件夹列表（紧贴黑金表头 y=214 铺满至底栏 y=952）
    private const int visible_rows = 14;
    private const int cursor_anchor_row = 6;
    private const float list_x = 1178f;
    private const float list_y = 214f;
    private const float row_width = 650f;
    private const float row_height = 52.5f;

    private static readonly HashSet<string> time_placeholders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "time0_g", "time1_g", "time2_g", "time3_g", "time4_g",
        "time5_g", "time6_g", "time7_g", "time8_g", "time9_g",
        "stage_extra",
    };

    // time 片段的瓣片追光轨在二进制里排在文字轨之后（=叠在文字上方），实机文字才是顶层，此处强制回正
    private static readonly HashSet<string> time_front_textures = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "33_txt_timeremain",
    };

    private static readonly HashSet<string> decide_text_placeholders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "decide_mu_title", "decide_mu_artist", "decide_mu_genre",
    };

    private static readonly HashSet<string> playstyle_text_placeholders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "txt_playstyle_dp", "txt_playstyle_sp",
    };

    private static readonly HashSet<string> name_music_e_placeholders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "t_txt_e", "t_txt_e_yellow",
    };

    private static readonly HashSet<string> radar_unfold_hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "icon_hell",
        "dot_notes", "dot_peak", "dot_scratch", "dot_sof_lan", "dot_charge", "dot_chord", "dot_all",
        "nradar_notes", "nradar_peak", "nradar_scratch", "nradar_sof_lan", "nradar_charge", "nradar_chord",
    };

    private static readonly Dictionary<string, string> radar_song_overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["nradar_waku01_pl"] = "nradar_waku01",
        ["nradar_waku02_pl"] = "nradar_waku02",
        ["nradar_name_pl"] = "nradar_name",
    };

    private static readonly Regex manual_keys_token_regex = new Regex(@"(?:^|\s)keys?\s*(?:<=|>=|!=|[=<>:])\s*\S+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex bracket_level_regex = new Regex(@"\[\s*(?:[★☆*]|Lv\.?\s*)?(\d{1,3})\s*\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // 5 只 33rd 果汁杯中心坐标（精确对齐 select_anim.bin X 步距 130 与 SCORE DATA 上方留白）
    private static readonly float[] diff_cup_center_x = { 242f, 372f, 502f, 632f, 762f };
    private const float diff_cup_center_y = 540f;
    private static readonly string[] diff_slot_codes = { "b", "n", "h", "a", "l" };
    private static readonly string[] diff_slot_names = { "beginner", "normal", "hyper", "another", "leggendaria" };
    private static readonly Color4[] diff_slot_colours =
    {
        new Color4(98, 240, 118, 255),
        new Color4(72, 198, 255, 255),
        new Color4(255, 206, 62, 255),
        new Color4(255, 86, 102, 255),
        new Color4(226, 112, 255, 255),
    };

    private readonly IScriptedSkin skin;

    [Resolved(canBeNull: true)]
    private ISongSelectThemeHost? themeHost { get; set; }

    [Resolved(canBeNull: true)]
    private ISongSelectHierarchyHost? hierarchyHost { get; set; }

    [Resolved(canBeNull: true)]
    private GameHost? gameHost { get; set; }

    private bool isHierarchyMode => hierarchyHost != null && themeHost == null;

    // Hierarchy (BMS) 模式状态快照与本地曲绘安全加载缓存
    private static readonly string[] hierarchy_root_tab_keys = { "tables", "commands", "folders", "backbeat", "search" };
    private IReadOnlyList<EzSongSelectHierarchyNode> hNodes = Array.Empty<EzSongSelectHierarchyNode>();
    private int hSelectedIndex = -1;
    private EzSongSelectHierarchyNode? hSelectedNode;
    private EzSongSelectHierarchyChartDetail? hSelectedDetail;
    private readonly EzSongSelectHierarchySiblingDifficulty?[] cupSlotSiblings = new EzSongSelectHierarchySiblingDifficulty?[5];
    private EzSongSelectHierarchySiblingDifficulty[] currentSetSiblings = Array.Empty<EzSongSelectHierarchySiblingDifficulty>();
    private string? lastHierarchyNodeId;
    private string? lastHierarchyArtPopupPath;
    private IResourceStore<TextureUpload>? localFileTextureLoader;
    private readonly Dictionary<string, Texture?> hierarchyArtCache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> hierarchyArtOrder = new Queue<string>();
    private OsuSpriteText[]? hierarchyBreadcrumbTexts;
    private OsuSpriteText? hierarchySortModeLabel;
    private OsuSpriteText? hierarchyModeHintText;

    [Resolved(canBeNull: true)]
    private IEzScreenTransitionOverlayHost? transitionOverlayHost { get; set; }

    [Resolved(canBeNull: true)]
    private SkinEditor? skinEditor { get; set; }

    [Resolved(canBeNull: true)]
    private Ez2ConfigManager? ezConfig { get; set; }

    [Resolved]
    private IBindable<WorkingBeatmap> workingBeatmap { get; set; } = null!;

    [Resolved]
    private IBindable<RulesetInfo> ruleset { get; set; } = null!;

    [Resolved]
    private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

    [Resolved(canBeNull: true)]
    private Bindable<IReadOnlyList<Mod>>? selectedMods { get; set; }

    [Resolved]
    private BeatmapManager beatmaps { get; set; } = null!;

    [Resolved]
    private EzAnalysisCache ezAnalysisCache { get; set; } = null!;

    [Resolved]
    private LeaderboardManager leaderboardManager { get; set; } = null!;

    [Resolved]
    private IAPIProvider api { get; set; } = null!;

    [Resolved(canBeNull: true)]
    private AudioManager? audioManager { get; set; }

    [Resolved(canBeNull: true)]
    private IRenderer? renderer { get; set; }

    private IDisposable? takeoverLease;
    private IBindable<bool>? enabledConfig;
    private IBindable<SoloSongSelectSource>? soloSongSelectSource;
    private IBindable<string>? languageConfig;
    private IBindable<string>? previewsDirConfig;
    private IBindable<WorkingBeatmap>? beatmapBound;
    private IBindable<RulesetInfo>? rulesetBound;
    private IBindable<IReadOnlyList<Mod>>? modsBound;
    private IBindable<LeaderboardScores?>? leaderboardBound;
    private IBindable<EzAnalysisResult>? analysisBound;
    private CancellationTokenSource? analysisCts;
    private ScheduledDelegate? previewDebounce;
    private bool hasUserMovedCursor;
    private bool pendingFolderExpandPreview;
    private Guid lastPreviewSongSetId = Guid.Empty;
    private string? lastPreviewAudioKey;
    private readonly Dictionary<string, PreviewManifestEntry> previewByTrackId = new Dictionary<string, PreviewManifestEntry>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PreviewManifestEntry> previewByTitle = new Dictionary<string, PreviewManifestEntry>(StringComparer.OrdinalIgnoreCase);
    private bool previewManifestLoaded;

    private readonly struct PreviewManifestEntry
    {
        public readonly string TrackId;
        public readonly bool IsValid;
        public readonly string FilePath;

        public PreviewManifestEntry(string trackId, bool isValid, string filePath)
        {
            TrackId = trackId;
            IsValid = isValid;
            FilePath = filePath;
        }
    }

    private string activeLang = "a";
    private bool isThemeActive;
    private bool isClosingToMainMenu;
    private bool exitScreenRequestedDuringClose;
    private Vector2 lastDrawSize = new Vector2(-1, -1);

    // 列表与焦点状态（100% 源自 themeHost.GetCarouselItems() 的可见快照）
    private IReadOnlyList<CarouselItem> rawItems = Array.Empty<CarouselItem>();
    private IReadOnlyList<CarouselItem> items = Array.Empty<CarouselItem>();
    private readonly Dictionary<Guid, List<BeatmapInfo>> filteredSetBeatmaps = new Dictionary<Guid, List<BeatmapInfo>>();
    private readonly Dictionary<Guid, BeatmapInfo> filteredSetDefaultPick = new Dictionary<Guid, BeatmapInfo>();
    private int focusedIndex = -1;
    private object? focusedModel;
    private bool isFolderFocused;
    private BeatmapInfo? currentDisplayBeatmap;
    private BeatmapInfo[] currentSetDifficulties = Array.Empty<BeatmapInfo>();
    private readonly BeatmapInfo?[] cupSlotBeatmaps = new BeatmapInfo?[5];
    private int currentSetDiffIndex = -1;
    private int selectedCupSlot = -1;
    private int selectedCupColorIndex = -1;
    private bool isDialCupMode;
    private Guid lastDialBeatmapSetId = Guid.Empty;
    private Container fixedCupsContainer = null!;
    private Container dialCupViewport = null!;
    private Container dialCupTrack = null!;
    private readonly List<Iidx33DiffCupSlot> dialCups = new List<Iidx33DiffCupSlot>(16);
    private OsuSpriteText dialLeftHint = null!;
    private OsuSpriteText dialRightHint = null!;
    private Guid lastJacketPopupBeatmapId = Guid.Empty;
    private Guid lastLeaderboardBeatmapId = Guid.Empty;
    private int lastRulesetOnlineId = -1;

    // 固定对象池：消除切曲/计数更新时的 Clear() + new Drawable 分配尖峰
    private int lastMusicNumberCount = -1;
    private readonly Sprite[] musicNumberDigitSprites = new Sprite[4];
    private int lastBpmDisplayed = -1;
    private readonly Sprite[] bpmDigitSprites = new Sprite[4];
    private int lastTimerGreenValue = -1;
    private readonly Sprite[] timerGreenDigitSprites = new Sprite[5];
    private string? lastExDigitsText;
    private string? lastMissDigitsText;
    private readonly SpDigitSlot[] exDigitSlots = new SpDigitSlot[8];
    private readonly SpDigitSlot[] missDigitSlots = new SpDigitSlot[8];
    private readonly Sprite[] clearVizSegments = new Sprite[8];
    private readonly IidxSelectClipPlayer?[] diffBurstPlayers = new IidxSelectClipPlayer?[5];

    private struct SpDigitSlot
    {
        public Sprite Sprite;
        public OsuSpriteText FallbackText;
    }

    // 原生 AFP 二进制时间轴（select/select_anim.bin，驱动透明原生 PNG，彻底消除不透明黑底）与核心系统音效
    private IidxSelectAnimData? selectAnimData;
    private Iidx33DlbgTransition? dlbgTransition;
    private IidxGlobalDlbgCurtain? activeExitCurtain;
    private long handledArrivalSequence;
    private bool awaitingGlobalCurtainReveal;
    private double curtainWaitElapsedMs;
    private bool transitionInitialDataPopulated;
    private int warmupFramesAfterPopulated;
    private bool curtainPrewarmPrimed;
    private bool immediateThumbsEnabled;
    private bool pendingTransitionItemsRefresh;
    private bool pendingTransitionScoresRefresh;
    private bool transitionScoreWarmupComplete = true;
    private int transitionScoreWarmupGeneration;
    private bool initialChartRadarReady;
    private bool initialLeaderboardReady;
    private bool gpuPreuploadStarted;
    private IidxTextureGpuPreuploader textureGpuPreuploader = null!;
    private readonly Dictionary<string, Texture?> animTexCache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture?> selectTexCache = new Dictionary<string, Texture?>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Prefix, int Digit), Texture?> listLevelDigitTextureCache = new Dictionary<(string Prefix, int Digit), Texture?>();
    private readonly Dictionary<string, ISample?> sfxCache = new Dictionary<string, ISample?>(StringComparer.OrdinalIgnoreCase);
    private string[] decidePrewarmTextures = Array.Empty<string>();
    private int decidePrewarmCursor;
    private double songSelectIdleMs;

    // 动画与 Premium Free 10:00 冻结显示状态
    private int lastPfDisplayedSeconds = -1;
    private bool sortMenuOpen;
    private bool infoOverlayOpen;
    private bool searchBarVisible;
    private string lastPlayStyleSignature = string.Empty;
    private bool playStyleInitialized;
    private BeatmapLeaderboardScope leaderboardScope = BeatmapLeaderboardScope.Local;
    private double wheelAccumulator;

    // 主画布与分区容器（供入场演出编排）
    private Container rootContent = null!;
    private Container canvas = null!;
    private Container rightColumnContainer = null!;
    private Container footerBarContainer = null!;
    private Container fxOverlayLayer = null!;
    private Container diffBurstLayer = null!;
    private Container? bgVideoSlot;
    private Video? bgVideo;
    private IidxSelectClipPlayer? bgFrameLayer3Player;
    private IidxSelectClipPlayer? bgFrameLayer2Player;
    private IidxSelectClipPlayer? frameCharaPlayer;
    private IidxSelectClipPlayer? qproPlayer;
    private IidxSelectClipPlayer? topFrameLayer1Player;
    private IidxSelectClipPlayer? topNameMusicPlayer;
    private IidxSelectClipPlayer? topNameMusicE1Player;
    private IidxSelectClipPlayer? topNameMusicE2Player;
    private IidxSelectClipPlayer? topTimePlayer;
    private IidxSelectClipPlayer? topPlayerIdleClip;
    private IidxSelectClipPlayer? topPlayerChangeClip;
    private IidxSelectClipPlayer? cursorSlideClipPlayer;
    private IidxSelectClipPlayer? cursorEmphasizerClip;
    private IidxSelectClipPlayer? cursorArrowsClip;
    private IidxSelectClipPlayer? musicChangeFxClip;
    private IidxSelectClipPlayer? sortOpenClipPlayer;
    private IidxSelectClipPlayer? sortCloseClipPlayer;
    private IidxSelectClipPlayer? subMusicInfoClipPlayer;
    private Sprite? sortStaticBottomSprite;

    // 顶部栏（对齐原生 1920×1080，y=0）
    private readonly Sprite[] pfTimerDigits = new Sprite[4];
    private Sprite pfQuitTextSprite = null!;
    private Sprite playstyleSprite = null!;
    private Sprite? playstyleOverlaySprite;
    private Sprite stageLabelSprite = null!;
    private Container timerDigitsContainer = null!;
    private Sprite? timerSplashSprite;

    // 左区双态容器 + 歌曲数胶囊 + 5 只果汁杯 + 底部原版窗口容器（曲绘气泡移至右栏选中行正上方）
    private Container songBrowsingLayer = null!;
    private Container folderFocusedLayer = null!;
    private Container lowerWindowsContainer = null!;
    private Container jacketPopupContainer = null!;
    private Iidx33SafeBeatmapThumb focusedJacketThumb = null!;
    private Sprite folderTitleBannerSprite = null!;
    private Sprite folderLogoBannerSprite = null!;
    private OsuSpriteText genreShadowText = null!;
    private OsuSpriteText genreText = null!;
    private OsuSpriteText titleShadowText = null!;
    private OsuSpriteText titleText = null!;
    private OsuSpriteText artistShadowText = null!;
    private OsuSpriteText artistMapperText = null!;
    private Sprite musicNumberBgSprite = null!;
    private Container musicNumberDigitsContainer = null!;
    private readonly Iidx33DiffCupSlot[] diffCups = new Iidx33DiffCupSlot[5];
    private OsuSpriteText activeDiffStripShadow = null!;
    private OsuSpriteText activeDiffStripText = null!;

    // 中上无黑盒六维雷达
    private Iidx33NotesRadarCard radarCard = null!;

    // 中下原版 SCORE DATA & RIVAL SCORE DATA 街机信息窗（0 自绘矩形底框！）
    private Sprite scoreDjLevelSprite = null!;
    private Container scoreExDigitsContainer = null!;
    private Container scoreMissDigitsContainer = null!;
    private OsuSpriteText scoreExtraMetaText = null!;
    private Container scoreGaugeFillClip = null!;
    private Sprite scoreGaugeFillSprite = null!;
    private Container bpmDigitsContainer = null!;
    private OsuSpriteText chartStatsShadowText = null!;
    private OsuSpriteText chartStatsText = null!;
    private readonly Iidx33RivalRow[] rivalRows = new Iidx33RivalRow[6];
    private OsuSpriteText rivalEmptyHintText = null!;

    // 右栏原版黑金表头（category_frame1_roc）
    private Sprite categoryHeaderFrameSprite = null!;
    private Sprite breadcrumbActivePosSprite = null!;
    private Sprite categoryInfoBannerSprite = null!;
    private Sprite sortValueSprite = null!;
    private OsuSpriteText sortDirArrowText = null!;
    private readonly Iidx33CategoryButton[] categoryButtons = new Iidx33CategoryButton[5];
    private Container inlineSearchOverlay = null!;
    private Iidx33SearchTextBox searchBox = null!;
    private bool suppressSearchCallback;

    // 右栏 14 行列表 + 居中选中条 + CLEAR VISUALIZATION + 青柠滚动条
    private readonly Iidx33SongRow[] listRows = new Iidx33SongRow[visible_rows];
    private Sprite listCursorGlow = null!;
    private Sprite listCursorBase = null!;
    private Container listCursorSlideMask = null!;
    private Iidx33FocusedRowOverlay focusedRowOverlay = null!;
    private Container clearVizBarContainer = null!;
    private Sprite scrollThumbLight = null!;

    // 排序小窗与完整详情排行榜浮层（全部采用原生贴图，0 自绘方框按钮）
    private Container sortMenuContainer = null!;
    private readonly Iidx33SortOptionRow[] sortOptionRows = new Iidx33SortOptionRow[7];
    private Container infoOverlayContainer = null!;
    private FillFlowContainer infoScoreListFlow = null!;
    private OsuSpriteText infoHeaderTitleText = null!;
    private OsuSpriteText infoHeaderSubText = null!;
    private OsuSpriteText infoScopeButtonText = null!;

    // 底部 1P 原版 sousa 硬件栏
    private OsuSpriteText sousaEffectValueText = null!;
    private Sprite sousaSelectSprite = null!;
    private Sprite sousaSortSprite = null!;
    private Sprite sousaDecideSprite = null!;
    private Sprite sousaOptionChangeSprite = null!;
    private Sprite sousaDiffChangeSprite = null!;
    private Sprite sousaSpinArrowSprite = null!;
    private readonly Iidx33TenkeySpriteButton[] tenkeyButtons = new Iidx33TenkeySpriteButton[4];

    // 右栏 5 个原版分类图标（严格映射 osu!lazer 真实 GroupMode）
    private static readonly (string Key, GroupMode Group)[] category_specs =
    {
        ("custom", GroupMode.Collections),
        ("notesradar", GroupMode.RankAchieved),
        ("version", GroupMode.None),
        ("level", GroupMode.Difficulty),
        ("musicname", GroupMode.Title),
    };

    // 原生テンキー2 循环为 10 项（デフォルト/曲名/レベル/クリアレート/フルコンボレート/BPM/譜面難易度/クリアランプ/スコアレート/ミスカウント），
    // 宿主仅支持其中曲名/レベル(星级)/BPM 三项，按官方顺序前置；其余为宿主真实支持的 Ez 扩展（无原生贴图，以文本行呈现）
    private static readonly (SortMode Mode, string? TexKey, string FallbackLabel)[] sort_specs =
    {
        (SortMode.Title, "sort_musicname.png", "TITLE"),
        (SortMode.Difficulty, "sort_music_lv.png", "LEVEL"),
        (SortMode.BPM, "sort_bpm.png", "BPM"),
        (SortMode.Artist, null, "ARTIST"),
        (SortMode.DateAdded, null, "DATE ADDED"),
        (SortMode.Length, null, "LENGTH"),
        (SortMode.PP, null, "PP"),
    };

    public SongSelectBeatmaniaIidx(IScriptedSkin skin)
    {
        this.skin = skin;
        RelativeSizeAxes = Axes.Both;
    }

    [BackgroundDependencyLoader]
    private void load()
    {
        preloadCoreAnimations();
        preloadCommonDigitTextures();
        dlbgTransition = new Iidx33DlbgTransition(this);

        InternalChild = rootContent = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            Alpha = 0f,
            Children = new Drawable[]
            {
                // 全屏 100% 不透明纯黑 Letterbox 底板，彻底屏蔽底层谱面 BG 透出
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black,
                },
                canvas = new Container
                {
                    Size = new Vector2(design_width, design_height),
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    Masking = true,
                    Children = new Drawable[]
                    {
                        buildSparkleStageBackdrop(),
                        buildLeftStage(),
                        buildRadarCard(),
                        buildLowerArcadeWindows(),
                        rightColumnContainer = buildRightColumn(),
                        buildTopHeader(),
                        footerBarContainer = buildFooterBar(),
                        buildSortPopup(),
                        buildInfoRankingOverlay(),
                        fxOverlayLayer = new Container
                        {
                            Position = Vector2.Zero,
                            Size = new Vector2(design_width, design_height),
                        },
                        textureGpuPreuploader = new IidxTextureGpuPreuploader
                        {
                            Position = Vector2.Zero,
                            Size = new Vector2(1f),
                            Alpha = 0f,
                        },
                        // 顶部 2px 纯黑压边封口，吞掉 y=0 处 1px 采样/混合白边，不挡 y>=2 顶栏内容
                        new Box
                        {
                            Position = new Vector2(-1f, -1f),
                            Size = new Vector2(design_width + 2f, 2f),
                            Colour = Color4.Black,
                        },
                    },
                },
                dlbgTransition,
            },
        };
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();

        enabledConfig = skin.GetConfig<string, bool>("iidx/songselect/enabled");
        languageConfig = skin.GetConfig<string, string>("iidx/songselect/language");
        previewsDirConfig = skin.GetConfig<string, string>("iidx/bgm/previews_dir");

        if (previewsDirConfig != null)
            previewsDirConfig.BindValueChanged(e => loadPreviewManifest(e.NewValue), true);

        if (languageConfig != null)
        {
            languageConfig.BindValueChanged(e =>
            {
                activeLang = normalizeLang(e.NewValue);
                refreshLocalizedTextures();
            }, true);
        }
        else
        {
            activeLang = "a";
        }

        soloSongSelectSource = ezConfig?.GetBindable<SoloSongSelectSource>(Ez2Setting.SoloSongSelectSource).GetBoundCopy();
        if (soloSongSelectSource != null)
            soloSongSelectSource.BindValueChanged(_ => updateTakeoverLifecycle(), true);

        if (enabledConfig != null)
            enabledConfig.BindValueChanged(_ => updateTakeoverLifecycle(), true);
        else
            updateTakeoverLifecycle();

        if (themeHost != null)
        {
            themeHost.ItemsChanged += onHostItemsChanged;
            themeHost.LocalScoresInvalidated += onLocalScoresInvalidated;
            themeHost.ScreenActiveChanged += onHostScreenActiveChanged;
            themeHost.Arrived += onHostArrived;
        }

        if (hierarchyHost != null)
        {
            hierarchyHost.NodesChanged += onHierarchyNodesChanged;
            hierarchyHost.SelectionChanged += onHierarchySelectionChanged;
            hierarchyHost.DetailChanged += onHierarchyDetailChanged;
            hierarchyHost.ScreenActiveChanged += onHostScreenActiveChanged;
            hierarchyHost.Arrived += onHostArrived;
        }

        beatmapBound = workingBeatmap.GetBoundCopy();
        beatmapBound.BindValueChanged(_ => onBeatmapOrRulesetChanged(), true);

        rulesetBound = ruleset.GetBoundCopy();
        rulesetBound.BindValueChanged(_ =>
        {
            onBeatmapOrRulesetChanged();
            refreshPlayerSummary();
        }, true);

        modsBound = mods.GetBoundCopy();
        modsBound.BindValueChanged(_ =>
        {
            refreshActiveModsUi();
            refreshCurrentChartMetrics();
        }, true);

        leaderboardBound = leaderboardManager.Scores.GetBoundCopy();
        leaderboardBound.BindValueChanged(_ => Schedule(() =>
        {
            if (IsDisposed)
                return;

            refreshRivalWindowRows();
            initialLeaderboardReady = true;
            if (infoOverlayOpen)
                rebuildInfoScoreList();
        }));

        updatePfTimeLimitDigits(600);

        Schedule(() =>
        {
            if (IsDisposed)
                return;

            if (isHierarchyMode)
            {
                refreshFromHierarchyHost();
                syncHierarchyHeaderAndIndicators();
            }
            else
            {
                refreshFromHostItems();
            }

            refreshPlayerSummary();
            refreshLocalizedTextures();
        });
    }

    protected override void Update()
    {
        base.Update();

        if (!isThemeActive)
            return;

        if (bgVideo != null)
        {
            if (bgVideo.IsFaulted)
                unmountBackgroundVideo();
            else if (bgVideo.FramesProcessed > 0 && bgVideo.Alpha < 1f)
                bgVideo.Alpha = 1f;
        }

        if (DrawSize != lastDrawSize && DrawSize.X > 1 && DrawSize.Y > 1)
        {
            lastDrawSize = DrawSize;
            float scale = MathF.Min(DrawSize.X / design_width, DrawSize.Y / design_height);
            canvas.Scale = new Vector2(scale);
            canvas.Position = new Vector2(
                MathF.Floor((DrawSize.X - design_width * scale) * 0.5f),
                MathF.Floor((DrawSize.Y - design_height * scale) * 0.5f));
        }

        double dt = Math.Clamp(Clock.ElapsedFrameTime, 0, 50);

        if (isClosingToMainMenu)
        {
            bool closed = activeExitCurtain != null
                ? activeExitCurtain.HasReachedCloseLoop
                : (dlbgTransition == null || dlbgTransition.HasReachedCloseLoop);
            if (closed && !exitScreenRequestedDuringClose)
            {
                exitScreenRequestedDuringClose = true;
                unmountBackgroundVideo();
                if (isHierarchyMode)
                    hierarchyHost?.ExitScreen(dlbgClosedByCaller: true);
                else
                    themeHost?.ExitScreen(dlbgClosedByCaller: true);
            }
            return;
        }

        if (awaitingGlobalCurtainReveal)
        {
            if (transitionOverlayHost?.HasActiveOverlay != true || transitionOverlayHost.ActiveOverlayTag != global_dlbg_overlay_tag)
            {
                awaitingGlobalCurtainReveal = false;
                setImmediateThumbLoading(false);
                curtainPrewarmPrimed = false;
                gpuPreuploadStarted = false;
                canvas.Alpha = 1f;
                playSongSelectEntrance();
            }
            else
            {
                tickCurtainWarmupAndCheckReveal(dt, useGlobalCurtain: true);
                return;
            }
        }

        if (dlbgTransition?.IsRunning == true)
        {
            if (dlbgTransition.IsClosing)
            {
                if (dlbgTransition.IsFinished)
                    finishDlbgTransition();
            }
            else if (dlbgTransition.HasReachedCloseLoop)
            {
                tickCurtainWarmupAndCheckReveal(dt, useGlobalCurtain: false);
            }
            return;
        }

        // Time Freeze：顶部 TIME LIMIT 固定锁定 10:00 不递减
        if (lastPfDisplayedSeconds != 600)
            updatePfTimeLimitDigits(600);

        // 转盘旋转箭头与青柠光环（左侧大立绘已改由原生 frame_chara_02 AFP 时间轴驱动）
        sousaSpinArrowSprite.Rotation = (float)((Clock.CurrentTime * 0.045) % 360.0);
        if (timerSplashSprite != null)
            timerSplashSprite.Rotation = (float)((Clock.CurrentTime * 0.012) % 360.0);

        if (isDialCupMode)
        {
            int count = isHierarchyMode
                ? Math.Min(currentSetSiblings.Length, dialCups.Count)
                : Math.Min(currentSetDifficulties.Length, dialCups.Count);
            for (int i = 0; i < count; i++)
                dialCups[i].TickSelectionRing(dt);
        }
        else
        {
            for (int i = 0; i < diffCups.Length; i++)
                diffCups[i].TickSelectionRing(dt);
        }

        // 选歌稳态 1.5s 后按每帧 2 张的节奏渐进预热 music_decide_1p 贴图，避免按 Enter 进图瞬间同步解码 44 张大图造成严重卡顿
        songSelectIdleMs += dt;
        if (songSelectIdleMs >= 1500.0)
            prewarmDecideTextures();

        // 当透明 AFP 选曲滑入播完时无缝交回静态 listr（0 黑底）
        if (cursorSlideClipPlayer != null && cursorSlideClipPlayer.IsPlaying)
        {
            if (cursorSlideClipPlayer.IsFinished)
            {
                cursorSlideClipPlayer.Alpha = 0f;
                int listCount = isHierarchyMode ? hNodes.Count : items.Count;
                listCursorBase.Alpha = listCount > 0 ? 1f : 0.25f;
            }
        }
    }

    #region Takeover & Lifecycle

    private void updateTakeoverLifecycle()
    {
        bool hasHost = themeHost != null || hierarchyHost != null;
        bool hostActive = isHierarchyMode
            ? (hierarchyHost?.IsScreenActive ?? false)
            : (themeHost?.IsScreenActive ?? false);

        bool sourceAllowsScript = soloSongSelectSource == null || soloSongSelectSource.Value == SoloSongSelectSource.Script;
        bool wantActive = hasHost
                          && skinEditor == null
                          && (enabledConfig?.Value ?? true)
                          && sourceAllowsScript
                          && hostActive;

        if (wantActive == isThemeActive)
        {
            if (wantActive && !isClosingToMainMenu)
                tryStartDlbgTransitionForLatestArrival();
            else if (!wantActive && bgVideo != null)
                unmountBackgroundVideo();
            return;
        }

        isThemeActive = wantActive;

        if (wantActive)
        {
            isClosingToMainMenu = false;
            exitScreenRequestedDuringClose = false;
            activeExitCurtain = null;

            if (isHierarchyMode)
            {
                takeoverLease ??= hierarchyHost!.BeginThemeTakeover();
                hierarchyHost!.SetPlayerLoaderTransitionProvider(createHierarchyDecideTransition);
            }
            else
            {
                takeoverLease ??= themeHost!.BeginThemeTakeover();
                themeHost!.SetPlayerLoaderTransitionProvider(createDecideTransition);
            }

            mountBackgroundVideo();
            rootContent.Alpha = 1f;
            hasUserMovedCursor = false;
            cancelPendingPreviewDebounce();
            updatePfTimeLimitDigits(600);
            bool transitionStarted = tryStartDlbgTransitionForLatestArrival();
            if (isHierarchyMode)
            {
                refreshFromHierarchyHost();
                syncHierarchyHeaderAndIndicators();
            }
            else
            {
                refreshFromHostItems();
                refreshPlayerSummary();
                syncSearchAndSortIndicators();
            }

            if (!transitionStarted)
            {
                dlbgTransition?.Stop();
                awaitingGlobalCurtainReveal = false;
                curtainPrewarmPrimed = false;
                setImmediateThumbLoading(false);
                canvas.Alpha = 1f;
                playSongSelectEntrance();
            }
        }
        else if (isClosingToMainMenu)
        {
            playStyleInitialized = false;
            unmountBackgroundVideo();
            hasUserMovedCursor = false;
            pendingFolderExpandPreview = false;
            cancelPendingPreviewDebounce();
            themeHost?.CancelThemeSongPreview(clearCompletedState: true);
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: true);
        }
        else
        {
            playStyleInitialized = false;
            unmountBackgroundVideo();
            long latestSeq = isHierarchyMode
                ? (hierarchyHost?.LastArrival.Sequence ?? 0)
                : (themeHost?.LastArrival.Sequence ?? 0);
            handledArrivalSequence = Math.Max(handledArrivalSequence, latestSeq);
            transitionScoreWarmupGeneration++;
            transitionScoreWarmupComplete = true;
            awaitingGlobalCurtainReveal = false;
            curtainPrewarmPrimed = false;
            activeExitCurtain = null;
            setImmediateThumbLoading(false);
            dlbgTransition?.Stop();
            canvas.Alpha = 1f;
            rootContent.Alpha = 0f;
            hasUserMovedCursor = false;
            pendingFolderExpandPreview = false;
            cancelPendingPreviewDebounce();
            themeHost?.CancelThemeSongPreview(clearCompletedState: true);
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: true);
            themeHost?.SetPlayerLoaderTransitionProvider(null);
            hierarchyHost?.SetPlayerLoaderTransitionProvider(null);
            takeoverLease?.Dispose();
            takeoverLease = null;
        }
    }

    private bool tryStartDlbgTransitionForLatestArrival()
    {
        if (themeHost == null && hierarchyHost == null)
            return false;

        EzSongSelectArrival arrival = isHierarchyMode
            ? hierarchyHost!.LastArrival
            : themeHost!.LastArrival;
        if (arrival.Sequence <= handledArrivalSequence
            || (arrival.Reason != EzSongSelectArrivalReason.MainMenu && arrival.Reason != EzSongSelectArrivalReason.Results))
            return false;

        bool mainMenuClosedByCaller = arrival.Reason == EzSongSelectArrivalReason.MainMenu && arrival.DlbgClosedByCaller;
        bool hasActiveGlobalCurtain = transitionOverlayHost?.HasActiveOverlay == true
                                      && transitionOverlayHost.ActiveOverlayTag == global_dlbg_overlay_tag;

        if (arrival.Reason == EzSongSelectArrivalReason.MainMenu && hasActiveGlobalCurtain)
        {
            handledArrivalSequence = arrival.Sequence;
            dlbgTransition?.Stop();
            awaitingGlobalCurtainReveal = true;
            curtainWaitElapsedMs = 0.0;
            warmupFramesAfterPopulated = 0;
            transitionInitialDataPopulated = false;
            pendingTransitionItemsRefresh = false;
            pendingTransitionScoresRefresh = false;
            initialChartRadarReady = false;
            initialLeaderboardReady = false;
            gpuPreuploadStarted = false;
            textureGpuPreuploader?.Reset();
            curtainPrewarmPrimed = true;
            canvas.Alpha = 1f;
            setImmediateThumbLoading(true);
            primeSongSelectEntrancePaused();
            startCurtainGpuPreupload();
            startTransitionScoreWarmup();
            return true;
        }

        if (mainMenuClosedByCaller && transitionOverlayHost != null)
        {
            // 全局幕布已不在场（被外部释放/清幕）：严禁回退调用 RestartFromCloseLoop() 播放第二次 open_in！
            handledArrivalSequence = arrival.Sequence;
            dlbgTransition?.Stop();
            awaitingGlobalCurtainReveal = false;
            curtainPrewarmPrimed = false;
            initialChartRadarReady = true;
            initialLeaderboardReady = true;
            gpuPreuploadStarted = false;
            setImmediateThumbLoading(false);
            canvas.Alpha = 1f;
            if (isHierarchyMode)
            {
                refreshFromHierarchyHost();
                syncHierarchyHeaderAndIndicators();
            }
            else
            {
                refreshFromHostItems();
                refreshPlayerSummary();
                syncSearchAndSortIndicators();
            }
            playSongSelectEntrance();
            return true;
        }

        if (dlbgTransition?.IsAvailable != true)
            return false;

        handledArrivalSequence = arrival.Sequence;
        awaitingGlobalCurtainReveal = false;
        curtainWaitElapsedMs = 0.0;
        warmupFramesAfterPopulated = 0;
        transitionInitialDataPopulated = false;
        pendingTransitionItemsRefresh = false;
        pendingTransitionScoresRefresh = false;
        initialChartRadarReady = false;
        initialLeaderboardReady = false;
        gpuPreuploadStarted = false;
        textureGpuPreuploader?.Reset();
        curtainPrewarmPrimed = false;
        canvas.Alpha = 0f;
        if (!mainMenuClosedByCaller)
        {
            playSfx("shutter");
            if (arrival.Reason == EzSongSelectArrivalReason.Results)
                playSfx("mresult_efx");
        }
        startTransitionScoreWarmup();
        if (mainMenuClosedByCaller)
            dlbgTransition.RestartFromCloseLoop();
        else
            dlbgTransition.Restart();
        return true;
    }

    private void setImmediateThumbLoading(bool immediate)
    {
        if (immediateThumbsEnabled == immediate)
            return;

        immediateThumbsEnabled = immediate;
        for (int i = 0; i < listRows.Length; i++)
            listRows[i].SetImmediateThumbLoad(immediate);
        focusedRowOverlay.SetImmediateThumbLoad(immediate);
        focusedJacketThumb.BypassLoadDelay = immediate;
    }

    private bool areVisibleThumbsReady()
    {
        if (isHierarchyMode)
            return true;

        for (int i = 0; i < listRows.Length; i++)
        {
            if (!listRows[i].IsThumbReady)
                return false;
        }

        if (!focusedRowOverlay.IsThumbReady)
            return false;

        var currentBeatmap = currentDisplayBeatmap ?? (workingBeatmap.IsDefault ? null : workingBeatmap.Value.BeatmapInfo);
        if (currentBeatmap != null && !isFolderFocused && !focusedJacketThumb.IsContentReady)
            return false;

        return true;
    }

    private void startCurtainGpuPreupload()
    {
        if (gpuPreuploadStarted || textureGpuPreuploader == null)
            return;

        gpuPreuploadStarted = true;
        var unique = new HashSet<Texture>();

        foreach (Texture? tex in animTexCache.Values)
        {
            if (tex is { Available: true })
                unique.Add(tex);
        }

        foreach (Texture? tex in selectTexCache.Values)
        {
            if (tex is { Available: true })
                unique.Add(tex);
        }

        textureGpuPreuploader.StartUpload(unique.ToArray());
    }

    private void primeSongSelectEntrancePaused()
    {
        bgFrameLayer3Player?.PrimePausedAtStart();
        bgFrameLayer2Player?.PrimePausedAtStart();
        frameCharaPlayer?.PrimePausedAtStart();
        qproPlayer?.PrimePausedAtStart();
        topFrameLayer1Player?.PrimePausedAtStart();
        topNameMusicPlayer?.PrimePausedAtStart();
        topNameMusicE1Player?.PrimePausedAtStart();
        topNameMusicE2Player?.PrimePausedAtStart();
        hideAllPlayStyleClips();
        playStyleInitialized = false;
        resolvePlayStyleLayerTextures(out _, out _, out Texture? baseTex, out Texture? overlayTex);
        applyPlayStyleFallbackSprites(baseTex, overlayTex);
        topPlayerIdleClip?.SetTrackLayerTextures("txt_playstyle_sp", baseTex, overlayTex);
        topPlayerChangeClip?.SetTrackLayerTextures("txt_playstyle_dp", baseTex, overlayTex);
        topPlayerIdleClip?.PrimePausedAtStart();
        topTimePlayer?.PrimePausedAtStart();
        cursorEmphasizerClip?.PrimePausedAtStart();
        cursorArrowsClip?.PrimePausedAtStart();
        if (cursorSlideClipPlayer != null)
        {
            cursorSlideClipPlayer.PrimePausedAtStart();
            cursorSlideClipPlayer.Alpha = 0f;
        }
        radarCard?.PrimeEntranceClipsPaused();
    }

    private void tickCurtainWarmupAndCheckReveal(double dt, bool useGlobalCurtain)
    {
        canvas.Alpha = 1f;
        setImmediateThumbLoading(true);
        if (!curtainPrewarmPrimed)
        {
            primeSongSelectEntrancePaused();
            curtainPrewarmPrimed = true;
        }

        if (!gpuPreuploadStarted)
            startCurtainGpuPreupload();

        if (pendingTransitionItemsRefresh || pendingTransitionScoresRefresh)
            refreshPendingTransitionData();

        bool carouselReady = isHierarchyMode || themeHost?.CarouselItemsPresented == true;
        if (!transitionInitialDataPopulated
            && carouselReady
            && transitionScoreWarmupComplete
            && !pendingTransitionItemsRefresh
            && !pendingTransitionScoresRefresh)
        {
            if (isHierarchyMode)
            {
                refreshFromHierarchyHost();
                syncHierarchyHeaderAndIndicators();
                initialChartRadarReady = true;
                initialLeaderboardReady = true;
            }
            else
            {
                refreshFromHostItems();
                refreshPlayerSummary();
                syncSearchAndSortIndicators();

                BeatmapInfo? initialBeatmap = currentDisplayBeatmap ?? (workingBeatmap.IsDefault ? null : workingBeatmap.Value.BeatmapInfo);
                if (initialBeatmap != null && !isFolderFocused)
                {
                    updateFocusedJacketPopup(initialBeatmap);
                    if (ezAnalysisCache != null)
                        requestChartRadarAnalysis(initialBeatmap, immediate: true);
                    else
                        initialChartRadarReady = true;

                    if (leaderboardManager == null)
                        initialLeaderboardReady = true;
                }
                else
                {
                    initialChartRadarReady = true;
                    initialLeaderboardReady = true;
                }
            }

            transitionInitialDataPopulated = true;
            warmupFramesAfterPopulated = 0;
        }

        curtainWaitElapsedMs += dt;

        bool preuploadReady = textureGpuPreuploader == null || textureGpuPreuploader.IsComplete;
        bool scoreReady = transitionScoreWarmupComplete;
        bool initialDataReady = transitionInitialDataPopulated
                                && !pendingTransitionItemsRefresh
                                && !pendingTransitionScoresRefresh;
        bool radarClipsLoaded = radarCard?.AreEntranceClipsLoaded ?? true;
        bool thumbsReady = areVisibleThumbsReady();
        bool chartRadarReady = initialChartRadarReady || ezAnalysisCache == null || curtainWaitElapsedMs >= 1800.0;
        bool leaderboardReady = initialLeaderboardReady || leaderboardManager == null || curtainWaitElapsedMs >= 900.0;
        bool bgVideoReady = bgVideo == null || bgVideo.IsFaulted || bgVideo.FramesProcessed > 0 || curtainWaitElapsedMs >= 900.0;

        bool allReady = preuploadReady
                        && carouselReady
                        && scoreReady
                        && initialDataReady
                        && radarClipsLoaded
                        && thumbsReady
                        && chartRadarReady
                        && leaderboardReady
                        && bgVideoReady;

        if (allReady)
            warmupFramesAfterPopulated++;
        else
            warmupFramesAfterPopulated = 0;

        bool gateSatisfied = allReady && warmupFramesAfterPopulated >= 3;

        if (!gateSatisfied && curtainWaitElapsedMs < curtain_reveal_timeout_ms)
            return;

        if (!useGlobalCurtain && dlbgTransition?.IsReadyToClose != true)
            return;

        setImmediateThumbLoading(false);
        curtainPrewarmPrimed = false;
        gpuPreuploadStarted = false;
        songSelectIdleMs = 0.0;
        playSongSelectEntrance();
        if (useGlobalCurtain)
        {
            awaitingGlobalCurtainReveal = false;
            transitionOverlayHost?.RequestOpenOverlay(global_dlbg_overlay_tag);
        }
        else
        {
            dlbgTransition?.Close();
        }
    }

    private void startTransitionScoreWarmup()
    {
        if (themeHost == null)
        {
            transitionScoreWarmupComplete = true;
            return;
        }

        int generation = ++transitionScoreWarmupGeneration;
        transitionScoreWarmupComplete = false;
        ISongSelectThemeHost host = themeHost;
        _ = Task.Run(() => host.GetPlayerSummary())
                .ContinueWith(_ => Schedule(() =>
                {
                    if (!IsDisposed && generation == transitionScoreWarmupGeneration)
                        transitionScoreWarmupComplete = true;
                }));
    }

    private void prewarmDecideTextures()
    {
        int end = Math.Min(decidePrewarmCursor + 2, decidePrewarmTextures.Length);
        while (decidePrewarmCursor < end)
            resolveAnimTex(decidePrewarmTextures[decidePrewarmCursor++]);
    }

    private void finishDlbgTransition()
    {
        dlbgTransition?.Stop();
        canvas.Alpha = 1f;
    }

    private bool deferRefreshDuringTransition =>
        dlbgTransition?.IsRunning == true
        && !dlbgTransition.HasReachedCloseLoop
        && !dlbgTransition.IsClosing;

    private bool refreshingTransitionData;

    private void refreshPendingTransitionData()
    {
        bool itemsRefresh = pendingTransitionItemsRefresh;
        bool scoresRefresh = pendingTransitionScoresRefresh;
        pendingTransitionItemsRefresh = false;
        pendingTransitionScoresRefresh = false;
        refreshingTransitionData = true;
        try
        {
            if (itemsRefresh)
                refreshFromHostItems();
            if (scoresRefresh)
            {
                refreshPlayerSummary();
                if (!itemsRefresh)
                {
                    refreshVisibleRows();
                    refreshCurrentChartMetrics();
                    rebuildClearVisualizationBar();
                }
            }
        }
        finally
        {
            refreshingTransitionData = false;
        }

        // 到达刷新收口：宿主侧排序/搜索可能已被外部恢复，指示器与本体对齐
        syncSearchAndSortIndicators();
    }

    private void playSongSelectEntrance()
    {
        bgFrameLayer3Player?.ResumeFromPause();
        bgFrameLayer3Player?.Restart(0.0);
        bgFrameLayer2Player?.ResumeFromPause();
        bgFrameLayer2Player?.Restart(0.0);
        qproPlayer?.ResumeFromPause();
        qproPlayer?.Restart(120.0);
        topFrameLayer1Player?.ResumeFromPause();
        topFrameLayer1Player?.Restart(0.0);
        topNameMusicPlayer?.ResumeFromPause();
        topNameMusicPlayer?.Restart(60.0);
        topNameMusicE1Player?.ResumeFromPause();
        topNameMusicE1Player?.Restart(393.3);
        topNameMusicE2Player?.ResumeFromPause();
        topNameMusicE2Player?.Restart(393.3);
        topTimePlayer?.ResumeFromPause();
        topTimePlayer?.Restart(0.0);
        resolvePlayStyleLayerTextures(out string baseKey, out string textKey, out Texture? baseTex, out Texture? overlayTex);
        lastPlayStyleSignature = $"{baseKey}:{textKey}";
        playStyleInitialized = true;
        applyPlayStyleFallbackSprites(baseTex, overlayTex);
        topPlayerIdleClip?.SetTrackLayerTextures("txt_playstyle_sp", baseTex, overlayTex);
        topPlayerChangeClip?.SetTrackLayerTextures("txt_playstyle_dp", baseTex, overlayTex);
        activatePlayStyleClip(topPlayerIdleClip, startDelayMs: 80.0);
        cursorEmphasizerClip?.ResumeFromPause();
        cursorEmphasizerClip?.Restart(0.0);
        cursorArrowsClip?.ResumeFromPause();
        cursorArrowsClip?.Restart(0.0);
        cursorSlideClipPlayer?.ResumeFromPause();
        radarCard.PlayEntranceAnimation();

        // 主立绘重启原生 frame_chara_02 时间轴；右栏列表从右滑入、底栏从下升起、5 只果汁杯交错弹出
        frameCharaPlayer?.ResumeFromPause();
        frameCharaPlayer?.Restart(0.0);

        rightColumnContainer.FinishTransforms();
        rightColumnContainer.MoveToX(180f).FadeTo(0f)
                            .MoveToX(0f, 440, Easing.OutQuint)
                            .FadeIn(320, Easing.OutQuint);

        footerBarContainer.FinishTransforms();
        footerBarContainer.MoveToY(1080f)
                          .MoveToY(952f, 380, Easing.OutQuint);

        for (int i = 0; i < diffCups.Length; i++)
        {
            var cup = diffCups[i];
            cup.FinishTransforms();
            cup.MoveToY(diff_cup_center_y + 42f)
               .Delay(80 + i * 45)
               .MoveToY(diff_cup_center_y, 340, Easing.OutBack);
        }

        triggerCursorSlideAnimation();
    }

    private ISongSelectPlayerLoaderTransition? createDecideTransition(BeatmapInfo beatmap)
    {
        if (!isThemeActive)
            return null;

        return new Iidx33MusicDecideOverlay(this, beatmap, ruleset.Value, mods.Value);
    }

    private ISongSelectPlayerLoaderTransition? createHierarchyDecideTransition(EzSongSelectHierarchyNode node)
    {
        if (!isThemeActive)
            return null;

        return new Iidx33MusicDecideOverlay(this, node);
    }

    protected override void Dispose(bool isDisposing)
    {
        cancelPendingPreviewDebounce();

        if (isDisposing)
        {
            themeHost?.CancelThemeSongPreview(clearCompletedState: true);
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: true);
        }

        bgVideo = null;

        if (themeHost != null)
        {
            themeHost.ItemsChanged -= onHostItemsChanged;
            themeHost.LocalScoresInvalidated -= onLocalScoresInvalidated;
            themeHost.ScreenActiveChanged -= onHostScreenActiveChanged;
            themeHost.Arrived -= onHostArrived;
            themeHost.SetPlayerLoaderTransitionProvider(null);
        }

        if (hierarchyHost != null)
        {
            hierarchyHost.NodesChanged -= onHierarchyNodesChanged;
            hierarchyHost.SelectionChanged -= onHierarchySelectionChanged;
            hierarchyHost.DetailChanged -= onHierarchyDetailChanged;
            hierarchyHost.ScreenActiveChanged -= onHostScreenActiveChanged;
            hierarchyHost.Arrived -= onHostArrived;
            hierarchyHost.SetPlayerLoaderTransitionProvider(null);
        }

        foreach (var tex in hierarchyArtCache.Values)
            tex?.Dispose();
        hierarchyArtCache.Clear();
        hierarchyArtOrder.Clear();
        localFileTextureLoader?.Dispose();
        localFileTextureLoader = null;

        dlbgTransition?.Stop();
        takeoverLease?.Dispose();
        takeoverLease = null;
        isThemeActive = false;

        soloSongSelectSource?.UnbindAll();
        soloSongSelectSource = null;

        analysisBound?.UnbindAll();
        analysisBound = null;
        analysisCts?.Cancel();
        analysisCts?.Dispose();
        analysisCts = null;

        base.Dispose(isDisposing);
    }

    #endregion

    #region A. Authentic 33rd Stage Backdrop (100% Native PNGs, Zero Self-Drawn Boxes)

    private Container buildSparkleStageBackdrop()
    {
        var backdrop = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(design_width, design_height),
            Children = new Drawable[]
            {
                // 1. IIDX 33 原生不透明黄→青绿→亮青渐变底图 (33frame_bg_01.png, alpha=255；外层 rootContent 已有纯黑 Letterbox，无需重复黑 Box)
                new Sprite
                {
                    Position = Vector2.Zero,
                    Size = new Vector2(design_width, design_height),
                    FillMode = FillMode.Stretch,
                    Texture = getSelectTex("frame/33frame_bg_01.png"),
                },
                // 1.5 原版循环背景视频槽位（music_sel_bg.mp4，缺失或首帧未就绪时静默透明，保留底层渐变底图）
                bgVideoSlot = new Container
                {
                    Position = Vector2.Zero,
                    Size = new Vector2(design_width, design_height),
                },
            },
        };

        // 2. 原生 frame_layer3 白色半调波点渐变动画（仅 33_dot_grade.png）；缺失时静态回退
        bgFrameLayer3Player = createClipPlayer("frame_layer3", offsetY: 0f);
        if (bgFrameLayer3Player != null)
        {
            bgFrameLayer3Player.Alpha = 0.88f;
            backdrop.Add(bgFrameLayer3Player);
        }
        else
        {
            backdrop.Add(new Sprite
            {
                Position = new Vector2(-1f, 408f),
                Size = new Vector2(1922f, 674f),
                Texture = getSelectTex("frame/33_dot_grade.png"),
                Alpha = 0.88f,
            });
        }

        // 3. 33rd Sparkle Shower 原生 AFP 完整 2520f 大框体 + 水果六边形循环动画（frame_layer2，32 轨静止层入 FBO 缓存、11 轨无跳变循环）
        bgFrameLayer2Player = createClipPlayer("frame_layer2", offsetY: 0f, cacheStaticInLoop: true);
        if (bgFrameLayer2Player != null)
        {
            backdrop.Add(bgFrameLayer2Player);
        }
        else
        {
            backdrop.AddRange(new Drawable[]
            {
                new Sprite
                {
                    Position = new Vector2(382f, 20f),
                    Size = new Vector2(1538f, 788f),
                    Texture = getSelectTex("frame/33frame_parts_03.png"),
                    Alpha = 0.84f,
                },
                new Sprite
                {
                    Position = new Vector2(-118f, 44f),
                    Size = new Vector2(2038f, 948f),
                    Texture = getSelectTex("frame/33frame_parts_04.png"),
                },
                new Sprite
                {
                    Position = new Vector2(-92f, 48f),
                    Size = new Vector2(2012f, 1082f),
                    Texture = getSelectTex("frame/33frame_parts_02.png"),
                },
                new Sprite
                {
                    Position = new Vector2(-40f, 434f),
                    Size = new Vector2(1690f, 558f),
                    Texture = getSelectTex("frame/33frame_parts_05.png"),
                    Alpha = 0.92f,
                },
                new Sprite
                {
                    Position = new Vector2(560f, 838f),
                    Size = new Vector2(994f, 102f),
                    Texture = getSelectTex("frame/33frame_parts_06.png"),
                    Alpha = 0.90f,
                },
                new Sprite
                {
                    Position = new Vector2(60f, 332f),
                    Size = new Vector2(1484f, 608f),
                    Texture = getSelectTex("frame/33frame_parts_07.png"),
                    Alpha = 0.86f,
                },
                new Sprite
                {
                    Position = new Vector2(0f, 440f),
                    Size = new Vector2(1392f, 480f),
                    Texture = getSelectTex("frame/33frame_parts_08.png"),
                    Alpha = 0.86f,
                },
                new Sprite
                {
                    Position = new Vector2(40f, 324f),
                    Size = new Vector2(1546f, 636f),
                    Texture = getSelectTex("frame/33frame_parts_10.png"),
                    Alpha = 0.84f,
                },
                new Sprite
                {
                    Position = new Vector2(1596f, 734f),
                    Size = new Vector2(184f, 22f),
                    Texture = getSelectTex("frame/33_frame_txt_04.png"),
                },
            });
        }

        // 4. 左侧 33rd Sparkle Shower 原生大立绘（frame_chara_02 AFP 时间轴驱动，offsetY=0f 对齐原生 f90 落点 (0,78,546,869)）
        frameCharaPlayer = createClipPlayer("frame_chara_02", offsetY: 0f);
        if (frameCharaPlayer != null)
        {
            backdrop.Add(frameCharaPlayer);
        }
        else
        {
            var frameCharaTex = getSelectTex("chara/frame_chara_02.png");
            if (frameCharaTex != null)
            {
                backdrop.Add(new Sprite
                {
                    Position = new Vector2(0f, 78f),
                    Size = new Vector2(546f, 869f),
                    FillMode = FillMode.Fit,
                    Texture = frameCharaTex,
                });
            }
        }

        // 5. 中央原版 Q 版角色（qpro_music_1player AFP 时间轴驱动 usr_qpro / qpro_usr，精确对齐实机截图）
        qproPlayer = createClipPlayer("qpro_music_1player", offsetY: 0f);
        if (qproPlayer != null)
        {
            backdrop.Add(qproPlayer);
        }
        else
        {
            var qproTex = getSelectTex("chara/qpro_usr.png") ?? getSelectTex("frame/usr_qpro.png");
            if (qproTex != null)
            {
                backdrop.Add(new Sprite
                {
                    Position = new Vector2(812f, 371f),
                    Size = new Vector2(385f, 350f),
                    FillMode = FillMode.Fit,
                    Texture = qproTex,
                });
            }
        }

        // 6. 5 档果汁杯切换特效层（置于背景与左区信息之间）
        backdrop.Add(diffBurstLayer = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(design_width, design_height),
        });

        return backdrop;
    }

    private string? resolveSelectBackgroundVideoPath()
    {
        string? transitionDir = skin.GetConfig<string, string>("iidx/songselect/transition_directory")?.Value;
        if (string.IsNullOrWhiteSpace(transitionDir))
            return null;

        string? skinRoot = Path.GetDirectoryName(transitionDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(skinRoot))
            return null;

        string selectCandidate = Path.Combine(skinRoot, "select", "frame", "music_sel_bg.mp4");
        if (File.Exists(selectCandidate))
            return selectCandidate;

        string mainMenuCandidate = Path.Combine(skinRoot, "mainmenu", "native", "basic_frame_ifs", "music_sel_bg.mp4");
        if (File.Exists(mainMenuCandidate))
            return mainMenuCandidate;

        return null;
    }

    private void mountBackgroundVideo()
    {
        if (bgVideo != null || bgVideoSlot == null || IsDisposed)
            return;

        string? path = resolveSelectBackgroundVideoPath();
        if (string.IsNullOrEmpty(path))
            return;

        FileStream? stream = null;
        Video? video = null;
        try
        {
            stream = File.OpenRead(path);
            video = new Video(stream, startAtCurrentTime: true)
            {
                RelativeSizeAxes = Axes.Both,
                FillMode = FillMode.Stretch,
                Loop = true,
                Clock = new FramedClock(new StopwatchClock(true)),
                Alpha = 0f,
            };
            bgVideoSlot.Add(video);
            bgVideo = video;
        }
        catch
        {
            bgVideo = null;
            bgVideoSlot.Clear(disposeChildren: true);
            video?.Dispose();
            stream?.Dispose();
        }
    }

    private void unmountBackgroundVideo()
    {
        bgVideo = null;
        bgVideoSlot?.Clear(disposeChildren: true);
    }

    #endregion

    #region B. Top Bar (y=0 Native 1920x1080: TIME LIMIT + VEFX+EFFECT + EXTRA STAGE + Lime Timer)

    private Container buildTopHeader()
    {
        var header = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(design_width, 232f),
        };

        // 1. 顶部亮绿黄斜边底条 + 动态斜杠星形（原生 frame_layer1 AFP，对齐 y=0）
        topFrameLayer1Player = createClipPlayer("frame_layer1", offsetY: 0f);
        if (topFrameLayer1Player != null)
        {
            header.Add(topFrameLayer1Player);
        }
        else
        {
            header.Add(new Sprite
            {
                Position = new Vector2(0f, 0f),
                Size = new Vector2(1684f, 104f),
                Texture = getSelectTex("frame/33frame_parts_01.png"),
            });
        }

        // 2. 顶部中央 Premium Free 时间条 pf_waku.png (1922x36) + VEFX+EFFECT 退出热区
        header.Add(new Sprite
        {
            Position = new Vector2(-1f, 0f),
            Size = new Vector2(1922f, 36f),
            Texture = getSelectTex("pf/pf_waku.png"),
        });

        header.Add(new Iidx33Hotspot(handleBackAction)
        {
            Position = new Vector2(1054f, 2f),
            Size = new Vector2(302f, 32f),
            Child = pfQuitTextSprite = new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                FillMode = FillMode.Fit,
                Texture = getLocalizedPfTex("pf_text.png"),
            },
        });

        // 3. 左上 MUSIC SELECT 字标 + 独立 280f 周期旋转双 E 动画（name_music 驱动主字标 + x_txt_e 周期转 E）
        topNameMusicPlayer = createClipPlayer("name_music", offsetY: 0f, hiddenTextures: name_music_e_placeholders);
        if (topNameMusicPlayer != null)
        {
            header.Add(topNameMusicPlayer);
            topNameMusicE1Player = createClipPlayer("x_txt_e", offsetX: 231f, offsetY: 33f);
            topNameMusicE2Player = createClipPlayer("x_txt_e", offsetX: 286f, offsetY: 33f);
            if (topNameMusicE1Player != null)
                header.Add(topNameMusicE1Player);
            if (topNameMusicE2Player != null)
                header.Add(topNameMusicE2Player);
        }
        else
        {
            header.Add(new Container
            {
                Position = new Vector2(44f, 38f),
                Size = new Vector2(332f, 40f),
                Children = new Drawable[]
                {
                    new Sprite
                    {
                        Position = Vector2.Zero,
                        Size = new Vector2(332f, 40f),
                        Texture = getSelectTex("frame/t_music_sel.png"),
                    },
                    new Sprite
                    {
                        Position = new Vector2(183f, 0f),
                        Size = new Vector2(40f, 40f),
                        Texture = getSelectTex("frame/t_txt_e_yellow.png"),
                    },
                    new Sprite
                    {
                        Position = new Vector2(236f, 0f),
                        Size = new Vector2(40f, 40f),
                        Texture = getSelectTex("frame/t_txt_e_yellow.png"),
                    },
                },
            });
        }

        // 4. PLAY STYLE 徽标：仅保留 2 个严格互斥的原生剪辑播放器（player_idle 入场 + player_change 全键数切换 360° 旋转与爆发特效），运行期动态替换徽标贴图；自绘贴图仅在所有 clip 均为空时回退，落点对齐原生 (394,37)
        topPlayerIdleClip = createClipPlayer("player_idle", offsetY: 0f, overlayTrackTexName: "txt_playstyle_sp");
        if (topPlayerIdleClip != null)
            header.Add(topPlayerIdleClip);

        header.Add(playstyleSprite = new Sprite
        {
            Position = new Vector2(394f, 37f),
            Size = new Vector2(170f, 118f),
            FillMode = FillMode.Fit,
            Texture = getSelectTex("frame/playstyle_base_sp.png") ?? getSelectTex("frame/txt_playstyle_sp.png"),
            Alpha = 0f,
        });

        header.Add(playstyleOverlaySprite = new Sprite
        {
            Position = new Vector2(394f, 37f),
            Size = new Vector2(170f, 118f),
            FillMode = FillMode.Fit,
            Texture = getSelectTex("frame/playstyle_txt_sp.png"),
            Alpha = 0f,
        });

        topPlayerChangeClip = createClipPlayer("player_change", offsetY: 0f, overlayTrackTexName: "txt_playstyle_dp");
        if (topPlayerChangeClip != null)
        {
            topPlayerChangeClip.Alpha = 0f;
            header.Add(topPlayerChangeClip);
        }

        bool hasAnyPlayStyleClip = topPlayerIdleClip != null || topPlayerChangeClip != null;
        playstyleSprite.Alpha = hasAnyPlayStyleClip ? 0f : 1f;
        playstyleOverlaySprite.Alpha = (!hasAnyPlayStyleClip && playstyleOverlaySprite.Texture != null) ? 1f : 0f;

        // 5. 右上青柠倒计时圆环 + 动态 STAGE 标识（屏蔽 time 内写死的 stage_extra 与 25 占位数字）
        topTimePlayer = createClipPlayer("time", offsetY: 0f, hiddenTextures: time_placeholders, frontTextures: time_front_textures);
        if (topTimePlayer != null)
        {
            header.Add(topTimePlayer);
            stageLabelSprite = new Sprite
            {
                Position = new Vector2(856f, 43f),
                Size = new Vector2(260f, 36f),
                FillMode = FillMode.Fit,
                Alpha = 1f,
                Texture = getSelectTex("frame/stage_1st.png") ?? getSelectTex("frame/stage_extra.png"),
            };
            header.Add(stageLabelSprite);
            header.Add(timerDigitsContainer = new Container
            {
                Position = new Vector2(1756f, 64f),
                Size = new Vector2(136f, 66f),
                // 计时数字必须压在 time 片段（含青柠瓣片追光轨）之上，任何层序变化都不得让瓣片盖住数字
                Depth = -1f,
            });
        }
        else
        {
            header.Add(stageLabelSprite = new Sprite
            {
                Position = new Vector2(856f, 43f),
                Size = new Vector2(260f, 36f),
                FillMode = FillMode.Fit,
                Texture = getSelectTex("frame/stage_extra.png"),
            });

            header.Add(new Container
            {
                Position = new Vector2(1736f, 8f),
                Size = new Vector2(178f, 180f),
                Children = new Drawable[]
                {
                    timerSplashSprite = new Sprite
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(238f, 188f),
                        FillMode = FillMode.Fit,
                        Texture = getSelectTex("frame/33_time_waku_splash.png"),
                        Alpha = 0.88f,
                    },
                    new Sprite
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(178f, 180f),
                        Texture = getSelectTex("frame/33_time_waku.png"),
                    },
                    new Sprite
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0f, 24f),
                        Size = new Vector2(126f, 17f),
                        FillMode = FillMode.Fit,
                        Texture = getSelectTex("frame/33_txt_timeremain.png"),
                    },
                    timerDigitsContainer = new Container
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Position = new Vector2(0f, 8f),
                        Size = new Vector2(136f, 66f),
                        Depth = -1f,
                    },
                },
            });
        }

        // pf_waku 冒号 (x=770..775) 两侧的 4 位实时时间数字 (pf_0..9.png, 28x24)
        float[] digitXs = { 713f, 740f, 781f, 808f };
        for (int i = 0; i < 4; i++)
        {
            pfTimerDigits[i] = new Sprite
            {
                Position = new Vector2(digitXs[i], 6f),
                Size = new Vector2(26f, 22f),
                FillMode = FillMode.Fit,
                Texture = getSelectTex("pf/pf_0.png"),
            };
            header.Add(pfTimerDigits[i]);
        }

        return header;
    }

    private void updatePfTimeLimitDigits(int totalSeconds)
    {
        lastPfDisplayedSeconds = totalSeconds;
        int mins = Math.Clamp(totalSeconds / 60, 0, 99);
        int secs = Math.Clamp(totalSeconds % 60, 0, 59);

        int[] d = { mins / 10, mins % 10, secs / 10, secs % 10 };
        for (int i = 0; i < 4; i++)
            pfTimerDigits[i].Texture = getSelectTex($"pf/pf_{d[i]}.png");
    }

    #endregion

    #region C. Left Stage (Folder Focused / Song Browsing + Songs Capsule + 5 Native Juice Cups)

    private Container buildLeftStage()
    {
        var leftContainer = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(1140f, 680f),
        };

        // 1. 歌曲浏览态（严格对齐 IIDX 33 真机：避开立绘面部 x<384 与雷达 x>=868，在 x=394..856 居中排布曲风/曲名/艺人）
        songBrowsingLayer = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(890f, 405f),
            Children = new Drawable[]
            {
                genreShadowText = new TruncatingSpriteText
                {
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(627f, 206f),
                    MaxWidth = 456f,
                    Text = "MUSIC",
                    Font = OsuFont.Default.With(size: 20f, weight: FontWeight.Bold),
                    Colour = new Color4(8, 18, 28, 235),
                },
                genreText = new TruncatingSpriteText
                {
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(625f, 204f),
                    MaxWidth = 456f,
                    Text = "MUSIC",
                    Font = OsuFont.Default.With(size: 20f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                titleShadowText = new TruncatingSpriteText
                {
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(628f, 241f),
                    MaxWidth = 460f,
                    Text = "Select a Beatmap",
                    Font = OsuFont.Default.With(size: 44f, weight: FontWeight.Bold),
                    Colour = new Color4(6, 14, 24, 242),
                },
                titleText = new TruncatingSpriteText
                {
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(625f, 238f),
                    MaxWidth = 460f,
                    Text = "Select a Beatmap",
                    Font = OsuFont.Default.With(size: 44f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                artistShadowText = new TruncatingSpriteText
                {
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(627f, 306f),
                    MaxWidth = 456f,
                    Text = string.Empty,
                    Font = OsuFont.Default.With(size: 22f, weight: FontWeight.SemiBold),
                    Colour = new Color4(6, 14, 24, 235),
                },
                artistMapperText = new TruncatingSpriteText
                {
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(625f, 304f),
                    MaxWidth = 456f,
                    Text = string.Empty,
                    Font = OsuFont.Default.With(size: 22f, weight: FontWeight.SemiBold),
                    Colour = Color4.White,
                },
            },
        };

        // 2. 分组文件夹聚焦态（100% 原版贴图：ss_version.png + ss_33th.png，精确对齐图 1！）
        folderFocusedLayer = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(890f, 415f),
            Alpha = 0f,
            Children = new Drawable[]
            {
                folderTitleBannerSprite = new Sprite
                {
                    Position = new Vector2(318f, 196f),
                    Size = new Vector2(440f, 52f),
                    FillMode = FillMode.Fit,
                    Texture = getLocalizedSelectTex("ss_version.png"),
                },
                folderLogoBannerSprite = new Sprite
                {
                    Position = new Vector2(238f, 246f),
                    Size = new Vector2(592f, 188f),
                    FillMode = FillMode.Fit,
                    Texture = getSelectTex("mselect/ss_33th.png"),
                },
            },
        };

        // 3. 果汁杯正上方原版 `Songs 0125` 胶囊（居中对齐五杯中轴 x=502）
        var songsCapsule = new Container
        {
            Position = new Vector2(378f, 404f),
            Size = new Vector2(248f, 36f),
            Children = new Drawable[]
            {
                musicNumberBgSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getLocalizedSelectTex("music_number.png"),
                },
                musicNumberDigitsContainer = new Container
                {
                    Position = new Vector2(96f, 6f),
                    Size = new Vector2(140f, 24f),
                },
            },
        };

        leftContainer.Add(songBrowsingLayer);
        leftContainer.Add(folderFocusedLayer);
        leftContainer.Add(songsCapsule);

        // 4A. 传统 5 只固定槽位果汁杯（≤5 难度时显示，居中锚点，严格对齐 select_anim.bin X=242..762、Y=540）
        fixedCupsContainer = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(1140f, 680f),
        };
        for (int i = 0; i < 5; i++)
        {
            int slotIndex = i;
            var cup = new Iidx33DiffCupSlot(this, slotIndex)
            {
                Position = new Vector2(diff_cup_center_x[i], diff_cup_center_y),
                OnSelected = () => selectDifficultyCup(slotIndex),
            };
            diffCups[i] = cup;
            fixedCupsContainer.Add(cup);
        }

        leftContainer.Add(fixedCupsContainer);

        // 4B. 拨号盘式平移杯子列表（≥6 难度时启用：按谱面真实难度匹配杯色，首项靠第 1 格、中间项居中第 3 格平移）
        dialCupViewport = new Container
        {
            Position = new Vector2(162f, 434f),
            Size = new Vector2(680f, 212f),
            Masking = true,
            Alpha = 0f,
            Child = dialCupTrack = new Container
            {
                Position = Vector2.Zero,
                Size = new Vector2(680f, 212f),
            },
        };
        leftContainer.Add(dialCupViewport);

        leftContainer.Add(dialLeftHint = new OsuSpriteText
        {
            Origin = Anchor.Centre,
            Position = new Vector2(146f, diff_cup_center_y),
            Text = "◀",
            Font = OsuFont.Default.With(size: 24f, weight: FontWeight.Bold),
            Colour = new Color4(220, 255, 160, 235),
            Alpha = 0f,
        });
        leftContainer.Add(dialRightHint = new OsuSpriteText
        {
            Origin = Anchor.Centre,
            Position = new Vector2(858f, diff_cup_center_y),
            Text = "▶",
            Font = OsuFont.Default.With(size: 24f, weight: FontWeight.Bold),
            Colour = new Color4(220, 255, 160, 235),
            Alpha = 0f,
        });

        // 5. 五杯正下方居中全宽当前难度与星级条（y=642..660，距 SCORE DATA y=672 保留 12px 净空且绝不截断）
        leftContainer.Add(activeDiffStripShadow = new TruncatingSpriteText
        {
            Origin = Anchor.TopCentre,
            Position = new Vector2(503f, 643f),
            MaxWidth = 650f,
            Text = string.Empty,
            Font = OsuFont.Default.With(size: 16f, weight: FontWeight.Bold),
            Colour = new Color4(6, 10, 18, 240),
            Alpha = 0f,
        });
        leftContainer.Add(activeDiffStripText = new TruncatingSpriteText
        {
            Origin = Anchor.TopCentre,
            Position = new Vector2(502f, 642f),
            MaxWidth = 650f,
            Text = string.Empty,
            Font = OsuFont.Default.With(size: 16f, weight: FontWeight.Bold),
            Colour = Color4.White,
            Alpha = 0f,
        });

        return leftContainer;
    }

    #endregion

    #region D. Frameless Solid-Polygon NOTES RADAR (Aligned to Figure 1: x=868, y=174)

    private Iidx33NotesRadarCard buildRadarCard()
    {
        radarCard = new Iidx33NotesRadarCard(this)
        {
            Position = new Vector2(868f, 174f),
            Size = new Vector2(300f, 300f),
        };
        return radarCard;
    }

    #endregion

    #region E. Lower Arcade Windows (100% Native PNGs: s_window_flame00 + bpm + rw_window_flame00, Zero Self-Drawn Boxes)

    private Container buildLowerArcadeWindows()
    {
        // 1. 原版 SCORE DATA (s_window_flame00.png 486x132)
        var scoreDataWindow = new Container
        {
            Position = new Vector2(88f, 672f),
            Size = new Vector2(486f, 132f),
            Children = new Drawable[]
            {
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getSelectTex("status/s_window_flame00.png"),
                },
                scoreDjLevelSprite = new Sprite
                {
                    Position = new Vector2(18f, 28f),
                    Size = new Vector2(100f, 34f),
                    FillMode = FillMode.Fit,
                    Alpha = 0f,
                },
                new Sprite
                {
                    Position = new Vector2(136f, 33f),
                    Size = new Vector2(110f, 18f),
                    FillMode = FillMode.Fit,
                    Texture = getSelectTex("status/pdata_txt_exscore.png"),
                },
                scoreExDigitsContainer = new Container
                {
                    Position = new Vector2(254f, 32f),
                    Size = new Vector2(216f, 22f),
                },
                new Sprite
                {
                    Position = new Vector2(18f, 72f),
                    Size = new Vector2(92f, 18f),
                    FillMode = FillMode.Fit,
                    Texture = getSelectTex("status/pdata_txt_miss_count.png"),
                },
                scoreMissDigitsContainer = new Container
                {
                    Position = new Vector2(118f, 71f),
                    Size = new Vector2(108f, 20f),
                },
                scoreExtraMetaText = new TruncatingSpriteText
                {
                    Position = new Vector2(236f, 71f),
                    MaxWidth = 236f,
                    Text = "NO PLAY",
                    Font = OsuFont.Default.With(size: 15f, weight: FontWeight.Bold),
                    Colour = new Color4(196, 238, 255, 240),
                },
                scoreGaugeFillClip = new Container
                {
                    Position = new Vector2(22f, 102f),
                    Size = new Vector2(0f, 18f),
                    Masking = true,
                    Child = scoreGaugeFillSprite = new Sprite
                    {
                        Position = Vector2.Zero,
                        Size = new Vector2(442f, 18f),
                        Texture = getSelectTex("status/data_aaa_bar.png"),
                        Blending = BlendingParameters.Additive,
                        Alpha = 0.85f,
                    },
                },
            },
        };

        // 2. 原版 BPM 贴图 + 数字 + 干净投影谱面信息（0 自绘方框！）
        var bpmStrip = new Container
        {
            Position = new Vector2(88f, 814f),
            Size = new Vector2(486f, 72f),
            Children = new Drawable[]
            {
                new Sprite
                {
                    Position = new Vector2(4f, 4f),
                    Size = new Vector2(97f, 26f),
                    FillMode = FillMode.Fit,
                    Texture = getSelectTex("mselect/bpm.png"),
                },
                bpmDigitsContainer = new Container
                {
                    Position = new Vector2(108f, 4f),
                    Size = new Vector2(200f, 26f),
                },
                chartStatsShadowText = new TruncatingSpriteText
                {
                    Position = new Vector2(6f, 39f),
                    MaxWidth = 476f,
                    Text = "NOTES 0  ·  0:00  ·  ★0.00",
                    Font = OsuFont.Default.With(size: 18f, weight: FontWeight.Bold),
                    Colour = new Color4(8, 12, 20, 235),
                },
                chartStatsText = new TruncatingSpriteText
                {
                    Position = new Vector2(4f, 37f),
                    MaxWidth = 476f,
                    Text = "NOTES 0  ·  0:00  ·  ★0.00",
                    Font = OsuFont.Default.With(size: 18f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
            },
        };

        // 3. 原版 RIVAL SCORE DATA (rw_window_flame00.png 458x214，内建 6 行交替底槽，0 自绘底框与 0 假按钮)
        var rivalWindow = new Container
        {
            Position = new Vector2(598f, 672f),
            Size = new Vector2(458f, 214f),
            Children = new Drawable[]
            {
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getSelectTex("status/rw_window_flame00.png"),
                },
                new Iidx33Hotspot(toggleInfoOverlay)
                {
                    Position = new Vector2(4f, 2f),
                    Size = new Vector2(450f, 24f),
                },
                rivalEmptyHintText = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(0f, 10f),
                    Text = "NO LOCAL SCORES RECORDED",
                    Font = OsuFont.Default.With(size: 15f, weight: FontWeight.SemiBold),
                    Colour = new Color4(192, 214, 236, 220),
                },
            },
        };

        for (int i = 0; i < 6; i++)
        {
            var r = new Iidx33RivalRow(this, i + 1)
            {
                Position = new Vector2(10f, 26f + i * 30f),
                Size = new Vector2(438f, 28f),
            };
            rivalRows[i] = r;
            rivalWindow.Add(r);
        }

        lowerWindowsContainer = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(1140f, 952f),
            Children = new Drawable[]
            {
                scoreDataWindow,
                bpmStrip,
                rivalWindow,
            },
        };

        return lowerWindowsContainer;
    }

    #endregion

    #region F & G. Right Black-Gold Header + 14-Row Native List + Clear Visualization + Scrollbar

    private Container buildRightColumn()
    {
        var right = new Container
        {
            Position = Vector2.Zero,
            Size = new Vector2(design_width, design_height),
        };

        // 1. 右栏黑金表头（100% 原版 category_frame1_roc.png，x=1178, y=8，完整 742×206 底边紧贴 list_y=214）
        var header = new Container
        {
            Position = new Vector2(1178f, 8f),
            Size = new Vector2(742f, 206f),
            Masking = true,
            Children = new Drawable[]
            {
                categoryHeaderFrameSprite = new Sprite
                {
                    Position = Vector2.Zero,
                    Size = new Vector2(742f, 206f),
                    Texture = getLocalizedSelectTex("category_frame1_roc.png"),
                },
                breadcrumbActivePosSprite = new Sprite
                {
                    Position = new Vector2(356f, 40f),
                    Size = new Vector2(128f, 28f),
                    Texture = getSelectTex("mselect/category_frame_pos.png"),
                    Alpha = 0.90f,
                },
                new Iidx33Hotspot(() =>
                {
                    if (isHierarchyMode)
                    {
                        if (hierarchyHost?.GoBack() == true)
                            playSfx("opt_off");
                        return;
                    }
                    selectCategory(2);
                })
                {
                    Position = new Vector2(20f, 40f),
                    Size = new Vector2(128f, 28f),
                },
                new Iidx33Hotspot(() =>
                {
                    if (isHierarchyMode)
                    {
                        if (hierarchyHost?.GoBack() == true)
                            playSfx("opt_off");
                        return;
                    }
                    if (themeHost != null && themeHost.GroupMode == GroupMode.None)
                        themeHost.GroupMode = GroupMode.Difficulty;
                    syncSearchAndSortIndicators();
                })
                {
                    Position = new Vector2(188f, 40f),
                    Size = new Vector2(128f, 28f),
                },
                buildCategoryIconRow(),
                // 下排左侧原版 category_frame1_info1p.png（点击呼出极简搜索输入框）
                new Iidx33Hotspot(openInlineSearch)
                {
                    Position = new Vector2(6f, 152f),
                    Size = new Vector2(458f, 36f),
                    Child = categoryInfoBannerSprite = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        FillMode = FillMode.Fit,
                        Texture = getLocalizedSelectTex("category_frame1_info1p.png"),
                    },
                },
                // '/' 临时弹出的极简文字输入框（平时完全隐藏）
                inlineSearchOverlay = new Container
                {
                    Position = new Vector2(8f, 152f),
                    Size = new Vector2(454f, 34f),
                    Alpha = 0f,
                    Child = searchBox = new Iidx33SearchTextBox
                    {
                        RelativeSizeAxes = Axes.Both,
                        PlaceholderText = "SEARCH TITLE / ARTIST / TAG  [ESC]",
                    },
                },
                // 下排右侧原版排序窗 sort_window1.png (141x62) + sort_*.png（精准对齐图 1 右上 Default 框！）
                new Iidx33Hotspot(toggleSortMenu)
                {
                    Position = new Vector2(564f, 152f),
                    Size = new Vector2(141f, 44f),
                    Children = new Drawable[]
                    {
                        new Sprite
                        {
                            RelativeSizeAxes = Axes.Both,
                            Texture = getSelectTex("mselect/sort_window1.png"),
                        },
                        sortValueSprite = new Sprite
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(6f, 0f),
                            Size = new Vector2(114f, 26f),
                            FillMode = FillMode.Fit,
                            Texture = getLocalizedSelectTex("sort_default.png"),
                        },
                        sortDirArrowText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            Position = new Vector2(-8f, 0f),
                            Text = "▲",
                            Font = OsuFont.Default.With(size: 13f, weight: FontWeight.Bold),
                            Colour = new Color4(255, 210, 96, 255),
                        },
                        hierarchySortModeLabel = new TruncatingSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Position = new Vector2(-6f, 0f),
                            MaxWidth = 108f,
                            Text = string.Empty,
                            Font = OsuFont.Default.With(size: 13f, weight: FontWeight.Bold),
                            Colour = new Color4(255, 238, 168, 255),
                            Alpha = 0f,
                        },
                    },
                },
            },
        };
        hierarchyBreadcrumbTexts = new OsuSpriteText[3];
        float[] bcXs = { 20f, 188f, 356f };
        for (int i = 0; i < 3; i++)
        {
            var bc = new TruncatingSpriteText
            {
                Position = new Vector2(bcXs[i], 45f),
                MaxWidth = 128f,
                Text = string.Empty,
                Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                Colour = new Color4(226, 248, 255, 255),
                Alpha = 0f,
            };
            hierarchyBreadcrumbTexts[i] = bc;
            header.Add(bc);
        }
        right.Add(header);

        // 2. 14 行列表容器（x=1178, y=214, 宽 650）
        var listContainer = new Container
        {
            Position = new Vector2(list_x, list_y),
            Size = new Vector2(row_width, visible_rows * row_height),
        };

        for (int i = 0; i < visible_rows; i++)
        {
            int rowIdx = i;
            var row = new Iidx33SongRow(this)
            {
                Position = new Vector2(0f, rowIdx * row_height),
                Size = new Vector2(row_width, row_height),
                BoundRowIndex = rowIdx,
            };
            listRows[i] = row;
            listContainer.Add(row);
        }

        right.Add(listContainer);

        // 3. 居中原版蓝白金属选中条：严格按 listr.png(822x122, 内轨 y=33..90, mid=61.5) 对齐行 6，且右缘裁切于 x=1830 不侵占 CLEAR VISUALIZATION
        float anchorCenterY = list_y + cursor_anchor_row * row_height + row_height * 0.5f;
        const float cursor_x = 1146f;
        const float cursor_width = 684f;
        const float cursor_height = 128f;
        float cursorTopY = anchorCenterY - 61.5f * (cursor_height / 122f);

        var listCursorGlowMask = new Container
        {
            Position = new Vector2(1096f, anchorCenterY - 96f),
            Size = new Vector2(1830f - 1096f, 192f),
            Masking = true,
            Child = listCursorGlow = new Sprite
            {
                Position = Vector2.Zero,
                Size = new Vector2(764f, 192f),
                Texture = getSelectTex("mselect/listr_glow.png"),
                Blending = BlendingParameters.Additive,
                Alpha = 0.72f,
            },
        };
        listCursorBase = new Sprite
        {
            Position = new Vector2(cursor_x, cursorTopY),
            Size = new Vector2(cursor_width, cursor_height),
            Texture = getSelectTex("mselect/listr.png"),
        };

        listCursorSlideMask = new Container
        {
            Position = new Vector2(cursor_x, cursorTopY),
            Size = new Vector2(cursor_width, cursor_height),
            Masking = true,
        };
        cursorSlideClipPlayer = createClipPlayer("x_music_sel");
        if (cursorSlideClipPlayer != null)
        {
            cursorSlideClipPlayer.Size = new Vector2(820f, 120f);
            cursorSlideClipPlayer.Scale = new Vector2(cursor_width / 820f, cursor_height / 120f);
            cursorSlideClipPlayer.Alpha = 0f;
            listCursorSlideMask.Add(cursorSlideClipPlayer);
        }

        Container? cursorEmphasizerMask = null;
        cursorEmphasizerClip = createClipPlayer("list_emphasizer");
        if (cursorEmphasizerClip != null)
        {
            // list_wt 的 (-35,-35) 只是该 clip 自身画布内的摆放位置，实机构图时与选中框对齐：(+35*sx,+35*sy) 补偿即为对齐量，勿当作错位复原
            float emphScaleX = cursor_width / 820f;
            float emphScaleY = cursor_height / 120f;
            cursorEmphasizerClip.Position = new Vector2(35f * emphScaleX, 35f * emphScaleY);
            cursorEmphasizerClip.Size = new Vector2(820f, 120f);
            cursorEmphasizerClip.Scale = new Vector2(emphScaleX, emphScaleY);
            cursorEmphasizerClip.Blending = BlendingParameters.Additive;
            cursorEmphasizerClip.Alpha = 1f;

            cursorEmphasizerMask = new Container
            {
                Position = new Vector2(cursor_x, cursorTopY),
                Size = new Vector2(cursor_width, cursor_height),
                Masking = true,
                Child = cursorEmphasizerClip,
            };
        }

        focusedRowOverlay = new Iidx33FocusedRowOverlay(this)
        {
            Position = new Vector2(list_x, list_y + cursor_anchor_row * row_height),
            Size = new Vector2(row_width, row_height),
            OnActivated = activateFocusedItem,
        };

        right.Add(listCursorGlowMask);
        right.Add(listCursorBase);
        right.Add(listCursorSlideMask);
        if (cursorEmphasizerMask != null)
            right.Add(cursorEmphasizerMask);

        // 原生 mlist_sel 选中行上下 6 枚错峰脉动 listr_delta 指示箭头（位于 x=1769..1829，不侵占右侧 CLEAR VISUALIZATION）
        cursorArrowsClip = createClipPlayer("mlist_sel", offsetY: cursorTopY - 489f, onlyTexture: "listr_delta");
        if (cursorArrowsClip != null)
            right.Add(cursorArrowsClip);

        right.Add(focusedRowOverlay);

        // 4. 最右侧原版 CLEAR VISUALIZATION 纵栏（waku_visual_clear_lamp + visual_lamp_*.png）
        var clearVizPanel = new Container
        {
            Position = new Vector2(1830f, 248f),
            Size = new Vector2(58f, 668f),
            Children = new Drawable[]
            {
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getSelectTex("mselect/waku_visual_clear_lamp.png"),
                },
                clearVizBarContainer = new Container
                {
                    Position = new Vector2(25f, 8f),
                    Size = new Vector2(20f, 652f),
                    Masking = true,
                },
            },
        };
        right.Add(clearVizPanel);

        // 5. 最右缘原版青柠绿滚动条（mlist_bar_1 + mlist_light）
        right.Add(new Container
        {
            Position = new Vector2(1890f, 248f),
            Size = new Vector2(26f, 668f),
            Children = new Drawable[]
            {
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getSelectTex("mselect/mlist_bar_1.png"),
                },
                scrollThumbLight = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(13f, 24f),
                    Size = new Vector2(36f, 36f),
                    Texture = getSelectTex("mselect/mlist_light.png"),
                    Blending = BlendingParameters.Additive,
                },
            },
        });

        // 6. 原版悬浮气泡曲绘卡（严格对齐 IIDX 33 真机与 thumbnail AFP：388→360 上浮 28px，尖角指向 (1788,535)）
        right.Add(jacketPopupContainer = new Container
        {
            Position = new Vector2(1542f, 360f),
            Size = new Vector2(280f, 188f),
            Alpha = 0f,
            Children = new Drawable[]
            {
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getSelectTex("mselect/thumbnail_bg_usr.png"),
                },
                focusedJacketThumb = new Iidx33SafeBeatmapThumb(this, usePanel: false, loadDelayMs: 30)
                {
                    Position = new Vector2(22f, 20f),
                    Size = new Vector2(234f, 134f),
                },
            },
        });

        return right;
    }

    private Container buildCategoryIconRow()
    {
        var row = new Container
        {
            Position = new Vector2(14f, 72f),
            Size = new Vector2(510f, 74f),
        };

        for (int i = 0; i < category_specs.Length; i++)
        {
            int idx = i;
            var btn = new Iidx33CategoryButton(this, category_specs[i].Key, () => selectCategory(idx))
            {
                Position = new Vector2(i * 96f, 0f),
                Size = new Vector2(74f, 74f),
            };
            categoryButtons[i] = btn;
            row.Add(btn);
        }

        return row;
    }

    #endregion

    #region H. Bottom 1P Native sousa Hardware Bar (Strict Figure 1 Left -> Right Alignment)

    private Container buildFooterBar()
    {
        var footer = new Container
        {
            Position = new Vector2(0f, 952f),
            Size = new Vector2(design_width, 128f),
            Children = new Drawable[]
            {
                // 底板 sousa_base_waku.png (1922x128)
                new Sprite
                {
                    Position = new Vector2(-1f, 0f),
                    Size = new Vector2(1922f, 128f),
                    Texture = getSelectTex("sousa/sousa_base_waku.png"),
                },
                // 顶线 sousa_line.png + 居中 sousa_info.png (112x12)
                new Sprite
                {
                    Position = new Vector2(24f, 9f),
                    Size = new Vector2(870f, 4f),
                    Texture = getSelectTex("sousa/sousa_line.png"),
                },
                new Sprite
                {
                    Position = new Vector2(904f, 5f),
                    Size = new Vector2(112f, 12f),
                    FillMode = FillMode.Fit,
                    Texture = getSelectTex("sousa/sousa_info.png"),
                },
                new Sprite
                {
                    Position = new Vector2(1026f, 9f),
                    Size = new Vector2(870f, 4f),
                    Texture = getSelectTex("sousa/sousa_line.png"),
                },
                // 左上 PLAYER 01 SIDE (sousa_side_1p.png 132x14)
                new Sprite
                {
                    Position = new Vector2(14f, -14f),
                    Size = new Vector2(132f, 14f),
                    FillMode = FillMode.Fit,
                    Texture = getSelectTex("sousa/sousa_side_1p.png"),
                },

                // ── 左段（1P 选曲 / 转盘 / 7 键 / Sort / Confirm，严格对齐图 1） ──
                new Iidx33Hotspot(() => moveFocus(1))
                {
                    Position = new Vector2(14f, 42f),
                    Size = new Vector2(88f, 34f),
                    Child = sousaSelectSprite = new Sprite
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(86f, 24f),
                        FillMode = FillMode.Fit,
                        Texture = getLocalizedSousaTex("txt_sousa_select.png"),
                    },
                },
                // 原版蓝光转盘 sousa_io_turn.png (236x56) + 旋转箭头
                new Iidx33Hotspot(() => moveFocus(1))
                {
                    Position = new Vector2(16f, 30f),
                    Size = new Vector2(180f, 56f),
                    Children = new Drawable[]
                    {
                        new Sprite
                        {
                            Position = Vector2.Zero,
                            Size = new Vector2(236f, 56f),
                            Texture = getSelectTex("sousa/sousa_io_turn.png"),
                        },
                        sousaSpinArrowSprite = new Sprite
                        {
                            Origin = Anchor.Centre,
                            Position = new Vector2(124f, 28f),
                            Size = new Vector2(46f, 38f),
                            FillMode = FillMode.Fit,
                            Texture = getSelectTex("sousa/sousa_io_spin_arrow.png"),
                            Alpha = 0.85f,
                        },
                    },
                },
                // 原版 7 键图示 sousa_io_key.png (92x56)
                new Iidx33Hotspot(startCurrentSelection)
                {
                    Position = new Vector2(174f, 30f),
                    Size = new Vector2(92f, 56f),
                    Child = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Texture = getSelectTex("sousa/sousa_io_key.png"),
                    },
                },
                // Sort（上）与 Confirm（下）
                new Iidx33Hotspot(toggleSortMenu)
                {
                    Position = new Vector2(256f, 26f),
                    Size = new Vector2(182f, 28f),
                    Child = sousaSortSprite = new Sprite
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(182f, 24f),
                        FillMode = FillMode.Fit,
                        Texture = getLocalizedSousaTex("txt_sousa_sort_1p.png"),
                    },
                },
                new Iidx33Hotspot(startCurrentSelection)
                {
                    Position = new Vector2(256f, 58f),
                    Size = new Vector2(150f, 28f),
                    Child = sousaDecideSprite = new Sprite
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(142f, 24f),
                        FillMode = FillMode.Fit,
                        Texture = getLocalizedSousaTex("txt_sousa_decide_1p.png"),
                    },
                },

                // ── 中左段：START BUTTON + Change Game Options（点击开 Mod/选项） ──
                new Iidx33StartSousaButton(this, () => themeHost?.OpenModSelect())
                {
                    Position = new Vector2(506f, 38f),
                    Size = new Vector2(306f, 40f),
                    OptionLabelSprite = sousaOptionChangeSprite = new Sprite
                    {
                        Position = new Vector2(106f, 8f),
                        Size = new Vector2(194f, 24f),
                        FillMode = FillMode.Fit,
                        Texture = getLocalizedSousaTex("txt_sousa_option_change.png"),
                    },
                },

                // ── 中段上排：EFFECT ON/OFF（原生 sousa_parts_effect.png 292x40，0 自绘槽框） ──
                new Iidx33Hotspot(() => themeHost?.OpenModSelect())
                {
                    Position = new Vector2(818f, 24f),
                    Size = new Vector2(292f, 40f),
                    Children = new Drawable[]
                    {
                        new Sprite
                        {
                            RelativeSizeAxes = Axes.Both,
                            Texture = getSelectTex("sousa/sousa_parts_effect.png"),
                        },
                        sousaEffectValueText = new TruncatingSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Position = new Vector2(50f, 0f),
                            MaxWidth = 172f,
                            Text = "OFF",
                            Font = OsuFont.Default.With(size: 16f, weight: FontWeight.Bold),
                            Colour = new Color4(255, 240, 178, 255),
                        },
                    },
                },

                // ── 中段下排：VEFX CHANGE + Change difficulty（左键切难度 / 右键开关谱面预览） ──
                new Iidx33DualClickHotspot(() => stepDifficulty(1), () => themeHost?.ToggleBeatmapPreview())
                {
                    Position = new Vector2(818f, 68f),
                    Size = new Vector2(292f, 40f),
                    Children = new Drawable[]
                    {
                        new Sprite
                        {
                            RelativeSizeAxes = Axes.Both,
                            Texture = getSelectTex("sousa/sousa_parts_vefx.png"),
                        },
                        sousaDiffChangeSprite = new Sprite
                        {
                            Position = new Vector2(110f, 8f),
                            Size = new Vector2(174f, 24f),
                            FillMode = FillMode.Fit,
                            Texture = getLocalizedSousaTex("txt_sousa_diff_change.png"),
                        },
                    },
                },

                // ── 右中段：原版 sousa_10key_waku.png + 4 枚原版 tenkey sort1..4_off/on ──
                new Sprite
                {
                    Position = new Vector2(1122f, 38f),
                    Size = new Vector2(406f, 40f),
                    Texture = getSelectTex("sousa/sousa_10key_waku.png"),
                },

                // ── 底部左右原版街机状态字标（对齐图 1） ──
                new OsuSpriteText
                {
                    Position = new Vector2(18f, 106f),
                    Text = "PASELI: ******",
                    Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.BottomRight,
                    Origin = Anchor.BottomRight,
                    Position = new Vector2(-18f, -22f),
                    Text = "CREDIT: 0",
                    Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.BottomRight,
                    Origin = Anchor.BottomRight,
                    Position = new Vector2(-18f, -6f),
                    Text = "PASELI: NO ACCOUNT",
                    Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                hierarchyModeHintText = new TruncatingSpriteText
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Position = new Vector2(210f, -6f),
                    MaxWidth = 980f,
                    Text = string.Empty,
                    Font = OsuFont.Default.With(size: 13f, weight: FontWeight.Bold),
                    Colour = new Color4(198, 242, 255, 235),
                    Alpha = 0f,
                },
            },
        };

        // 排入原版 select/tenkey_{lang}/sort1..4_off.png（悬停自动切 *_on.png）
        (string BaseName, float Width, Action Handler)[] tenkeySpecs =
        {
            ("sort1", 158f, () => stepDifficulty(1)),
            ("sort2", 72f, toggleSortMenu),
            ("sort3", 134f, toggleSpDpKeyMode),
            ("sort4", 184f, toggleInfoOverlay),
        };

        float tx = 1164f;
        for (int i = 0; i < tenkeySpecs.Length; i++)
        {
            var spec = tenkeySpecs[i];
            var btn = new Iidx33TenkeySpriteButton(this, spec.BaseName, spec.Handler)
            {
                Position = new Vector2(tx, 45f),
                Size = new Vector2(spec.Width, 26f),
            };
            tenkeyButtons[i] = btn;
            footer.Add(btn);
            tx += spec.Width + 10f;
        }

        return footer;
    }

    #endregion

    #region Popups: 100% Native PNG Sort Window & Sub-Music-Info Ranking Overlay

    private Container buildSortPopup()
    {
        sortMenuContainer = new Container
        {
            Position = new Vector2(1706f, 200f),
            Size = new Vector2(176f, 344f),
            Masking = true,
            Alpha = 0f,
            Children = new Drawable[]
            {
                new Sprite
                {
                    Position = Vector2.Zero,
                    Size = new Vector2(176f, 24f),
                    Texture = getSelectTex("mselect/sort_window_top.png"),
                },
            },
        };

        // 优先使用原生 x_sort_window_open / x_sort_window_clause AFP 驱动底板滑动，避免静态底板双重重影
        sortOpenClipPlayer = createClipPlayer("x_sort_window_open");
        sortCloseClipPlayer = createClipPlayer("x_sort_window_clause");
        if (sortOpenClipPlayer != null)
        {
            sortOpenClipPlayer.Position = new Vector2(0f, 24f);
            sortOpenClipPlayer.Size = new Vector2(138f, 312f);
            sortOpenClipPlayer.Scale = new Vector2(176f / 138f, 320f / 312f);
            sortOpenClipPlayer.Alpha = 1f;
            sortMenuContainer.Add(sortOpenClipPlayer);
        }
        else
        {
            sortStaticBottomSprite = new Sprite
            {
                Position = new Vector2(0f, 24f),
                Size = new Vector2(176f, 320f),
                Texture = getSelectTex("mselect/sort_window_bottom.png"),
            };
            sortMenuContainer.Add(sortStaticBottomSprite);
        }

        if (sortCloseClipPlayer != null)
        {
            sortCloseClipPlayer.Position = new Vector2(0f, 24f);
            sortCloseClipPlayer.Size = new Vector2(138f, 312f);
            sortCloseClipPlayer.Scale = new Vector2(176f / 138f, 320f / 312f);
            sortCloseClipPlayer.Alpha = 0f;
            sortMenuContainer.Add(sortCloseClipPlayer);
        }

        float y = 26f;
        for (int i = 0; i < sort_specs.Length; i++)
        {
            var spec = sort_specs[i];
            var row = new Iidx33SortOptionRow(this, spec.TexKey, spec.FallbackLabel, () => applySortMode(spec.Mode))
            {
                Position = new Vector2(10f, y),
                Size = new Vector2(156f, 36f),
            };
            sortOptionRows[i] = row;
            sortMenuContainer.Add(row);
            y += 38f;
        }

        // 底行升降序切换（Ez 扩展功能；高亮底复用原生 sort_sel.png）
        sortMenuContainer.Add(new Iidx33SortOptionRow(this, null, "ASC / DESC", toggleSortDirection)
        {
            Position = new Vector2(10f, y + 6f),
            Size = new Vector2(156f, 36f),
        });

        return sortMenuContainer;
    }

    private Container buildInfoRankingOverlay()
    {
        infoOverlayContainer = new Container
        {
            Position = new Vector2(319f, 160f),
            Size = new Vector2(1282f, 722f),
            Alpha = 0f,
            Children = new Drawable[]
            {
                // 100% 原版 sub_music_info_bg.png (1282x722)
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getSelectTex("info/sub_music_info_bg.png"),
                },
                new Sprite
                {
                    Position = new Vector2(24f, 16f),
                    Size = new Vector2(158f, 68f),
                    FillMode = FillMode.Fit,
                    Texture = getSelectTex("info/ssm_33th.png"),
                },
                infoHeaderTitleText = new TruncatingSpriteText
                {
                    Position = new Vector2(200f, 18f),
                    MaxWidth = 740f,
                    Text = "RANKING & CHART MANAGEMENT",
                    Font = OsuFont.Default.With(size: 32f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                infoHeaderSubText = new TruncatingSpriteText
                {
                    Position = new Vector2(200f, 56f),
                    MaxWidth = 740f,
                    Text = "Left-click a score for 33rd Results  |  Right-click for Replay",
                    Font = OsuFont.Default.With(size: 16f, weight: FontWeight.Medium),
                    Colour = new Color4(178, 236, 255, 235),
                },
                new Sprite
                {
                    Position = new Vector2(24f, 92f),
                    Size = new Vector2(1234f, 4f),
                    Texture = getSelectTex("info/header_line.png"),
                },
                // 原生 sort_window1.png 承装 Scope 与 Close
                buildNativeWindowActionButton(956f, 24f, 166f, 46f, out infoScopeButtonText, "SCOPE: LOCAL", toggleLeaderboardScope),
                buildNativeWindowActionButton(1132f, 24f, 126f, 46f, out _, "CLOSE [ESC]", () => setInfoOverlayOpen(false)),
                new BasicScrollContainer
                {
                    Position = new Vector2(28f, 108f),
                    Size = new Vector2(1226f, 526f),
                    ClampExtension = 10f,
                    Child = infoScoreListFlow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0f, 6f),
                    },
                },
                buildNativeWindowActionButton(28f, 654f, 220f, 48f, out _, "COLLECTIONS", () => themeHost?.OpenManageCollections()),
                buildNativeWindowActionButton(262f, 654f, 220f, 48f, out _, "EDIT BEATMAP", () =>
                {
                    if (currentDisplayBeatmap != null)
                        themeHost?.EditBeatmap(currentDisplayBeatmap);
                }),
                buildNativeWindowActionButton(496f, 654f, 220f, 48f, out _, "PREVIEW CHART", () => themeHost?.ToggleBeatmapPreview()),
                buildNativeWindowActionButton(730f, 654f, 220f, 48f, out _, "RESTORE HIDDEN", () =>
                {
                    if (currentDisplayBeatmap?.BeatmapSet != null)
                        themeHost?.RestoreAllHidden(currentDisplayBeatmap.BeatmapSet);
                }),
                buildNativeWindowActionButton(964f, 654f, 290f, 48f, out _, "DELETE SET [SHIFT+DEL]", () =>
                {
                    if (currentDisplayBeatmap?.BeatmapSet != null)
                        themeHost?.DeleteBeatmapSet(currentDisplayBeatmap.BeatmapSet);
                }),
            },
        };

        searchBox.Current.BindValueChanged(e =>
        {
            if (suppressSearchCallback || isHierarchyMode || themeHost == null)
                return;

            themeHost.SearchText = e.NewValue ?? string.Empty;
        });

        return infoOverlayContainer;
    }

    private Drawable buildNativeWindowActionButton(float x, float y, float w, float h, out OsuSpriteText labelText, string label, Action action)
    {
        labelText = new OsuSpriteText
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Text = label,
            Font = OsuFont.Default.With(size: 15f, weight: FontWeight.Bold),
            Colour = Color4.White,
        };

        return new Iidx33Hotspot(action)
        {
            Position = new Vector2(x, y),
            Size = new Vector2(w, h),
            Children = new Drawable[]
            {
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = getSelectTex("mselect/sort_window1.png"),
                },
                labelText,
            },
        };
    }

    #endregion

    #region Data Synchronization & Virtual List Rendering

    private void onHostItemsChanged()
    {
        // 筛选进行中的中间快照不可作为账本：宿主在筛选完成时会再发一次 ItemsChanged
        if (themeHost?.IsFiltering == true)
            return;

        Schedule(refreshFromHostItems);
    }

    private void onHostArrived(EzSongSelectArrival arrival)
    {
        if (IsDisposed)
            return;

        if (IsLoaded)
            updateTakeoverLifecycle();
        else
            Schedule(updateTakeoverLifecycle);
    }

    private void onHostScreenActiveChanged(bool active)
    {
        if (IsDisposed)
            return;

        void apply()
        {
            if (IsDisposed)
                return;

            // 进入选歌或从结算/游玩返场：重置游标移动标志，保持系统 BGM 连续播放，等玩家首次移动光标停稳 250ms 后再触发试听
            hasUserMovedCursor = false;
            pendingFolderExpandPreview = false;
            cancelPendingPreviewDebounce();

            if (!active)
            {
                themeHost?.CancelThemeSongPreview(clearCompletedState: true);
                hierarchyHost?.CancelThemeSongPreview(clearCompletedState: true);
            }

            updateTakeoverLifecycle();
        }

        if (active && IsLoaded)
            apply();
        else
            Schedule(apply);
    }

    #region Hierarchy (BMS) Host Integration

    private void onHierarchyNodesChanged()
    {
        if (IsDisposed || !isHierarchyMode)
            return;

        Schedule(() =>
        {
            if (IsDisposed)
                return;

            refreshFromHierarchyHost();
            syncHierarchyHeaderAndIndicators();
            scheduleHierarchySongPreview(hSelectedNode);
        });
    }

    private void onHierarchySelectionChanged()
    {
        if (IsDisposed || !isHierarchyMode)
            return;

        Schedule(() =>
        {
            if (IsDisposed || hierarchyHost == null)
                return;

            int nextIdx = hierarchyHost.SelectedIndex;
            bool changed = nextIdx != hSelectedIndex;
            hSelectedIndex = nextIdx;
            hSelectedNode = hierarchyHost.SelectedNode;
            hSelectedDetail = hierarchyHost.SelectedChartDetail;
            isFolderFocused = hSelectedNode == null
                              || hSelectedNode.IsDirectory
                              || hSelectedNode.Kind == EzSongSelectHierarchyNodeKind.SectionHeader;

            if (changed)
            {
                hasUserMovedCursor = true;
                triggerCursorSlideAnimation();
            }

            lastHierarchyNodeId = hSelectedNode?.NodeId;
            refreshHierarchyVisibleRows();
            refreshHierarchyLeftPanel();
            syncHierarchyHeaderAndIndicators();
            scheduleHierarchySongPreview(hSelectedNode);
        });
    }

    private void onHierarchyDetailChanged()
    {
        if (IsDisposed || !isHierarchyMode)
            return;

        Schedule(() =>
        {
            if (IsDisposed || hierarchyHost == null)
                return;

            hSelectedNode = hierarchyHost.SelectedNode;
            hSelectedDetail = hierarchyHost.SelectedChartDetail;
            refreshHierarchyLeftPanel();
        });
    }

    private void refreshFromHierarchyHost()
    {
        if (IsDisposed || hierarchyHost == null)
            return;

        hNodes = hierarchyHost.CurrentNodes;
        hSelectedIndex = hNodes.Count > 0 ? Math.Clamp(hierarchyHost.SelectedIndex, 0, hNodes.Count - 1) : -1;
        hSelectedNode = hierarchyHost.SelectedNode;
        hSelectedDetail = hierarchyHost.SelectedChartDetail;
        isFolderFocused = hSelectedNode == null
                          || hSelectedNode.IsDirectory
                          || hSelectedNode.Kind == EzSongSelectHierarchyNodeKind.SectionHeader;
        lastHierarchyNodeId = hSelectedNode?.NodeId;

        refreshHierarchyVisibleRows();
        refreshHierarchyLeftPanel();
        rebuildHierarchyClearVisualizationBar();
    }

    private void syncHierarchyHeaderAndIndicators()
    {
        if (hierarchyHost == null)
            return;

        // 顶部 5 个分类按钮映射到 RootTabs: tables / commands / folders / backbeat / search
        string activeTab = hierarchyHost.ActiveRootTabKey ?? string.Empty;
        for (int i = 0; i < hierarchy_root_tab_keys.Length && i < categoryButtons.Length; i++)
            categoryButtons[i].SetSelected(string.Equals(activeTab, hierarchy_root_tab_keys[i], StringComparison.OrdinalIgnoreCase));

        // 顶部 3 段面包屑 (ROOT / BMS / ALL 或最后 3 段)
        if (hierarchyBreadcrumbTexts != null)
        {
            var segs = hierarchyHost.BreadcrumbSegments;
            string s0, s1, s2;
            if (segs.Count == 0 || hierarchyHost.IsAtRoot)
            {
                s0 = "ROOT";
                s1 = "BMS";
                s2 = "ALL";
            }
            else if (segs.Count == 1)
            {
                s0 = segs[0].ToUpperInvariant();
                s1 = "BMS";
                s2 = "ALL";
            }
            else if (segs.Count == 2)
            {
                s0 = segs[0].ToUpperInvariant();
                s1 = segs[1].ToUpperInvariant();
                s2 = "ITEMS";
            }
            else
            {
                s0 = segs[segs.Count - 3].ToUpperInvariant();
                s1 = segs[segs.Count - 2].ToUpperInvariant();
                s2 = segs[segs.Count - 1].ToUpperInvariant();
            }

            hierarchyBreadcrumbTexts[0].Text = s0;
            hierarchyBreadcrumbTexts[1].Text = s1;
            hierarchyBreadcrumbTexts[2].Text = s2;
            for (int i = 0; i < 3; i++)
                hierarchyBreadcrumbTexts[i].Alpha = 1f;
        }

        // 面包屑高亮框位置
        if (hierarchyHost.IsAtRoot)
            breadcrumbActivePosSprite.X = 20f;
        else if (isFolderFocused)
            breadcrumbActivePosSprite.X = 188f;
        else
            breadcrumbActivePosSprite.X = 356f;

        // 排序标签与模式过滤标签
        string sortLabel = string.IsNullOrWhiteSpace(hierarchyHost.CurrentSortLabel) ? "DEFAULT" : hierarchyHost.CurrentSortLabel.ToUpperInvariant();
        string modeLabel = string.IsNullOrWhiteSpace(hierarchyHost.CurrentModeFilterLabel) ? "ALL" : hierarchyHost.CurrentModeFilterLabel.ToUpperInvariant();
        sortValueSprite.Alpha = 0f;
        sortDirArrowText.Alpha = 0f;
        if (hierarchySortModeLabel != null)
        {
            hierarchySortModeLabel.Text = sortLabel;
            hierarchySortModeLabel.Alpha = 1f;
        }

        if (hierarchyModeHintText != null)
        {
            string pageInfo = hierarchyHost.HasPreviousPage || hierarchyHost.HasNextPage ? $"  |  PAGE {hierarchyHost.PageIndex + 1}" : string.Empty;
            hierarchyModeHintText.Text = $"[2] SORT: {sortLabel}  |  [3] MODE: {modeLabel}  |  [4] SAME FOLDER  |  [F5] REFRESH  [F6] SYNC  [F7] ADD URL  [F8] FOLDER{pageInfo}";
            hierarchyModeHintText.Alpha = 1f;
        }

        // 同步搜索框文本（仅在未聚焦时）
        if (!searchBox.HasFocus && !string.Equals(searchBox.Text, hierarchyHost.SearchText, StringComparison.Ordinal))
        {
            suppressSearchCallback = true;
            searchBox.Text = hierarchyHost.SearchText ?? string.Empty;
            suppressSearchCallback = false;
        }

        if (!string.IsNullOrWhiteSpace(hierarchyHost.SearchText) && !searchBarVisible)
        {
            searchBarVisible = true;
            inlineSearchOverlay.Alpha = 1f;
        }
    }

    private void refreshHierarchyVisibleRows()
    {
        int count = hNodes.Count;
        Span<int> targetItemIndices = stackalloc int[visible_rows];
        Span<bool> targetHideText = stackalloc bool[visible_rows];

        for (int row = 0; row < visible_rows; row++)
        {
            if (count == 0)
            {
                targetItemIndices[row] = -1;
                targetHideText[row] = false;
                continue;
            }

            int offset = row - cursor_anchor_row;
            int itemIndex;
            if (count >= visible_rows)
            {
                itemIndex = ((hSelectedIndex + offset) % count + count) % count;
            }
            else
            {
                itemIndex = hSelectedIndex + offset;
                if (itemIndex < 0 || itemIndex >= count)
                    itemIndex = -1;
            }

            targetItemIndices[row] = itemIndex;
            targetHideText[row] = itemIndex == hSelectedIndex && row == cursor_anchor_row;
        }

        for (int row = 0; row < visible_rows; row++)
        {
            var rowDrawable = listRows[row];
            rowDrawable.Y = row * row_height;
            rowDrawable.BoundRowIndex = row;

            int targetIdx = targetItemIndices[row];
            if (targetIdx < 0 || targetIdx >= count)
                rowDrawable.BindEmpty();
            else
                rowDrawable.BindHierarchyNode(hNodes[targetIdx], targetIdx, hideTextForCursorOverlay: targetHideText[row]);
        }

        if (count > 0 && hSelectedIndex >= 0 && hSelectedIndex < count)
        {
            focusedRowOverlay.BindHierarchyNode(hNodes[hSelectedIndex]);
            focusedRowOverlay.Alpha = 1f;
            listCursorBase.Alpha = cursorSlideClipPlayer is { IsPlaying: true } ? 0f : 1f;
            listCursorGlow.Alpha = 0.72f;
            if (cursorArrowsClip != null)
                cursorArrowsClip.Alpha = 1f;
        }
        else
        {
            focusedRowOverlay.Alpha = 0f;
            listCursorBase.Alpha = 0.25f;
            listCursorGlow.Alpha = 0f;
            if (cursorArrowsClip != null)
                cursorArrowsClip.Alpha = 0f;
        }

        if (count > 1 && hSelectedIndex >= 0)
            scrollThumbLight.Y = 20f + ((float)hSelectedIndex / (count - 1)) * 628f;
        else
            scrollThumbLight.Y = 20f;
    }

    private void rebuildHierarchyClearVisualizationBar()
    {
        if (clearVizSegments[0] == null)
        {
            for (int i = 0; i < clearVizSegments.Length; i++)
            {
                clearVizSegments[i] = new Sprite
                {
                    FillMode = FillMode.Stretch,
                    Alpha = 0f,
                };
                clearVizBarContainer.Add(clearVizSegments[i]);
            }
        }

        if (hNodes.Count == 0)
        {
            for (int i = 0; i < clearVizSegments.Length; i++)
                clearVizSegments[i].Alpha = 0f;
            return;
        }

        Span<int> counts = stackalloc int[8];
        int total = 0;

        for (int i = 0; i < hNodes.Count; i++)
        {
            var n = hNodes[i];
            if (n.Kind != EzSongSelectHierarchyNodeKind.Chart)
                continue;

            counts[(int)n.Lamp]++;
            total++;
        }

        if (total == 0)
        {
            for (int i = 0; i < clearVizSegments.Length; i++)
                clearVizSegments[i].Alpha = 0f;
            return;
        }

        float totalH = clearVizBarContainer.Height;
        float barW = clearVizBarContainer.Width;
        float curY = 0f;

        for (int l = 0; l < 8; l++)
        {
            var seg = clearVizSegments[l];
            if (counts[l] <= 0)
            {
                seg.Alpha = 0f;
                continue;
            }

            float segH = MathF.Max(2f, totalH * counts[l] / total);
            if (curY + segH > totalH)
                segH = totalH - curY;

            if (segH > 0.5f)
            {
                var lampEnum = (EzIidxClearLamp)l;
                Texture? nativeLampTex = getSelectTex($"mselect/{GetVisualLampTextureName(lampEnum)}");
                seg.Position = new Vector2(0f, curY);
                seg.Size = new Vector2(barW, segH);
                seg.Texture = nativeLampTex ?? renderer?.WhitePixel;
                seg.Colour = nativeLampTex != null ? Color4.White : GetLampColour(lampEnum);
                seg.Alpha = seg.Texture != null ? 1f : 0f;
                curY += segH;
            }
            else
            {
                seg.Alpha = 0f;
            }
        }
    }

    private void refreshHierarchyLeftPanel()
    {
        if (hierarchyHost == null)
            return;

        refreshModeHeader();

        int songsCount = hierarchyHost.TotalChartsInCurrentView;
        renderMusicNumberDigits(songsCount > 0 ? songsCount : (hSelectedNode?.ChildCount ?? 0));
        renderTimerGreenDigits(songsCount);

        var node = hSelectedNode;
        var detail = hSelectedDetail;

        if (node == null)
        {
            songBrowsingLayer.Alpha = 1f;
            folderFocusedLayer.Alpha = 0f;
            lowerWindowsContainer.Alpha = 1f;
            titleText.Text = "No Items";
            titleShadowText.Text = "No Items";
            artistMapperText.Text = "Select a root tab or search";
            artistShadowText.Text = "Select a root tab or search";
            genreText.Text = "BMS";
            genreShadowText.Text = "BMS";
            updateHierarchyJacketPopup(null);
            rebuildHierarchyDifficultyCups(null, null);
            radarCard.SetNoData();
            refreshHierarchyRivalRows(null);
            return;
        }

        if (node.IsDirectory || node.Kind == EzSongSelectHierarchyNodeKind.SectionHeader)
        {
            songBrowsingLayer.Alpha = 0f;
            folderFocusedLayer.Alpha = 1f;
            lowerWindowsContainer.Alpha = 0f;
            activeDiffStripText.Alpha = 0f;
            activeDiffStripShadow.Alpha = 0f;
            updateHierarchyJacketPopup(null);

            folderTitleBannerSprite.Texture = resolveHierarchyFolderHeaderTexture(node.Kind);
            folderLogoBannerSprite.Texture = resolveFolderBannerTexture(node.Title);

            radarCard.SetMode(isPlayerMode: true);
            radarCard.SetNoData();
            return;
        }

        songBrowsingLayer.Alpha = 1f;
        folderFocusedLayer.Alpha = 0f;
        lowerWindowsContainer.Alpha = 1f;
        radarCard.SetMode(isPlayerMode: false);

        string displayTitle = string.IsNullOrWhiteSpace(node.Title) ? "Untitled" : node.Title;
        if (node.Kind == EzSongSelectHierarchyNodeKind.MissingChart)
            displayTitle = node.CanDownload ? $"{displayTitle}  [未导入 · 可下载]" : $"{displayTitle}  [未导入]";

        string displayArtist = !string.IsNullOrWhiteSpace(node.Artist) ? node.Artist : node.Subtitle;
        string genre = !string.IsNullOrWhiteSpace(node.Genre) ? node.Genre.ToUpperInvariant() : "BMS";

        titleText.Text = displayTitle;
        titleShadowText.Text = displayTitle;
        artistMapperText.Text = displayArtist;
        artistShadowText.Text = displayArtist;
        genreText.Text = genre;
        genreShadowText.Text = genre;

        string? artPath = detail?.BannerPath ?? detail?.BackgroundPath ?? node.ArtworkPath;
        updateHierarchyJacketPopup(artPath);

        rebuildHierarchyDifficultyCups(node, detail);
        refreshHierarchyChartMetrics(node, detail);
        applyHierarchyRadar(detail);
        refreshHierarchyRivalRows(detail?.Leaderboard);

        if (infoOverlayOpen)
        {
            infoHeaderTitleText.Text = $"{node.Title}  [{node.DifficultyName}]";
            infoHeaderSubText.Text = "Local Leaderboard Snapshot  |  [ESC] Close";
            rebuildHierarchyInfoScoreList(detail?.Leaderboard);
        }
    }

    private void updateHierarchyJacketPopup(string? artworkPath)
    {
        if (string.IsNullOrWhiteSpace(artworkPath) || !File.Exists(artworkPath))
        {
            lastHierarchyArtPopupPath = null;
            focusedJacketThumb.SetArtworkPath(null);
            jacketPopupContainer.FadeOut(80, Easing.OutQuint);
            return;
        }

        bool changed = !string.Equals(lastHierarchyArtPopupPath, artworkPath, StringComparison.OrdinalIgnoreCase);
        lastHierarchyArtPopupPath = artworkPath;
        focusedJacketThumb.SetArtworkPath(artworkPath);

        if (changed || jacketPopupContainer.Alpha < 0.99f)
        {
            jacketPopupContainer.FinishTransforms();
            jacketPopupContainer.MoveToY(388f)
                                .MoveToY(360f, 167, Easing.OutQuint)
                                .FadeIn(110, Easing.OutQuint);
        }
    }

    private void rebuildHierarchyDifficultyCups(EzSongSelectHierarchyNode? selected, EzSongSelectHierarchyChartDetail? detail)
    {
        Array.Clear(cupSlotSiblings, 0, cupSlotSiblings.Length);
        selectedCupSlot = -1;
        selectedCupColorIndex = -1;

        var siblings = detail?.SiblingDifficulties;
        if (selected == null || siblings == null || siblings.Count == 0)
        {
            currentSetSiblings = Array.Empty<EzSongSelectHierarchySiblingDifficulty>();
            currentSetDiffIndex = -1;
            isDialCupMode = false;
            fixedCupsContainer.Alpha = 1f;
            dialCupViewport.Alpha = 0f;
            dialLeftHint.Alpha = 0f;
            dialRightHint.Alpha = 0f;
            activeDiffStripText.Alpha = 0f;
            activeDiffStripShadow.Alpha = 0f;
            for (int i = 0; i < 5; i++)
                diffCups[i].BindEmpty();
            return;
        }

        var ordered = siblings.ToArray();
        currentSetSiblings = ordered;
        currentSetDiffIndex = Array.FindIndex(ordered, s => s.IsCurrent || string.Equals(s.NodeId, selected.NodeId, StringComparison.Ordinal));
        if (currentSetDiffIndex < 0)
            currentSetDiffIndex = 0;

        if (ordered.Length <= 5)
        {
            isDialCupMode = false;
            fixedCupsContainer.Alpha = 1f;
            dialCupViewport.Alpha = 0f;
            dialLeftHint.Alpha = 0f;
            dialRightHint.Alpha = 0f;

            int[] assigned = assignHierarchySiblingCupSlots(ordered);
            for (int i = 0; i < ordered.Length; i++)
                cupSlotSiblings[assigned[i]] = ordered[i];

            for (int slot = 0; slot < 5; slot++)
            {
                var sib = cupSlotSiblings[slot];
                if (sib != null)
                {
                    bool isSel = sib.IsCurrent || string.Equals(sib.NodeId, selected.NodeId, StringComparison.Ordinal);
                    if (isSel)
                    {
                        selectedCupSlot = slot;
                        selectedCupColorIndex = Math.Clamp(sib.DifficultyTier, 0, diff_slot_colours.Length - 1);
                    }
                    diffCups[slot].BindHierarchySibling(sib, isSel, overrideCupType: Math.Clamp(sib.DifficultyTier, 0, 4));
                }
                else
                {
                    diffCups[slot].BindEmpty();
                }
            }
        }
        else
        {
            isDialCupMode = true;
            fixedCupsContainer.Alpha = 0f;
            dialCupViewport.Alpha = 1f;

            while (dialCups.Count < ordered.Length)
            {
                int diffIdx = dialCups.Count;
                var cup = new Iidx33DiffCupSlot(this, 1)
                {
                    Position = new Vector2(80f + diffIdx * 130f, 106f),
                    OnSelected = () =>
                    {
                        if (isHierarchyMode && diffIdx >= 0 && diffIdx < currentSetSiblings.Length)
                        {
                            playSfx("diff_change");
                            hierarchyHost?.SelectSiblingDifficulty(currentSetSiblings[diffIdx].NodeId);
                        }
                        else if (diffIdx >= 0 && diffIdx < currentSetDifficulties.Length)
                        {
                            selectDifficultyByIndex(diffIdx);
                        }
                    },
                };
                dialCups.Add(cup);
                dialCupTrack.Add(cup);
            }

            int windowStart = Math.Clamp(currentSetDiffIndex - 2, 0, ordered.Length - 5);
            selectedCupSlot = Math.Clamp(currentSetDiffIndex - windowStart, 0, 4);

            for (int i = 0; i < dialCups.Count; i++)
            {
                if (i < ordered.Length)
                {
                    var sib = ordered[i];
                    bool isSel = i == currentSetDiffIndex;
                    int cupType = Math.Clamp(sib.DifficultyTier, 0, 4);
                    if (isSel)
                        selectedCupColorIndex = cupType;
                    dialCups[i].BindHierarchySibling(sib, isSel, overrideCupType: cupType);
                }
                else
                {
                    dialCups[i].BindEmpty();
                    dialCups[i].Alpha = 0f;
                }
            }

            dialCupTrack.Width = MathF.Max(680f, ordered.Length * 130f + 160f);
            dialCupTrack.FinishTransforms();
            dialCupTrack.MoveToX(-windowStart * 130f, 165, Easing.OutQuint);
            dialLeftHint.Alpha = windowStart > 0 ? 0.92f : 0f;
            dialRightHint.Alpha = windowStart < ordered.Length - 5 ? 0.92f : 0f;
        }

        if (selectedCupSlot >= 0)
        {
            var cur = ordered[currentSetDiffIndex];
            int colorIdx = Math.Clamp(selectedCupColorIndex >= 0 ? selectedCupColorIndex : cur.DifficultyTier, 0, diff_slot_colours.Length - 1);
            string keyPrefix = cur.KeyCount > 0 ? $"{cur.KeyCount}K  ·  " : string.Empty;
            string pageHint = ordered.Length > 5 ? $"  ({currentSetDiffIndex + 1}/{ordered.Length})" : string.Empty;
            string lvDisplay = !string.IsNullOrWhiteSpace(cur.LevelText) ? cur.LevelText : cur.LevelValue.ToString(CultureInfo.InvariantCulture);
            string strip = $"{keyPrefix}{cur.DifficultyName}  LV {lvDisplay}{pageHint}";
            activeDiffStripText.Text = strip;
            activeDiffStripShadow.Text = strip;
            activeDiffStripText.Colour = diff_slot_colours[colorIdx];
            activeDiffStripText.Alpha = 1f;
            activeDiffStripShadow.Alpha = 1f;
        }
        else
        {
            activeDiffStripText.Alpha = 0f;
            activeDiffStripShadow.Alpha = 0f;
        }
    }

    private static int[] assignHierarchySiblingCupSlots(EzSongSelectHierarchySiblingDifficulty[] ordered)
    {
        int n = ordered.Length;
        int[] slots = new int[n];
        for (int i = 0; i < n; i++)
            slots[i] = Math.Clamp(ordered[i].DifficultyTier, 0, 4);

        for (int i = 0; i < n; i++)
        {
            int minSlot = i == 0 ? 0 : slots[i - 1] + 1;
            int maxSlot = 5 - (n - i);
            slots[i] = Math.Clamp(slots[i], minSlot, maxSlot);
        }

        for (int i = n - 2; i >= 0; i--)
        {
            if (slots[i] >= slots[i + 1])
                slots[i] = slots[i + 1] - 1;
        }

        return slots;
    }

    private void stepHierarchySiblingDifficulty(int delta)
    {
        if (hierarchyHost == null || currentSetSiblings.Length <= 1)
            return;

        int next = (currentSetDiffIndex + delta + currentSetSiblings.Length) % currentSetSiblings.Length;
        if (next == currentSetDiffIndex)
            return;

        playSfx("diff_change");
        hierarchyHost.SelectSiblingDifficulty(currentSetSiblings[next].NodeId);
    }

    private void refreshHierarchyChartMetrics(EzSongSelectHierarchyNode node, EzSongSelectHierarchyChartDetail? detail)
    {
        renderBpmDigits((int)Math.Round(node.Bpm));

        var ts = TimeSpan.FromMilliseconds(Math.Max(0, node.DurationMs));
        string keyLabel = node.KeyCount > 0 ? $"{node.KeyCount}K  ·  " : string.Empty;
        string lvLabel = !string.IsNullOrWhiteSpace(node.LevelText) ? node.LevelText : (node.LevelValue > 0 ? node.LevelValue.ToString(CultureInfo.InvariantCulture) : "--");
        string bpmRange = node.MinBpm > 0 && node.MaxBpm > node.MinBpm + 0.5
            ? $"  ·  BPM {node.MinBpm:0}-{node.MaxBpm:0}"
            : string.Empty;
        string stats = $"{keyLabel}NOTES {node.NoteCount}  ·  {(int)ts.TotalMinutes}:{ts.Seconds:D2}  ·  LV {lvLabel}{bpmRange}";
        chartStatsText.Text = stats;
        chartStatsShadowText.Text = stats;

        var best = detail?.BestScore;
        if (best.HasValue)
        {
            var s = best.Value;
            string lvKey = s.BestDjLevel.ToLowerInvariant();
            scoreDjLevelSprite.Texture = getSelectTex($"status/lv_{lvKey}s.png") ?? getSelectTex($"mselect/visual_djlevel_{lvKey}.png");
            scoreDjLevelSprite.Alpha = 1f;

            renderSpDigits(scoreExDigitsContainer, s.BestExScore.ToString(CultureInfo.InvariantCulture));
            renderSpDigits(scoreMissDigitsContainer, s.BestMissCount.HasValue ? s.BestMissCount.Value.ToString(CultureInfo.InvariantCulture) : "--");

            double exRatio = s.MaxExScore > 0 ? Math.Clamp((double)s.BestExScore / s.MaxExScore, 0.0, 1.0) : Math.Clamp(s.BestAccuracy, 0.0, 1.0);
            scoreExtraMetaText.Text = $"{s.BestAccuracy * 100.0:0.00}%   PLAYS {s.PlayCount}";

            bool isFc = s.BestLamp == EzIidxClearLamp.FullCombo;
            string barTex = s.BestDjLevel switch
            {
                "AAA" => isFc ? "status/data_aaa_fc_bar.png" : "status/data_aaa_bar.png",
                "AA" => isFc ? "status/data_aa_fc_bar.png" : "status/data_aa_bar.png",
                "A" => isFc ? "status/data_a_fc_bar.png" : "status/data_a_bar.png",
                _ => isFc ? "status/data_bcdef_fc_bar.png" : "status/data_bcdef_bar.png",
            };
            scoreGaugeFillSprite.Texture = getSelectTex(barTex) ?? getSelectTex("status/data_aaa_bar.png");
            scoreGaugeFillClip.ResizeWidthTo((float)(442.0 * exRatio), 180, Easing.OutQuint);
        }
        else
        {
            scoreDjLevelSprite.Alpha = 0f;
            renderSpDigits(scoreExDigitsContainer, "----");
            renderSpDigits(scoreMissDigitsContainer, "--");
            scoreExtraMetaText.Text = "NO PLAY  ·  0 PLAYS";
            scoreGaugeFillClip.ResizeWidthTo(0f, 140, Easing.OutQuint);
        }
    }

    private void applyHierarchyRadar(EzSongSelectHierarchyChartDetail? detail)
    {
        var ratios = detail?.NotesRadarRatios;
        if (ratios == null || ratios.Count < 6)
        {
            radarCard.SetNoData();
            return;
        }

        // ISongSelectHierarchyHost 六轴顺序对齐 NOTES RADAR: NOTES, PEAK, SCRATCH, SOF-LAN, CHARGE, CHORD
        radarCard.SetValues(
            notes: Math.Clamp(ratios[0], 0.08f, 1f),
            chord: Math.Clamp(ratios[5], 0.08f, 1f),
            peak: Math.Clamp(ratios[1], 0.08f, 1f),
            charge: Math.Clamp(ratios[4], 0.08f, 1f),
            scratch: Math.Clamp(ratios[2], 0.08f, 1f),
            sofLan: Math.Clamp(ratios[3], 0.08f, 1f));
    }

    private void refreshHierarchyRivalRows(IReadOnlyList<EzSongSelectHierarchyLeaderboardEntry>? entries)
    {
        int count = entries?.Count ?? 0;
        rivalEmptyHintText.Alpha = count == 0 ? 1f : 0f;

        for (int i = 0; i < rivalRows.Length; i++)
        {
            if (entries != null && i < count)
                rivalRows[i].BindHierarchyEntry(entries[i]);
            else
                rivalRows[i].BindEmpty();
        }
    }

    private void rebuildHierarchyInfoScoreList(IReadOnlyList<EzSongSelectHierarchyLeaderboardEntry>? entries)
    {
        infoScoreListFlow.Clear();
        if (entries == null || entries.Count == 0)
        {
            infoScoreListFlow.Add(new OsuSpriteText
            {
                Margin = new MarginPadding { Top = 40f, Left = 20f },
                Text = "NO SCORES RECORDED FOR THIS CHART YET",
                Font = OsuFont.Default.With(size: 24f, weight: FontWeight.SemiBold),
                Colour = new Color4(175, 204, 232, 220),
            });
            return;
        }

        foreach (var entry in entries.Take(30))
        {
            string missStr = entry.MissCount.HasValue ? entry.MissCount.Value.ToString(CultureInfo.InvariantCulture) : "--";
            infoScoreListFlow.Add(new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 46f,
                Children = new Drawable[]
                {
                    new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Texture = getSelectTex("status/rival_sco_bar.png"),
                        Alpha = entry.RankPosition % 2 == 1 ? 0.52f : 0.34f,
                    },
                    new Sprite
                    {
                        Position = new Vector2(12f, 12f),
                        Size = new Vector2(96f, 22f),
                        FillMode = FillMode.Fit,
                        Texture = getSelectTex($"status/{GetRivalLampTextureName(entry.Lamp)}"),
                    },
                    new OsuSpriteText
                    {
                        Position = new Vector2(120f, 11f),
                        Text = $"#{entry.RankPosition}",
                        Font = OsuFont.Default.With(size: 22f, weight: FontWeight.Bold),
                        Colour = entry.RankPosition == 1 ? new Color4(255, 218, 96, 255) : Color4.White,
                    },
                    new TruncatingSpriteText
                    {
                        Position = new Vector2(182f, 12f),
                        MaxWidth = 220f,
                        Text = string.IsNullOrWhiteSpace(entry.PlayerName) ? "PLAYER" : entry.PlayerName,
                        Font = OsuFont.Default.With(size: 20f, weight: FontWeight.SemiBold),
                        Colour = Color4.White,
                    },
                    new Sprite
                    {
                        Position = new Vector2(416f, 12f),
                        Size = new Vector2(68f, 22f),
                        FillMode = FillMode.Fit,
                        Texture = getSelectTex($"status/rival_{entry.DjLevel.ToLowerInvariant()}.png"),
                    },
                    new OsuSpriteText
                    {
                        Position = new Vector2(500f, 12f),
                        Text = $"EX {entry.ExScore:N0}  ({entry.Accuracy * 100.0:0.00}%)",
                        Font = OsuFont.Default.With(size: 20f, weight: FontWeight.Bold),
                        Colour = new Color4(190, 238, 255, 255),
                    },
                    new OsuSpriteText
                    {
                        Position = new Vector2(784f, 13f),
                        Text = $"MISS {missStr}  |  {entry.AchievedAt:yyyy-MM-dd}",
                        Font = OsuFont.Default.With(size: 17f, weight: FontWeight.Medium),
                        Colour = new Color4(220, 234, 248, 235),
                    },
                },
            });
        }
    }

    internal Texture? GetHierarchyFolderBarTexture(EzSongSelectHierarchyNodeKind kind)
    {
        string file = kind switch
        {
            EzSongSelectHierarchyNodeKind.Table => "mselect/so_b_version.png",
            EzSongSelectHierarchyNodeKind.Level => "mselect/so_b_difficulty.png",
            EzSongSelectHierarchyNodeKind.Command => "mselect/so_b_djlevel.png",
            EzSongSelectHierarchyNodeKind.Search => "mselect/so_b_alphabet.png",
            EzSongSelectHierarchyNodeKind.Course => "mselect/so_b_all.png",
            EzSongSelectHierarchyNodeKind.RandomAction => "mselect/so_b_all.png",
            _ => "mselect/so_b_version.png",
        };
        return getSelectTex(file) ?? getSelectTex("mselect/so_b_version.png") ?? getSelectTex("mselect/so_b_all.png");
    }

    private Texture? resolveHierarchyFolderHeaderTexture(EzSongSelectHierarchyNodeKind kind)
    {
        string file = kind switch
        {
            EzSongSelectHierarchyNodeKind.Level => "ss_difficulty.png",
            EzSongSelectHierarchyNodeKind.Search => "ss_alphabet.png",
            EzSongSelectHierarchyNodeKind.Command => "ss_notes_radar.png",
            EzSongSelectHierarchyNodeKind.Course => "ss_favorite.png",
            _ => "ss_version.png",
        };
        return getLocalizedSelectTex(file) ?? getLocalizedSelectTex("ss_version.png");
    }

    internal static string MapTierToDifficultyPrefix(int tier) => Math.Clamp(tier, 0, 4) switch
    {
        0 => "g",
        1 => "b",
        2 => "y",
        3 => "a",
        _ => "m",
    };

    private sealed class LocalFileByteStore : IResourceStore<byte[]>
    {
        public byte[]? Get(string name)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(name) && File.Exists(name) ? File.ReadAllBytes(name) : null;
            }
            catch
            {
                return null;
            }
        }

        public Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default) =>
            Task.Run(() => Get(name), cancellationToken);

        public Stream? GetStream(string name)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(name) && File.Exists(name) ? File.OpenRead(name) : null;
            }
            catch
            {
                return null;
            }
        }

        public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

        public void Dispose()
        {
        }
    }

    internal Texture? LoadLocalArtworkTexture(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || renderer == null || gameHost == null)
            return null;

        if (hierarchyArtCache.TryGetValue(filePath, out var cached))
            return cached;

        if (!File.Exists(filePath))
        {
            hierarchyArtCache[filePath] = null;
            return null;
        }

        try
        {
            localFileTextureLoader ??= gameHost.CreateTextureLoaderStore(new LocalFileByteStore());
            TextureUpload? upload = localFileTextureLoader?.Get(filePath);
            if (upload == null || upload.Width <= 0 || upload.Height <= 0)
            {
                upload?.Dispose();
                hierarchyArtCache[filePath] = null;
                return null;
            }

            Texture tex = renderer.CreateTexture(upload.Width, upload.Height);
            tex.SetData(upload);

            const int max_cached_artwork = 64;
            while (hierarchyArtOrder.Count >= max_cached_artwork)
            {
                string oldKey = hierarchyArtOrder.Dequeue();
                if (hierarchyArtCache.Remove(oldKey, out var oldTex))
                    oldTex?.Dispose();
            }

            hierarchyArtCache[filePath] = tex;
            hierarchyArtOrder.Enqueue(filePath);
            return tex;
        }
        catch
        {
            hierarchyArtCache[filePath] = null;
            return null;
        }
    }

    #endregion

    private void loadPreviewManifest(string? previewsDir)
    {
        previewByTrackId.Clear();
        previewByTitle.Clear();
        previewManifestLoaded = false;

        if (string.IsNullOrWhiteSpace(previewsDir) || !Directory.Exists(previewsDir))
            return;

        string manifestPath = Path.Combine(previewsDir, "preview_manifest.csv");
        if (!File.Exists(manifestPath))
            return;

        try
        {
            using var reader = new StreamReader(manifestPath, Encoding.UTF8);
            string? header = reader.ReadLine();
            if (header == null)
                return;

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var cols = parseCsvLine(line);
                if (cols.Count < 6)
                    continue;

                string trackId = cols[0].Trim();
                string title = cols[1].Trim();
                string status = cols[4].Trim();
                if (string.IsNullOrEmpty(trackId))
                    continue;

                string mp3Path = Path.Combine(previewsDir, $"{trackId}_pre.mp3");
                bool isValid = string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase) && File.Exists(mp3Path);
                var entry = new PreviewManifestEntry(trackId, isValid, mp3Path);

                previewByTrackId[trackId] = entry;
                if (!string.IsNullOrEmpty(title))
                {
                    string norm = normalizePreviewTitle(title);
                    if (!string.IsNullOrEmpty(norm) && !previewByTitle.ContainsKey(norm))
                        previewByTitle[norm] = entry;
                }
            }

            previewManifestLoaded = true;
        }
        catch
        {
            previewManifestLoaded = false;
        }
    }

    private static List<string> parseCsvLine(string line)
    {
        var result = new List<string>(16);
        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }

        result.Add(sb.ToString());
        return result;
    }

    private static string normalizePreviewTitle(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var sb = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (!char.IsWhiteSpace(c))
                sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString();
    }

    private bool tryResolveIidxPreview(BeatmapInfo beatmap, out PreviewManifestEntry entry)
    {
        entry = default;
        if (!previewManifestLoaded)
            return false;

        string t1 = normalizePreviewTitle(beatmap.Metadata.Title);
        if (!string.IsNullOrEmpty(t1) && previewByTitle.TryGetValue(t1, out entry))
            return true;

        string t2 = normalizePreviewTitle(beatmap.Metadata.TitleUnicode);
        if (!string.IsNullOrEmpty(t2) && previewByTitle.TryGetValue(t2, out entry))
            return true;

        // 支持 Source/Tags 中携带 5 位 IIDX 曲目 ID（如 30000..33999）精确命中
        string? src = beatmap.Metadata.Source;
        if (!string.IsNullOrWhiteSpace(src) && previewByTrackId.TryGetValue(src.Trim(), out entry))
            return true;

        return false;
    }

    private static string getSongPreviewKey(BeatmapInfo beatmap)
    {
        if (beatmap.BeatmapSet != null && beatmap.BeatmapSet.ID != Guid.Empty)
            return beatmap.BeatmapSet.ID.ToString("N");

        return $"{beatmap.Metadata.Title}|{beatmap.Metadata.AudioFile}";
    }

    private void cancelPendingPreviewDebounce()
    {
        previewDebounce?.Cancel();
        previewDebounce = null;
    }

    private static string getHierarchyPreviewKey(EzSongSelectHierarchyNode node)
        => !string.IsNullOrEmpty(node.ContentHash) ? node.ContentHash : node.NodeId;

    private void scheduleHierarchySongPreview(EzSongSelectHierarchyNode? node)
    {
        cancelPendingPreviewDebounce();

        if (!isThemeActive || !(hierarchyHost?.IsScreenActive ?? false))
            return;

        if (node == null || node.Kind != EzSongSelectHierarchyNodeKind.Chart || infoOverlayOpen || sortMenuOpen || searchBarVisible)
        {
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: true);
            return;
        }

        string songKey = getHierarchyPreviewKey(node);
        string nodeId = node.NodeId;

        // 严格遵循拍板规则：光标停止移动 250ms 后触发当前曲目试听
        previewDebounce = Scheduler.AddDelayed(() =>
        {
            previewDebounce = null;
            if (IsDisposed || !isThemeActive || !(hierarchyHost?.IsScreenActive ?? false))
                return;

            if (infoOverlayOpen || sortMenuOpen || searchBarVisible)
                return;

            var current = hierarchyHost?.SelectedNode;
            if (current == null || current.Kind != EzSongSelectHierarchyNodeKind.Chart)
                return;

            if (!string.Equals(current.NodeId, nodeId, StringComparison.Ordinal))
                return;

            hierarchyHost?.RequestThemeSongPreview(songKey, externalPreviewPath: null, fallbackDurationSec: 10.0);
        }, 250);
    }

    private void scheduleSongPreviewForCurrentFocus(BeatmapInfo? target)
    {
        cancelPendingPreviewDebounce();

        if (!isThemeActive || !(themeHost?.IsScreenActive ?? false))
            return;

        if (!hasUserMovedCursor || isFolderFocused || target == null || infoOverlayOpen || sortMenuOpen || searchBarVisible)
        {
            if (isFolderFocused)
                themeHost?.CancelThemeSongPreview(clearCompletedState: true);
            return;
        }

        string songKey = getSongPreviewKey(target);
        var capturedTarget = target;

        // 严格遵循拍板规则：光标停止移动 250ms 后触发当前曲目试听
        previewDebounce = Scheduler.AddDelayed(() =>
        {
            previewDebounce = null;
            if (IsDisposed || !isThemeActive || !(themeHost?.IsScreenActive ?? false))
                return;

            if (isFolderFocused || infoOverlayOpen || sortMenuOpen || searchBarVisible)
                return;

            if (currentDisplayBeatmap == null || !string.Equals(getSongPreviewKey(currentDisplayBeatmap), songKey, StringComparison.Ordinal))
                return;

            if (tryResolveIidxPreview(capturedTarget, out var manifestEntry))
            {
                if (manifestEntry.IsValid)
                    themeHost?.RequestThemeSongPreview(manifestEntry.TrackId, manifestEntry.FilePath);
                else
                    themeHost?.SuppressThemeSongPreviewForMissingTrack(manifestEntry.TrackId);
            }
            else
            {
                themeHost?.RequestThemeSongPreview(songKey, externalPreviewPath: null, fallbackDurationSec: 10.0);
            }
        }, 250);
    }

    private void onLocalScoresInvalidated() => Schedule(() =>
    {
        if (IsDisposed)
            return;
        if (deferRefreshDuringTransition)
        {
            pendingTransitionScoresRefresh = true;
            return;
        }
        refreshPlayerSummary();
        refreshVisibleRows();
        refreshCurrentChartMetrics();
        rebuildClearVisualizationBar();
    });

    private void onBeatmapOrRulesetChanged() => Schedule(() =>
    {
        if (IsDisposed || !isThemeActive)
            return;

        if (deferRefreshDuringTransition)
        {
            pendingTransitionItemsRefresh = true;
            pendingTransitionScoresRefresh = true;
            return;
        }

        int curRulesetId = ruleset.Value.OnlineID;
        bool rulesetChanged = curRulesetId != lastRulesetOnlineId;
        lastRulesetOnlineId = curRulesetId;

        bool displayChanged = false;
        if (!workingBeatmap.IsDefault)
        {
            // 本体唯一账本：绑定回流单向回拉光标；仅在聚焦行与展示曲目均已一致时视为自身回声跳过
            var currentInfo = workingBeatmap.Value.BeatmapInfo;
            bool rowMatches = focusedIndex >= 0 && focusedIndex < items.Count
                && currentDisplayBeatmap != null
                && currentDisplayBeatmap.Equals(currentInfo)
                && items[focusedIndex].Model switch
                {
                    GroupedBeatmap fg => fg.Beatmap.Equals(currentInfo),
                    GroupedBeatmapSet fgs => fgs.BeatmapSet.Equals(currentInfo.BeatmapSet),
                    _ => false,
                };

            if (!rowMatches && (!isFolderFocused || currentDisplayBeatmap == null))
            {
                currentDisplayBeatmap = currentInfo;
                syncFocusedIndexToBeatmap(currentInfo);
                if (focusedIndex >= 0 && focusedIndex < items.Count)
                    focusedModel = items[focusedIndex].Model;
                displayChanged = true;
            }
        }

        if (!displayChanged && !rulesetChanged)
            return;

        refreshModeHeader();
        refreshLeftPanel();
        refreshVisibleRows();
    });

    private void refreshFromHostItems()
    {
        if (IsDisposed || themeHost == null)
            return;

        if (!refreshingTransitionData && deferRefreshDuringTransition)
        {
            pendingTransitionItemsRefresh = true;
            return;
        }

        rawItems = themeHost.GetCarouselItems();
        filteredSetBeatmaps.Clear();
        filteredSetDefaultPick.Clear();

        bool hasSetHeaders = false;
        for (int i = 0; i < rawItems.Count; i++)
        {
            object m = rawItems[i].Model;
            if (m is GroupedBeatmapSet)
            {
                hasSetHeaders = true;
            }
            else if (m is GroupedBeatmap gb && gb.Beatmap.BeatmapSet != null)
            {
                Guid setId = gb.Beatmap.BeatmapSet.ID;
                if (!filteredSetBeatmaps.TryGetValue(setId, out var list))
                {
                    list = new List<BeatmapInfo>();
                    filteredSetBeatmaps[setId] = list;
                }

                if (!list.Any(b => b.ID == gb.Beatmap.ID))
                    list.Add(gb.Beatmap);
            }
        }

        var visible = new List<CarouselItem>(rawItems.Count);
        for (int i = 0; i < rawItems.Count; i++)
        {
            var item = rawItems[i];
            if (!item.IsVisible)
                continue;

            // 曲包分组模式下仅保留分组头与曲包头（难度通过左侧五档果汁杯切换，避免切曲包时列表行数抖动）
            if (hasSetHeaders && item.Model is GroupedBeatmap)
                continue;

            visible.Add(item);
        }

        applyCupAlignedListOrdering(visible, hasSetHeaders);

        items = visible;

        if (items.Count == 0)
        {
            focusedIndex = -1;
            focusedModel = null;
            isFolderFocused = false;
            refreshVisibleRows();
            refreshLeftPanel();
            rebuildClearVisualizationBar();
            return;
        }

        // 光标单一回拉通道：只信宿主当前选中，展示缓存不再参与定位
        var targetBeatmap = themeHost.CurrentGroupedBeatmap?.Beatmap
                            ?? (workingBeatmap.IsDefault ? null : workingBeatmap.Value.BeatmapInfo);

        focusedIndex = -1;
        if (targetBeatmap != null)
            syncFocusedIndexToBeatmap(targetBeatmap);

        if (focusedIndex < 0 || focusedIndex >= items.Count)
            focusedIndex = findFirstSelectableIndex();

        focusedModel = focusedIndex >= 0 && focusedIndex < items.Count ? items[focusedIndex].Model : null;

        bool wasFolder = isFolderFocused;
        updateFocusDerivedState(triggerHostSelect: false);
        if ((wasFolder || pendingFolderExpandPreview) && !isFolderFocused && currentDisplayBeatmap != null)
        {
            pendingFolderExpandPreview = false;
            hasUserMovedCursor = true;
            scheduleSongPreviewForCurrentFocus(currentDisplayBeatmap);
        }
        else if (isFolderFocused)
        {
            pendingFolderExpandPreview = false;
        }
        refreshVisibleRows();
        refreshLeftPanel();
        rebuildClearVisualizationBar();
    }

    private int findFirstSelectableIndex()
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Model is GroupedBeatmap or GroupedBeatmapSet)
                return i;
        }

        return items.Count > 0 ? 0 : -1;
    }

    private void applyCupAlignedListOrdering(List<CarouselItem> visible, bool hasSetHeaders)
    {
        if (visible.Count <= 1 || themeHost == null)
            return;

        if (themeHost.SortMode == SortMode.Difficulty)
        {
            int dir = themeHost.SortDirection == SortDirection.Descending ? -1 : 1;
            int segStart = 0;

            while (segStart < visible.Count)
            {
                if (visible[segStart].Model is GroupDefinition)
                {
                    segStart++;
                    continue;
                }

                int segEnd = segStart + 1;
                while (segEnd < visible.Count && visible[segEnd].Model is not GroupDefinition)
                    segEnd++;

                int segLen = segEnd - segStart;
                if (segLen > 1)
                {
                    visible.Sort(segStart, segLen, Comparer<CarouselItem>.Create((x, y) =>
                    {
                        BeatmapInfo? bx = extractRepresentativeBeatmapForList(x);
                        BeatmapInfo? by = extractRepresentativeBeatmapForList(y);
                        if (bx == null && by == null)
                            return 0;
                        if (bx == null)
                            return 1;
                        if (by == null)
                            return -1;

                        int cmp = CompareBeatmapsByCupOrder(bx, by);
                        if (cmp != 0)
                            return cmp * dir;

                        return string.Compare(bx.Metadata.Title, by.Metadata.Title, StringComparison.OrdinalIgnoreCase) * dir;
                    }));
                }

                segStart = segEnd;
            }

            return;
        }

        // 非按难度排序且列表展开为单谱行时，将同曲包相邻难度的顺序与左侧杯子顺序同步
        if (!hasSetHeaders)
        {
            int runStart = 0;
            while (runStart < visible.Count)
            {
                if (visible[runStart].Model is not GroupedBeatmap firstGb || firstGb.Beatmap.BeatmapSet == null)
                {
                    runStart++;
                    continue;
                }

                Guid setId = firstGb.Beatmap.BeatmapSet.ID;
                int runEnd = runStart + 1;
                while (runEnd < visible.Count
                       && visible[runEnd].Model is GroupedBeatmap nextGb
                       && nextGb.Beatmap.BeatmapSet != null
                       && nextGb.Beatmap.BeatmapSet.ID == setId)
                {
                    runEnd++;
                }

                int runLen = runEnd - runStart;
                if (runLen > 1)
                {
                    visible.Sort(runStart, runLen, Comparer<CarouselItem>.Create((x, y) =>
                        CompareBeatmapsByCupOrder(((GroupedBeatmap)x.Model).Beatmap, ((GroupedBeatmap)y.Model).Beatmap)));
                }

                runStart = runEnd;
            }
        }
    }

    private BeatmapInfo? extractRepresentativeBeatmapForList(CarouselItem item) => item.Model switch
    {
        GroupedBeatmap gb => gb.Beatmap,
        GroupedBeatmapSet gs => pickBestDifficultyInSet(gs.BeatmapSet, null),
        _ => null,
    };

    internal static int CompareBeatmapsByCupOrder(BeatmapInfo a, BeatmapInfo b)
    {
        int cmp = ResolveIidxDisplayLevel(a.StarRating, a.DifficultyName)
            .CompareTo(ResolveIidxDisplayLevel(b.StarRating, b.DifficultyName));
        if (cmp != 0)
            return cmp;

        cmp = MapDifficultySlotIndex(a.StarRating, a.DifficultyName)
            .CompareTo(MapDifficultySlotIndex(b.StarRating, b.DifficultyName));
        if (cmp != 0)
            return cmp;

        cmp = a.StarRating.CompareTo(b.StarRating);
        if (cmp != 0)
            return cmp;

        return string.Compare(a.DifficultyName, b.DifficultyName, StringComparison.OrdinalIgnoreCase);
    }

    private void syncFocusedIndexToBeatmap(BeatmapInfo beatmap)
    {
        if (items.Count == 0)
            return;

        int setFallback = -1;

        for (int i = 0; i < items.Count; i++)
        {
            switch (items[i].Model)
            {
                case GroupedBeatmap gb when gb.Beatmap.Equals(beatmap):
                    focusedIndex = i;
                    return;

                case GroupedBeatmapSet gs when setFallback < 0 && gs.BeatmapSet.Equals(beatmap.BeatmapSet):
                    setFallback = i;
                    break;
            }
        }

        if (setFallback >= 0)
            focusedIndex = setFallback;
    }

    private void moveFocus(int delta)
    {
        if (isHierarchyMode)
        {
            if (hierarchyHost != null && hNodes.Count > 0)
            {
                playSfx("turn");
                cancelPendingPreviewDebounce();
                hierarchyHost.CancelThemeSongPreview(clearCompletedState: false);
                hierarchyHost.MoveSelection(delta);
            }
            return;
        }

        if (items.Count == 0)
            return;

        int next = focusedIndex < 0 ? 0 : focusedIndex + delta;
        next = ((next % items.Count) + items.Count) % items.Count;
        setFocusedIndex(next, triggerHostSelect: true);
    }

    private void setFocusedIndex(int index, bool triggerHostSelect)
    {
        if (items.Count == 0)
            return;

        index = Math.Clamp(index, 0, items.Count - 1);
        bool changed = index != focusedIndex;
        focusedIndex = index;
        focusedModel = items[index].Model;

        if (changed && triggerHostSelect)
        {
            hasUserMovedCursor = true;
            playSfx("turn");
        }

        triggerCursorSlideAnimation();
        updateFocusDerivedState(triggerHostSelect, changed);
        refreshVisibleRows();
        refreshLeftPanel();
    }

    private void updateFocusDerivedState(bool triggerHostSelect, bool userMoved = false)
    {
        if (focusedIndex < 0 || focusedIndex >= items.Count)
        {
            isFolderFocused = false;
            scheduleSongPreviewForCurrentFocus(null);
            return;
        }

        object model = items[focusedIndex].Model;

        if (model is GroupDefinition)
        {
            isFolderFocused = true;
            breadcrumbActivePosSprite.X = 188f; // Folder 高亮
            lastPreviewSongSetId = Guid.Empty;
            lastPreviewAudioKey = null;
            scheduleSongPreviewForCurrentFocus(null);
            return;
        }

        isFolderFocused = false;
        breadcrumbActivePosSprite.X = 356f; // Songs 高亮

        Guid prevSetId = lastPreviewSongSetId;
        BeatmapInfo? picked = null;

        if (model is GroupedBeatmap gb)
        {
            picked = gb.Beatmap;
            currentDisplayBeatmap = picked;
            if (triggerHostSelect)
                themeHost?.SelectBeatmap(gb);
        }
        else if (model is GroupedBeatmapSet gs)
        {
            BeatmapInfo? pick = pickBestDifficultyInSet(gs.BeatmapSet, currentDisplayBeatmap);
            if (pick != null)
            {
                picked = pick;
                currentDisplayBeatmap = pick;
                if (triggerHostSelect)
                    themeHost?.SelectBeatmapInfo(pick, gs.Group);
            }
        }

        Guid newSetId = picked?.BeatmapSet?.ID ?? Guid.Empty;
        string? newSongKey = picked != null ? getSongPreviewKey(picked) : null;
        bool songChanged = !string.Equals(newSongKey, lastPreviewAudioKey, StringComparison.Ordinal);

        if (picked != null && userMoved && triggerHostSelect && prevSetId != Guid.Empty && newSetId != prevSetId)
            triggerMusicChangeBurst(alpha: 0.65f);

        lastPreviewSongSetId = newSetId;
        lastPreviewAudioKey = newSongKey;

        if (triggerHostSelect && hasUserMovedCursor && (userMoved || songChanged))
            scheduleSongPreviewForCurrentFocus(picked);
    }

    private void refreshVisibleRows()
    {
        int count = items.Count;

        // 按 itemIndex 复用已绑定行：滚 1 格时 13 行仅移动 Y 坐标并保留已加载曲绘，只重绑 1 条新入屏行（~93% 降开销）
        Span<int> targetItemIndices = stackalloc int[visible_rows];
        Span<bool> targetHideText = stackalloc bool[visible_rows];

        for (int row = 0; row < visible_rows; row++)
        {
            if (count == 0)
            {
                targetItemIndices[row] = -1;
                targetHideText[row] = false;
                continue;
            }

            int offset = row - cursor_anchor_row;
            int itemIndex;

            if (count >= visible_rows)
            {
                itemIndex = ((focusedIndex + offset) % count + count) % count;
            }
            else
            {
                itemIndex = focusedIndex + offset;
                if (itemIndex < 0 || itemIndex >= count)
                    itemIndex = -1;
            }

            targetItemIndices[row] = itemIndex;
            targetHideText[row] = itemIndex == focusedIndex && row == cursor_anchor_row;
        }

        Span<int> matchedPoolSlot = stackalloc int[visible_rows];
        Span<bool> poolUsed = stackalloc bool[visible_rows];
        matchedPoolSlot.Fill(-1);

        // 第一遍：精确复用已绑定同一 itemIndex 且无折叠冲突的行
        for (int row = 0; row < visible_rows; row++)
        {
            int targetIdx = targetItemIndices[row];
            if (targetIdx < 0)
                continue;

            object targetModel = items[targetIdx].Model;
            for (int p = 0; p < visible_rows; p++)
            {
                if (poolUsed[p])
                    continue;

                var candidate = listRows[p];
                if (candidate.BoundItemIndex == targetIdx && ReferenceEquals(candidate.BoundModel, targetModel))
                {
                    poolUsed[p] = true;
                    matchedPoolSlot[row] = p;
                    break;
                }
            }
        }

        // 第二遍：为空缺行分配未使用的池槽并定位 Y + 更新点击行号
        int nextFree = 0;
        for (int row = 0; row < visible_rows; row++)
        {
            int slot = matchedPoolSlot[row];
            bool reused = slot >= 0;
            if (!reused)
            {
                while (nextFree < visible_rows && poolUsed[nextFree])
                    nextFree++;

                slot = nextFree;
                poolUsed[slot] = true;
            }

            var rowDrawable = listRows[slot];
            rowDrawable.Y = row * row_height;
            rowDrawable.BoundRowIndex = row;

            int targetIdx = targetItemIndices[row];
            if (targetIdx < 0)
            {
                rowDrawable.BindEmpty();
            }
            else if (reused)
            {
                rowDrawable.SetHideTextForCursorOverlay(targetHideText[row]);
            }
            else
            {
                rowDrawable.BindItem(items[targetIdx], targetIdx, hideTextForCursorOverlay: targetHideText[row]);
            }
        }

        if (count > 0 && focusedIndex >= 0 && focusedIndex < count)
        {
            focusedRowOverlay.BindItem(items[focusedIndex], currentDisplayBeatmap);
            focusedRowOverlay.Alpha = 1f;
            // x_music_sel 滑入播放期间静态框保持隐藏（播完后由 Update 交回），防止双框叠影
            listCursorBase.Alpha = cursorSlideClipPlayer is { IsPlaying: true } ? 0f : 1f;
            listCursorGlow.Alpha = 0.72f;
            if (cursorArrowsClip != null)
                cursorArrowsClip.Alpha = 1f;
        }
        else
        {
            focusedRowOverlay.Alpha = 0f;
            listCursorBase.Alpha = 0.25f;
            listCursorGlow.Alpha = 0f;
            if (cursorArrowsClip != null)
                cursorArrowsClip.Alpha = 0f;
        }

        if (count > 1 && focusedIndex >= 0)
        {
            float ratio = (float)focusedIndex / (count - 1);
            scrollThumbLight.Y = 20f + ratio * 628f;
        }
        else
        {
            scrollThumbLight.Y = 20f;
        }
    }

    private void rebuildClearVisualizationBar()
    {
        if (clearVizSegments[0] == null)
        {
            for (int i = 0; i < clearVizSegments.Length; i++)
            {
                clearVizSegments[i] = new Sprite
                {
                    FillMode = FillMode.Stretch,
                    Alpha = 0f,
                };
                clearVizBarContainer.Add(clearVizSegments[i]);
            }
        }

        if (items.Count == 0)
        {
            for (int i = 0; i < clearVizSegments.Length; i++)
                clearVizSegments[i].Alpha = 0f;
            return;
        }

        Span<int> counts = stackalloc int[8];
        int total = 0;

        for (int i = 0; i < items.Count; i++)
        {
            BeatmapInfo? map = items[i].Model switch
            {
                GroupedBeatmap gb => gb.Beatmap,
                GroupedBeatmapSet gs => pickBestDifficultyInSet(gs.BeatmapSet, null),
                _ => null,
            };

            if (map == null)
                continue;

            var lamp = themeHost?.GetLocalBestScore(map.ID)?.BestLamp ?? EzIidxClearLamp.NoPlay;
            counts[(int)lamp]++;
            total++;
        }

        if (total == 0)
        {
            for (int i = 0; i < clearVizSegments.Length; i++)
                clearVizSegments[i].Alpha = 0f;
            return;
        }

        float totalH = clearVizBarContainer.Height;
        float barW = clearVizBarContainer.Width;
        float curY = 0f;

        for (int l = 0; l < 8; l++)
        {
            var seg = clearVizSegments[l];
            if (counts[l] <= 0)
            {
                seg.Alpha = 0f;
                continue;
            }

            float segH = MathF.Max(2f, totalH * counts[l] / total);
            if (curY + segH > totalH)
                segH = totalH - curY;

            if (segH > 0.5f)
            {
                var lampEnum = (EzIidxClearLamp)l;
                Texture? nativeLampTex = getSelectTex($"mselect/{GetVisualLampTextureName(lampEnum)}");
                seg.Position = new Vector2(0f, curY);
                seg.Size = new Vector2(barW, segH);
                seg.Texture = nativeLampTex ?? renderer?.WhitePixel;
                seg.Colour = nativeLampTex != null ? Color4.White : GetLampColour(lampEnum);
                seg.Alpha = seg.Texture != null ? 1f : 0f;
                curY += segH;
            }
            else
            {
                seg.Alpha = 0f;
            }
        }
    }

    private void refreshLeftPanel()
    {
        refreshModeHeader();

        if (isFolderFocused && focusedIndex >= 0 && focusedIndex < items.Count && items[focusedIndex].Model is GroupDefinition group)
        {
            songBrowsingLayer.Alpha = 0f;
            folderFocusedLayer.Alpha = 1f;
            lowerWindowsContainer.Alpha = 0f;
            activeDiffStripText.Alpha = 0f;
            activeDiffStripShadow.Alpha = 0f;
            updateFocusedJacketPopup(null);

            folderTitleBannerSprite.Texture = resolveFolderGroupHeaderTexture();
            folderLogoBannerSprite.Texture = resolveFolderBannerTexture(group.Title.ToString());

            int songsInGroup = countSongsUnderGroup(focusedIndex);
            renderMusicNumberDigits(songsInGroup);

            radarCard.SetMode(isPlayerMode: true);
            refreshPlayerRadar();
            return;
        }

        songBrowsingLayer.Alpha = 1f;
        folderFocusedLayer.Alpha = 0f;
        lowerWindowsContainer.Alpha = 1f;
        radarCard.SetMode(isPlayerMode: false);

        renderMusicNumberDigits(themeHost?.MatchedBeatmapsCount ?? items.Count);

        var beatmap = currentDisplayBeatmap ?? (workingBeatmap.IsDefault ? null : workingBeatmap.Value.BeatmapInfo);
        if (beatmap == null)
        {
            titleText.Text = "No Beatmaps Matched";
            titleShadowText.Text = "No Beatmaps Matched";
            artistMapperText.Text = "Clear search or change filter";
            artistShadowText.Text = "Clear search or change filter";
            genreText.Text = "EMPTY";
            genreShadowText.Text = "EMPTY";
            updateFocusedJacketPopup(null);
            rebuildDifficultyCups(null);
            radarCard.SetNoData();
            return;
        }

        var meta = beatmap.Metadata;
        string displayTitle = !string.IsNullOrWhiteSpace(meta.TitleUnicode) ? meta.TitleUnicode : meta.Title;
        string displayArtist = !string.IsNullOrWhiteSpace(meta.ArtistUnicode) ? meta.ArtistUnicode : meta.Artist;
        string mapper = meta.Author?.Username ?? string.Empty;
        string artistLine = string.IsNullOrEmpty(mapper) ? displayArtist : $"{displayArtist}  //  {mapper}";
        string genre = !string.IsNullOrWhiteSpace(meta.Source)
            ? meta.Source.ToUpperInvariant()
            : (!string.IsNullOrWhiteSpace(meta.Tags) ? meta.Tags.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToUpperInvariant() ?? "MUSIC" : "MUSIC");

        titleText.Text = displayTitle;
        titleShadowText.Text = displayTitle;
        artistMapperText.Text = artistLine;
        artistShadowText.Text = artistLine;
        genreText.Text = genre;
        genreShadowText.Text = genre;

        updateFocusedJacketPopup(beatmap);

        rebuildDifficultyCups(beatmap);
        refreshCurrentChartMetrics();
        requestChartRadarAnalysis(beatmap);
        requestLeaderboardForCurrent(force: false);
    }

    private void updateFocusedJacketPopup(BeatmapInfo? beatmap)
    {
        if (beatmap == null)
        {
            lastJacketPopupBeatmapId = Guid.Empty;
            focusedJacketThumb.SetBeatmap(null);
            jacketPopupContainer.FadeOut(80, Easing.OutQuint);
            return;
        }

        bool changed = lastJacketPopupBeatmapId != beatmap.ID;
        lastJacketPopupBeatmapId = beatmap.ID;
        focusedJacketThumb.SetBeatmap(beatmap);

        if (changed || jacketPopupContainer.Alpha < 0.99f)
        {
            // 对齐原版 thumbnail AFP 10 帧（167ms）28px 上浮曲线（388 -> 360）
            jacketPopupContainer.FinishTransforms();
            jacketPopupContainer.MoveToY(388f)
                                .MoveToY(360f, 167, Easing.OutQuint)
                                .FadeIn(110, Easing.OutQuint);
        }
    }

    private void renderMusicNumberDigits(int count)
    {
        int clamped = Math.Clamp(count, 0, 9999);
        if (clamped == lastMusicNumberCount && musicNumberDigitSprites[0] != null)
            return;

        lastMusicNumberCount = clamped;

        if (musicNumberDigitSprites[0] == null)
        {
            for (int i = 0; i < 4; i++)
            {
                musicNumberDigitSprites[i] = new Sprite
                {
                    Position = new Vector2(i * 32f, 0f),
                    Size = new Vector2(32f, 24f),
                    FillMode = FillMode.Fit,
                };
                musicNumberDigitsContainer.Add(musicNumberDigitSprites[i]);
            }
        }

        int d0 = (clamped / 1000) % 10;
        int d1 = (clamped / 100) % 10;
        int d2 = (clamped / 10) % 10;
        int d3 = clamped % 10;
        int[] digits = { d0, d1, d2, d3 };

        for (int i = 0; i < 4; i++)
            musicNumberDigitSprites[i].Texture = getSelectTex($"mselect/mn_{digits[i]}.png");
    }

    private void rebuildDifficultyCups(BeatmapInfo? selected)
    {
        Array.Clear(cupSlotBeatmaps, 0, cupSlotBeatmaps.Length);
        selectedCupSlot = -1;
        selectedCupColorIndex = -1;

        if (selected?.BeatmapSet == null)
        {
            currentSetDifficulties = Array.Empty<BeatmapInfo>();
            currentSetDiffIndex = -1;
            isDialCupMode = false;
            lastDialBeatmapSetId = Guid.Empty;
            fixedCupsContainer.Alpha = 1f;
            dialCupViewport.Alpha = 0f;
            dialLeftHint.Alpha = 0f;
            dialRightHint.Alpha = 0f;
            activeDiffStripText.Alpha = 0f;
            activeDiffStripShadow.Alpha = 0f;
            for (int i = 0; i < 5; i++)
                diffCups[i].BindEmpty();
            return;
        }

        BeatmapInfo[] filtered;
        if (filteredSetBeatmaps.TryGetValue(selected.BeatmapSet.ID, out var filteredPool) && filteredPool.Count > 0)
        {
            filtered = filteredPool
                       .OrderBy(b => ResolveIidxDisplayLevel(b.StarRating, b.DifficultyName))
                       .ThenBy(b => MapDifficultySlotIndex(b.StarRating, b.DifficultyName))
                       .ThenBy(b => b.StarRating)
                       .ThenBy(b => b.DifficultyName, StringComparer.OrdinalIgnoreCase)
                       .ToArray();
        }
        else
        {
            int currentRulesetId = ruleset.Value.OnlineID;
            filtered = selected.BeatmapSet.Beatmaps
                               .Where(b => !b.Hidden && (b.Ruleset.OnlineID == currentRulesetId || b.Ruleset.OnlineID == 0))
                               .OrderBy(b => ResolveIidxDisplayLevel(b.StarRating, b.DifficultyName))
                               .ThenBy(b => MapDifficultySlotIndex(b.StarRating, b.DifficultyName))
                               .ThenBy(b => b.StarRating)
                               .ThenBy(b => b.DifficultyName, StringComparer.OrdinalIgnoreCase)
                               .ToArray();
        }

        if (filtered.Length == 0)
            filtered = new[] { selected };

        currentSetDifficulties = filtered;
        currentSetDiffIndex = Array.FindIndex(filtered, b => b.Equals(selected));
        if (currentSetDiffIndex < 0)
        {
            currentSetDiffIndex = 0;
            selected = filtered[0];
        }

        if (filtered.Length <= 5)
        {
            // ≤5 难度：保留传统 5 只固定槽位（B/N/H/A/L）
            isDialCupMode = false;
            lastDialBeatmapSetId = Guid.Empty;
            fixedCupsContainer.Alpha = 1f;
            dialCupViewport.Alpha = 0f;
            dialLeftHint.Alpha = 0f;
            dialRightHint.Alpha = 0f;

            int[] assigned = assignSemanticCupSlots(filtered);
            for (int i = 0; i < filtered.Length; i++)
                cupSlotBeatmaps[assigned[i]] = filtered[i];

            for (int slot = 0; slot < 5; slot++)
            {
                var b = cupSlotBeatmaps[slot];
                if (b != null)
                {
                    bool isSel = b.Equals(selected);
                    if (isSel)
                    {
                        selectedCupSlot = slot;
                        selectedCupColorIndex = slot;
                    }

                    var score = themeHost?.GetLocalBestScore(b.ID);
                    diffCups[slot].BindBeatmap(b, isSel, score?.BestLamp ?? EzIidxClearLamp.NoPlay, overrideCupType: slot);
                }
                else
                {
                    diffCups[slot].BindEmpty();
                }
            }
        }
        else
        {
            // ≥6 难度：拨号盘式平移杯子列表（每只杯子按谱面自身难度动态匹配杯型/颜色，首项靠第 1 格、中间项居中第 3 格平移）
            bool sameSet = isDialCupMode && lastDialBeatmapSetId == selected.BeatmapSet.ID;
            isDialCupMode = true;
            lastDialBeatmapSetId = selected.BeatmapSet.ID;
            fixedCupsContainer.Alpha = 0f;
            dialCupViewport.Alpha = 1f;

            while (dialCups.Count < filtered.Length)
            {
                int diffIdx = dialCups.Count;
                var cup = new Iidx33DiffCupSlot(this, 1)
                {
                    Position = new Vector2(80f + diffIdx * 130f, 106f),
                    OnSelected = () =>
                    {
                        if (diffIdx >= 0 && diffIdx < currentSetDifficulties.Length)
                            selectDifficultyByIndex(diffIdx);
                    },
                };
                dialCups.Add(cup);
                dialCupTrack.Add(cup);
            }

            int windowStart = Math.Clamp(currentSetDiffIndex - 2, 0, filtered.Length - 5);
            selectedCupSlot = Math.Clamp(currentSetDiffIndex - windowStart, 0, 4);

            for (int i = 0; i < dialCups.Count; i++)
            {
                if (i < filtered.Length)
                {
                    var b = filtered[i];
                    bool isSel = i == currentSetDiffIndex;
                    int cupType = MapDifficultySlotIndex(b.StarRating, b.DifficultyName);
                    if (isSel)
                        selectedCupColorIndex = cupType;

                    var score = themeHost?.GetLocalBestScore(b.ID);
                    dialCups[i].BindBeatmap(b, isSel, score?.BestLamp ?? EzIidxClearLamp.NoPlay, overrideCupType: cupType);
                }
                else
                {
                    dialCups[i].BindEmpty();
                    dialCups[i].Alpha = 0f;
                }
            }

            // 关键：dialCupTrack 宽度必须包住全部 N 只杯子，否则左移超过 680px（第 9 个杯子起）会被 dialCupViewport 的 Masking 判定 IsMaskedAway 整条裁掉
            dialCupTrack.Width = MathF.Max(680f, filtered.Length * 130f + 160f);

            float targetTrackX = -windowStart * 130f;
            dialCupTrack.FinishTransforms();
            if (sameSet)
                dialCupTrack.MoveToX(targetTrackX, 165, Easing.OutQuint);
            else
                dialCupTrack.X = targetTrackX;

            dialLeftHint.Alpha = windowStart > 0 ? 0.92f : 0f;
            dialRightHint.Alpha = windowStart < filtered.Length - 5 ? 0.92f : 0f;
        }

        if (selectedCupSlot >= 0)
        {
            int colorIdx = Math.Clamp(selectedCupColorIndex >= 0 ? selectedCupColorIndex : selectedCupSlot, 0, diff_slot_colours.Length - 1);
            string keyPrefix = ruleset.Value.OnlineID == 3 ? $"{(int)Math.Round(selected.Difficulty.CircleSize)}K  ·  " : string.Empty;
            string pageHint = filtered.Length > 5 ? $"  ({currentSetDiffIndex + 1}/{filtered.Length})" : string.Empty;
            string strip = $"{keyPrefix}{selected.DifficultyName}  ★{selected.StarRating:0.00}{pageHint}";
            activeDiffStripText.Text = strip;
            activeDiffStripShadow.Text = strip;
            activeDiffStripText.Colour = diff_slot_colours[colorIdx];
            activeDiffStripText.Alpha = 1f;
            activeDiffStripShadow.Alpha = 1f;
        }
        else
        {
            activeDiffStripText.Alpha = 0f;
            activeDiffStripShadow.Alpha = 0f;
        }
    }

    private static int[] assignSemanticCupSlots(BeatmapInfo[] sorted)
    {
        int n = sorted.Length;
        int[] slots = new int[n];
        for (int i = 0; i < n; i++)
            slots[i] = MapDifficultySlotIndex(sorted[i].StarRating, sorted[i].DifficultyName);

        // 先自左向右确保严格递增（不越界保留右侧剩余槽位）
        for (int i = 0; i < n; i++)
        {
            int minSlot = i == 0 ? 0 : slots[i - 1] + 1;
            int maxSlot = 5 - (n - i);
            slots[i] = Math.Clamp(slots[i], minSlot, maxSlot);
        }

        // 再自右向左回压一次以防前推越界
        for (int i = n - 2; i >= 0; i--)
        {
            if (slots[i] >= slots[i + 1])
                slots[i] = slots[i + 1] - 1;
        }

        return slots;
    }

    private void selectDifficultyCup(int slotIndex)
    {
        if (isHierarchyMode)
        {
            if (slotIndex < 0 || slotIndex >= cupSlotSiblings.Length)
                return;

            var sib = cupSlotSiblings[slotIndex];
            if (sib == null)
                return;

            playSfx("diff_change");
            hierarchyHost?.SelectSiblingDifficulty(sib.NodeId);
            triggerDifficultyBurst(slotIndex, Math.Clamp(sib.DifficultyTier, 0, 4));
            return;
        }

        if (slotIndex < 0 || slotIndex >= cupSlotBeatmaps.Length)
            return;

        var target = cupSlotBeatmaps[slotIndex];
        if (target == null)
            return;

        int targetIdx = Array.FindIndex(currentSetDifficulties, b => b.Equals(target));
        if (targetIdx < 0)
            return;

        selectDifficultyByIndex(targetIdx, explicitSlotIndex: slotIndex);
    }

    private void stepDifficulty(int delta)
    {
        if (isHierarchyMode)
        {
            stepHierarchySiblingDifficulty(delta);
            return;
        }

        if (isFolderFocused || currentSetDifficulties.Length <= 1)
            return;

        int next = (currentSetDiffIndex + delta + currentSetDifficulties.Length) % currentSetDifficulties.Length;
        if (next == currentSetDiffIndex)
            return;

        selectDifficultyByIndex(next);
    }

    private void selectDifficultyByIndex(int targetIdx, int explicitSlotIndex = -1)
    {
        var target = currentSetDifficulties[targetIdx];
        currentSetDiffIndex = targetIdx;
        currentDisplayBeatmap = target;

        playSfx("diff_change");

        themeHost?.SelectBeatmapInfo(target);
        syncFocusedIndexToBeatmap(target);
        if (focusedIndex >= 0 && focusedIndex < items.Count)
            focusedModel = items[focusedIndex].Model;

        triggerCursorSlideAnimation();
        refreshVisibleRows();
        refreshLeftPanel();

        int burstSlot = explicitSlotIndex >= 0 ? explicitSlotIndex : selectedCupSlot;
        int burstColorSlot = selectedCupColorIndex >= 0 ? selectedCupColorIndex : burstSlot;
        if (burstSlot >= 0)
            triggerDifficultyBurst(burstSlot, burstColorSlot);
    }

    private void triggerDifficultyBurst(int visualSlotIndex, int colorSlotIndex = -1)
    {
        int clampedVisualSlot = Math.Clamp(visualSlotIndex, 0, diff_slot_codes.Length - 1);
        int clampedColorSlot = Math.Clamp(colorSlotIndex >= 0 ? colorSlotIndex : clampedVisualSlot, 0, diff_slot_codes.Length - 1);

        // 复用 5 槽缓存播放器并改用 diff_{code}_on（从 f20 起播，0ms 延迟触发 33decide_splash_03；拨号盘模式自动平移 X 对齐当前可视槽位）
        for (int i = 0; i < diffBurstPlayers.Length; i++)
        {
            if (i != clampedColorSlot && diffBurstPlayers[i] != null)
            {
                diffBurstPlayers[i]!.FinishTransforms();
                diffBurstPlayers[i]!.Alpha = 0f;
            }
        }

        var burst = diffBurstPlayers[clampedColorSlot];
        if (burst == null)
        {
            string code = diff_slot_codes[clampedColorSlot];
            burst = createClipPlayer($"diff_{code}_on", offsetY: -12f, onlyTexture: "33decide_splash_03")
                    ?? createClipPlayer($"diff_{code}", offsetY: -12f, onlyTexture: "33decide_splash_03");
            if (burst == null)
                return;

            burst.Alpha = 0f;
            diffBurstLayer.Add(burst);
            diffBurstPlayers[clampedColorSlot] = burst;
        }

        burst.X = diff_cup_center_x[clampedVisualSlot] - diff_cup_center_x[clampedColorSlot];
        burst.FinishTransforms();
        burst.Alpha = 0.88f;
        burst.Restart(0.0);
        burst.Delay(380).FadeOut(220, Easing.OutQuint);
    }

    private void refreshCurrentChartMetrics()
    {
        var beatmap = currentDisplayBeatmap;
        if (beatmap == null)
            return;

        double rate = ModUtils.CalculateRateWithMods(mods.Value);
        double bpm = beatmap.BPM * rate;
        renderBpmDigits((int)Math.Round(bpm));

        double lenMs = beatmap.Length / Math.Max(0.05, rate);
        var ts = TimeSpan.FromMilliseconds(Math.Max(0, lenMs));
        int notes = beatmap.TotalObjectCount;
        string keyLabel = ruleset.Value.OnlineID == 3 ? $"{(int)Math.Round(beatmap.Difficulty.CircleSize)}K  ·  " : string.Empty;

        string stats = $"{keyLabel}NOTES {notes}  ·  {(int)ts.TotalMinutes}:{ts.Seconds:D2}  ·  ★{beatmap.StarRating:0.00}  ·  {beatmap.DifficultyName}";
        chartStatsText.Text = stats;
        chartStatsShadowText.Text = stats;

        var best = themeHost?.GetLocalBestScore(beatmap.ID);
        if (best.HasValue)
        {
            var s = best.Value;
            string lvKey = s.BestDjLevel.ToLowerInvariant();
            scoreDjLevelSprite.Texture = getSelectTex($"status/lv_{lvKey}s.png") ?? getSelectTex($"mselect/visual_djlevel_{lvKey}.png");
            scoreDjLevelSprite.Alpha = 1f;

            renderSpDigits(scoreExDigitsContainer, s.BestExScore.ToString(CultureInfo.InvariantCulture));
            renderSpDigits(scoreMissDigitsContainer, s.BestMissCount.HasValue ? s.BestMissCount.Value.ToString(CultureInfo.InvariantCulture) : "--");

            double exRatio = s.MaxExScore > 0 ? Math.Clamp((double)s.BestExScore / s.MaxExScore, 0.0, 1.0) : Math.Clamp(s.BestAccuracy, 0.0, 1.0);
            scoreExtraMetaText.Text = $"{s.BestAccuracy * 100.0:0.00}%   PLAYS {s.PlayCount}";

            bool isFc = s.BestLamp == EzIidxClearLamp.FullCombo;
            string barTex = s.BestDjLevel switch
            {
                "AAA" => isFc ? "status/data_aaa_fc_bar.png" : "status/data_aaa_bar.png",
                "AA" => isFc ? "status/data_aa_fc_bar.png" : "status/data_aa_bar.png",
                "A" => isFc ? "status/data_a_fc_bar.png" : "status/data_a_bar.png",
                _ => isFc ? "status/data_bcdef_fc_bar.png" : "status/data_bcdef_bar.png",
            };
            scoreGaugeFillSprite.Texture = getSelectTex(barTex) ?? getSelectTex("status/data_aaa_bar.png");
            scoreGaugeFillClip.ResizeWidthTo((float)(442.0 * exRatio), 180, Easing.OutQuint);
        }
        else
        {
            scoreDjLevelSprite.Alpha = 0f;
            renderSpDigits(scoreExDigitsContainer, "----");
            renderSpDigits(scoreMissDigitsContainer, "--");
            scoreExtraMetaText.Text = "NO PLAY  ·  0 PLAYS";
            scoreGaugeFillClip.ResizeWidthTo(0f, 140, Easing.OutQuint);
        }
    }

    private void renderSpDigits(Container target, string text)
    {
        bool isEx = ReferenceEquals(target, scoreExDigitsContainer);
        if (isEx)
        {
            if (string.Equals(lastExDigitsText, text, StringComparison.Ordinal))
                return;
            lastExDigitsText = text;
        }
        else
        {
            if (string.Equals(lastMissDigitsText, text, StringComparison.Ordinal))
                return;
            lastMissDigitsText = text;
        }

        var pool = isEx ? exDigitSlots : missDigitSlots;
        if (pool[0].Sprite == null)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                var sp = new Sprite
                {
                    Size = new Vector2(20f, 18f),
                    FillMode = FillMode.Fit,
                    Alpha = 0f,
                };
                var fb = new OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 19f, weight: FontWeight.Bold),
                    Colour = new Color4(186, 220, 240, 220),
                    Alpha = 0f,
                };
                pool[i] = new SpDigitSlot { Sprite = sp, FallbackText = fb };
                target.Add(sp);
                target.Add(fb);
            }
        }

        float x = 0f;
        int len = Math.Min(text.Length, pool.Length);
        for (int i = 0; i < pool.Length; i++)
        {
            ref var slot = ref pool[i];
            if (i >= len)
            {
                slot.Sprite.Alpha = 0f;
                slot.FallbackText.Alpha = 0f;
                continue;
            }

            char c = text[i];
            Texture? tex = c >= '0' && c <= '9' ? getSelectTex($"status/sp_num{c}.png") : null;
            if (tex != null)
            {
                slot.Sprite.Position = new Vector2(x, 1f);
                slot.Sprite.Texture = tex;
                slot.Sprite.Alpha = 1f;
                slot.FallbackText.Alpha = 0f;
                x += 19f;
            }
            else
            {
                slot.Sprite.Alpha = 0f;
                slot.FallbackText.Position = new Vector2(x, -1f);
                slot.FallbackText.Text = c.ToString();
                slot.FallbackText.Alpha = 1f;
                x += 13f;
            }
        }
    }

    private void renderBpmDigits(int bpm)
    {
        int clamped = Math.Clamp(bpm, 0, 9999);
        if (clamped == lastBpmDisplayed && bpmDigitSprites[0] != null)
            return;

        lastBpmDisplayed = clamped;

        if (bpmDigitSprites[0] == null)
        {
            for (int i = 0; i < bpmDigitSprites.Length; i++)
            {
                bpmDigitSprites[i] = new Sprite
                {
                    Size = new Vector2(30f, 24f),
                    FillMode = FillMode.Fit,
                    Alpha = 0f,
                };
                bpmDigitsContainer.Add(bpmDigitSprites[i]);
            }
        }

        string digits = clamped.ToString(CultureInfo.InvariantCulture);
        float x = 0f;
        for (int i = 0; i < bpmDigitSprites.Length; i++)
        {
            var sp = bpmDigitSprites[i];
            if (i < digits.Length && digits[i] >= '0' && digits[i] <= '9')
            {
                sp.Position = new Vector2(x, 0f);
                sp.Texture = getSelectTex($"mselect/bpm{digits[i]}.png");
                sp.Alpha = sp.Texture != null ? 1f : 0f;
                x += 27f;
            }
            else
            {
                sp.Alpha = 0f;
            }
        }
    }

    private void renderTimerGreenDigits(int value)
    {
        int clamped = Math.Clamp(value, 0, 99999);
        if (clamped == lastTimerGreenValue && timerGreenDigitSprites[0] != null)
            return;

        lastTimerGreenValue = clamped;

        if (timerGreenDigitSprites[0] == null)
        {
            for (int i = 0; i < timerGreenDigitSprites.Length; i++)
            {
                timerGreenDigitSprites[i] = new Sprite
                {
                    FillMode = FillMode.Fit,
                    Alpha = 0f,
                };
                timerDigitsContainer.Add(timerGreenDigitSprites[i]);
            }
        }

        string digits = clamped.ToString(CultureInfo.InvariantCulture);
        int len = Math.Min(digits.Length, timerGreenDigitSprites.Length);

        float digitW = len <= 2 ? 52f : (len == 3 ? 38f : (len == 4 ? 30f : 24f));
        float digitH = len <= 2 ? 62f : (len == 3 ? 46f : (len == 4 ? 36f : 30f));
        float step = digitW - 2f;
        float totalW = len * step + 2f;
        float startX = (timerDigitsContainer.Width - totalW) * 0.5f;
        float y = (timerDigitsContainer.Height - digitH) * 0.5f;

        for (int i = 0; i < timerGreenDigitSprites.Length; i++)
        {
            var sp = timerGreenDigitSprites[i];
            if (i < len)
            {
                sp.Position = new Vector2(startX + i * step, y);
                sp.Size = new Vector2(digitW, digitH);
                sp.Texture = getSelectTex($"frame/time{digits[i]}_g.png");
                sp.Alpha = sp.Texture != null ? 1f : 0f;
            }
            else
            {
                sp.Alpha = 0f;
            }
        }
    }

    private int resolveCurrentPlayStyleKeyCount()
    {
        if (isHierarchyMode)
        {
            var siblings = hSelectedDetail?.SiblingDifficulties;
            if (siblings != null)
            {
                for (int i = 0; i < siblings.Count; i++)
                {
                    if (siblings[i].IsCurrent && siblings[i].KeyCount > 0)
                        return siblings[i].KeyCount;
                }
            }

            if (hSelectedNode != null && hSelectedNode.KeyCount > 0)
                return hSelectedNode.KeyCount;

            string modeLabel = hierarchyHost?.CurrentModeFilterLabel?.ToUpperInvariant() ?? string.Empty;
            if (modeLabel.Contains("14K")) return 14;
            if (modeLabel.Contains("10K")) return 10;
            if (modeLabel.Contains("5K")) return 5;
            if (modeLabel.Contains("7K")) return 7;
            if (modeLabel.Contains("DP")) return 14;
            if (modeLabel.Contains("SP")) return 7;
            return 7;
        }

        var keyFilter = themeHost?.KeyModeFilter;

        if (ruleset.Value.OnlineID == 3 && keyFilter != null && keyFilter.Count == 1)
            return keyFilter[0];
        if (ruleset.Value.OnlineID == 3 && currentDisplayBeatmap != null)
            return (int)Math.Round(currentDisplayBeatmap.Difficulty.CircleSize);
        return 8;
    }

    private static string resolvePlayStyleBaseKey(int kc) => kc >= 10 ? "dp" : "sp";

    private string resolvePlayStyleTextKey(int kc) => kc switch
    {
        4 => "4k",
        5 or 6 => "5k",
        7 or 8 => "sp",
        10 or 12 => "10k",
        14 or 16 => "dp",
        _ => getSelectTex($"frame/playstyle_txt_{kc}k.png") != null ? $"{kc}k" : (kc >= 10 ? "dp" : "sp"),
    };

    private void resolvePlayStyleLayerTextures(out string baseKey, out string textKey, out Texture? baseTex, out Texture? overlayTex)
    {
        int kc = resolveCurrentPlayStyleKeyCount();
        baseKey = resolvePlayStyleBaseKey(kc);
        textKey = resolvePlayStyleTextKey(kc);

        Texture? candidateBase = getSelectTex($"frame/playstyle_base_{baseKey}.png");
        Texture? candidateOverlay = getSelectTex($"frame/playstyle_txt_{textKey}.png");

        if (candidateBase != null && candidateOverlay != null)
        {
            baseTex = candidateBase;
            overlayTex = candidateOverlay;
            return;
        }

        baseTex = getSelectTex($"frame/txt_playstyle_{textKey}.png")
                  ?? getSelectTex(baseKey == "dp" ? "frame/txt_playstyle_dp.png" : "frame/txt_playstyle_sp.png");
        overlayTex = null;
    }

    private void applyPlayStyleFallbackSprites(Texture? baseTex, Texture? overlayTex)
    {
        bool hasAnyPlayStyleClip = topPlayerIdleClip != null || topPlayerChangeClip != null;
        playstyleSprite.Texture = baseTex;
        playstyleSprite.Alpha = hasAnyPlayStyleClip ? 0f : (baseTex != null ? 1f : 0f);
        if (playstyleOverlaySprite != null)
        {
            playstyleOverlaySprite.Texture = overlayTex;
            playstyleOverlaySprite.Alpha = (!hasAnyPlayStyleClip && overlayTex != null) ? 1f : 0f;
        }
    }

    private void hideAllPlayStyleClips()
    {
        if (topPlayerIdleClip != null)
        {
            topPlayerIdleClip.FinishTransforms();
            topPlayerIdleClip.Stop();
        }

        if (topPlayerChangeClip != null)
        {
            topPlayerChangeClip.FinishTransforms();
            topPlayerChangeClip.Stop();
        }
    }

    private void activatePlayStyleClip(IidxSelectClipPlayer? target, double startDelayMs = 0.0, double initialElapsedMs = 0.0)
    {
        hideAllPlayStyleClips();
        if (target != null)
        {
            target.ResumeFromPause();
            target.Restart(startDelayMs, initialElapsedMs);
        }
    }

    private void refreshModeHeader(bool forceSplash = false)
    {
        resolvePlayStyleLayerTextures(out string baseKey, out string textKey, out Texture? baseTex, out Texture? overlayTex);
        string signature = $"{baseKey}:{textKey}";

        applyPlayStyleFallbackSprites(baseTex, overlayTex);

        if (!isThemeActive || !playStyleInitialized)
        {
            lastPlayStyleSignature = signature;
            if (!awaitingGlobalCurtainReveal && dlbgTransition?.IsRunning != true)
            {
                bool anyVisible = (topPlayerIdleClip?.Alpha ?? 0f) > 0f
                                  || (topPlayerChangeClip?.Alpha ?? 0f) > 0f;
                if (!anyVisible)
                {
                    topPlayerIdleClip?.SetTrackLayerTextures("txt_playstyle_sp", baseTex, overlayTex);
                    topPlayerChangeClip?.SetTrackLayerTextures("txt_playstyle_dp", baseTex, overlayTex);
                    activatePlayStyleClip(topPlayerIdleClip, startDelayMs: 0.0, initialElapsedMs: 1000.0);
                }
            }

            return;
        }

        if (forceSplash || !string.Equals(signature, lastPlayStyleSignature, StringComparison.OrdinalIgnoreCase))
        {
            lastPlayStyleSignature = signature;
            topPlayerIdleClip?.SetTrackLayerTextures("txt_playstyle_sp", baseTex, overlayTex);
            topPlayerChangeClip?.SetTrackLayerTextures("txt_playstyle_dp", baseTex, overlayTex);
            activatePlayStyleClip(topPlayerChangeClip, startDelayMs: 0.0);
        }
    }

    private void toggleSpDpKeyMode()
    {
        if (isHierarchyMode)
        {
            playSfx("spdp_change");
            hierarchyHost?.CycleModeFilter();
            refreshModeHeader(forceSplash: true);
            syncHierarchyHeaderAndIndicators();
            return;
        }

        if (themeHost == null || ruleset.Value.OnlineID != 3)
            return;

        // 清理搜索栏可能残留的手动 keys= 条件，避免与 EzKeyModeSelector 做 AND 交集导致空列表
        string search = themeHost.SearchText;
        if (!string.IsNullOrEmpty(search) && manual_keys_token_regex.IsMatch(search))
        {
            string cleaned = Regex.Replace(manual_keys_token_regex.Replace(search, " "), @"\s+", " ").Trim();
            themeHost.SearchText = cleaned;
        }

        var current = themeHost.KeyModeFilter;
        bool isOnly8 = current.Count == 1 && current[0] == 8;
        bool isOnly16 = current.Count == 1 && current[0] == 16;

        if (isOnly8)
            themeHost.KeyModeFilter = new[] { 16 };
        else if (isOnly16)
            themeHost.KeyModeFilter = Array.Empty<int>();
        else
            themeHost.KeyModeFilter = new[] { 8 };

        playSfx("spdp_change");
        refreshModeHeader(forceSplash: true);
    }

    private void refreshActiveModsUi()
    {
        if (mods.Value.Count == 0)
            sousaEffectValueText.Text = "OFF";
        else
            sousaEffectValueText.Text = string.Join(" / ", mods.Value.Select(m => m.Acronym));
    }

    private void refreshPlayerSummary()
    {
        if (themeHost == null)
            return;

        if (!refreshingTransitionData && deferRefreshDuringTransition)
        {
            pendingTransitionScoresRefresh = true;
            return;
        }

        var summary = themeHost.GetPlayerSummary();
        if (summary.TotalDjPoint > 0)
            renderTimerGreenDigits(summary.TotalDjPoint);
        else
            renderTimerGreenDigits(themeHost.MatchedBeatmapsCount);
    }

    private void refreshPlayerRadar()
    {
        if (themeHost == null)
        {
            radarCard.SetNoData();
            return;
        }

        var s = themeHost.GetPlayerSummary();
        if (s.PlayedCharts <= 0)
        {
            radarCard.SetNoData();
            return;
        }

        float playedNorm = Math.Clamp(s.PlayedCharts / 100f, 0.2f, 1f);
        float clearRate = Math.Clamp((float)s.ClearedCharts / s.PlayedCharts, 0.15f, 1f);
        float fcRate = Math.Clamp((float)s.FullComboCharts / s.PlayedCharts, 0.12f, 1f);
        float aaaRate = Math.Clamp((float)s.AaaCharts / s.PlayedCharts, 0.12f, 1f);
        float djpNorm = Math.Clamp(s.TotalDjPoint / 5000f, 0.18f, 1f);

        radarCard.SetValues(
            notes: playedNorm,
            chord: clearRate,
            peak: djpNorm,
            charge: aaaRate,
            scratch: fcRate,
            sofLan: (clearRate + aaaRate) * 0.5f);
    }

    private void requestChartRadarAnalysis(BeatmapInfo beatmap, bool immediate = false)
    {
        analysisBound?.UnbindAll();
        analysisBound = null;

        analysisCts?.Cancel();
        analysisCts?.Dispose();
        analysisCts = new CancellationTokenSource();

        try
        {
            analysisBound = ezAnalysisCache.GetBindableAnalysis(beatmap, analysisCts.Token, computationDelay: immediate ? 0 : 80);
            analysisBound.BindValueChanged(e => Schedule(() => applyChartRadar(beatmap, e.NewValue)), true);
        }
        catch
        {
            applyFallbackRadarFromMetadata(beatmap);
        }
    }

    private void applyChartRadar(BeatmapInfo beatmap, EzAnalysisResult result)
    {
        if (currentDisplayBeatmap == null || !currentDisplayBeatmap.Equals(beatmap) || isFolderFocused)
            return;

        initialChartRadarReady = true;

        if (result.AverageKps <= 0 && result.MaxKps <= 0 && result.Axes.Count == 0)
        {
            applyFallbackRadarFromMetadata(beatmap);
            return;
        }

        float notes = Math.Clamp((float)(result.AverageKps / 24.0), 0.12f, 1f);
        float peak = Math.Clamp((float)(result.MaxKps / 36.0), 0.12f, 1f);

        float charge = 0.16f;
        float scratch = 0.18f;
        if (result.ManiaSummary is { } mania && mania.ColumnCounts.Count > 0)
        {
            int totalCols = mania.ColumnCounts.Values.Sum();
            int totalHolds = mania.HoldNoteCounts.Values.Sum();
            if (totalCols > 0)
                charge = Math.Clamp((float)totalHolds / totalCols * 2.2f, 0.12f, 1f);

            int edgeCount = 0;
            if (mania.ColumnCounts.TryGetValue(0, out int leftEdge))
                edgeCount += leftEdge;
            int maxCol = mania.ColumnCounts.Keys.Max();
            if (maxCol > 0 && mania.ColumnCounts.TryGetValue(maxCol, out int rightEdge))
                edgeCount += rightEdge;

            if (totalCols > 0)
                scratch = Math.Clamp((float)edgeCount / totalCols * 2.8f, 0.14f, 1f);
        }

        float chord = Math.Clamp((notes + peak) * 0.5f, 0.14f, 1f);
        foreach (var systemAxes in result.Axes.Values)
        {
            if (systemAxes.Count == 0)
                continue;

            foreach (var kv in systemAxes)
            {
                if (kv.Key.Contains("chord", StringComparison.OrdinalIgnoreCase)
                    || kv.Key.Contains("stream", StringComparison.OrdinalIgnoreCase))
                {
                    chord = Math.Clamp((float)(kv.Value / 35.0), 0.16f, 1f);
                    break;
                }
            }
        }

        float sofLan = Math.Clamp((float)(Math.Min(beatmap.BPM, 300.0) / 300.0) * 0.65f + 0.18f, 0.14f, 1f);
        radarCard.SetValues(notes, chord, peak, charge, scratch, sofLan);
    }

    private void applyFallbackRadarFromMetadata(BeatmapInfo beatmap)
    {
        if (currentDisplayBeatmap != null && currentDisplayBeatmap.Equals(beatmap))
            initialChartRadarReady = true;

        float sr = (float)Math.Clamp(beatmap.StarRating / 10.0, 0.16, 1.0);
        double secs = Math.Max(1.0, beatmap.Length / 1000.0);
        float density = (float)Math.Clamp((beatmap.TotalObjectCount / secs) / 22.0, 0.14, 1.0);
        float bpmNorm = (float)Math.Clamp(beatmap.BPM / 260.0, 0.16, 1.0);

        radarCard.SetValues(
            notes: density,
            chord: sr * 0.9f,
            peak: Math.Clamp(sr * 1.05f, 0.16f, 1f),
            charge: Math.Clamp(density * 0.72f, 0.14f, 1f),
            scratch: Math.Clamp(sr * 0.78f, 0.14f, 1f),
            sofLan: bpmNorm);
    }

    internal WorkingBeatmap GetWorkingBeatmap(BeatmapInfo beatmap) => beatmaps.GetWorkingBeatmap(beatmap);

    #endregion

    #region Actions, Sort, Categories, Rival Window, Info Overlay & Input

    private void triggerCursorSlideAnimation()
    {
        listCursorGlow.FinishTransforms();
        listCursorGlow.FadeTo(1f, 35, Easing.OutQuint).Then().FadeTo(0.72f, 260, Easing.OutQuint);

        int count = isHierarchyMode ? hNodes.Count : items.Count;
        if (cursorSlideClipPlayer != null && count > 0)
        {
            // 使用透明原生 AFP x_music_sel 驱动 listr.png 从右平滑滑入，绝无不透明黑底
            listCursorBase.Alpha = 0f;
            cursorSlideClipPlayer.Alpha = 1f;
            cursorSlideClipPlayer.Restart(0.0);
        }
        else
        {
            listCursorBase.Alpha = count > 0 ? 1f : 0.25f;
        }
    }

    private void onRowClicked(int rowIdx)
    {
        int itemIndex = listRows[rowIdx].BoundItemIndex;
        if (isHierarchyMode)
        {
            if (itemIndex < 0 || itemIndex >= hNodes.Count)
                return;

            var clicked = hNodes[itemIndex];
            if (!clicked.IsSelectable || clicked.Kind == EzSongSelectHierarchyNodeKind.SectionHeader)
                return;

            if (itemIndex == hSelectedIndex)
                hierarchyHost?.OpenSelected();
            else
            {
                playSfx("turn");
                hierarchyHost?.SelectIndex(itemIndex);
            }
            return;
        }

        if (itemIndex < 0 || itemIndex >= items.Count)
            return;

        if (itemIndex == focusedIndex)
        {
            activateFocusedItem();
            return;
        }

        setFocusedIndex(itemIndex, triggerHostSelect: true);
    }

    private void activateFocusedItem()
    {
        if (isHierarchyMode)
        {
            if (hierarchyHost == null || hSelectedNode == null)
                return;

            cancelPendingPreviewDebounce();
            hierarchyHost.CancelThemeSongPreview(clearCompletedState: true);

            if (hSelectedNode.IsDirectory)
                playSfx("folder_open");
            hierarchyHost.OpenSelected();
            return;
        }

        if (themeHost == null || focusedIndex < 0 || focusedIndex >= items.Count)
            return;

        CarouselItem item = items[focusedIndex];

        if (item.Model is GroupDefinition)
        {
            playSfx("folder_open");
            cancelPendingPreviewDebounce();
            themeHost.CancelThemeSongPreview(clearCompletedState: true);
            pendingFolderExpandPreview = true;
            themeHost.ActivateItem(item);
            return;
        }

        if (item.Model is GroupedBeatmapSet)
        {
            if (currentDisplayBeatmap != null)
                themeHost.StartBeatmap(currentDisplayBeatmap);
            else
                themeHost.ActivateItem(item);
            return;
        }

        if (item.Model is GroupedBeatmap gb)
            themeHost.StartBeatmap(gb.Beatmap);
    }

    private void startCurrentSelection()
    {
        if (isHierarchyMode)
        {
            activateFocusedItem();
            return;
        }

        if (themeHost == null)
            return;

        if (isFolderFocused)
        {
            activateFocusedItem();
            return;
        }

        var target = currentDisplayBeatmap ?? (workingBeatmap.IsDefault ? null : workingBeatmap.Value.BeatmapInfo);
        if (target != null)
            themeHost.StartBeatmap(target);
    }

    private void triggerNextRandom()
    {
        if (themeHost == null)
            return;

        focusedModel = null;
        if (themeHost.NextRandom())
        {
            currentDisplayBeatmap = themeHost.CurrentGroupedBeatmap?.Beatmap;
            Schedule(refreshFromHostItems);
        }
    }

    private void triggerPreviousRandom()
    {
        if (themeHost == null)
            return;

        focusedModel = null;
        if (themeHost.PreviousRandom())
        {
            currentDisplayBeatmap = themeHost.CurrentGroupedBeatmap?.Beatmap;
            Schedule(refreshFromHostItems);
        }
    }

    private void selectCategory(int idx)
    {
        if (isHierarchyMode)
        {
            if (hierarchyHost == null || idx < 0 || idx >= hierarchy_root_tab_keys.Length)
                return;

            playSfx("folder_open");
            cancelPendingPreviewDebounce();
            hierarchyHost.CancelThemeSongPreview(clearCompletedState: true);
            categoryButtons[idx].PlayDecideFlash();
            triggerMusicChangeBurst(alpha: 0.85f);
            string tabKey = hierarchy_root_tab_keys[idx];
            if (string.Equals(tabKey, "search", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(searchBox.Text))
                    hierarchyHost.JumpToRootTab("search");
                openInlineSearch();
            }
            else
            {
                hierarchyHost.JumpToRootTab(tabKey);
            }
            syncHierarchyHeaderAndIndicators();
            return;
        }

        if (themeHost == null || idx < 0 || idx >= category_specs.Length)
            return;

        playSfx("spdp_change");
        categoryButtons[idx].PlayDecideFlash();
        triggerMusicChangeBurst(alpha: 0.85f);
        themeHost.GroupMode = category_specs[idx].Group;
        syncSearchAndSortIndicators();
    }

    private void triggerMusicChangeBurst(float alpha)
    {
        // 使用纯净 30 轨 x_ef_music_change（无硬编码 ss_1st / ss_version 占位污染）
        if (musicChangeFxClip == null)
        {
            musicChangeFxClip = createClipPlayer("x_ef_music_change")
                                ?? createClipPlayer("category_change", hiddenTextures: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ss_1st", "ss_version" });
            if (musicChangeFxClip != null)
                fxOverlayLayer.Add(musicChangeFxClip);
        }

        if (musicChangeFxClip != null)
        {
            musicChangeFxClip.Alpha = alpha;
            musicChangeFxClip.Restart(0.0);
        }
    }

    private void openInlineSearch()
    {
        searchBarVisible = true;
        cancelPendingPreviewDebounce();
        themeHost?.CancelThemeSongPreview(clearCompletedState: false);
        hierarchyHost?.CancelThemeSongPreview(clearCompletedState: false);
        inlineSearchOverlay.FadeIn(110, Easing.OutQuint);
        GetContainingFocusManager()?.ChangeFocus(searchBox);
    }

    private void closeInlineSearchIfEmpty()
    {
        if (string.IsNullOrWhiteSpace(searchBox.Text))
        {
            searchBarVisible = false;
            inlineSearchOverlay.FadeOut(110, Easing.OutQuint);
        }
    }

    private void toggleSortMenu()
    {
        if (isHierarchyMode)
        {
            playSfx("opt_on");
            hierarchyHost?.CycleSort();
            syncHierarchyHeaderAndIndicators();
            return;
        }

        sortMenuOpen = !sortMenuOpen;
        if (sortMenuOpen)
        {
            playSfx("opt_on");
            cancelPendingPreviewDebounce();
            themeHost?.CancelThemeSongPreview(clearCompletedState: false);
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: false);

            if (sortCloseClipPlayer != null)
                sortCloseClipPlayer.Alpha = 0f;
            if (sortOpenClipPlayer != null)
            {
                sortOpenClipPlayer.Alpha = 1f;
                sortOpenClipPlayer.Restart(0.0);
            }

            sortMenuContainer.FinishTransforms();
            sortMenuContainer.FadeIn(110, Easing.OutQuint);
        }
        else
        {
            playSfx("opt_off");
            closeSortMenuAnimated();
        }
    }

    private void closeSortMenuAnimated()
    {
        if (sortCloseClipPlayer != null)
        {
            if (sortOpenClipPlayer != null)
                sortOpenClipPlayer.Alpha = 0f;
            sortCloseClipPlayer.Alpha = 1f;
            sortCloseClipPlayer.Restart(0.0);
            sortMenuContainer.FinishTransforms();
            sortMenuContainer.Delay(260).FadeOut(120, Easing.OutQuint);
        }
        else
        {
            sortMenuContainer.FadeOut(120, Easing.OutQuint);
        }
    }

    private void applySortMode(SortMode mode)
    {
        if (themeHost == null)
            return;

        themeHost.SortMode = mode;
        syncSearchAndSortIndicators();
        sortMenuOpen = false;
        closeSortMenuAnimated();
    }

    private void toggleSortDirection()
    {
        if (themeHost == null)
            return;

        themeHost.SortDirection = themeHost.SortDirection == SortDirection.Ascending
            ? SortDirection.Descending
            : SortDirection.Ascending;
        syncSearchAndSortIndicators();
    }

    private void syncSearchAndSortIndicators()
    {
        if (themeHost == null)
            return;

        if (!searchBox.HasFocus && !string.Equals(searchBox.Text, themeHost.SearchText, StringComparison.Ordinal))
        {
            suppressSearchCallback = true;
            searchBox.Text = themeHost.SearchText;
            suppressSearchCallback = false;
        }

        if (!string.IsNullOrWhiteSpace(themeHost.SearchText) && !searchBarVisible)
        {
            searchBarVisible = true;
            inlineSearchOverlay.Alpha = 1f;
        }

        sortDirArrowText.Text = themeHost.SortDirection == SortDirection.Ascending ? "▲" : "▼";
        string? sortTex = sort_specs.FirstOrDefault(s => s.Mode == themeHost.SortMode).TexKey;
        if (sortTex != null)
        {
            sortValueSprite.Texture = getLocalizedSelectTex(sortTex) ?? getLocalizedSelectTex("sort_default.png");
            sortValueSprite.Alpha = 1f;
        }
        else
        {
            // Ez 扩展排序无原生指示贴图：隐藏指示牌，避免错显デフォルト
            sortValueSprite.Alpha = 0f;
        }

        for (int i = 0; i < sortOptionRows.Length; i++)
            sortOptionRows[i].SetActive(sort_specs[i].Mode == themeHost.SortMode);

        GroupMode gm = themeHost.GroupMode;
        for (int i = 0; i < category_specs.Length; i++)
            categoryButtons[i].SetSelected(category_specs[i].Group == gm);
    }

    private void toggleInfoOverlay() => setInfoOverlayOpen(!infoOverlayOpen);

    private void setInfoOverlayOpen(bool open)
    {
        infoOverlayOpen = open;
        if (open)
        {
            playSfx("opt_on");
            cancelPendingPreviewDebounce();
            themeHost?.CancelThemeSongPreview(clearCompletedState: false);
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: false);
            sortMenuOpen = false;
            sortMenuContainer.FadeOut(80);
            if (subMusicInfoClipPlayer == null)
            {
                // 仅保留 header_line 扫光线，彻底消除 27th style / DEMONSTRATION / i_usr 占位残影
                subMusicInfoClipPlayer = createClipPlayer("sub_music_info", onlyTexture: "header_line");
                if (subMusicInfoClipPlayer != null)
                {
                    subMusicInfoClipPlayer.Size = new Vector2(1280f, 720f);
                    subMusicInfoClipPlayer.Alpha = 0.92f;
                    subMusicInfoClipPlayer.Depth = -1;
                    infoOverlayContainer.Add(subMusicInfoClipPlayer);
                }
            }

            subMusicInfoClipPlayer?.Restart(0.0);
            infoOverlayContainer.FadeIn(160, Easing.OutQuint);
            if (isHierarchyMode)
            {
                if (hSelectedNode != null)
                {
                    infoHeaderTitleText.Text = $"{hSelectedNode.Title}  [{hSelectedNode.DifficultyName}]";
                    infoHeaderSubText.Text = "Local Leaderboard Snapshot  |  [ESC] Close";
                }
                rebuildHierarchyInfoScoreList(hSelectedDetail?.Leaderboard);
            }
            else
            {
                requestLeaderboardForCurrent(force: true);
            }
        }
        else
        {
            playSfx("opt_off");
            infoOverlayContainer.FadeOut(140, Easing.OutQuint);
        }
    }

    private void toggleLeaderboardScope()
    {
        leaderboardScope = leaderboardScope == BeatmapLeaderboardScope.Local
            ? BeatmapLeaderboardScope.Global
            : BeatmapLeaderboardScope.Local;

        infoScopeButtonText.Text = leaderboardScope == BeatmapLeaderboardScope.Local ? "SCOPE: LOCAL" : "SCOPE: GLOBAL";
        requestLeaderboardForCurrent(force: true);
    }

    private void requestLeaderboardForCurrent(bool force)
    {
        var beatmap = currentDisplayBeatmap ?? (workingBeatmap.IsDefault ? null : workingBeatmap.Value.BeatmapInfo);
        if (beatmap == null)
            return;

        if (infoOverlayOpen)
        {
            infoHeaderTitleText.Text = $"{beatmap.Metadata.Title}  [{beatmap.DifficultyName}]";
            infoHeaderSubText.Text = "Left-click a score for 33rd Results  |  Right-click for Replay";
        }

        if (!force && lastLeaderboardBeatmapId == beatmap.ID)
        {
            refreshRivalWindowRows();
            return;
        }

        lastLeaderboardBeatmapId = beatmap.ID;

        try
        {
            var criteria = new LeaderboardCriteria(beatmap, ruleset.Value, infoOverlayOpen ? leaderboardScope : BeatmapLeaderboardScope.Local, null);
            leaderboardManager.FetchWithCriteria(criteria, forceRefresh: false);
        }
        catch
        {
        }

        refreshRivalWindowRows();
        if (infoOverlayOpen)
            rebuildInfoScoreList();
    }

    private void refreshRivalWindowRows()
    {
        var data = leaderboardManager.Scores.Value;
        var scores = data?.AllScores.Take(6).ToArray() ?? Array.Empty<ScoreInfo>();

        rivalEmptyHintText.Alpha = scores.Length == 0 ? 1f : 0f;

        for (int i = 0; i < rivalRows.Length; i++)
        {
            if (i < scores.Length)
                rivalRows[i].BindScore(scores[i]);
            else
                rivalRows[i].BindEmpty();
        }
    }

    private void rebuildInfoScoreList()
    {
        infoScoreListFlow.Clear();
        var data = leaderboardManager.Scores.Value;

        if (data == null || !data.AllScores.Any())
        {
            infoScoreListFlow.Add(new OsuSpriteText
            {
                Margin = new MarginPadding { Top = 40f, Left = 20f },
                Text = "NO SCORES RECORDED FOR THIS CHART YET",
                Font = OsuFont.Default.With(size: 24f, weight: FontWeight.SemiBold),
                Colour = new Color4(175, 204, 232, 220),
            });
            return;
        }

        int rank = 1;
        foreach (var score in data.AllScores.Take(30))
        {
            var captured = score;
            int ex = EzSongSelectLocalScoreCache.ComputeExScore(captured);
            int maxEx = EzSongSelectLocalScoreCache.ComputeMaxExScore(captured);
            string djLevel = maxEx > 0
                ? EzSongSelectLocalScoreCache.ComputeDjLevel((double)ex / maxEx)
                : EzSongSelectLocalScoreCache.ComputeDjLevel(captured.Accuracy);
            var lamp = EzSongSelectLocalScoreCache.ComputeClearLamp(captured);
            int miss = EzSongSelectLocalScoreCache.ComputeMissCount(captured);
            string modStr = captured.APIMods.Any() ? string.Join(",", captured.APIMods.Select(m => m.Acronym)) : "NM";

            var row = new Iidx33DualClickHotspot(
                () => PresentScore(captured, ScorePresentType.Results),
                () => PresentScore(captured, ScorePresentType.Gameplay))
            {
                RelativeSizeAxes = Axes.X,
                Height = 46f,
                Children = new Drawable[]
                {
                    new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Texture = getSelectTex("status/rival_sco_bar.png"),
                        Alpha = rank % 2 == 1 ? 0.52f : 0.34f,
                    },
                    new Sprite
                    {
                        Position = new Vector2(12f, 12f),
                        Size = new Vector2(96f, 22f),
                        FillMode = FillMode.Fit,
                        Texture = getSelectTex($"status/{GetRivalLampTextureName(lamp)}"),
                    },
                    new OsuSpriteText
                    {
                        Position = new Vector2(120f, 11f),
                        Text = $"#{rank}",
                        Font = OsuFont.Default.With(size: 22f, weight: FontWeight.Bold),
                        Colour = rank == 1 ? new Color4(255, 218, 96, 255) : Color4.White,
                    },
                    new TruncatingSpriteText
                    {
                        Position = new Vector2(182f, 12f),
                        MaxWidth = 220f,
                        Text = captured.User?.Username ?? "Player",
                        Font = OsuFont.Default.With(size: 20f, weight: FontWeight.SemiBold),
                        Colour = Color4.White,
                    },
                    new Sprite
                    {
                        Position = new Vector2(416f, 12f),
                        Size = new Vector2(68f, 22f),
                        FillMode = FillMode.Fit,
                        Texture = getSelectTex($"status/rival_{djLevel.ToLowerInvariant()}.png"),
                    },
                    new OsuSpriteText
                    {
                        Position = new Vector2(500f, 12f),
                        Text = $"EX {ex:N0}  ({captured.Accuracy * 100.0:0.00}%)",
                        Font = OsuFont.Default.With(size: 20f, weight: FontWeight.Bold),
                        Colour = new Color4(190, 238, 255, 255),
                    },
                    new OsuSpriteText
                    {
                        Position = new Vector2(784f, 13f),
                        Text = $"MISS {miss}  |  {captured.MaxCombo}x  |  {modStr}",
                        Font = OsuFont.Default.With(size: 17f, weight: FontWeight.Medium),
                        Colour = new Color4(220, 234, 248, 235),
                    },
                },
            };

            infoScoreListFlow.Add(row);
            rank++;
        }
    }

    internal void PresentScore(ScoreInfo score, ScorePresentType type)
    {
        setInfoOverlayOpen(false);
        themeHost?.PresentScore(score, type);
    }

    private void handleBackAction()
    {
        if (infoOverlayOpen)
        {
            setInfoOverlayOpen(false);
            return;
        }

        if (sortMenuOpen)
        {
            toggleSortMenu();
            return;
        }

        if (searchBox.HasFocus || searchBarVisible)
        {
            searchBox.Text = string.Empty;
            GetContainingFocusManager()?.ChangeFocus(null);
            closeInlineSearchIfEmpty();
            return;
        }

        if (isHierarchyMode)
        {
            if (hierarchyHost != null && hierarchyHost.GoBack())
            {
                cancelPendingPreviewDebounce();
                hierarchyHost.CancelThemeSongPreview(clearCompletedState: true);
                playSfx("opt_off");
                return;
            }
        }

        if (isClosingToMainMenu)
            return;

        if (transitionOverlayHost != null && dlbgTransition?.IsAvailable == true)
        {
            isClosingToMainMenu = true;
            exitScreenRequestedDuringClose = false;
            cancelPendingPreviewDebounce();
            themeHost?.CancelThemeSongPreview(clearCompletedState: true);
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: true);
            canvas.Alpha = 1f;
            var curtain = new IidxGlobalDlbgCurtain(skin, transitionOverlayHost);
            activeExitCurtain = curtain;
            curtain.StartClosing();
            transitionOverlayHost.ShowOverlay(global_dlbg_overlay_tag, curtain, () => curtain.HasReachedCloseLoop, () => curtain.RequestOpen());
            playSfx("shutter");
            return;
        }

        if (dlbgTransition?.IsAvailable == true)
        {
            isClosingToMainMenu = true;
            exitScreenRequestedDuringClose = false;
            cancelPendingPreviewDebounce();
            themeHost?.CancelThemeSongPreview(clearCompletedState: true);
            hierarchyHost?.CancelThemeSongPreview(clearCompletedState: true);
            canvas.Alpha = 1f;
            playSfx("shutter");
            dlbgTransition.Restart();
            return;
        }

        themeHost?.ExitScreen();
    }

    private void clearAllSelectedMods()
    {
        if (isHierarchyMode || selectedMods == null || selectedMods.Disabled || selectedMods.Value.Count == 0)
            return;

        selectedMods.Value = Array.Empty<Mod>();
        playSfx("opt_on");
    }

    private void jumpToAdjacentGroup(int direction)
    {
        if (isHierarchyMode || items.Count == 0 || direction == 0)
            return;

        int start = focusedIndex < 0 ? 0 : focusedIndex;
        for (int step = 1; step < items.Count; step++)
        {
            int idx = (((start + direction * step) % items.Count) + items.Count) % items.Count;
            if (items[idx].Model is GroupDefinition)
            {
                setFocusedIndex(idx, triggerHostSelect: true);
                return;
            }
        }
    }

    private void toggleCurrentGroupItem()
    {
        if (isHierarchyMode || themeHost == null || items.Count == 0 || focusedIndex < 0 || focusedIndex >= items.Count)
            return;

        if (items[focusedIndex].Model is GroupDefinition)
        {
            themeHost.ActivateItem(items[focusedIndex]);
            return;
        }

        for (int i = focusedIndex; i >= 0; i--)
        {
            if (items[i].Model is GroupDefinition)
            {
                themeHost.ActivateItem(items[i]);
                setFocusedIndex(i, triggerHostSelect: false);
                return;
            }
        }
    }

    private void jumpToEdgeItem(bool toEnd)
    {
        if (isHierarchyMode)
        {
            if (hierarchyHost != null && hNodes.Count > 0)
            {
                playSfx("turn");
                cancelPendingPreviewDebounce();
                hierarchyHost.CancelThemeSongPreview(clearCompletedState: false);
                hierarchyHost.SelectIndex(toEnd ? hNodes.Count - 1 : 0);
            }
            return;
        }

        if (items.Count == 0)
            return;

        setFocusedIndex(toEnd ? items.Count - 1 : 0, triggerHostSelect: true);
    }

    private static char? tryConvertDirectSearchKey(Key key, bool shiftPressed)
    {
        if (key >= Key.A && key <= Key.Z)
        {
            char baseChar = shiftPressed ? 'A' : 'a';
            return (char)(baseChar + (key - Key.A));
        }

        return null;
    }

    public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
    {
        if (!isThemeActive || searchBox.HasFocus)
            return false;

        if (isClosingToMainMenu)
            return true;

        switch (e.Action)
        {
            case GlobalAction.SelectNext:
                if (!infoOverlayOpen)
                    moveFocus(1);
                return true;

            case GlobalAction.SelectPrevious:
                if (!infoOverlayOpen)
                    moveFocus(-1);
                return true;

            case GlobalAction.ActivatePreviousSet:
                if (!infoOverlayOpen)
                {
                    if (isHierarchyMode)
                    {
                        if (!e.Repeat)
                            handleBackAction();
                    }
                    else
                    {
                        stepDifficulty(-1);
                    }
                }
                return true;

            case GlobalAction.ActivateNextSet:
                if (!infoOverlayOpen)
                {
                    if (isHierarchyMode)
                    {
                        if (!e.Repeat)
                            hierarchyHost?.OpenSelected();
                    }
                    else
                    {
                        stepDifficulty(1);
                    }
                }
                return true;

            case GlobalAction.SelectNextRandom:
                if (!isHierarchyMode && !infoOverlayOpen && !e.Repeat)
                    triggerNextRandom();
                return true;

            case GlobalAction.SelectPreviousRandom:
                if (!isHierarchyMode && !infoOverlayOpen && !e.Repeat)
                    triggerPreviousRandom();
                return true;

            case GlobalAction.ToggleBeatmapOptions:
                if (!e.Repeat)
                    toggleInfoOverlay();
                return true;

            case GlobalAction.DeselectAllMods:
                if (!isHierarchyMode && !e.Repeat)
                    clearAllSelectedMods();
                return true;

            case GlobalAction.ExpandPreviousGroup:
                if (!isHierarchyMode && !infoOverlayOpen)
                    jumpToAdjacentGroup(-1);
                return true;

            case GlobalAction.ExpandNextGroup:
                if (!isHierarchyMode && !infoOverlayOpen)
                    jumpToAdjacentGroup(1);
                return true;

            case GlobalAction.ToggleCurrentGroup:
                if (!isHierarchyMode && !infoOverlayOpen && !e.Repeat)
                    toggleCurrentGroupItem();
                return true;

            case GlobalAction.Select:
                if (infoOverlayOpen)
                    return true;
                activateFocusedItem();
                return true;

            case GlobalAction.ToggleModSelection:
                if (!isHierarchyMode)
                    themeHost?.OpenModSelect();
                return true;

            case GlobalAction.Back:
                handleBackAction();
                return true;
        }

        return false;
    }

    public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
    {
    }

    protected override bool OnMouseDown(MouseDownEvent e)
    {
        if (isClosingToMainMenu)
            return true;

        if (isHierarchyMode && e.Button == MouseButton.Right && !searchBox.HasFocus)
        {
            handleBackAction();
            return true;
        }

        return base.OnMouseDown(e);
    }

    protected override bool OnKeyDown(KeyDownEvent e)
    {
        if (!isThemeActive)
            return false;

        if (isClosingToMainMenu)
            return true;

        if (searchBox.HasFocus)
        {
            if (e.Key == Key.Escape)
            {
                searchBox.Text = string.Empty;
                GetContainingFocusManager()?.ChangeFocus(null);
                closeInlineSearchIfEmpty();
                return true;
            }

            if (e.Key == Key.Enter || e.Key == Key.KeypadEnter)
            {
                if (isHierarchyMode)
                    hierarchyHost?.Search(searchBox.Text ?? string.Empty);

                GetContainingFocusManager()?.ChangeFocus(null);
                closeInlineSearchIfEmpty();
                return true;
            }

            return false;
        }

        if (isHierarchyMode && hierarchyHost != null)
        {
            if (e.ControlPressed && e.Key == Key.F && !e.Repeat)
            {
                openInlineSearch();
                return true;
            }

            switch (e.Key)
            {
                case Key.BackSpace:
                    if (!e.Repeat)
                        handleBackAction();
                    return true;

                case Key.PageUp:
                    if (!infoOverlayOpen)
                        hierarchyHost.PreviousPage();
                    return true;

                case Key.PageDown:
                    if (!infoOverlayOpen)
                        hierarchyHost.NextPage();
                    return true;

                case Key.Home:
                    if (!infoOverlayOpen)
                        jumpToEdgeItem(toEnd: false);
                    return true;

                case Key.End:
                    if (!infoOverlayOpen)
                        jumpToEdgeItem(toEnd: true);
                    return true;

                case Key.Tab:
                    if (!e.Repeat)
                        toggleInfoOverlay();
                    return true;

                case Key.Number1:
                case Key.Keypad1:
                    if (!e.Repeat && !infoOverlayOpen)
                    {
                        stepHierarchySiblingDifficulty(1);
                        return true;
                    }
                    break;

                case Key.Number2:
                case Key.Keypad2:
                    if (!e.Repeat && !infoOverlayOpen)
                    {
                        playSfx("opt_on");
                        hierarchyHost.CycleSort();
                        syncHierarchyHeaderAndIndicators();
                        return true;
                    }
                    break;

                case Key.Number3:
                case Key.Keypad3:
                    if (!e.Repeat && !infoOverlayOpen)
                    {
                        toggleSpDpKeyMode();
                        return true;
                    }
                    break;

                case Key.Number4:
                case Key.Keypad4:
                    if (!e.Repeat && !infoOverlayOpen)
                    {
                        playSfx("folder_open");
                        hierarchyHost.ShowSameFolder();
                        return true;
                    }
                    break;

                case Key.F5:
                    if (!e.Repeat)
                        hierarchyHost.RefreshLibrary();
                    return true;

                case Key.F6:
                    if (!e.Repeat)
                        hierarchyHost.SyncBuiltinTables();
                    return true;

                case Key.F7:
                    if (!e.Repeat)
                        hierarchyHost.PromptAddTableUrl();
                    return true;

                case Key.F8:
                    if (!e.Repeat)
                        hierarchyHost.OpenTablesFolder();
                    return true;

                case Key.Slash:
                    if (!e.Repeat)
                        openInlineSearch();
                    return true;
            }
        }

        if (!isHierarchyMode && e.ControlPressed && e.Key == Key.E && !e.Repeat && currentDisplayBeatmap != null)
        {
            themeHost?.EditBeatmap(currentDisplayBeatmap);
            return true;
        }

        switch (e.Key)
        {
            case Key.PageUp:
                if (!infoOverlayOpen)
                    moveFocus(-visible_rows / 2);
                return true;

            case Key.PageDown:
                if (!infoOverlayOpen)
                    moveFocus(visible_rows / 2);
                return true;

            case Key.Home:
                if (!infoOverlayOpen)
                    jumpToEdgeItem(toEnd: false);
                return true;

            case Key.End:
                if (!infoOverlayOpen)
                    jumpToEdgeItem(toEnd: true);
                return true;

            case Key.Tab:
            case Key.Number4:
            case Key.Keypad4:
                if (!e.Repeat)
                    toggleInfoOverlay();
                return true;

            case Key.Number1:
            case Key.Keypad1:
                if (!e.Repeat && !infoOverlayOpen)
                {
                    stepDifficulty(1);
                    return true;
                }

                break;

            case Key.Number2:
            case Key.Keypad2:
                if (!e.Repeat && !infoOverlayOpen)
                {
                    toggleSortMenu();
                    return true;
                }

                break;

            case Key.Number3:
            case Key.Keypad3:
                if (!e.Repeat && !infoOverlayOpen)
                {
                    toggleSpDpKeyMode();
                    return true;
                }

                break;

            case Key.P:
                if (!isHierarchyMode && !e.Repeat && !infoOverlayOpen)
                {
                    themeHost?.ToggleBeatmapPreview();
                    return true;
                }

                break;

            case Key.Slash:
                if (!e.Repeat)
                    openInlineSearch();
                return true;

            case Key.Delete:
                if (!isHierarchyMode && !e.Repeat && e.ShiftPressed && currentDisplayBeatmap?.BeatmapSet != null)
                {
                    themeHost?.DeleteBeatmapSet(currentDisplayBeatmap.BeatmapSet);
                    return true;
                }

                break;
        }

        if (!searchBox.HasFocus
            && !infoOverlayOpen
            && !sortMenuOpen
            && !e.ControlPressed
            && !e.AltPressed
            && !e.SuperPressed
            && !e.Repeat)
        {
            char? typedChar = tryConvertDirectSearchKey(e.Key, e.ShiftPressed);
            if (typedChar.HasValue)
            {
                openInlineSearch();
                searchBox.Text = typedChar.Value.ToString();
                return true;
            }
        }

        return base.OnKeyDown(e);
    }

    protected override bool OnScroll(ScrollEvent e)
    {
        if (!isThemeActive || infoOverlayOpen)
            return false;

        wheelAccumulator += e.ScrollDelta.Y;
        const double threshold = 0.65;

        while (wheelAccumulator >= threshold)
        {
            wheelAccumulator -= threshold;
            moveFocus(-1);
        }

        while (wheelAccumulator <= -threshold)
        {
            wheelAccumulator += threshold;
            moveFocus(1);
        }

        return true;
    }

    #endregion

    #region Asset & Helper Utilities

    private void preloadCoreAnimations()
    {
        try
        {
            byte[]? bin = skin.GetConfig<string, byte[]>("iidx/songselect/anim_bin")?.Value;
            if (bin != null && bin.Length > 10)
            {
                selectAnimData = IidxSelectAnimData.Parse(bin);
                if (selectAnimData != null)
                {
                    var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string clipName in new[] { "music_decide_1p", "music_decide_chara_01" })
                    {
                        if (!selectAnimData.TryGetClip(clipName, out var decideClip))
                            continue;

                        for (int i = 0; i < decideClip.Tracks.Length; i++)
                        {
                            int tidx = decideClip.Tracks[i].TexIdx;
                            if (tidx >= 0 && tidx < selectAnimData.Textures.Length)
                            {
                                string tname = selectAnimData.Textures[tidx].Name;
                                if (!string.IsNullOrEmpty(tname) && !decide_text_placeholders.Contains(tname))
                                    unique.Add(tname);
                            }
                        }
                    }

                    decidePrewarmTextures = unique.ToArray();
                    decidePrewarmCursor = 0;
                }
            }
        }
        catch
        {
            selectAnimData = null;
        }

        string[] sfxKeys = { "turn", "diff_change", "folder_open", "opt_on", "opt_off", "spdp_change", "music_decide", "shutter", "mresult_efx" };
        for (int i = 0; i < sfxKeys.Length; i++)
        {
            string k = sfxKeys[i];
            try
            {
                sfxCache[k] = skin.GetSample(new SampleInfo($"select/sound/{k}.wav"));
            }
            catch
            {
                sfxCache[k] = null;
            }
        }
    }

    private static readonly BindableDouble sfx_vol_turn = new BindableDouble(0.35);
    private static readonly BindableDouble sfx_vol_ui = new BindableDouble(0.55);
    private static readonly BindableDouble sfx_vol_decide = new BindableDouble(0.75);

    private static BindableDouble getSfxVolumeBindable(string key) => key switch
    {
        "turn" => sfx_vol_turn,
        "diff_change" or "folder_open" or "opt_on" or "opt_off" or "spdp_change" => sfx_vol_ui,
        "music_decide" or "shutter" or "mresult_efx" => sfx_vol_decide,
        _ => sfx_vol_decide,
    };

    internal ISampleChannel? playSfx(string key)
    {
        if (sfxCache.TryGetValue(key, out ISample? sample) && sample != null)
        {
            try
            {
                return sample.GetChannel() is { } ch ? playChannel(ch, getSfxVolumeBindable(key)) : null;
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static ISampleChannel playChannel(ISampleChannel channel, BindableDouble volume)
    {
        if (channel is IAdjustableAudioComponent adjustable)
            adjustable.AddAdjustment(AdjustableProperty.Volume, volume);
        channel.Play();
        return channel;
    }

    internal IidxSelectClipPlayer? createClipPlayer(
        string clipName,
        float offsetX = 0f,
        float offsetY = 0f,
        IReadOnlyDictionary<string, string>? textureOverrides = null,
        HashSet<string>? hiddenTextures = null,
        string? onlyTexture = null,
        bool cacheStaticInLoop = false,
        HashSet<string>? frontTextures = null,
        string? overlayTrackTexName = null)
    {
        if (selectAnimData == null || !selectAnimData.TryGetClip(clipName, out var clip))
            return null;

        return new IidxSelectClipPlayer(this, selectAnimData, clip, offsetX, offsetY, textureOverrides, hiddenTextures, onlyTexture, cacheStaticInLoop, frontTextures, overlayTrackTexName);
    }

    internal Texture? resolveAnimTex(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        if (string.Equals(name, "__solid_white", StringComparison.Ordinal))
            return renderer?.WhitePixel;

        if (animTexCache.TryGetValue(name, out Texture? cached))
            return cached;

        bool isNativeDecideCharacter = name == "chara_01" || name == "chara_02" || name == "chara_03";
        bool isNativeFrameCharacter = name == "frame_chara_01" || name == "frame_chara_02" || name == "frame_chara_03";
        Texture? tex = (isNativeDecideCharacter || isNativeFrameCharacter)
            ? getSelectTex($"chara/{name}.png")
            : getSelectTex($"mselect/{name}.png")
              ?? getSelectTex($"frame/{name}.png")
              ?? getSelectTex($"radar/{name}.png")
              ?? getSelectTex($"chara/{name}.png")
              ?? getSelectTex($"info/{name}.png")
              ?? getSelectTex($"status/{name}.png")
              ?? getSelectTex($"sousa/{name}.png")
              ?? getSelectTex($"pf/{name}.png")
              ?? getLocalizedSelectTex($"{name}.png");

        if (tex != null && isNativeDecideCharacter)
        {
            // 原生 GEO 的 UV 跳过 602×642 PNG 四边各 1px，实际绘制区域为 600×640。
            tex = tex.Crop(new RectangleF(1, 1, 600, 640), Axes.None);
        }
        else if (tex != null && isNativeFrameCharacter)
        {
            // 原生 frame_chara_01~03 裁边区域为 700×800（四边跳过 1px）。
            tex = tex.Crop(new RectangleF(1, 1, 700, 800), Axes.None);
        }
        else if (tex != null && string.Equals(name, "33frame_parts_01", StringComparison.OrdinalIgnoreCase) && tex.Width >= 1684 && tex.Height >= 104)
        {
            // 与 select_anim.bin 元数据 1682×102 精确对齐，杜绝 PNG y=103 透明白边参与双线性采样。
            tex = tex.Crop(new RectangleF(1, 1, 1682, 102), Axes.None);
        }

        animTexCache[name] = tex;
        return tex;
    }

    internal static int MapDifficultySlotIndex(double starRating, string difficultyName)
    {
        string lower = difficultyName.ToLowerInvariant();

        if (lower.Contains("leggendaria") || lower.Contains("black") || lower.Contains("overjoy")
            || hasDifficultyToken(lower, "ex") || hasDifficultyToken(lower, "extra") || hasDifficultyToken(lower, "lunatic"))
            return 4;

        if (lower.Contains("another") || lower.Contains("insane")
            || hasDifficultyToken(lower, "mx") || hasDifficultyToken(lower, "shd") || hasDifficultyToken(lower, "an"))
            return 3;

        if (lower.Contains("hyper") || lower.Contains("hard")
            || hasDifficultyToken(lower, "hd") || hasDifficultyToken(lower, "adv"))
            return 2;

        if (lower.Contains("beginner") || lower.Contains("easy")
            || hasDifficultyToken(lower, "ez") || hasDifficultyToken(lower, "bg") || hasDifficultyToken(lower, "light"))
            return 0;

        if (lower.Contains("normal") || hasDifficultyToken(lower, "nm") || hasDifficultyToken(lower, "std"))
            return 1;

        int lv = ResolveIidxDisplayLevel(starRating, difficultyName);
        if (lv >= 13)
            return 4;
        if (lv >= 10)
            return 3;
        if (lv >= 7)
            return 2;
        if (lv <= 3)
            return 0;
        return 1;
    }

    private static bool hasDifficultyToken(string lower, string token)
    {
        int start = 0;
        while ((start = lower.IndexOf(token, start, StringComparison.Ordinal)) >= 0)
        {
            bool leftOk = start == 0 || !char.IsLetterOrDigit(lower[start - 1]);
            int end = start + token.Length;
            bool rightOk = end >= lower.Length || !char.IsLetterOrDigit(lower[end]);
            if (leftOk && rightOk)
                return true;
            start = end;
        }

        return false;
    }

    internal static string MapDifficultyCupCode(double starRating, string difficultyName) =>
        diff_slot_codes[MapDifficultySlotIndex(starRating, difficultyName)];

    private void refreshLocalizedTextures()
    {
        pfQuitTextSprite.Texture = getLocalizedPfTex("pf_text.png");
        categoryHeaderFrameSprite.Texture = getLocalizedSelectTex("category_frame1_roc.png");
        categoryInfoBannerSprite.Texture = getLocalizedSelectTex("category_frame1_info1p.png");
        musicNumberBgSprite.Texture = getLocalizedSelectTex("music_number.png");

        sousaSelectSprite.Texture = getLocalizedSousaTex("txt_sousa_select.png");
        sousaSortSprite.Texture = getLocalizedSousaTex("txt_sousa_sort_1p.png");
        sousaDecideSprite.Texture = getLocalizedSousaTex("txt_sousa_decide_1p.png");
        sousaOptionChangeSprite.Texture = getLocalizedSousaTex("txt_sousa_option_change.png");
        sousaDiffChangeSprite.Texture = getLocalizedSousaTex("txt_sousa_diff_change.png");

        for (int i = 0; i < categoryButtons.Length; i++)
            categoryButtons[i].RefreshTexture();

        for (int i = 0; i < tenkeyButtons.Length; i++)
            tenkeyButtons[i].RefreshTexture();

        for (int i = 0; i < sortOptionRows.Length; i++)
            sortOptionRows[i].RefreshTexture();

        if (isFolderFocused)
            folderTitleBannerSprite.Texture = isHierarchyMode && hSelectedNode != null
                ? resolveHierarchyFolderHeaderTexture(hSelectedNode.Kind)
                : resolveFolderGroupHeaderTexture();

        if (isHierarchyMode)
            syncHierarchyHeaderAndIndicators();
        else
            syncSearchAndSortIndicators();
    }

    private void preloadCommonDigitTextures()
    {
        for (int d = 0; d <= 9; d++)
        {
            _ = getSelectTex($"pf/pf_{d}.png");
            _ = getSelectTex($"mselect/mn_{d}.png");
            _ = getSelectTex($"status/sp_num{d}.png");
            _ = getSelectTex($"mselect/bpm{d}.png");
            _ = getSelectTex($"frame/time{d}_g.png");
        }

        foreach (string path in new[]
        {
            "frame/playstyle_base_sp.png",
            "frame/playstyle_base_dp.png",
            "frame/playstyle_txt_4k.png",
            "frame/playstyle_txt_5k.png",
            "frame/playstyle_txt_sp.png",
            "frame/playstyle_txt_10k.png",
            "frame/playstyle_txt_dp.png",
        })
            _ = getSelectTex(path);
    }

    internal Texture? getSelectTex(string relPath)
    {
        if (string.IsNullOrWhiteSpace(relPath))
            return null;

        if (selectTexCache.TryGetValue(relPath, out Texture? cached))
        {
            if (cached == null || cached.Available)
                return cached;

            selectTexCache.Remove(relPath);
        }

        Texture? tex = skin.GetTexture($"select/{relPath}");
        selectTexCache[relPath] = tex;
        return tex;
    }

    internal Texture? getLocalizedSelectTex(string name) =>
        skin.GetTexture($"select/{activeLang}/{name}")
        ?? skin.GetTexture($"select/a/{name}")
        ?? skin.GetTexture($"select/mselect/{name}");

    internal Texture? getLocalizedSousaTex(string name) =>
        skin.GetTexture($"select/sousa_{activeLang}/{name}")
        ?? skin.GetTexture($"select/sousa_a/{name}")
        ?? skin.GetTexture($"select/sousa/{name}");

    internal Texture? getLocalizedPfTex(string name) =>
        (activeLang != "a" ? skin.GetTexture($"select/pf_{activeLang}/{name}") : null)
        ?? skin.GetTexture($"select/pf/{name}");

    internal Texture? getLocalizedTenkeyTex(string name) =>
        skin.GetTexture($"select/tenkey_{activeLang}/{name}")
        ?? skin.GetTexture($"select/tenkey_a/{name}");

    internal EzSongSelectLocalScoreSummary? GetLocalBestScore(Guid beatmapId) => themeHost?.GetLocalBestScore(beatmapId);

    internal Texture? GetFolderBarTexture()
    {
        string file = (themeHost?.GroupMode ?? GroupMode.None) switch
        {
            GroupMode.None => "mselect/so_b_version.png",
            GroupMode.Difficulty => "mselect/so_b_difficulty.png",
            GroupMode.Title => "mselect/so_b_alphabet.png",
            // so_b_playlist.png 左侧自带白色 PLAYLIST 底字，改用无底字的 so_b_all.png 彻底消除分组名重影
            GroupMode.Collections => "mselect/so_b_all.png",
            GroupMode.RankAchieved => "mselect/so_b_djlevel.png",
            _ => "mselect/so_b_version.png",
        };
        return getSelectTex(file) ?? getSelectTex("mselect/so_b_version.png") ?? getSelectTex("mselect/so_b_all.png");
    }

    private Texture? resolveFolderGroupHeaderTexture()
    {
        string file = (themeHost?.GroupMode ?? GroupMode.None) switch
        {
            GroupMode.Difficulty => "ss_difficulty.png",
            GroupMode.Title => "ss_alphabet.png",
            GroupMode.RankAchieved => "ss_notes_radar.png",
            GroupMode.Collections => "ss_favorite.png",
            _ => "ss_version.png",
        };
        return getLocalizedSelectTex(file) ?? getLocalizedSelectTex("ss_version.png");
    }

    private Texture? resolveFolderBannerTexture(string title)
    {
        string lower = title.ToLowerInvariant();
        if (lower.Contains("collection") || lower.Contains("playlist"))
            return getSelectTex("mselect/ss_myplaylist.png") ?? getSelectTex("mselect/ss_33th.png");
        if (lower.Contains("rank") || lower.Contains("aaa"))
            return getSelectTex("mselect/ss_lv_aaa.png") ?? getSelectTex("mselect/ss_33th.png");

        return getSelectTex("mselect/ss_33th.png");
    }

    private static string normalizeLang(string? lang) =>
        string.Equals(lang, "J", StringComparison.OrdinalIgnoreCase)
            ? "j"
            : string.Equals(lang, "K", StringComparison.OrdinalIgnoreCase)
                ? "k"
                : "a";

    private int countSongsUnderGroup(int groupIdx)
    {
        if (groupIdx < 0 || groupIdx >= items.Count || items[groupIdx].Model is not GroupDefinition targetGroup)
            return 0;

        if (items[groupIdx].NestedItemCount > 0)
            return items[groupIdx].NestedItemCount;

        int count = 0;
        for (int i = 0; i < rawItems.Count; i++)
        {
            object m = rawItems[i].Model;
            if (m is GroupedBeatmap gb && Equals(gb.Group, targetGroup))
                count++;
        }

        return count;
    }

    private BeatmapInfo? pickBestDifficultyInSet(BeatmapSetInfo set, BeatmapInfo? preferred)
    {
        if (filteredSetBeatmaps.TryGetValue(set.ID, out var filteredList) && filteredList.Count > 0)
        {
            if (preferred != null && filteredList.Any(b => b.ID == preferred.ID))
                return preferred;

            if (filteredSetDefaultPick.TryGetValue(set.ID, out var cachedPick))
                return cachedPick;

            var ordered = filteredList
                          .OrderBy(b => ResolveIidxDisplayLevel(b.StarRating, b.DifficultyName))
                          .ThenBy(b => MapDifficultySlotIndex(b.StarRating, b.DifficultyName))
                          .ThenBy(b => b.StarRating)
                          .ThenBy(b => b.DifficultyName, StringComparer.OrdinalIgnoreCase)
                          .ToArray();
            var pick = ordered[ordered.Length / 2];
            filteredSetDefaultPick[set.ID] = pick;
            return pick;
        }

        if (preferred != null && preferred.BeatmapSet != null && preferred.BeatmapSet.Equals(set) && !preferred.Hidden)
            return preferred;

        if (filteredSetDefaultPick.TryGetValue(set.ID, out var cachedFallback))
            return cachedFallback;

        int currentRulesetId = ruleset.Value.OnlineID;
        var candidates = set.Beatmaps
                            .Where(b => !b.Hidden && b.Ruleset.OnlineID == currentRulesetId)
                            .OrderBy(b => ResolveIidxDisplayLevel(b.StarRating, b.DifficultyName))
                            .ThenBy(b => MapDifficultySlotIndex(b.StarRating, b.DifficultyName))
                            .ThenBy(b => b.StarRating)
                            .ToArray();
        BeatmapInfo? result = candidates.Length > 0
            ? candidates[candidates.Length / 2]
            : (set.Beatmaps.FirstOrDefault(b => !b.Hidden) ?? set.Beatmaps.FirstOrDefault());

        if (result != null)
            filteredSetDefaultPick[set.ID] = result;

        return result;
    }

    internal static int MapStarToIidxLevel(double starRating) =>
        Math.Clamp((int)Math.Round(starRating * 1.5), 1, 12);

    /// <summary>
    /// 统一难度数字解析：优先从谱面难度名提取方括号等级（如 "[6]"、"[9]"、"[★12]"、"[Lv.11]"），
    /// 所有 0 难统一提升为 1 难；未命中时回退至常规星数换算 Round(starRating * 1.5)（1~12）。
    /// </summary>
    internal static int ResolveIidxDisplayLevel(double starRating, string? difficultyName)
    {
        if (!string.IsNullOrWhiteSpace(difficultyName))
        {
            var m = bracket_level_regex.Match(difficultyName);
            if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0)
                return Math.Max(1, parsed);
        }

        return MapStarToIidxLevel(starRating);
    }

    internal static string MapDifficultyPrefix(double starRating, string difficultyName) =>
        MapDifficultySlotIndex(starRating, difficultyName) switch
        {
            0 => "g",
            1 => "b",
            2 => "y",
            3 => "a",
            _ => "m",
        };

    internal Texture? ResolveListLevelTexture(string prefix, int level)
    {
        int safeLevel = Math.Max(1, level);
        return safeLevel <= 12 ? getSelectTex($"mselect/list_{prefix}{safeLevel}.png") : null;
    }

    private Texture? resolveListLevelDigitTexture(string prefix, int digit)
    {
        var key = (prefix, digit);
        if (listLevelDigitTextureCache.TryGetValue(key, out Texture? cached))
            return cached;

        Texture? source = getSelectTex($"mselect/list_{prefix}{digit}.png");
        // 裁去原生单字贴图的透明留白后，13px 的十位与 34px 的个位可在 48px 列宽内原尺寸组合。
        int x = digit == 1 ? 16 : 7;
        int width = digit == 1 ? 13 : 34;
        Texture? glyph = source?.Crop(new RectangleF(x, 0, width, 30), Axes.None);
        listLevelDigitTextureCache[key] = glyph;
        return glyph;
    }

    internal static string GetRivalLampTextureName(EzIidxClearLamp lamp) => lamp switch
    {
        EzIidxClearLamp.FullCombo => "rival_w_fcb.png",
        EzIidxClearLamp.ExHardClear => "rival_w_exhdcle.png",
        EzIidxClearLamp.HardClear => "rival_w_hdcle.png",
        EzIidxClearLamp.Clear => "rival_w_clear.png",
        EzIidxClearLamp.EasyClear => "rival_w_easyc.png",
        EzIidxClearLamp.AssistClear => "rival_w_ascr_clear.png",
        EzIidxClearLamp.Failed => "rival_w_faile.png",
        _ => "rival_w_noplay.png",
    };

    internal static string GetVisualLampTextureName(EzIidxClearLamp lamp) => lamp switch
    {
        EzIidxClearLamp.FullCombo => "visual_lamp_fcombo1.png",
        EzIidxClearLamp.ExHardClear => "visual_lamp_exhard.png",
        EzIidxClearLamp.HardClear => "visual_lamp_hard.png",
        EzIidxClearLamp.Clear => "visual_lamp_clear.png",
        EzIidxClearLamp.EasyClear => "visual_lamp_easy.png",
        EzIidxClearLamp.AssistClear => "visual_lamp_assist.png",
        EzIidxClearLamp.Failed => "visual_lamp_failed.png",
        _ => "visual_lamp_noplay.png",
    };

    internal static string? GetCupClearLampTextureName(EzIidxClearLamp lamp) => lamp switch
    {
        EzIidxClearLamp.FullCombo => "clearlump_blue.png",
        EzIidxClearLamp.ExHardClear => "clearlump_orange.png",
        EzIidxClearLamp.HardClear => "clearlump_red.png",
        EzIidxClearLamp.Clear => "clearlump_white.png",
        EzIidxClearLamp.EasyClear => "clearlump_green.png",
        EzIidxClearLamp.AssistClear => "clearlump_purple.png",
        EzIidxClearLamp.Failed => "clearlump_red.png",
        _ => null,
    };

    internal static Color4 GetLampColour(EzIidxClearLamp lamp) => lamp switch
    {
        EzIidxClearLamp.FullCombo => new Color4(94, 245, 255, 255),
        EzIidxClearLamp.ExHardClear => new Color4(255, 224, 72, 255),
        EzIidxClearLamp.HardClear => new Color4(255, 92, 92, 255),
        EzIidxClearLamp.Clear => new Color4(72, 186, 255, 255),
        EzIidxClearLamp.EasyClear => new Color4(98, 232, 124, 255),
        EzIidxClearLamp.AssistClear => new Color4(194, 114, 255, 255),
        EzIidxClearLamp.Failed => new Color4(210, 68, 46, 255),
        _ => new Color4(58, 66, 78, 190),
    };

    #endregion

    #region Sub-Components (Strict ui-layout.mdc & RefCount-Safe Texture Lifecycle)

    /// <summary>
    /// 零悬空引用安全的谱面曲绘视图：绝不缓存或跨对象共享裸 TextureWithRefCount！
    /// 底层固定显示原版 select/mselect/thumbnail_dummy_usr.png，上层由 DelayedLoadUnloadWrapper
    /// 按需挂载独立 BeatmapBackgroundSprite / 安全面板加载器，销毁时自动释放引用计数。
    /// </summary>
    private sealed partial class Iidx33SafeBeatmapThumb : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly bool usePanel;
        private readonly double loadDelayMs;
        private readonly Container dynamicLayer;
        private string? boundKey;
        private BeatmapInfo? boundMap;
        private DelayedLoadUnloadWrapper? activeWrapper;
        private bool hasLoadedContent;
        private bool loadFailed;
        private bool bypassLoadDelay;

        public bool BypassLoadDelay
        {
            get => bypassLoadDelay;
            set
            {
                if (bypassLoadDelay == value)
                    return;

                bypassLoadDelay = value;
                if (value && boundMap != null && !IsContentReady)
                    mountWrapper(boundMap);
            }
        }

        public bool IsContentReady =>
            boundKey == null
            || activeWrapper == null
            || loadFailed
            || hasLoadedContent
            || activeWrapper.Content is { IsLoaded: true };

        public Iidx33SafeBeatmapThumb(SongSelectBeatmaniaIidx owner, bool usePanel, double loadDelayMs)
        {
            this.owner = owner;
            this.usePanel = usePanel;
            this.loadDelayMs = loadDelayMs;
            Masking = true;

            InternalChildren = new Drawable[]
            {
                new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    FillMode = FillMode.Fill,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Texture = owner.getSelectTex("mselect/thumbnail_dummy_usr.png") ?? owner.getSelectTex("mselect/mv_default_thum.png"),
                },
                dynamicLayer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                },
            };
        }

        public void SetBeatmap(BeatmapInfo? map)
        {
            string? bgFile = map?.Metadata?.BackgroundFile;
            string? key = map != null && !string.IsNullOrEmpty(bgFile)
                ? $"{map.BeatmapSet?.ID}:{bgFile}"
                : null;

            if (string.Equals(boundKey, key, StringComparison.Ordinal))
                return;

            boundKey = key;
            boundMap = map;
            activeWrapper = null;
            hasLoadedContent = false;
            loadFailed = false;
            dynamicLayer.Clear();

            if (map == null || string.IsNullOrEmpty(bgFile))
                return;

            mountWrapper(map);
        }

        private void mountWrapper(BeatmapInfo targetMap)
        {
            hasLoadedContent = false;
            loadFailed = false;
            dynamicLayer.Clear();

            var wrapper = new DelayedLoadUnloadWrapper(() =>
            {
                try
                {
                    var working = owner.GetWorkingBeatmap(targetMap);
                    if (!usePanel)
                    {
                        return new Iidx33SafeFullBackgroundSprite(working, instantShow: bypassLoadDelay);
                    }

                    return new Iidx33SafePanelBackgroundSprite(working, instantShow: bypassLoadDelay);
                }
                catch
                {
                    loadFailed = true;
                    return Empty();
                }
            }, timeBeforeLoad: bypassLoadDelay ? 0 : loadDelayMs, timeBeforeUnload: 4000)
            {
                RelativeSizeAxes = Axes.Both,
            };
            wrapper.DelayedLoadComplete += _ => hasLoadedContent = true;
            activeWrapper = wrapper;
            dynamicLayer.Add(wrapper);
        }

        public void SetArtworkPath(string? filePath)
        {
            string? key = !string.IsNullOrWhiteSpace(filePath) ? $"file:{filePath}" : null;
            if (string.Equals(boundKey, key, StringComparison.OrdinalIgnoreCase))
                return;

            boundKey = key;
            boundMap = null;
            activeWrapper = null;
            hasLoadedContent = false;
            loadFailed = false;
            dynamicLayer.Clear();

            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            string capturedPath = filePath;
            var wrapper = new DelayedLoadUnloadWrapper(() =>
            {
                try
                {
                    Texture? tex = owner.LoadLocalArtworkTexture(capturedPath);
                    if (tex is { Available: true })
                    {
                        return new Sprite
                        {
                            RelativeSizeAxes = Axes.Both,
                            FillMode = FillMode.Fill,
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Texture = tex,
                        };
                    }
                }
                catch
                {
                    loadFailed = true;
                }

                return Empty();
            }, timeBeforeLoad: bypassLoadDelay ? 0 : loadDelayMs, timeBeforeUnload: 4000)
            {
                RelativeSizeAxes = Axes.Both,
            };
            wrapper.DelayedLoadComplete += _ => hasLoadedContent = true;
            activeWrapper = wrapper;
            dynamicLayer.Add(wrapper);
        }
    }

    private sealed partial class Iidx33SafeFullBackgroundSprite : BeatmapBackgroundSprite
    {
        private readonly bool instantShow;

        public Iidx33SafeFullBackgroundSprite(IWorkingBeatmap working, bool instantShow = false)
            : base(working)
        {
            this.instantShow = instantShow;
            RelativeSizeAxes = Axes.Both;
            FillMode = FillMode.Fill;
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            Alpha = 0f;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            if (Texture is { Available: true })
            {
                if (instantShow)
                    Alpha = 1f;
                else
                    this.FadeIn(110, Easing.OutQuint);
            }
            else
            {
                Texture = null;
                Alpha = 0f;
            }
        }
    }

    private sealed partial class Iidx33SafePanelBackgroundSprite : Sprite
    {
        private readonly IWorkingBeatmap working;
        private readonly bool instantShow;

        public Iidx33SafePanelBackgroundSprite(IWorkingBeatmap working, bool instantShow = false)
        {
            this.working = working;
            this.instantShow = instantShow;
            RelativeSizeAxes = Axes.Both;
            FillMode = FillMode.Fill;
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            Alpha = 0f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            try
            {
                Texture? tex = working.GetPanelBackground() ?? working.GetBackground();
                if (tex is { Available: true })
                    Texture = tex;
            }
            catch
            {
                Texture = null;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            if (Texture is { Available: true })
            {
                if (instantShow)
                    Alpha = 1f;
                else
                    this.FadeIn(110, Easing.OutQuint);
            }
            else
                Alpha = 0f;
        }
    }

    /// <summary>
    /// 合幕期间在绘制线程分批（每帧最多 24 张）真实提交 DrawQuad，提前完成 GPU 上传与 TextureAtlas 分配。
    /// 不在 DrawNode 中直接修改 Drawable 属性，使用快照 + volatile 已绘制进度保障线程安全。
    /// </summary>
    private sealed partial class IidxTextureGpuPreuploader : Drawable
    {
        private const int batch_size = 24;

        private Texture[] textures = Array.Empty<Texture>();
        private int uploadCursor;
        private int pendingBatchStart;
        private int pendingBatchCount;
        private int pendingDrawSeq;
        private bool awaitingDraw;
        private bool finalizeDrawQueued;
        private volatile int lastDrawSeq;
        private volatile bool complete;

        public bool IsComplete => complete;

        public void StartUpload(IReadOnlyList<Texture> sourceTextures)
        {
            var list = new List<Texture>(sourceTextures.Count);
            for (int i = 0; i < sourceTextures.Count; i++)
            {
                Texture tex = sourceTextures[i];
                if (tex is { Available: true })
                    list.Add(tex);
            }

            uploadCursor = 0;
            pendingBatchStart = 0;
            pendingBatchCount = 0;
            awaitingDraw = false;
            finalizeDrawQueued = false;
            pendingDrawSeq = 0;
            lastDrawSeq = 0;

            if (list.Count == 0)
            {
                textures = Array.Empty<Texture>();
                complete = true;
                Alpha = 0f;
                return;
            }

            textures = list.ToArray();
            complete = false;
            Alpha = 1f;
            queueNextBatch();
        }

        public void Reset()
        {
            textures = Array.Empty<Texture>();
            uploadCursor = 0;
            pendingBatchStart = 0;
            pendingBatchCount = 0;
            pendingDrawSeq = 0;
            awaitingDraw = false;
            finalizeDrawQueued = false;
            lastDrawSeq = 0;
            complete = false;
            Alpha = 0f;
            Invalidate(Invalidation.DrawNode);
        }

        protected override void Update()
        {
            base.Update();

            if (complete || textures.Length == 0)
            {
                Alpha = 0f;
                return;
            }

            if (!awaitingDraw || lastDrawSeq < pendingDrawSeq)
                return;

            uploadCursor = Math.Min(textures.Length, pendingBatchStart + pendingBatchCount);
            awaitingDraw = false;

            if (uploadCursor < textures.Length)
            {
                queueNextBatch();
            }
            else if (!finalizeDrawQueued)
            {
                finalizeDrawQueued = true;
                pendingBatchStart = uploadCursor;
                pendingBatchCount = 0;
                pendingDrawSeq++;
                awaitingDraw = true;
                Invalidate(Invalidation.DrawNode);
            }
            else
            {
                complete = true;
                textures = Array.Empty<Texture>();
                Alpha = 0f;
            }
        }

        private void queueNextBatch()
        {
            pendingBatchStart = uploadCursor;
            pendingBatchCount = Math.Min(batch_size, textures.Length - uploadCursor);
            pendingDrawSeq++;
            awaitingDraw = true;
            Invalidate(Invalidation.DrawNode);
        }

        private void markDrawCompleted(int drawSeq)
        {
            int current = lastDrawSeq;
            while (drawSeq > current)
            {
                int prev = Interlocked.CompareExchange(ref lastDrawSeq, drawSeq, current);
                if (prev == current)
                    break;
                current = prev;
            }
        }

        protected override DrawNode CreateDrawNode() => new PreuploadDrawNode(this);

        private sealed class PreuploadDrawNode : DrawNode
        {
            private IidxTextureGpuPreuploader source => (IidxTextureGpuPreuploader)Source;
            private Texture[] snapshotTextures = Array.Empty<Texture>();
            private int snapshotStart;
            private int snapshotCount;
            private int snapshotDrawSeq;
            private bool shouldMark;

            public PreuploadDrawNode(IidxTextureGpuPreuploader source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();
                snapshotTextures = source.textures;
                snapshotStart = source.pendingBatchStart;
                snapshotCount = source.pendingBatchCount;
                snapshotDrawSeq = source.pendingDrawSeq;
                shouldMark = source.awaitingDraw;
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                if (snapshotCount > 0 && snapshotTextures.Length > 0)
                {
                    int end = Math.Min(snapshotStart + snapshotCount, snapshotTextures.Length);
                    Quad quad = new Quad(0, 0, 1, 1) * DrawInfo.Matrix;
                    ColourInfo white = ColourInfo.SingleColour(Color4.White);

                    for (int i = snapshotStart; i < end; i++)
                    {
                        Texture tex = snapshotTextures[i];
                        if (tex is { Available: true })
                            renderer.DrawQuad(tex, quad, white);
                    }
                }

                if (shouldMark)
                    source.markDrawCompleted(snapshotDrawSeq);
            }
        }
    }

    /// <summary>
    /// 实心凸六边形渲染器（仅用于六维雷达实心多边形）。
    /// </summary>
    private sealed partial class ConvexHexagonSprite : Box
    {
        private Vector2 center;
        private readonly Vector2[] vertices = new Vector2[6];
        private bool hasVertices;

        public void SetPolygon(Vector2 polyCenter, Vector2[] polyVertices)
        {
            center = polyCenter;
            for (int i = 0; i < 6 && i < polyVertices.Length; i++)
                vertices[i] = polyVertices[i];

            hasVertices = polyVertices.Length >= 6;
            Invalidate(Invalidation.DrawNode);
        }

        public void ClearPolygon()
        {
            hasVertices = false;
            Invalidate(Invalidation.DrawNode);
        }

        protected override DrawNode CreateDrawNode() => new ConvexHexagonDrawNode(this);

        private sealed class ConvexHexagonDrawNode : SpriteDrawNode
        {
            private Vector2 center;
            private readonly Vector2[] vertices = new Vector2[6];
            private bool hasVertices;

            private ConvexHexagonSprite source => (ConvexHexagonSprite)Source;

            public ConvexHexagonDrawNode(ConvexHexagonSprite source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();
                center = source.center;
                hasVertices = source.hasVertices;
                if (hasVertices)
                {
                    for (int i = 0; i < 6; i++)
                        vertices[i] = source.vertices[i];
                }
            }

            protected override void Blit(IRenderer renderer)
            {
                if (!hasVertices)
                    return;

                var white = renderer.WhitePixel;
                Vector2 c = Vector2Extensions.Transform(center, DrawInfo.Matrix);

                for (int i = 0; i < 6; i++)
                {
                    Vector2 p1 = Vector2Extensions.Transform(vertices[i], DrawInfo.Matrix);
                    Vector2 p2 = Vector2Extensions.Transform(vertices[(i + 1) % 6], DrawInfo.Matrix);
                    var triQuad = new Quad(c, p1, p2, p2);
                    renderer.DrawQuad(white, triQuad, DrawColourInfo.Colour);
                }
            }

            protected override bool CanDrawOpaqueInterior => false;
        }
    }

    private sealed partial class Iidx33NotesRadarCard : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly Sprite wakuOuter;
        private readonly Sprite wakuInner;
        private readonly Sprite titleSprite;
        private readonly Sprite noDataSprite;
        private readonly ConvexHexagonSprite solidPolygon;
        private readonly Container outlineLayer;
        private readonly Sprite[] axisDots = new Sprite[6];
        private bool playerMode;

        private static readonly string[] axis_keys = { "notes", "peak", "scratch", "sof_lan", "charge", "chord" };
        private static readonly Vector2[] label_offsets =
        {
            new Vector2(116f, 34f),
            new Vector2(226f, 94f),
            new Vector2(220f, 204f),
            new Vector2(114f, 258f),
            new Vector2(6f, 204f),
            new Vector2(10f, 94f),
        };

        public Iidx33NotesRadarCard(SongSelectBeatmaniaIidx owner)
        {
            this.owner = owner;

            InternalChildren = new Drawable[]
            {
                new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(0f, 6f),
                    Size = new Vector2(228f, 228f),
                    Texture = owner.getSelectTex("radar/nradar_circle_shadow.png"),
                    Alpha = 0.90f,
                },
                wakuOuter = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(0f, 4f),
                    Size = new Vector2(224f, 254f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex("radar/nradar_waku01.png"),
                },
                wakuInner = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(0f, 8f),
                    Size = new Vector2(154f, 154f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex("radar/nradar_waku02.png"),
                },
                solidPolygon = new ConvexHexagonSprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(236, 48, 154, 178),
                },
                outlineLayer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                },
                titleSprite = new Sprite
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Position = new Vector2(0f, 10f),
                    Size = new Vector2(202f, 16f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex("radar/nradar_name.png"),
                },
                noDataSprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Position = new Vector2(0f, 6f),
                    Size = new Vector2(148f, 30f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex("radar/nradar_nodata.png"),
                    Alpha = 0f,
                },
            };

            for (int i = 0; i < 6; i++)
            {
                AddInternal(axisLabelSprites[i] = new Sprite
                {
                    Position = label_offsets[i],
                    Size = new Vector2(68f, 14f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex($"radar/nradar_{axis_keys[i]}.png"),
                });

                axisDots[i] = new Sprite
                {
                    Origin = Anchor.Centre,
                    Size = new Vector2(10f, 10f),
                    Texture = owner.getSelectTex($"radar/dot_{axis_keys[i]}.png"),
                    Alpha = 0f,
                };
                AddInternal(axisDots[i]);
            }
        }

        public void SetMode(bool isPlayerMode)
        {
            if (playerMode == isPlayerMode)
                return;

            playerMode = isPlayerMode;
            wakuOuter.Texture = owner.getSelectTex(isPlayerMode ? "radar/nradar_waku01_pl.png" : "radar/nradar_waku01.png");
            wakuInner.Texture = owner.getSelectTex(isPlayerMode ? "radar/nradar_waku02_pl.png" : "radar/nradar_waku02.png");
            titleSprite.Texture = owner.getSelectTex(isPlayerMode ? "radar/nradar_name_pl.png" : "radar/nradar_name.png");
            PlayEntranceAnimation();
        }

        private IidxSelectClipPlayer? unfoldSongClip;
        private IidxSelectClipPlayer? unfoldPlayerClip;

        public bool AreEntranceClipsLoaded =>
            (unfoldSongClip == null || unfoldSongClip.IsLoaded)
            && (unfoldPlayerClip == null || unfoldPlayerClip.IsLoaded);

        [BackgroundDependencyLoader]
        private void load()
        {
            unfoldSongClip = createRadarUnfoldClip(isPlayer: false);
            unfoldPlayerClip = createRadarUnfoldClip(isPlayer: true);
            PrimeEntranceClipsPaused();
        }

        public void PrimeEntranceClipsPaused()
        {
            if (unfoldSongClip != null)
            {
                unfoldSongClip.PrimePausedAtStart();
                unfoldSongClip.Alpha = 0f;
            }
            if (unfoldPlayerClip != null)
            {
                unfoldPlayerClip.PrimePausedAtStart();
                unfoldPlayerClip.Alpha = 0f;
            }
        }
        private readonly Box[] spokeLines = new Box[6];
        private readonly Box[] borderLines = new Box[6];
        private readonly float[] scratchValues = new float[6];
        private readonly Vector2[] scratchPts = new Vector2[6];
        private bool linesAllocated;
        private readonly Sprite[] axisLabelSprites = new Sprite[6];
        private readonly float[] displayedValues = new float[6];
        private float unfoldProgress = 1f;
        private float unfoldElapsedMs;
        private bool unfoldAnimating;
        private bool radarHasData;

        private void ensureLinePool()
        {
            if (linesAllocated)
                return;

            linesAllocated = true;
            var spokeCol = new Color4(255, 224, 246, 125);
            var borderCol = new Color4(255, 138, 214, 235);

            for (int i = 0; i < 6; i++)
            {
                spokeLines[i] = new Box
                {
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(1f, 1.4f),
                    Colour = spokeCol,
                    Alpha = 0f,
                };
                borderLines[i] = new Box
                {
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(1f, 2.0f),
                    Colour = borderCol,
                    Alpha = 0f,
                };
                outlineLayer.Add(spokeLines[i]);
                outlineLayer.Add(borderLines[i]);
            }
        }

        public void PlayEntranceAnimation()
        {
            // 按 Song/Player 模式分别驱动预建的 x_notes_radar，绝不在揭幕瞬间懒建
            IidxSelectClipPlayer? activeClip;
            if (playerMode)
            {
                activeClip = unfoldPlayerClip;
                if (unfoldSongClip != null)
                    unfoldSongClip.Alpha = 0f;
            }
            else
            {
                activeClip = unfoldSongClip;
                if (unfoldPlayerClip != null)
                    unfoldPlayerClip.Alpha = 0f;
            }

            if (activeClip != null)
            {
                activeClip.ResumeFromPause();
                activeClip.FinishTransforms();
                activeClip.Alpha = 0.72f;
                activeClip.Restart(0.0);
                activeClip.Delay(470).FadeOut(180, Easing.OutQuint);
            }

            // 复刻原生节奏：六边形与数值随外框缩入展开（~430ms），六个标签 33ms 步进淡入
            unfoldProgress = 0f;
            unfoldElapsedMs = 0f;
            unfoldAnimating = true;
            for (int i = 0; i < 6; i++)
            {
                axisLabelSprites[i].FinishTransforms();
                axisLabelSprites[i].Alpha = 0f;
                axisLabelSprites[i].Delay(i * 33.0).FadeTo(1f, 120.0, Easing.OutQuint);
            }
        }

        private IidxSelectClipPlayer? createRadarUnfoldClip(bool isPlayer)
        {
            var clip = owner.createClipPlayer(
                "x_notes_radar",
                textureOverrides: isPlayer ? null : radar_song_overrides,
                hiddenTextures: radar_unfold_hidden);
            if (clip != null)
            {
                clip.Size = new Vector2(300f, 300f);
                clip.Alpha = 0f;
                AddInternal(clip);
            }

            return clip;
        }

        public void SetNoData()
        {
            ensureLinePool();
            solidPolygon.ClearPolygon();
            noDataSprite.Alpha = 1f;
            for (int i = 0; i < 6; i++)
            {
                axisDots[i].Alpha = 0f;
                spokeLines[i].Alpha = 0f;
                borderLines[i].Alpha = 0f;
            }
        }

        public void SetValues(float notes, float chord, float peak, float charge, float scratch, float sofLan)
        {
            ensureLinePool();
            noDataSprite.Alpha = 0f;

            // 目标值入账；实际落点由 Update 渐变推进（入场随外框展开、换曲 ~300ms 插值），不再瞬时跳变
            scratchValues[0] = Math.Clamp(notes, 0.08f, 1f);
            scratchValues[1] = Math.Clamp(peak, 0.08f, 1f);
            scratchValues[2] = Math.Clamp(scratch, 0.08f, 1f);
            scratchValues[3] = Math.Clamp(sofLan, 0.08f, 1f);
            scratchValues[4] = Math.Clamp(charge, 0.08f, 1f);
            scratchValues[5] = Math.Clamp(chord, 0.08f, 1f);
            radarHasData = true;
            applyRadarGeometry();
        }

        protected override void Update()
        {
            base.Update();

            bool dirty = false;

            if (unfoldAnimating)
            {
                unfoldElapsedMs += Math.Min((float)Time.Elapsed, 50f);
                float next = Math.Clamp(unfoldElapsedMs / 430f, 0f, 1f);
                if (next != unfoldProgress)
                {
                    unfoldProgress = next;
                    dirty = true;
                }

                if (unfoldProgress >= 1f)
                    unfoldAnimating = false;
            }

            if (radarHasData)
            {
                float factor = 1f - MathF.Exp(-Math.Max((float)Time.Elapsed, 0f) / 80f);
                for (int i = 0; i < 6; i++)
                {
                    float target = scratchValues[i];
                    if (MathF.Abs(displayedValues[i] - target) > 0.0005f)
                    {
                        displayedValues[i] += (target - displayedValues[i]) * factor;
                        if (MathF.Abs(displayedValues[i] - target) <= 0.0005f)
                            displayedValues[i] = target;
                        dirty = true;
                    }
                }
            }

            if (dirty && radarHasData)
                applyRadarGeometry();
        }

        private void applyRadarGeometry()
        {
            if (!linesAllocated)
                return;

            Vector2 center = new Vector2(150f, 156f);
            const float radius = 84f;

            for (int i = 0; i < 6; i++)
            {
                float angleRad = (-90f + i * 60f) * MathF.PI / 180f;
                Vector2 dir = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));
                scratchPts[i] = center + dir * (radius * displayedValues[i] * unfoldProgress);

                axisDots[i].Position = scratchPts[i];
                axisDots[i].Alpha = unfoldProgress > 0.01f ? 1f : 0f;

                updateLineSegment(spokeLines[i], center, scratchPts[i], 1.4f);
            }

            solidPolygon.SetPolygon(center, scratchPts);

            for (int i = 0; i < 6; i++)
                updateLineSegment(borderLines[i], scratchPts[i], scratchPts[(i + 1) % 6], 2.0f);
        }

        private static void updateLineSegment(Box line, Vector2 a, Vector2 b, float thickness)
        {
            Vector2 diff = b - a;
            float len = diff.Length;
            if (len < 0.5f)
            {
                line.Alpha = 0f;
                return;
            }

            line.Position = a;
            line.Size = new Vector2(len, thickness);
            line.Rotation = MathF.Atan2(diff.Y, diff.X) * 180f / MathF.PI;
            line.Alpha = 1f;
        }
    }

    private sealed partial class Iidx33DiffCupSlot : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private int activeCupTypeIndex;
        private string slotCode;
        private readonly Sprite selRing;
        private readonly Sprite strawSprite;
        private readonly Sprite cupBodySprite;
        private readonly Sprite wakuMaskSprite;
        private readonly Sprite cupLiquidSprite;
        private readonly Sprite txSprite;
        private readonly Sprite levelNumberSprite;
        private readonly Sprite levelGlowSprite;
        private readonly OsuSpriteText levelFallbackText;
        private readonly Sprite clearLampGlow;
        private bool hasBeatmap;
        private bool isSelected;
        private double glowPhaseSec;

        public Action? OnSelected;

        public Iidx33DiffCupSlot(SongSelectBeatmaniaIidx owner, int slotIndex)
        {
            this.owner = owner;
            activeCupTypeIndex = Math.Clamp(slotIndex, 0, diff_slot_codes.Length - 1);
            slotCode = diff_slot_codes[activeCupTypeIndex];
            Origin = Anchor.Centre;
            Size = new Vector2(152f, 196f);

            string txName = diff_slot_names[activeCupTypeIndex];

            InternalChildren = new Drawable[]
            {
                selRing = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(76f, 86f),
                    Size = new Vector2(152f, 152f),
                    Texture = owner.getSelectTex("mselect/33diff_waku_sel.png"),
                    Alpha = 0f,
                },
                // 对齐原版 diff_* AFP：吸管以底部枢轴 (rot_orig=(3.7,100)) 选中时左倾 -30°、失焦回正 0°
                strawSprite = new Sprite
                {
                    Origin = Anchor.BottomCentre,
                    Position = new Vector2(76f, 96f),
                    Size = new Vector2(24f, 92f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex("mselect/33diff_straw.png"),
                },
                cupBodySprite = new Sprite
                {
                    Position = new Vector2(20f, 18f),
                    Size = new Vector2(112f, 138f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex($"mselect/33diff_waku_{slotCode}.png"),
                },
                wakuMaskSprite = new Sprite
                {
                    Position = new Vector2(20f, 18f),
                    Size = new Vector2(112f, 138f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex("mselect/33diff_waku_mask.png"),
                    Blending = BlendingParameters.Additive,
                    Alpha = 0f,
                },
                cupLiquidSprite = new Sprite
                {
                    Position = new Vector2(46f, 48f),
                    Size = new Vector2(60f, 64f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex($"mselect/33diff_liquid_{slotCode}.png"),
                },
                // 杯内原版 IIDX 33 等级数字贴图 (n_{code}{lv:D2}[_sel].png) + 选中态加法呼吸微光
                levelNumberSprite = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(76f, 82f),
                    Size = new Vector2(66f, 62f),
                    FillMode = FillMode.Fit,
                    Alpha = 0f,
                },
                levelGlowSprite = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(76f, 82f),
                    Size = new Vector2(74f, 74f),
                    FillMode = FillMode.Fit,
                    Blending = BlendingParameters.Additive,
                    Alpha = 0f,
                },
                levelFallbackText = new OsuSpriteText
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(76f, 82f),
                    Text = string.Empty,
                    Font = OsuFont.Default.With(size: 38f, weight: FontWeight.Bold),
                    Colour = diff_slot_colours[activeCupTypeIndex],
                    Alpha = 0f,
                },
                txSprite = new Sprite
                {
                    Origin = Anchor.Centre,
                    Position = new Vector2(76f, 166f),
                    Size = new Vector2(126f, 32f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getSelectTex($"mselect/33diff_tx_{txName}.png"),
                },
                clearLampGlow = new Sprite
                {
                    Position = new Vector2(36f, 184f),
                    Size = new Vector2(80f, 9f),
                    FillMode = FillMode.Stretch,
                    Alpha = 0f,
                },
            };
        }

        public void ApplyCupType(int cupTypeIndex)
        {
            int clamped = Math.Clamp(cupTypeIndex, 0, diff_slot_codes.Length - 1);
            if (clamped == activeCupTypeIndex)
                return;

            activeCupTypeIndex = clamped;
            slotCode = diff_slot_codes[clamped];
            string txName = diff_slot_names[clamped];

            cupBodySprite.Texture = owner.getSelectTex($"mselect/33diff_waku_{slotCode}.png");
            cupLiquidSprite.Texture = owner.getSelectTex($"mselect/33diff_liquid_{slotCode}.png");
            txSprite.Texture = owner.getSelectTex($"mselect/33diff_tx_{txName}.png");
            levelFallbackText.Colour = diff_slot_colours[clamped];
        }

        public void TickSelectionRing(double dt)
        {
            if (!isSelected)
                return;

            // 原版 diff_* AFP 选环角速度为 180°/s (0.18°/ms)，并附带 n_*_sel 加法脉冲呼吸
            selRing.Rotation = (float)((selRing.Rotation + dt * 0.18) % 360.0);
            glowPhaseSec += dt / 1000.0;
            if (levelGlowSprite.Texture != null)
                levelGlowSprite.Alpha = 0.20f + 0.18f * MathF.Sin((float)(glowPhaseSec * MathF.PI * 2.0));
        }

        public void BindEmpty()
        {
            bool wasSelected = isSelected;
            hasBeatmap = false;
            isSelected = false;
            Alpha = 0.28f;
            selRing.Alpha = 0f;
            wakuMaskSprite.Alpha = 0f;
            levelNumberSprite.Alpha = 0f;
            levelGlowSprite.Alpha = 0f;
            levelFallbackText.Alpha = 0f;
            clearLampGlow.Alpha = 0f;
            if (wasSelected || MathF.Abs(strawSprite.Rotation) > 0.1f)
                strawSprite.RotateTo(0f, 167, Easing.OutQuint);
            this.ScaleTo(0.96f, 130, Easing.OutQuint);
        }

        public void BindBeatmap(BeatmapInfo beatmap, bool selected, EzIidxClearLamp lamp, int? overrideCupType = null)
        {
            if (overrideCupType.HasValue)
                ApplyCupType(overrideCupType.Value);

            bool selectionChanged = isSelected != selected;
            hasBeatmap = true;
            isSelected = selected;
            Alpha = selected ? 1f : 0.88f;

            if (selectionChanged)
            {
                strawSprite.FinishTransforms();
                strawSprite.RotateTo(selected ? -30f : 0f, 167, Easing.OutQuint);

                wakuMaskSprite.FinishTransforms();
                wakuMaskSprite.FadeTo(selected ? 0.34f : 0f, 167, Easing.OutQuint);

                selRing.FinishTransforms();
                if (selected)
                {
                    selRing.ScaleTo(0.25f).ScaleTo(1f, 167, Easing.OutBack);
                    selRing.FadeIn(140, Easing.OutQuint);
                    txSprite.FinishTransforms();
                    txSprite.ScaleTo(1f).ScaleTo(0.90f, 65, Easing.OutQuad).Then().ScaleTo(1f, 110, Easing.OutBack);
                    glowPhaseSec = 0.0;
                }
                else
                {
                    selRing.FadeOut(120, Easing.OutQuint);
                    levelGlowSprite.Alpha = 0f;
                }
            }
            else
            {
                selRing.Alpha = selected ? 1f : 0f;
                wakuMaskSprite.Alpha = selected ? 0.34f : 0f;
                if (!selected)
                    levelGlowSprite.Alpha = 0f;
            }

            int lv = ResolveIidxDisplayLevel(beatmap.StarRating, beatmap.DifficultyName);
            string suffix = selected ? "_sel" : string.Empty;
            Texture? lvTex = lv >= 0 && lv <= 12
                ? (owner.getSelectTex($"mselect/n_{slotCode}{lv:D2}{suffix}.png")
                   ?? owner.getSelectTex($"mselect/n_{slotCode}{lv:D2}.png"))
                : null;

            if (lvTex != null)
            {
                levelNumberSprite.Texture = lvTex;
                levelNumberSprite.Size = selected ? new Vector2(74f, 74f) : new Vector2(66f, 62f);
                levelNumberSprite.Alpha = 1f;
                levelGlowSprite.Texture = selected ? lvTex : null;
                levelFallbackText.Alpha = 0f;
            }
            else
            {
                levelNumberSprite.Alpha = 0f;
                levelGlowSprite.Texture = null;
                levelGlowSprite.Alpha = 0f;
                levelFallbackText.Text = lv.ToString(CultureInfo.InvariantCulture);
                levelFallbackText.Colour = selected ? Color4.White : diff_slot_colours[activeCupTypeIndex];
                levelFallbackText.Scale = new Vector2(selected ? 1.12f : 1.0f);
                levelFallbackText.Alpha = 1f;
            }

            string? lampTex = GetCupClearLampTextureName(lamp);
            if (lampTex != null)
            {
                clearLampGlow.Texture = owner.getSelectTex($"mselect/{lampTex}");
                clearLampGlow.Alpha = 0.92f;
            }
            else
            {
                clearLampGlow.Alpha = 0f;
            }

            this.ScaleTo(selected ? 1.04f : 0.96f, 130, Easing.OutQuint);
        }

        public void BindHierarchySibling(EzSongSelectHierarchySiblingDifficulty sibling, bool selected, int? overrideCupType = null)
        {
            ApplyCupType(overrideCupType ?? Math.Clamp(sibling.DifficultyTier, 0, 4));

            bool selectionChanged = isSelected != selected;
            hasBeatmap = true;
            isSelected = selected;
            Alpha = selected ? 1f : 0.88f;

            if (selectionChanged)
            {
                strawSprite.FinishTransforms();
                strawSprite.RotateTo(selected ? -30f : 0f, 167, Easing.OutQuint);

                wakuMaskSprite.FinishTransforms();
                wakuMaskSprite.FadeTo(selected ? 0.34f : 0f, 167, Easing.OutQuint);

                selRing.FinishTransforms();
                if (selected)
                {
                    selRing.ScaleTo(0.25f).ScaleTo(1f, 167, Easing.OutBack);
                    selRing.FadeIn(140, Easing.OutQuint);
                    txSprite.FinishTransforms();
                    txSprite.ScaleTo(1f).ScaleTo(0.90f, 65, Easing.OutQuad).Then().ScaleTo(1f, 110, Easing.OutBack);
                    glowPhaseSec = 0.0;
                }
                else
                {
                    selRing.FadeOut(120, Easing.OutQuint);
                    levelGlowSprite.Alpha = 0f;
                }
            }
            else
            {
                selRing.Alpha = selected ? 1f : 0f;
                wakuMaskSprite.Alpha = selected ? 0.34f : 0f;
                if (!selected)
                    levelGlowSprite.Alpha = 0f;
            }

            int lv = sibling.LevelValue > 0 ? sibling.LevelValue : 0;
            if (lv <= 0 && !string.IsNullOrWhiteSpace(sibling.LevelText))
            {
                var m = Regex.Match(sibling.LevelText, @"\d+");
                if (m.Success)
                    int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv);
            }

            string suffix = selected ? "_sel" : string.Empty;
            Texture? lvTex = lv >= 1 && lv <= 12
                ? (owner.getSelectTex($"mselect/n_{slotCode}{lv:D2}{suffix}.png")
                   ?? owner.getSelectTex($"mselect/n_{slotCode}{lv:D2}.png"))
                : null;

            if (lvTex != null)
            {
                levelNumberSprite.Texture = lvTex;
                levelNumberSprite.Size = selected ? new Vector2(74f, 74f) : new Vector2(66f, 62f);
                levelNumberSprite.Alpha = 1f;
                levelGlowSprite.Texture = selected ? lvTex : null;
                levelFallbackText.Alpha = 0f;
            }
            else
            {
                levelNumberSprite.Alpha = 0f;
                levelGlowSprite.Texture = null;
                levelGlowSprite.Alpha = 0f;
                levelFallbackText.Text = !string.IsNullOrWhiteSpace(sibling.LevelText) ? sibling.LevelText : (lv > 0 ? lv.ToString(CultureInfo.InvariantCulture) : "?");
                levelFallbackText.Colour = selected ? Color4.White : diff_slot_colours[activeCupTypeIndex];
                levelFallbackText.Scale = new Vector2(selected ? 1.12f : 1.0f);
                levelFallbackText.Alpha = 1f;
            }

            string? lampTex = GetCupClearLampTextureName(sibling.Lamp);
            if (lampTex != null)
            {
                clearLampGlow.Texture = owner.getSelectTex($"mselect/{lampTex}");
                clearLampGlow.Alpha = 0.92f;
            }
            else
            {
                clearLampGlow.Alpha = 0f;
            }

            this.ScaleTo(selected ? 1.04f : 0.96f, 130, Easing.OutQuint);
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (!hasBeatmap)
                return false;

            OnSelected?.Invoke();
            return true;
        }
    }

    private sealed partial class Iidx33RivalRow : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly Sprite lampSprite;
        private readonly Sprite djLevelSprite;
        private readonly TruncatingSpriteText playerText;
        private readonly OsuSpriteText exText;
        private ScoreInfo? boundScore;

        public Iidx33RivalRow(SongSelectBeatmaniaIidx owner, int rankNumber)
        {
            this.owner = owner;

            InternalChild = new Iidx33DualClickHotspot(
                () =>
                {
                    if (boundScore != null)
                        owner.PresentScore(boundScore, ScorePresentType.Results);
                },
                () =>
                {
                    if (boundScore != null)
                        owner.PresentScore(boundScore, ScorePresentType.Gameplay);
                })
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Position = new Vector2(6f, 5f),
                        Text = $"#{rankNumber}",
                        Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                        Colour = rankNumber == 1 ? new Color4(255, 224, 92, 255) : new Color4(210, 226, 244, 240),
                    },
                    lampSprite = new Sprite
                    {
                        Position = new Vector2(36f, 4f),
                        Size = new Vector2(74f, 19f),
                        FillMode = FillMode.Fit,
                    },
                    djLevelSprite = new Sprite
                    {
                        Position = new Vector2(114f, 5f),
                        Size = new Vector2(46f, 17f),
                        FillMode = FillMode.Fit,
                    },
                    playerText = new TruncatingSpriteText
                    {
                        Position = new Vector2(168f, 5f),
                        MaxWidth = 176f,
                        Text = string.Empty,
                        Font = OsuFont.Default.With(size: 15f, weight: FontWeight.Bold),
                        Colour = Color4.White,
                    },
                    exText = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Position = new Vector2(-8f, 0f),
                        Text = string.Empty,
                        Font = OsuFont.Default.With(size: 15f, weight: FontWeight.Bold),
                        Colour = new Color4(178, 242, 255, 255),
                    },
                },
            };

            Alpha = 0f;
        }

        public void BindEmpty()
        {
            boundScore = null;
            Alpha = 0f;
        }

        public void BindScore(ScoreInfo score)
        {
            boundScore = score;
            Alpha = 1f;

            int ex = EzSongSelectLocalScoreCache.ComputeExScore(score);
            int maxEx = EzSongSelectLocalScoreCache.ComputeMaxExScore(score);
            string djLevel = maxEx > 0
                ? EzSongSelectLocalScoreCache.ComputeDjLevel((double)ex / maxEx)
                : EzSongSelectLocalScoreCache.ComputeDjLevel(score.Accuracy);
            var lamp = EzSongSelectLocalScoreCache.ComputeClearLamp(score);

            lampSprite.Texture = owner.getSelectTex($"status/{GetRivalLampTextureName(lamp)}");
            djLevelSprite.Texture = owner.getSelectTex($"status/rival_{djLevel.ToLowerInvariant()}.png");
            playerText.Text = string.IsNullOrWhiteSpace(score.User?.Username) ? "PLAYER" : score.User.Username.ToUpperInvariant();
            exText.Text = ex.ToString("N0", CultureInfo.InvariantCulture);
        }

        public void BindHierarchyEntry(EzSongSelectHierarchyLeaderboardEntry entry)
        {
            boundScore = null;
            Alpha = 1f;
            lampSprite.Texture = owner.getSelectTex($"status/{GetRivalLampTextureName(entry.Lamp)}");
            djLevelSprite.Texture = owner.getSelectTex($"status/rival_{entry.DjLevel.ToLowerInvariant()}.png");
            playerText.Text = string.IsNullOrWhiteSpace(entry.PlayerName) ? "PLAYER" : entry.PlayerName.ToUpperInvariant();
            exText.Text = entry.ExScore.ToString("N0", CultureInfo.InvariantCulture);
        }
    }

    private sealed partial class Iidx33ListLevelNumber : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly Sprite numberSprite;
        private readonly Sprite tensSprite;
        private readonly Sprite unitsSprite;

        public Iidx33ListLevelNumber(SongSelectBeatmaniaIidx owner)
        {
            this.owner = owner;
            InternalChildren = new Drawable[]
            {
                numberSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    FillMode = FillMode.Fit,
                },
                tensSprite = new Sprite
                {
                    Size = new Vector2(13f, 30f),
                },
                unitsSprite = new Sprite
                {
                    Position = new Vector2(14f, 0f),
                    Size = new Vector2(34f, 30f),
                },
            };
        }

        public bool SetLevel(string prefix, int level)
        {
            numberSprite.Texture = owner.ResolveListLevelTexture(prefix, level);
            bool composeDigits = level >= 13 && level <= 15;
            tensSprite.Texture = composeDigits ? owner.resolveListLevelDigitTexture(prefix, 1) : null;
            unitsSprite.Texture = composeDigits ? owner.resolveListLevelDigitTexture(prefix, level % 10) : null;

            bool hasDigits = tensSprite.Texture != null && unitsSprite.Texture != null;
            numberSprite.Alpha = numberSprite.Texture != null ? 1f : 0f;
            tensSprite.Alpha = hasDigits ? 1f : 0f;
            unitsSprite.Alpha = hasDigits ? 1f : 0f;
            return numberSprite.Texture != null || hasDigits;
        }
    }

    private sealed partial class Iidx33SongRow : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly Sprite bgSprite;
        private readonly Box lampBar;
        private readonly Iidx33ListLevelNumber levelSprite;
        private readonly OsuSpriteText levelFallbackText;
        private readonly TruncatingSpriteText titleShadow;
        private readonly TruncatingSpriteText titleText;
        private readonly Iidx33SafeBeatmapThumb miniThumb;

        public int BoundItemIndex { get; private set; } = -1;
        public object? BoundModel { get; private set; }
        public int BoundRowIndex { get; set; } = -1;
        private bool boundIsGroup;
        private bool boundHasLevelTex;
        private BeatmapInfo? boundBeatmap;

        public Iidx33SongRow(SongSelectBeatmaniaIidx owner)
        {
            this.owner = owner;

            InternalChildren = new Drawable[]
            {
                bgSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = owner.getSelectTex("mselect/listb.png"),
                },
                // 极细 Clear Lamp 竖色条
                lampBar = new Box
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(4f, 0f),
                    Size = new Vector2(6f, 40f),
                    Colour = GetLampColour(EzIidxClearLamp.NoPlay),
                },
                levelSprite = new Iidx33ListLevelNumber(owner)
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(16f, 0f),
                    Size = new Vector2(48f, 30f),
                },
                levelFallbackText = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(20f, 0f),
                    Font = OsuFont.Default.With(size: 21f, weight: FontWeight.Bold),
                    Colour = new Color4(255, 212, 92, 255),
                },
                titleShadow = new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(76f, 2f),
                    MaxWidth = 486f,
                    Font = OsuFont.Default.With(size: 25f, weight: FontWeight.Bold),
                    Colour = new Color4(4, 14, 28, 225),
                },
                titleText = new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(74f, 0f),
                    MaxWidth = 486f,
                    Font = OsuFont.Default.With(size: 25f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                // 右端 64x40 零悬空引用安全缩略图（DelayedLoadUnloadWrapper + 原版 dummy 兜底）
                miniThumb = new Iidx33SafeBeatmapThumb(owner, usePanel: true, loadDelayMs: 70)
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Position = new Vector2(-8f, 0f),
                    Size = new Vector2(64f, 40f),
                },
            };
        }

        public void BindEmpty()
        {
            BoundItemIndex = -1;
            BoundModel = null;
            boundIsGroup = false;
            boundHasLevelTex = false;
            boundBeatmap = null;
            miniThumb.SetBeatmap(null);
            Alpha = 0f;
        }

        public void SetHideTextForCursorOverlay(bool hide)
        {
            titleText.Alpha = hide ? 0f : 1f;
            titleShadow.Alpha = hide ? 0f : 1f;

            if (boundIsGroup)
                return;

            levelSprite.Alpha = !hide && boundHasLevelTex ? 1f : 0f;
            levelFallbackText.Alpha = !hide && !boundHasLevelTex ? 1f : 0f;
            miniThumb.Alpha = hide ? 0f : 1f;
            if (!hide && boundBeatmap != null)
                miniThumb.SetBeatmap(boundBeatmap);
        }

        public bool IsThumbReady => !IsPresent || Alpha <= 0f || miniThumb.Alpha <= 0f || miniThumb.IsContentReady;
        public void SetImmediateThumbLoad(bool immediate) => miniThumb.BypassLoadDelay = immediate;

        public void BindItem(CarouselItem item, int itemIndex, bool hideTextForCursorOverlay)
        {
            BoundItemIndex = itemIndex;
            BoundModel = item.Model;
            Alpha = 1f;

            if (item.Model is GroupDefinition group)
            {
                boundIsGroup = true;
                boundHasLevelTex = false;
                boundBeatmap = null;
                // 原版无底字金属文件夹条 so_b_*.png (752x52) + 原生 CATEGORY 尾槽
                bgSprite.Texture = owner.GetFolderBarTexture();
                bgSprite.Colour = Color4.White;
                lampBar.Alpha = 0f;
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = 0f;

                string gTitle = group.Title.ToString().ToUpperInvariant();
                titleText.Position = new Vector2(30f, 0f);
                titleShadow.Position = new Vector2(32f, 2f);
                titleText.MaxWidth = 448f;
                titleShadow.MaxWidth = 448f;
                titleText.Text = gTitle;
                titleShadow.Text = gTitle;
                titleText.Colour = Color4.White;
                titleText.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                titleShadow.Alpha = hideTextForCursorOverlay ? 0f : 1f;

                miniThumb.SetBeatmap(null);
                miniThumb.Alpha = 0f;
                return;
            }

            BeatmapInfo? map = item.Model switch
            {
                GroupedBeatmap gb => gb.Beatmap,
                GroupedBeatmapSet gs => owner.pickBestDifficultyInSet(gs.BeatmapSet, null),
                _ => null,
            };

            if (map == null)
            {
                BindEmpty();
                return;
            }

            boundIsGroup = false;
            boundBeatmap = map;

            bgSprite.Texture = owner.getSelectTex("mselect/listb.png");
            bgSprite.Colour = Color4.White;

            var best = owner.GetLocalBestScore(map.ID);
            lampBar.Alpha = 1f;
            lampBar.Colour = GetLampColour(best?.BestLamp ?? EzIidxClearLamp.NoPlay);

            int level = ResolveIidxDisplayLevel(map.StarRating, map.DifficultyName);
            int slotIdx = MapDifficultySlotIndex(map.StarRating, map.DifficultyName);
            string prefix = MapDifficultyPrefix(map.StarRating, map.DifficultyName);
            boundHasLevelTex = levelSprite.SetLevel(prefix, level);

            if (boundHasLevelTex)
            {
                levelSprite.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                levelFallbackText.Alpha = 0f;
            }
            else
            {
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                levelFallbackText.Colour = diff_slot_colours[slotIdx];
                levelFallbackText.Text = level.ToString(CultureInfo.InvariantCulture);
            }

            string title = !string.IsNullOrWhiteSpace(map.Metadata.TitleUnicode) ? map.Metadata.TitleUnicode : map.Metadata.Title;
            string shown = item.Model is GroupedBeatmap ? $"{title}  [{map.DifficultyName}]" : title;
            titleText.Position = new Vector2(74f, 0f);
            titleShadow.Position = new Vector2(76f, 2f);
            titleText.MaxWidth = 486f;
            titleShadow.MaxWidth = 486f;
            titleText.Text = shown;
            titleShadow.Text = shown;
            titleText.Colour = new Color4(242, 248, 255, 255);
            titleText.Alpha = hideTextForCursorOverlay ? 0f : 1f;
            titleShadow.Alpha = hideTextForCursorOverlay ? 0f : 1f;

            miniThumb.Alpha = hideTextForCursorOverlay ? 0f : 1f;
            miniThumb.SetBeatmap(map);
        }

        public void BindHierarchyNode(EzSongSelectHierarchyNode node, int itemIndex, bool hideTextForCursorOverlay)
        {
            BoundItemIndex = itemIndex;
            BoundModel = node;
            Alpha = 1f;

            if (node.Kind == EzSongSelectHierarchyNodeKind.SectionHeader)
            {
                boundIsGroup = true;
                boundHasLevelTex = false;
                boundBeatmap = null;
                bgSprite.Texture = owner.GetHierarchyFolderBarTexture(node.Kind);
                bgSprite.Colour = new Color4(170, 195, 220, 255);
                Alpha = 0.55f;
                lampBar.Alpha = 0f;
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = 0f;

                string hTitle = (node.Title ?? string.Empty).ToUpperInvariant();
                titleText.Position = new Vector2(30f, 0f);
                titleShadow.Position = new Vector2(32f, 2f);
                titleText.MaxWidth = 540f;
                titleShadow.MaxWidth = 540f;
                titleText.Text = hTitle;
                titleShadow.Text = hTitle;
                titleText.Colour = new Color4(255, 232, 152, 230);
                titleText.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                titleShadow.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                miniThumb.SetArtworkPath(null);
                miniThumb.Alpha = 0f;
                return;
            }

            if (node.IsDirectory)
            {
                boundIsGroup = true;
                boundHasLevelTex = false;
                boundBeatmap = null;
                bgSprite.Texture = owner.GetHierarchyFolderBarTexture(node.Kind);
                bgSprite.Colour = Color4.White;
                lampBar.Alpha = 0f;
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = 0f;

                string gTitle = (node.Title ?? string.Empty).ToUpperInvariant();
                if (node.ChildCount > 0)
                    gTitle = $"{gTitle}  ({node.ChildCount})";

                titleText.Position = new Vector2(30f, 0f);
                titleShadow.Position = new Vector2(32f, 2f);
                titleText.MaxWidth = 520f;
                titleShadow.MaxWidth = 520f;
                titleText.Text = gTitle;
                titleShadow.Text = gTitle;
                titleText.Colour = Color4.White;
                titleText.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                titleShadow.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                miniThumb.SetArtworkPath(null);
                miniThumb.Alpha = 0f;
                return;
            }

            boundIsGroup = false;
            boundBeatmap = null;
            bool isMissing = node.Kind == EzSongSelectHierarchyNodeKind.MissingChart;

            bgSprite.Texture = owner.getSelectTex("mselect/listb.png");
            bgSprite.Colour = isMissing ? new Color4(170, 178, 190, 255) : Color4.White;
            Alpha = isMissing ? 0.68f : 1f;

            lampBar.Alpha = 1f;
            lampBar.Colour = isMissing ? new Color4(88, 124, 152, 220) : GetLampColour(node.Lamp);

            int level = node.LevelValue;
            if (level <= 0 && !string.IsNullOrWhiteSpace(node.LevelText))
            {
                var m = Regex.Match(node.LevelText, @"\d+");
                if (m.Success)
                    int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out level);
            }

            int slotIdx = Math.Clamp(node.DifficultyTier, 0, diff_slot_colours.Length - 1);
            string prefix = MapTierToDifficultyPrefix(slotIdx);
            boundHasLevelTex = level >= 1 && level <= 15 && levelSprite.SetLevel(prefix, level);

            if (boundHasLevelTex)
            {
                levelSprite.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                levelFallbackText.Alpha = 0f;
            }
            else
            {
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                levelFallbackText.Colour = diff_slot_colours[slotIdx];
                levelFallbackText.Text = !string.IsNullOrWhiteSpace(node.LevelText) ? node.LevelText : (level > 0 ? level.ToString(CultureInfo.InvariantCulture) : "--");
            }

            string shown = string.IsNullOrWhiteSpace(node.Title) ? "Untitled" : node.Title;
            if (isMissing)
                shown = node.CanDownload ? $"{shown}  [未导入 · 可下载]" : $"{shown}  [未导入]";

            titleText.Position = new Vector2(74f, 0f);
            titleShadow.Position = new Vector2(76f, 2f);
            titleText.MaxWidth = 486f;
            titleShadow.MaxWidth = 486f;
            titleText.Text = shown;
            titleShadow.Text = shown;
            titleText.Colour = isMissing ? new Color4(200, 214, 228, 235) : new Color4(242, 248, 255, 255);
            titleText.Alpha = hideTextForCursorOverlay ? 0f : 1f;
            titleShadow.Alpha = hideTextForCursorOverlay ? 0f : 1f;

            if (!isMissing && !string.IsNullOrWhiteSpace(node.ArtworkPath))
            {
                miniThumb.Alpha = hideTextForCursorOverlay ? 0f : 1f;
                miniThumb.SetArtworkPath(node.ArtworkPath);
            }
            else
            {
                miniThumb.SetArtworkPath(null);
                miniThumb.Alpha = 0f;
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (BoundItemIndex >= 0 && BoundRowIndex >= 0)
            {
                owner.onRowClicked(BoundRowIndex);
                return true;
            }

            return false;
        }
    }

    private sealed partial class Iidx33FocusedRowOverlay : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly Iidx33ListLevelNumber levelSprite;
        private readonly OsuSpriteText levelFallbackText;
        private readonly TruncatingSpriteText titleShadow;
        private readonly TruncatingSpriteText titleText;
        private readonly Iidx33SafeBeatmapThumb miniThumb;

        public Action? OnActivated;

        public Iidx33FocusedRowOverlay(SongSelectBeatmaniaIidx owner)
        {
            this.owner = owner;

            InternalChildren = new Drawable[]
            {
                levelSprite = new Iidx33ListLevelNumber(owner)
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(16f, 0f),
                    Size = new Vector2(48f, 30f),
                },
                levelFallbackText = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(18f, 0f),
                    Font = OsuFont.Default.With(size: 22f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                titleShadow = new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(76f, 2f),
                    MaxWidth = 486f,
                    Font = OsuFont.Default.With(size: 26f, weight: FontWeight.Bold),
                    Colour = new Color4(4, 18, 42, 235),
                },
                titleText = new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Position = new Vector2(74f, 0f),
                    MaxWidth = 486f,
                    Font = OsuFont.Default.With(size: 26f, weight: FontWeight.Bold),
                    Colour = Color4.White,
                },
                miniThumb = new Iidx33SafeBeatmapThumb(owner, usePanel: true, loadDelayMs: 40)
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Position = new Vector2(-8f, 0f),
                    Size = new Vector2(64f, 40f),
                },
            };
        }

        public void BindItem(CarouselItem item, BeatmapInfo? activeBeatmap)
        {
            if (item.Model is GroupDefinition group)
            {
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = 0f;
                string gTitle = group.Title.ToString().ToUpperInvariant();
                titleText.Position = new Vector2(30f, 0f);
                titleShadow.Position = new Vector2(32f, 2f);
                titleText.MaxWidth = 448f;
                titleShadow.MaxWidth = 448f;
                titleText.Text = gTitle;
                titleShadow.Text = gTitle;
                miniThumb.SetBeatmap(null);
                miniThumb.Alpha = 0f;
                return;
            }

            BeatmapInfo? map = activeBeatmap ?? item.Model switch
            {
                GroupedBeatmap gb => gb.Beatmap,
                GroupedBeatmapSet gs => owner.pickBestDifficultyInSet(gs.BeatmapSet, null),
                _ => null,
            };

            if (map == null)
                return;

            int level = ResolveIidxDisplayLevel(map.StarRating, map.DifficultyName);
            int slotIdx = MapDifficultySlotIndex(map.StarRating, map.DifficultyName);
            string prefix = MapDifficultyPrefix(map.StarRating, map.DifficultyName);
            bool hasLevelTexture = levelSprite.SetLevel(prefix, level);

            if (hasLevelTexture)
            {
                levelSprite.Alpha = 1f;
                levelFallbackText.Alpha = 0f;
            }
            else
            {
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = 1f;
                levelFallbackText.Colour = diff_slot_colours[slotIdx];
                levelFallbackText.Text = level.ToString(CultureInfo.InvariantCulture);
            }

            string title = !string.IsNullOrWhiteSpace(map.Metadata.TitleUnicode) ? map.Metadata.TitleUnicode : map.Metadata.Title;
            string shown = item.Model is GroupedBeatmap ? $"{title}  [{map.DifficultyName}]" : title;
            titleText.Position = new Vector2(74f, 0f);
            titleShadow.Position = new Vector2(76f, 2f);
            titleText.MaxWidth = 486f;
            titleShadow.MaxWidth = 486f;
            titleText.Text = shown;
            titleShadow.Text = shown;

            miniThumb.Alpha = 1f;
            miniThumb.SetBeatmap(map);
        }

        public void BindHierarchyNode(EzSongSelectHierarchyNode node)
        {
            if (node.IsDirectory || node.Kind == EzSongSelectHierarchyNodeKind.SectionHeader)
            {
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = 0f;
                string gTitle = (node.Title ?? string.Empty).ToUpperInvariant();
                if (node.ChildCount > 0)
                    gTitle = $"{gTitle}  ({node.ChildCount})";
                titleText.Position = new Vector2(30f, 0f);
                titleShadow.Position = new Vector2(32f, 2f);
                titleText.MaxWidth = 520f;
                titleShadow.MaxWidth = 520f;
                titleText.Text = gTitle;
                titleShadow.Text = gTitle;
                miniThumb.SetArtworkPath(null);
                miniThumb.Alpha = 0f;
                return;
            }

            bool isMissing = node.Kind == EzSongSelectHierarchyNodeKind.MissingChart;
            int level = node.LevelValue;
            if (level <= 0 && !string.IsNullOrWhiteSpace(node.LevelText))
            {
                var m = Regex.Match(node.LevelText, @"\d+");
                if (m.Success)
                    int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out level);
            }

            int slotIdx = Math.Clamp(node.DifficultyTier, 0, diff_slot_colours.Length - 1);
            string prefix = MapTierToDifficultyPrefix(slotIdx);
            bool hasLevelTexture = level >= 1 && level <= 15 && levelSprite.SetLevel(prefix, level);

            if (hasLevelTexture)
            {
                levelSprite.Alpha = 1f;
                levelFallbackText.Alpha = 0f;
            }
            else
            {
                levelSprite.Alpha = 0f;
                levelFallbackText.Alpha = 1f;
                levelFallbackText.Colour = diff_slot_colours[slotIdx];
                levelFallbackText.Text = !string.IsNullOrWhiteSpace(node.LevelText) ? node.LevelText : (level > 0 ? level.ToString(CultureInfo.InvariantCulture) : "--");
            }

            string shown = string.IsNullOrWhiteSpace(node.Title) ? "Untitled" : node.Title;
            if (isMissing)
                shown = node.CanDownload ? $"{shown}  [未导入 · 可下载]" : $"{shown}  [未导入]";

            titleText.Position = new Vector2(74f, 0f);
            titleShadow.Position = new Vector2(76f, 2f);
            titleText.MaxWidth = 486f;
            titleShadow.MaxWidth = 486f;
            titleText.Text = shown;
            titleShadow.Text = shown;

            if (!isMissing && !string.IsNullOrWhiteSpace(node.ArtworkPath))
            {
                miniThumb.Alpha = 1f;
                miniThumb.SetArtworkPath(node.ArtworkPath);
            }
            else
            {
                miniThumb.SetArtworkPath(null);
                miniThumb.Alpha = 0f;
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            OnActivated?.Invoke();
            return true;
        }

        public bool IsThumbReady => !IsPresent || Alpha <= 0f || miniThumb.Alpha <= 0f || miniThumb.IsContentReady;
        public void SetImmediateThumbLoad(bool immediate) => miniThumb.BypassLoadDelay = immediate;
    }

    private sealed partial class Iidx33CategoryButton : CompositeDrawable
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly string key;
        private readonly Action onClick;
        private readonly Sprite selFrameSprite;
        private readonly IidxSelectClipPlayer? selLoopClip;
        private readonly IidxSelectClipPlayer? selDecideClip;
        private readonly Sprite iconSprite;
        private bool selected;

        public Iidx33CategoryButton(SongSelectBeatmaniaIidx owner, string key, Action onClick)
        {
            this.owner = owner;
            this.key = key;
            this.onClick = onClick;

            selLoopClip = owner.createClipPlayer("category_sel_frame");
            if (selLoopClip != null)
            {
                selLoopClip.Size = new Vector2(200f, 200f);
                selLoopClip.Scale = new Vector2(74f / 200f);
                selLoopClip.Alpha = 0f;
            }

            selDecideClip = owner.createClipPlayer("category_sel_frame_decide");
            if (selDecideClip != null)
            {
                selDecideClip.Size = new Vector2(200f, 200f);
                selDecideClip.Scale = new Vector2(74f / 200f);
                selDecideClip.Alpha = 0f;
            }

            InternalChildren = new Drawable[]
            {
                selFrameSprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(74f, 74f),
                    Texture = owner.getSelectTex("mselect/category_frame_sel3.png"),
                    Alpha = 0f,
                },
                iconSprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(68f, 68f),
                    FillMode = FillMode.Fit,
                },
            };

            if (selLoopClip != null)
                AddInternal(selLoopClip);
            if (selDecideClip != null)
                AddInternal(selDecideClip);

            RefreshTexture();
        }

        public void SetSelected(bool isSelected)
        {
            bool changed = selected != isSelected;
            selected = isSelected;
            selFrameSprite.Alpha = selected ? 0.72f : 0f;
            if (selLoopClip != null)
            {
                selLoopClip.Alpha = selected ? 1f : 0f;
                if (selected && changed)
                    selLoopClip.Restart(0.0);
            }

            RefreshTexture();
        }

        public void PlayDecideFlash()
        {
            if (selDecideClip == null)
                return;

            selDecideClip.FinishTransforms();
            selDecideClip.Alpha = 1f;
            selDecideClip.Restart(0.0);
            selDecideClip.Delay(480).FadeOut(180, Easing.OutQuint);
        }

        public void RefreshTexture()
        {
            string suffix = selected ? "2" : "1";
            iconSprite.Texture = owner.getLocalizedSelectTex($"category_icon_{key}{suffix}.png")
                                 ?? owner.getLocalizedSelectTex($"category_icon_{key}1.png");
        }

        protected override bool OnClick(ClickEvent e)
        {
            onClick();
            return true;
        }
    }

    private sealed partial class Iidx33TenkeySpriteButton : ClickableContainer
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly string baseName;
        private readonly Sprite sprite;
        private bool hovered;

        public Iidx33TenkeySpriteButton(SongSelectBeatmaniaIidx owner, string baseName, Action action)
        {
            this.owner = owner;
            this.baseName = baseName;
            Action = action;

            InternalChild = sprite = new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                FillMode = FillMode.Fit,
            };

            RefreshTexture();
        }

        public void RefreshTexture()
        {
            string suffix = hovered ? "on" : "off";
            sprite.Texture = owner.getLocalizedTenkeyTex($"{baseName}_{suffix}.png")
                             ?? owner.getLocalizedTenkeyTex($"{baseName}_off.png");
        }

        protected override bool OnHover(HoverEvent e)
        {
            hovered = true;
            RefreshTexture();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hovered = false;
            RefreshTexture();
            base.OnHoverLost(e);
        }
    }

    private sealed partial class Iidx33SortOptionRow : ClickableContainer
    {
        private readonly SongSelectBeatmaniaIidx owner;
        private readonly string? texKey;
        private readonly Sprite highlightSprite;
        private readonly Sprite? labelSprite;
        private bool active;
        private bool hovered;

        public Iidx33SortOptionRow(SongSelectBeatmaniaIidx owner, string? texKey, string fallbackLabel, Action action)
        {
            this.owner = owner;
            this.texKey = texKey;
            Action = action;

            InternalChildren = new Drawable[]
            {
                highlightSprite = new Sprite
                {
                    RelativeSizeAxes = Axes.Both,
                    Texture = owner.getSelectTex("mselect/sort_sel.png"),
                    Alpha = 0f,
                },
            };

            if (texKey != null)
            {
                AddInternal(labelSprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(132f, 26f),
                    FillMode = FillMode.Fit,
                    Texture = owner.getLocalizedSelectTex(texKey),
                });
            }
            else
            {
                AddInternal(new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = fallbackLabel,
                    Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                    Colour = new Color4(255, 224, 112, 255),
                });
            }
        }

        public void SetActive(bool isActive)
        {
            active = isActive;
            updateHighlight();
        }

        public void RefreshTexture()
        {
            if (labelSprite != null && texKey != null)
                labelSprite.Texture = owner.getLocalizedSelectTex(texKey);
        }

        private void updateHighlight()
        {
            highlightSprite.FadeTo(hovered ? 0.95f : (active ? 0.65f : 0f), 80, Easing.OutQuint);
        }

        protected override bool OnHover(HoverEvent e)
        {
            hovered = true;
            updateHighlight();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hovered = false;
            updateHighlight();
            base.OnHoverLost(e);
        }
    }

    private sealed partial class Iidx33StartSousaButton : ClickableContainer
    {
        private readonly Sprite glowSprite;
        public Sprite OptionLabelSprite { init => Add(value); }

        public Iidx33StartSousaButton(SongSelectBeatmaniaIidx owner, Action action)
        {
            Action = action;
            AddInternal(new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                Texture = owner.getSelectTex("sousa/sousa_parts_start.png"),
            });
            AddInternal(glowSprite = new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                Texture = owner.getSelectTex("sousa/sousa_start_glow.png"),
                Blending = BlendingParameters.Additive,
                Alpha = 0f,
            });
        }

        protected override bool OnHover(HoverEvent e)
        {
            glowSprite.FadeTo(0.85f, 90, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            glowSprite.FadeOut(140, Easing.OutQuint);
            base.OnHoverLost(e);
        }
    }

    private sealed partial class Iidx33Hotspot : ClickableContainer
    {
        public Iidx33Hotspot(Action action)
        {
            Action = action;
        }

        protected override bool OnHover(HoverEvent e)
        {
            this.FadeColour(new Color4(255, 255, 224, 255), 80, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.FadeColour(Color4.White, 120, Easing.OutQuint);
            base.OnHoverLost(e);
        }
    }

    private sealed partial class Iidx33DualClickHotspot : Container
    {
        private readonly Action onLeftClick;
        private readonly Action onRightClick;

        public Iidx33DualClickHotspot(Action onLeftClick, Action onRightClick)
        {
            this.onLeftClick = onLeftClick;
            this.onRightClick = onRightClick;
        }

        protected override bool OnClick(ClickEvent e)
        {
            onLeftClick();
            return true;
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (e.Button == MouseButton.Right)
            {
                onRightClick();
                return true;
            }

            return base.OnMouseDown(e);
        }

        protected override bool OnHover(HoverEvent e)
        {
            this.FadeColour(new Color4(255, 255, 220, 255), 80, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.FadeColour(Color4.White, 120, Easing.OutQuint);
            base.OnHoverLost(e);
        }
    }

    private sealed partial class Iidx33SearchTextBox : BasicTextBox
    {
        public Iidx33SearchTextBox()
        {
            BackgroundFocused = new Color4(18, 22, 32, 248);
            BackgroundUnfocused = new Color4(12, 16, 24, 232);
        }
    }

    #endregion

    #region Zero-GC IRSA v1 AFP Timeline Runtime & 1:1 Music Decide Overlay

    internal readonly struct IidxSelectTextureEntry
    {
        public readonly string Name;
        public readonly int Width;
        public readonly int Height;

        public IidxSelectTextureEntry(string name, int width, int height)
        {
            Name = name;
            Width = width;
            Height = height;
        }
    }

    internal readonly struct IidxSelectKeyframe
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

        public IidxSelectKeyframe(float timeMs, float tx, float ty, float sx, float sy, float rotDeg, byte r, byte g, byte b, byte a)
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

    internal sealed class IidxSelectTrack
    {
        public readonly int TexIdx;
        public readonly byte Blend;
        public readonly IidxSelectKeyframe[] Keyframes;

        public IidxSelectTrack(int texIdx, byte blend, IidxSelectKeyframe[] keyframes)
        {
            TexIdx = texIdx;
            Blend = blend;
            Keyframes = keyframes;
        }
    }

    internal sealed class IidxSelectClip
    {
        public readonly string Name;
        public readonly float DurationMs;
        public readonly float LoopMs;
        public readonly IidxSelectTrack[] Tracks;

        public IidxSelectClip(string name, float durationMs, float loopMs, IidxSelectTrack[] tracks)
        {
            Name = name;
            DurationMs = durationMs;
            LoopMs = loopMs;
            Tracks = tracks;
        }
    }

    internal sealed class IidxSelectAnimData
    {
        public readonly IidxSelectTextureEntry[] Textures;
        public readonly Dictionary<string, IidxSelectClip> Clips;

        private IidxSelectAnimData(IidxSelectTextureEntry[] textures, Dictionary<string, IidxSelectClip> clips)
        {
            Textures = textures;
            Clips = clips;
        }

        public static IidxSelectAnimData? Parse(byte[] bin)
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

                var textures = new IidxSelectTextureEntry[texCount];
                for (int i = 0; i < texCount; i++)
                {
                    int nameLen = br.ReadUInt16();
                    string name = nameLen > 0 ? Encoding.UTF8.GetString(br.ReadBytes(nameLen)) : string.Empty;
                    int w = br.ReadUInt16();
                    int h = br.ReadUInt16();
                    textures[i] = new IidxSelectTextureEntry(name, w, h);
                }

                var clips = new Dictionary<string, IidxSelectClip>(clipCount, StringComparer.OrdinalIgnoreCase);
                for (int c = 0; c < clipCount; c++)
                {
                    int nameLen = br.ReadUInt16();
                    string clipName = nameLen > 0 ? Encoding.UTF8.GetString(br.ReadBytes(nameLen)) : string.Empty;
                    float durationMs = br.ReadSingle();
                    float loopMs = br.ReadSingle();
                    int trackCount = br.ReadUInt16();

                    var tracks = new IidxSelectTrack[trackCount];
                    for (int t = 0; t < trackCount; t++)
                    {
                        int texIdx = br.ReadUInt16();
                        byte blend = br.ReadByte();
                        int kfCount = br.ReadUInt16();
                        var kfs = new IidxSelectKeyframe[kfCount];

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
                            kfs[k] = new IidxSelectKeyframe(timeMs, tx, ty, sx, sy, rot, r, g, b, a);
                        }

                        tracks[t] = new IidxSelectTrack(texIdx, blend, kfs);
                    }

                    clips[clipName] = new IidxSelectClip(clipName, durationMs, loopMs, tracks);
                }

                return new IidxSelectAnimData(textures, clips);
            }
            catch
            {
                return null;
            }
        }

        public bool TryGetClip(string name, out IidxSelectClip clip) => Clips.TryGetValue(name, out clip!);

        public static bool Evaluate(IidxSelectKeyframe[] kfs, float durationMs, float loopMs, double timeMs, ref int cursor, out IidxSelectKeyframe result, out bool settled)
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

            // 仅在真正循环回绕或越界时重置游标，避免循环态每帧 O(N) 从头线性扫描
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
            // ±180° 最短弧归一化，彻底消除跨 180° 边界时的单帧 358° 倒转闪烁
            float dRot = ((k1.RotDeg - k0.RotDeg + 180f) % 360f + 360f) % 360f - 180f;
            float tx = k0.Tx + (k1.Tx - k0.Tx) * u;
            float ty = k0.Ty + (k1.Ty - k0.Ty) * u;
            if (MathF.Abs(dRot) > 15f && MathF.Abs(dRot) < 175f
                && MathF.Abs(k0.Sx - k1.Sx) < 0.001f && MathF.Abs(k0.Sy - k1.Sy) < 0.001f)
            {
                float dr = dRot * (MathF.PI / 180f);
                float halfTan = MathF.Tan(dr * 0.5f);
                if (MathF.Abs(halfTan) > 0.0001f)
                {
                    float cot = 1f / halfTan;
                    float vx = k1.Tx - k0.Tx;
                    float vy = k1.Ty - k0.Ty;
                    float p0x = 0.5f * (vx - cot * vy);
                    float p0y = 0.5f * (cot * vx + vy);
                    float cx = k0.Tx + p0x;
                    float cy = k0.Ty + p0y;
                    float ru = dr * u;
                    float cu = MathF.Cos(ru);
                    float su = MathF.Sin(ru);
                    tx = cx - (cu * p0x - su * p0y);
                    ty = cy - (su * p0x + cu * p0y);
                }
            }
            result = new IidxSelectKeyframe(
                (float)evalT,
                tx,
                ty,
                k0.Sx + (k1.Sx - k0.Sx) * u,
                k0.Sy + (k1.Sy - k0.Sy) * u,
                k0.RotDeg + dRot * u,
                (byte)Math.Clamp((int)Math.Round(k0.R + (k1.R - k0.R) * u), 0, 255),
                (byte)Math.Clamp((int)Math.Round(k0.G + (k1.G - k0.G) * u), 0, 255),
                (byte)Math.Clamp((int)Math.Round(k0.B + (k1.B - k0.B) * u), 0, 255),
                (byte)Math.Clamp((int)Math.Round(k0.A + (k1.A - k0.A) * u), 0, 255));

            return result.A > 0;
        }
    }

    internal partial class IidxSelectClipPlayer : CompositeDrawable
    {
        private readonly IidxSelectClip clip;
        private readonly Node[] nodes;
        private readonly BufferedContainer? staticLoopBuffer;
        private List<Sprite>? deferredFrontSprites;
        private double delayMs;
        private double elapsedMs;
        private bool clockPrimed;
        private bool playing;
        private bool paused;
        private int activeCount;

        public bool IsPlaying => playing;
        public bool IsFinished => !playing || activeCount <= 0;
        public double ElapsedMs => Math.Max(0.0, elapsedMs - delayMs);
        public float DurationMs => clip.DurationMs;

        private struct Node
        {
            public readonly IidxSelectTrack Track;
            public readonly Sprite Sprite;
            public Sprite? OverlaySprite;
            public readonly string OriginalTexName;
            public readonly bool StaticInLoop;
            public readonly bool InStaticBuffer;
            public int Cursor;
            public bool Settled;

            public Node(IidxSelectTrack track, Sprite sprite, string originalTexName, bool staticInLoop, bool inStaticBuffer, Sprite? overlaySprite = null)
            {
                Track = track;
                Sprite = sprite;
                OverlaySprite = overlaySprite;
                OriginalTexName = originalTexName;
                StaticInLoop = staticInLoop;
                InStaticBuffer = inStaticBuffer;
                Cursor = 0;
                Settled = false;
            }
        }

        private static bool isTrackStaticInLoop(IidxSelectKeyframe[] kfs, float durationMs, float loopMs)
        {
            if (kfs.Length == 0 || loopMs < 0f || loopMs >= durationMs - 0.5f)
                return false;

            // 检查在 [loopMs..end] 区间内所有关键帧（及跨越 loopMs 的前驱帧）是否完全静止
            int firstIdx = 0;
            while (firstIdx < kfs.Length - 1 && kfs[firstIdx + 1].TimeMs <= loopMs + 0.01f)
                firstIdx++;

            var refKf = kfs[firstIdx];
            for (int i = firstIdx + 1; i < kfs.Length; i++)
            {
                var k = kfs[i];
                if (MathF.Abs(k.Tx - refKf.Tx) > 0.05f
                    || MathF.Abs(k.Ty - refKf.Ty) > 0.05f
                    || MathF.Abs(k.Sx - refKf.Sx) > 0.001f
                    || MathF.Abs(k.Sy - refKf.Sy) > 0.001f
                    || MathF.Abs(k.RotDeg - refKf.RotDeg) > 0.05f
                    || k.R != refKf.R || k.G != refKf.G || k.B != refKf.B || k.A != refKf.A)
                {
                    return false;
                }
            }

            return true;
        }

        public IidxSelectClipPlayer(
            SongSelectBeatmaniaIidx owner,
            IidxSelectAnimData data,
            IidxSelectClip clip,
            float offsetX = 0f,
            float offsetY = 0f,
            IReadOnlyDictionary<string, string>? textureOverrides = null,
            HashSet<string>? hiddenTextures = null,
            string? onlyTexture = null,
            bool cacheStaticInLoop = false,
            HashSet<string>? frontTextures = null,
            string? overlayTrackTexName = null)
        {
            this.clip = clip;
            Position = new Vector2(offsetX, offsetY);
            Size = new Vector2(design_width, design_height);

            if (cacheStaticInLoop && clip.LoopMs >= 0f && clip.LoopMs < clip.DurationMs - 0.5f)
            {
                staticLoopBuffer = new BufferedContainer(cachedFrameBuffer: true)
                {
                    RelativeSizeAxes = Axes.Both,
                };
                AddInternal(staticLoopBuffer);
            }

            var list = new List<Node>(clip.Tracks.Length);
            for (int i = 0; i < clip.Tracks.Length; i++)
            {
                var tr = clip.Tracks[i];
                if (tr.TexIdx < 0 || tr.TexIdx >= data.Textures.Length || tr.Keyframes.Length == 0)
                    continue;

                var texEntry = data.Textures[tr.TexIdx];
                if (!string.IsNullOrEmpty(onlyTexture) && !string.Equals(texEntry.Name, onlyTexture, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (hiddenTextures != null && hiddenTextures.Contains(texEntry.Name))
                    continue;

                string texName = textureOverrides != null && textureOverrides.TryGetValue(texEntry.Name, out var mappedName)
                    ? mappedName
                    : texEntry.Name;

                bool isSolidWhite = string.Equals(texName, "__solid_white", StringComparison.Ordinal);
                Texture? tex = isSolidWhite ? null : owner.resolveAnimTex(texName);
                if (!isSolidWhite && tex == null)
                    continue;

                Sprite sp = isSolidWhite
                    ? new Box
                    {
                        Origin = Anchor.TopLeft,
                        Size = new Vector2(texEntry.Width, texEntry.Height),
                        Blending = tr.Blend == 8 ? BlendingParameters.Additive : BlendingParameters.Inherit,
                        Alpha = 0f,
                    }
                    : new Sprite
                    {
                        Texture = tex,
                        Origin = Anchor.TopLeft,
                        Size = new Vector2(texEntry.Width, texEntry.Height),
                        Blending = tr.Blend == 8 ? BlendingParameters.Additive : BlendingParameters.Inherit,
                        Alpha = 0f,
                    };

                Sprite? overlaySprite = null;
                if (overlayTrackTexName != null && string.Equals(texEntry.Name, overlayTrackTexName, StringComparison.OrdinalIgnoreCase))
                {
                    overlaySprite = new Sprite
                    {
                        Origin = Anchor.TopLeft,
                        Size = sp.Size,
                        Blending = sp.Blending,
                        Alpha = 0f,
                    };
                }

                bool staticInLoop = isTrackStaticInLoop(tr.Keyframes, clip.DurationMs, clip.LoopMs);
                bool putInBuffer = staticLoopBuffer != null && staticInLoop;

                if (frontTextures != null && frontTextures.Contains(texEntry.Name))
                {
                    var deferred = deferredFrontSprites ??= new List<Sprite>();
                    deferred.Add(sp);
                    if (overlaySprite != null)
                        deferred.Add(overlaySprite);
                }
                else if (putInBuffer)
                {
                    staticLoopBuffer!.Add(sp);
                    if (overlaySprite != null)
                        staticLoopBuffer!.Add(overlaySprite);
                }
                else
                {
                    AddInternal(sp);
                    if (overlaySprite != null)
                        AddInternal(overlaySprite);
                }

                list.Add(new Node(tr, sp, texEntry.Name, staticInLoop, putInBuffer, overlaySprite));
            }

            if (deferredFrontSprites != null)
            {
                foreach (Sprite frontSprite in deferredFrontSprites)
                    AddInternal(frontSprite);
            }

            nodes = list.ToArray();
            activeCount = nodes.Length;
        }

        public void SetTrackLayerTextures(string originalTrackTexName, Texture? baseTex, Texture? overlayTex)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (!string.Equals(nodes[i].OriginalTexName, originalTrackTexName, StringComparison.OrdinalIgnoreCase))
                    continue;

                nodes[i].Sprite.Texture = baseTex;
                if (nodes[i].OverlaySprite != null)
                {
                    nodes[i].OverlaySprite.Texture = overlayTex;
                    nodes[i].OverlaySprite.Alpha = overlayTex != null ? nodes[i].Sprite.Alpha : 0f;
                }
            }
        }

        public void ReplaceTrackTexture(string originalTrackTexName, Texture? newTexture)
        {
            if (newTexture == null)
                return;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (string.Equals(nodes[i].OriginalTexName, originalTrackTexName, StringComparison.OrdinalIgnoreCase))
                    nodes[i].Sprite.Texture = newTexture;
            }
        }

        public void PrimePausedAtStart()
        {
            delayMs = 0.0;
            elapsedMs = 0.0;
            clockPrimed = false;
            playing = false;
            paused = true;
            Alpha = 1f;
            activeCount = nodes.Length;

            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i].Cursor = 0;
                nodes[i].Settled = false;
            }

            EvaluateAt(0.0);
            staticLoopBuffer?.ForceRedraw();
        }

        public void ResumeFromPause() => paused = false;

        public void Restart(double startDelayMs = 0.0, double initialElapsedMs = 0.0)
        {
            delayMs = Math.Max(0.0, startDelayMs);
            elapsedMs = initialElapsedMs;
            clockPrimed = false;
            playing = true;
            paused = false;
            Alpha = 1f;
            activeCount = nodes.Length;

            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i].Cursor = 0;
                nodes[i].Settled = false;
            }

            EvaluateAt(elapsedMs - delayMs);
        }

        public void Stop()
        {
            playing = false;
            paused = false;
            activeCount = 0;
            Alpha = 0f;
        }

        protected override void Update()
        {
            base.Update();

            if (paused || !playing || activeCount <= 0)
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

            elapsedMs += Math.Min(dt, 50.0);
            EvaluateAt(elapsedMs - delayMs);
        }

        private void EvaluateAt(double evalTimeMs)
        {
            bool staticBufferDirty = false;
            bool pastLoopStart = clip.LoopMs >= 0f && evalTimeMs >= clip.LoopMs + 0.5;

            for (int i = 0; i < nodes.Length; i++)
            {
                ref var node = ref nodes[i];
                if (node.Settled)
                    continue;

                bool vis = IidxSelectAnimData.Evaluate(node.Track.Keyframes, clip.DurationMs, clip.LoopMs, evalTimeMs, ref node.Cursor, out var kf, out bool settled);
                if (!settled && node.StaticInLoop && pastLoopStart)
                    settled = true;

                if (settled)
                {
                    node.Settled = true;
                    activeCount--;
                }

                if (node.InStaticBuffer)
                    staticBufferDirty = true;

                if (!vis || MathF.Abs(kf.Sx) < 0.0001f || MathF.Abs(kf.Sy) < 0.0001f)
                {
                    node.Sprite.Alpha = 0f;
                    if (node.OverlaySprite != null)
                        node.OverlaySprite.Alpha = 0f;
                    continue;
                }

                node.Sprite.Position = new Vector2(kf.Tx, kf.Ty);
                node.Sprite.Scale = new Vector2(kf.Sx, kf.Sy);
                node.Sprite.Rotation = kf.RotDeg;
                node.Sprite.Colour = new Color4(kf.R, kf.G, kf.B, 255);
                node.Sprite.Alpha = kf.A / 255f;

                if (node.OverlaySprite != null)
                {
                    if (node.OverlaySprite.Texture == null)
                    {
                        node.OverlaySprite.Alpha = 0f;
                    }
                    else
                    {
                        node.OverlaySprite.Position = node.Sprite.Position;
                        node.OverlaySprite.Scale = node.Sprite.Scale;
                        node.OverlaySprite.Rotation = node.Sprite.Rotation;
                        node.OverlaySprite.Colour = node.Sprite.Colour;
                        node.OverlaySprite.Alpha = node.Sprite.Alpha;
                    }
                }
            }

            if (staticBufferDirty)
                staticLoopBuffer?.ForceRedraw();
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private record struct IidxAfpParameters
    {
        public UniformVector4 Bounds;
        public UniformVector4 Inverse0;
        public UniformVector4 Inverse1;
        public UniformVector4 Inverse2;
        public UniformVector4 Multiply;
        public UniformVector4 Add;
        public UniformVector4 Hsl;
        public UniformVector4 Solid;
        public UniformVector4 Atlas;
        public UniformVector4 Plane0;
        public UniformVector4 Plane1;
        public UniformVector4 Plane2;
        public UniformVector4 Plane3;
        public UniformVector4 Plane4;
        public UniformVector4 Plane5;
        public UniformVector4 Plane6;
        public UniformVector4 Plane7;
        public UniformVector4 Plane8;
        public UniformVector4 Plane9;
        public UniformVector4 Plane10;
        public UniformVector4 Plane11;
        public UniformVector4 Plane12;
        public UniformVector4 Plane13;
        public UniformVector4 Plane14;
        public UniformVector4 Plane15;
    }

    private readonly record struct IidxAfpCommand(int TextureIndex, byte Blend, IidxAfpParameters Parameters);

    private sealed class IidxAfpShaderStore : ResourceStore<byte[]>
    {
        private readonly string directory;
        private readonly ShaderManager fallback;

        public IidxAfpShaderStore(string directory, ShaderManager fallback)
        {
            this.directory = directory;
            this.fallback = fallback;
        }

        public override byte[] Get(string name)
        {
            string path = Path.Combine(directory, name);
            return File.Exists(path) ? File.ReadAllBytes(path) : fallback.GetRawData(name)!;
        }
    }

    private sealed partial class IidxNativeDlbgPlayer : Sprite
    {
        private readonly IScriptedSkin skin;
        private readonly IidxAfpCommand[][] frames;
        private readonly string[] textureNames;
        private Texture[] textures = Array.Empty<Texture>();
        private ShaderManager? shaderManager;
        private IShader? afpShader;
        private readonly List<IUniformBuffer<IidxAfpParameters>> parameterBuffers = new List<IUniformBuffer<IidxAfpParameters>>();
        private int currentFrame = -1;
        private double elapsedMs;
        private double segmentEndMs = 2500;
        private bool clockPrimed;
        private bool playing;

        public bool IsAvailable => frames.Length == 150;
        public double ElapsedMs => elapsedMs;

        public IidxNativeDlbgPlayer(IScriptedSkin skin)
        {
            this.skin = skin;
            Size = new Vector2(design_width, design_height);
            byte[] data = skin.GetConfig<string, byte[]>("iidx/songselect/transition_anim_bin")?.Value
                          ?? throw new FileNotFoundException("Missing transition/dlbg_native.bin");
            using var stream = new MemoryStream(data, false);
            using var reader = new BinaryReader(stream, Encoding.UTF8);
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "DLBG" || reader.ReadUInt16() != 1)
                throw new InvalidDataException("Unsupported native dlbg timeline");
            int textureCount = reader.ReadUInt16();
            int frameCount = reader.ReadUInt16();
            if (frameCount != 150 || reader.ReadUInt16() != 60)
                throw new InvalidDataException("Expected 150 native dlbg frames at 60fps");
            textureNames = new string[textureCount];
            for (int i = 0; i < textureCount; i++)
                textureNames[i] = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16()));
            frames = new IidxAfpCommand[frameCount][];
            for (int frame = 0; frame < frameCount; frame++)
            {
                var commands = new IidxAfpCommand[reader.ReadUInt16()];
                for (int i = 0; i < commands.Length; i++)
                {
                    int texture = reader.ReadInt16();
                    byte blend = reader.ReadByte();
                    var parameters = new IidxAfpParameters
                    {
                        Bounds = readVector(reader),
                        Inverse0 = readRow(reader),
                        Inverse1 = readRow(reader),
                        Inverse2 = readRow(reader),
                        Multiply = readVector(reader),
                        Add = readVector(reader),
                        Hsl = readVector(reader),
                        Solid = readVector(reader),
                    };
                    int count = reader.ReadUInt16();
                    if (count > 16 || texture < -1 || texture >= textureCount || (blend != 0 && blend != 8))
                    {
                        throw new InvalidDataException(
                            $"Unsupported native dlbg draw command at frame {frame + 1}, command {i}: texture={texture}/{textureCount}, blend={blend}, planes={count}.");
                    }
                    Span<UniformVector4> planes = MemoryMarshal.CreateSpan(ref parameters.Plane0, 16);
                    for (int plane = 0; plane < count; plane++)
                        planes[plane] = readVector(reader);
                    commands[i] = new IidxAfpCommand(texture, blend, parameters);
                }
                frames[frame] = commands;
            }
            if (stream.Position != stream.Length)
                throw new InvalidDataException("Trailing native dlbg timeline data");
        }

        private static Vector4 readVector(BinaryReader reader) =>
            new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        private static Vector4 readRow(BinaryReader reader) =>
            new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer, ShaderManager shaders)
        {
            string directory = skin.GetConfig<string, string>("iidx/songselect/transition_directory")?.Value
                               ?? throw new DirectoryNotFoundException("Missing native dlbg shader directory");
            shaderManager = new ShaderManager(renderer, new IidxAfpShaderStore(directory, shaders));
            afpShader = shaderManager.Load("Texture2D", "IidxAfp");
            TextureShader = afpShader;
            Texture = renderer.WhitePixel;
            Size = new Vector2(design_width, design_height);
            textures = new Texture[textureNames.Length];
            for (int i = 0; i < textures.Length; i++)
            {
                string path = $"transition/dlbg_ifs/{textureNames[i]}.png";
                textures[i] = skin.GetTexture(path) ?? throw new FileNotFoundException(path);
            }
        }

        public void BindCommandParameters(IUniformBuffer<IidxAfpParameters> buffer, IidxAfpParameters parameters)
        {
            buffer.Data = parameters;
            afpShader!.BindUniformBlock("m_AfpParameters", buffer);
        }

        public IUniformBuffer<IidxAfpParameters> GetCommandBuffer(int commandIndex, IRenderer renderer)
        {
            while (parameterBuffers.Count <= commandIndex)
                parameterBuffers.Add(renderer.CreateUniformBuffer<IidxAfpParameters>());

            return parameterBuffers[commandIndex];
        }

        public void Restart(double initialElapsedMs, double endMs = 2500)
        {
            elapsedMs = initialElapsedMs;
            segmentEndMs = endMs;
            clockPrimed = false;
            playing = true;
            setFrame();
        }

        public void Stop() => playing = false;

        private void setFrame()
        {
            int frame = Math.Clamp((int)(elapsedMs * 60 / 1000), 0, frames.Length - 1);
            if (frame == currentFrame)
                return;
            currentFrame = frame;
            Invalidate(Invalidation.DrawNode);
        }

        protected override void Update()
        {
            base.Update();
            if (!playing)
                return;
            if (!clockPrimed)
            {
                clockPrimed = true;
                return;
            }
            elapsedMs = Math.Min(segmentEndMs, elapsedMs + Math.Clamp(Time.Elapsed, 0, 50));
            setFrame();
        }

        protected override DrawNode CreateDrawNode() => new NativeDlbgDrawNode(this);

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            foreach (var buffer in parameterBuffers)
                buffer.Dispose();
            shaderManager?.Dispose();
        }

        private sealed class NativeDlbgDrawNode : SpriteDrawNode
        {
            private IidxAfpCommand[] commands = Array.Empty<IidxAfpCommand>();
            private Texture[] textures = Array.Empty<Texture>();

            private IidxNativeDlbgPlayer source => (IidxNativeDlbgPlayer)Source;

            public NativeDlbgDrawNode(IidxNativeDlbgPlayer source) : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();
                commands = source.currentFrame < 0 ? Array.Empty<IidxAfpCommand>() : source.frames[source.currentFrame];
                textures = source.textures;
            }

            protected override void Blit(IRenderer renderer)
            {
                for (int i = 0; i < commands.Length; i++)
                {
                    var command = commands[i];
                    Texture texture = command.TextureIndex < 0 ? renderer.WhitePixel : textures[command.TextureIndex];
                    var parameters = command.Parameters;
                    RectangleF atlas = texture.GetTextureRect();
                    parameters.Atlas = new Vector4(atlas.X, atlas.Y, atlas.Width, atlas.Height);
                    source.BindCommandParameters(source.GetCommandBuffer(i, renderer), parameters);
                    renderer.SetBlend(command.Blend == 8 ? BlendingParameters.Additive : BlendingParameters.Mixture);
                    Vector4 bounds = parameters.Bounds;
                    Quad quad = new Quad(bounds.X, bounds.Y, bounds.Z, bounds.W) * DrawInfo.Matrix;
                    renderer.DrawQuad(texture, quad, DrawColourInfo.Colour);
                }
            }

            protected override bool CanDrawOpaqueInterior => false;


        }
    }

    private sealed partial class Iidx33DlbgTransition : CompositeDrawable
    {
        private const double close_loop_ms = 60 * 1000.0 / 60;
        private const double open_in_ms = 80 * 1000.0 / 60;
        private const double duration_ms = 150 * 1000.0 / 60;
        private const double expanded_hold_ms = 79 * 1000.0 / 60;
        private readonly IidxNativeDlbgPlayer player;
        private readonly Container canvas;
        private Vector2 lastDrawSize = new Vector2(-1, -1);

        public bool IsAvailable => player.IsAvailable;
        public bool IsRunning { get; private set; }
        private bool closing;
        public bool IsClosing => closing;
        public bool HasReachedCloseLoop => IsRunning && !closing && player.ElapsedMs >= close_loop_ms;
        public bool IsReadyToClose => IsRunning && !closing && player.ElapsedMs >= expanded_hold_ms;
        public bool IsFinished => IsRunning && closing && player.ElapsedMs >= duration_ms;

        public Iidx33DlbgTransition(SongSelectBeatmaniaIidx owner)
        {
            RelativeSizeAxes = Axes.Both;
            Alpha = 0f;
            Masking = true;

            player = new IidxNativeDlbgPlayer(owner.skin);

            InternalChild = canvas = new Container
            {
                Size = new Vector2(design_width, design_height),
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Masking = true,
                Children = new Drawable[] { player },
            };
        }

        public void Restart()
        {
            if (!IsAvailable)
                return;

            IsRunning = true;
            closing = false;
            Alpha = 1f;
            player.Restart(initialElapsedMs: 0, endMs: expanded_hold_ms);
        }

        public void RestartFromCloseLoop()
        {
            if (!IsAvailable)
                return;

            IsRunning = true;
            closing = false;
            Alpha = 1f;
            player.Restart(initialElapsedMs: close_loop_ms, endMs: expanded_hold_ms);
        }

        public void Close()
        {
            if (!IsReadyToClose)
                return;
            closing = true;
            player.Restart(initialElapsedMs: open_in_ms);
        }

        public void Stop()
        {
            IsRunning = false;
            closing = false;
            Alpha = 0f;
            player.Stop();
        }

        protected override void Update()
        {
            base.Update();

            if (DrawSize != lastDrawSize && DrawSize.X > 1 && DrawSize.Y > 1)
            {
                lastDrawSize = DrawSize;
                float scale = MathF.Min(DrawSize.X / design_width, DrawSize.Y / design_height);
                canvas.Scale = new Vector2(scale);
            }
        }
    }

    /// <summary>
    /// 独立可跨屏存活的全局顶层 DLBG 幕布（挂载于 IEzScreenTransitionOverlayHost）。
    /// 不依赖 SongSelectBeatmaniaIidx 实例生命周期，内置 6000ms 硬超时自释放与满屏纯黑 Letterbox。
    /// </summary>
    private sealed partial class IidxGlobalDlbgCurtain : CompositeDrawable
    {
        private const double close_loop_ms = 60 * 1000.0 / 60;
        private const double open_in_ms = 80 * 1000.0 / 60;
        private const double open_exit_ms = 130 * 1000.0 / 60;
        private const double open_pass_through_ms = 105 * 1000.0 / 60;
        private const double expanded_hold_ms = 79 * 1000.0 / 60;
        private const double hard_timeout_ms = 6000.0;

        private readonly IidxNativeDlbgPlayer player;
        private readonly IEzScreenTransitionOverlayHost? overlayHost;
        private readonly Container canvas;
        private readonly Box topLetterbox;
        private readonly Box bottomLetterbox;
        private readonly Box leftLetterbox;
        private readonly Box rightLetterbox;
        private Vector2 lastDrawSize = new Vector2(-1, -1);
        private bool opening;
        private bool released;
        private double timeoutElapsedMs;

        public bool IsAvailable => player.IsAvailable;
        public bool HasReachedCloseLoop => !opening && player.ElapsedMs >= close_loop_ms;
        public bool IsFinished => opening && player.ElapsedMs >= open_exit_ms;

        public IidxGlobalDlbgCurtain(IScriptedSkin skin, IEzScreenTransitionOverlayHost? overlayHost)
        {
            this.overlayHost = overlayHost;
            RelativeSizeAxes = Axes.Both;
            Masking = true;

            player = new IidxNativeDlbgPlayer(skin);

            InternalChildren = new Drawable[]
            {
                canvas = new Container
                {
                    Size = new Vector2(design_width, design_height),
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Masking = true,
                    Children = new Drawable[] { player },
                },
                topLetterbox = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.X,
                    Colour = Color4.Black,
                    Alpha = 0f,
                },
                bottomLetterbox = new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Colour = Color4.Black,
                    Alpha = 0f,
                },
                leftLetterbox = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Y,
                    Colour = Color4.Black,
                    Alpha = 0f,
                },
                rightLetterbox = new Box
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    RelativeSizeAxes = Axes.Y,
                    Colour = Color4.Black,
                    Alpha = 0f,
                },
            };
        }

        public void StartClosing()
        {
            if (!IsAvailable)
                return;

            opening = false;
            released = false;
            timeoutElapsedMs = 0.0;
            player.Restart(initialElapsedMs: 0, endMs: expanded_hold_ms);
        }

        public void RequestOpen()
        {
            if (opening || !IsAvailable)
                return;

            opening = true;
            timeoutElapsedMs = 0.0;
            player.Restart(initialElapsedMs: open_in_ms, endMs: open_exit_ms);
        }

        private void releaseSelf()
        {
            if (released)
                return;

            released = true;
            player.Stop();
            overlayHost?.ReleaseOverlay(this);
        }

        protected override bool OnMouseDown(MouseDownEvent e) => !(opening && player.ElapsedMs >= open_pass_through_ms);

        protected override void Update()
        {
            base.Update();

            if (DrawSize != lastDrawSize && DrawSize.X > 1 && DrawSize.Y > 1)
            {
                lastDrawSize = DrawSize;
                float scale = MathF.Min(DrawSize.X / design_width, DrawSize.Y / design_height);
                canvas.Scale = new Vector2(scale);
                float padX = MathF.Max(0f, (DrawSize.X - design_width * scale) * 0.5f);
                float padY = MathF.Max(0f, (DrawSize.Y - design_height * scale) * 0.5f);
                float hBar = padY > 0.5f ? MathF.Ceiling(padY) + 1f : 0f;
                float vBar = padX > 0.5f ? MathF.Ceiling(padX) + 1f : 0f;
                topLetterbox.Height = hBar;
                bottomLetterbox.Height = hBar;
                leftLetterbox.Width = vBar;
                rightLetterbox.Width = vBar;
                topLetterbox.Alpha = bottomLetterbox.Alpha = hBar > 0f ? 1f : 0f;
                leftLetterbox.Alpha = rightLetterbox.Alpha = vBar > 0f ? 1f : 0f;
            }

            if (released)
                return;

            if (!opening && player.ElapsedMs >= expanded_hold_ms)
                player.Restart(initialElapsedMs: close_loop_ms, endMs: expanded_hold_ms);

            timeoutElapsedMs += Math.Clamp(Clock.ElapsedFrameTime, 0, 50);
            if ((opening && player.ElapsedMs >= open_exit_ms) || timeoutElapsedMs >= hard_timeout_ms)
                releaseSelf();
        }
    }

    /// <summary>
    /// 1:1 IIDX 33rd Sparkle Shower 决定切入过渡覆层（挂载于 PlayerLoader 顶层，与后台 Player 加载并发执行）。
    /// 播放 150 帧原生 music_decide_1p AFP 时间轴 + syssd_music_decide_se_v1.wav，并按实机坐标叠加当前曲目信息与难度杯。
    /// </summary>
    private sealed partial class Iidx33MusicDecideOverlay : CompositeDrawable, ISongSelectPlayerLoaderTransition
    {
        // 对齐 150 帧 / 60fps 原生决定演出与 music_decide_flash 落黑帧，消除尾段纯黑空等。
        private const double decide_full_duration_ms = 2500.0;
        private const double decide_min_skip_ms = 550.0;

        private readonly SongSelectBeatmaniaIidx owner;
        private readonly BeatmapInfo? beatmap;
        private readonly RulesetInfo? ruleset;
        private readonly IReadOnlyList<Mod>? activeMods;
        private readonly EzSongSelectHierarchyNode? hierarchyNode;

        private Container canvas = null!;
        private IidxSelectClipPlayer? decideClip;
        private IidxSelectClipPlayer? decideCharaClip;
        private IidxSelectClipPlayer? decideFlashClip;
        private Box skipBlackCurtain = null!;
        private Container songMetaLayer = null!;
        private OsuSpriteText readyHintText = null!;
        private ISampleChannel? decideSfxChannel;

        private Vector2 lastSize = new Vector2(-1, -1);
        private double elapsedMs;
        private bool clockPrimed;
        private bool skipRequested;
        private bool blackHoldEntered;

        public Drawable Overlay => this;

        public bool IsReadyToEnterGameplay =>
            elapsedMs >= decide_full_duration_ms
            || (skipRequested && elapsedMs >= decide_min_skip_ms);

        // 前 2.5s 决定演出全程零后台/硬解/GPU 争抢，确保 150 帧动画 100% 连续无停顿；
        // 到达 2.5s 落黑点或玩家提前按键跳过瞬间立即启动 Player 加载与皮肤预热，不再空等任何一帧。
        public bool IsReadyToStartLoading => IsReadyToEnterGameplay;

        public Iidx33MusicDecideOverlay(SongSelectBeatmaniaIidx owner, BeatmapInfo beatmap, RulesetInfo ruleset, IReadOnlyList<Mod> activeMods)
        {
            this.owner = owner;
            this.beatmap = beatmap;
            this.ruleset = ruleset;
            this.activeMods = activeMods;
            RelativeSizeAxes = Axes.Both;
        }

        public Iidx33MusicDecideOverlay(SongSelectBeatmaniaIidx owner, EzSongSelectHierarchyNode node)
        {
            this.owner = owner;
            hierarchyNode = node;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            string diffCode;
            int level;
            string displayTitle;
            string artistLine;
            string genre;
            string chartLine;

            if (hierarchyNode != null)
            {
                int tier = Math.Clamp(hierarchyNode.DifficultyTier, 0, diff_slot_codes.Length - 1);
                diffCode = diff_slot_codes[tier];
                level = hierarchyNode.LevelValue > 0 ? hierarchyNode.LevelValue : 1;
                displayTitle = !string.IsNullOrWhiteSpace(hierarchyNode.Title) ? hierarchyNode.Title : "Untitled";
                artistLine = !string.IsNullOrWhiteSpace(hierarchyNode.Artist) ? hierarchyNode.Artist : hierarchyNode.Subtitle;
                genre = !string.IsNullOrWhiteSpace(hierarchyNode.Genre) ? hierarchyNode.Genre.ToUpperInvariant() : "BEATMANIA IIDX 33";
                string keyStr = hierarchyNode.KeyCount > 0 ? $"{hierarchyNode.KeyCount}K  ·  " : string.Empty;
                string lvText = !string.IsNullOrWhiteSpace(hierarchyNode.LevelText) ? hierarchyNode.LevelText : level.ToString(CultureInfo.InvariantCulture);
                chartLine = $"{keyStr}{hierarchyNode.DifficultyName.ToUpperInvariant()}  ·  LV {lvText}  ·  BPM {(int)Math.Round(hierarchyNode.Bpm)}";
            }
            else
            {
                diffCode = MapDifficultyCupCode(beatmap!.StarRating, beatmap.DifficultyName);
                level = ResolveIidxDisplayLevel(beatmap.StarRating, beatmap.DifficultyName);
                var meta = beatmap.Metadata;
                displayTitle = !string.IsNullOrWhiteSpace(meta.TitleUnicode) ? meta.TitleUnicode : meta.Title;
                string displayArtist = !string.IsNullOrWhiteSpace(meta.ArtistUnicode) ? meta.ArtistUnicode : meta.Artist;
                string mapper = meta.Author?.Username ?? string.Empty;
                artistLine = string.IsNullOrEmpty(mapper) ? displayArtist : $"{displayArtist}  //  {mapper}";
                genre = !string.IsNullOrWhiteSpace(meta.Source)
                    ? meta.Source.ToUpperInvariant()
                    : (!string.IsNullOrWhiteSpace(meta.Tags) ? meta.Tags.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToUpperInvariant() ?? "BEATMANIA IIDX 33" : "BEATMANIA IIDX 33");

                double rate = ModUtils.CalculateRateWithMods(activeMods ?? Array.Empty<Mod>());
                int bpm = (int)Math.Round(beatmap.BPM * rate);
                string keyStr = ruleset?.OnlineID == 3 ? $"{(int)Math.Round(beatmap.Difficulty.CircleSize)}K  ·  " : string.Empty;
                chartLine = $"{keyStr}{beatmap.DifficultyName.ToUpperInvariant()}  ·  ★{beatmap.StarRating:0.00}  ·  BPM {bpm}";
            }

            int clampedLv = diffCode == "b" ? Math.Clamp(level, 1, 3) : (diffCode == "l" ? Math.Clamp(level, 9, 12) : Math.Clamp(level, 1, 12));

            var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["decide_diff_a"] = $"decide_diff_{diffCode}",
                ["decide_diff_a12"] = $"decide_diff_{diffCode}{clampedLv:D2}",
                ["decide_ef_a"] = $"decide_ef_{diffCode}",
                ["stage_decideex"] = "stage_decide1st",
            };

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black,
                },
                canvas = new Container
                {
                    Size = new Vector2(design_width, design_height),
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Masking = true,
                },
            };

            decideClip = owner.createClipPlayer("music_decide_1p", textureOverrides: overrides, hiddenTextures: decide_text_placeholders);
            if (decideClip != null)
                canvas.Add(decideClip);

            // 严格对齐 music_decide_1p AFP 中 decide_mu_genre (627,350) / decide_mu_title (632,409) / decide_mu_artist (645,587) 坐标
            songMetaLayer = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Size = new Vector2(design_width, design_height),
                Alpha = 0f,
                Children = new Drawable[]
                {
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(2f, 344f),
                        MaxWidth = 1040f,
                        Text = genre,
                        Font = OsuFont.Default.With(size: 26f, weight: FontWeight.Bold),
                        Colour = new Color4(8, 16, 26, 230),
                    },
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0f, 342f),
                        MaxWidth = 1040f,
                        Text = genre,
                        Font = OsuFont.Default.With(size: 26f, weight: FontWeight.Bold),
                        Colour = new Color4(226, 255, 138, 255),
                    },
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(3f, 415f),
                        MaxWidth = 1280f,
                        Text = displayTitle,
                        Font = OsuFont.Default.With(size: 74f, weight: FontWeight.Bold),
                        Colour = new Color4(4, 12, 24, 240),
                    },
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0f, 412f),
                        MaxWidth = 1280f,
                        Text = displayTitle,
                        Font = OsuFont.Default.With(size: 74f, weight: FontWeight.Bold),
                        Colour = Color4.White,
                    },
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(2f, 586f),
                        MaxWidth = 1080f,
                        Text = artistLine,
                        Font = OsuFont.Default.With(size: 30f, weight: FontWeight.SemiBold),
                        Colour = new Color4(4, 12, 24, 235),
                    },
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0f, 584f),
                        MaxWidth = 1080f,
                        Text = artistLine,
                        Font = OsuFont.Default.With(size: 30f, weight: FontWeight.SemiBold),
                        Colour = Color4.White,
                    },
                    new TruncatingSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Position = new Vector2(0f, 628f),
                        MaxWidth = 960f,
                        Text = chartLine,
                        Font = OsuFont.Default.With(size: 20f, weight: FontWeight.Bold),
                        Colour = new Color4(210, 244, 255, 240),
                    },
                    readyHintText = new OsuSpriteText
                    {
                        Anchor = Anchor.BottomCentre,
                        Origin = Anchor.BottomCentre,
                        Position = new Vector2(0f, -26f),
                        Text = "PRESS ENTER OR CLICK TO SKIP",
                        Font = OsuFont.Default.With(size: 16f, weight: FontWeight.Bold),
                        Colour = new Color4(236, 255, 192, 220),
                        Alpha = 0.78f,
                    },
                },
            };

            canvas.Add(songMetaLayer);

            decideCharaClip = owner.createClipPlayer("music_decide_chara_01");
            if (decideCharaClip != null)
                canvas.Add(decideCharaClip);

            // 补齐 mselect_ifs 伴随闪白/黑场过渡 music_decide_flash (150f，尾帧全黑保持)。
            // 必须位于角色层之上：尾段黑场淡入时角色随背景一起变暗（实机行为），不得压在黑场之上常亮。
            decideFlashClip = owner.createClipPlayer("music_decide_flash");
            if (decideFlashClip != null)
                canvas.Add(decideFlashClip);

            // 玩家主动提前跳过或进入全黑加载阶段时的不透明黑幕兜底，防止底图闪烁并让后台加载零 GPU 争抢
            canvas.Add(skipBlackCurtain = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = Color4.Black,
                Alpha = 0f,
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            decideClip?.Restart(0.0);
            decideCharaClip?.Restart(0.0);
            decideFlashClip?.Restart(0.0);
            decideSfxChannel = owner.playSfx("music_decide");

            songMetaLayer.ScaleTo(1.12f)
                         .Delay(220)
                         .FadeIn(260, Easing.OutQuint)
                         .ScaleTo(1f, 340, Easing.OutQuint);
        }

        protected override void Update()
        {
            base.Update();

            if (DrawSize != lastSize && DrawSize.X > 1 && DrawSize.Y > 1)
            {
                lastSize = DrawSize;
                float scale = MathF.Min(DrawSize.X / design_width, DrawSize.Y / design_height);
                canvas.Scale = new Vector2(scale);
            }

            if (!clockPrimed)
            {
                clockPrimed = true;
                return;
            }

            double dt = Time.Elapsed;
            if (dt > 0.0)
                elapsedMs += Math.Min(dt, 50.0);

            if (!blackHoldEntered && IsReadyToEnterGameplay)
            {
                blackHoldEntered = true;
                skipBlackCurtain.Alpha = 1f;
                if (decideClip != null)
                    decideClip.Alpha = 0f;
                decideCharaClip?.Stop();
                songMetaLayer.Alpha = 0f;
            }
        }

        public void OnPlayerReady()
        {
        }

        public void OnCancelled()
        {
            try
            {
                decideSfxChannel?.Stop();
            }
            catch
            {
            }

            decideSfxChannel = null;
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (!e.Repeat && (e.Key == Key.Enter || e.Key == Key.KeypadEnter || e.Key == Key.Space))
            {
                skipRequested = true;
                return true;
            }

            return base.OnKeyDown(e);
        }

        protected override bool OnClick(ClickEvent e)
        {
            skipRequested = true;
            return true;
        }

        protected override void Dispose(bool isDisposing)
        {
            decideSfxChannel = null;
            base.Dispose(isDisposing);
        }
    }

    #endregion
}
