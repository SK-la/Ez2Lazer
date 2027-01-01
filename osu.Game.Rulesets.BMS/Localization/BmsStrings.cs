// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.Rulesets.BMS.Localization
{
    public static class BmsStrings
    {
        #region Settings

        public static readonly LocalisableString SETTINGS_OPEN_BACKBEAT = new BmsLocalisableString("打开 Backbeat 曲库（测试）", "Open Backbeat library (test)");
        public static readonly LocalisableString BACKBEAT_TITLE = new BmsLocalisableString("Backbeat BMS 曲库", "Backbeat BMS library");
        public static readonly LocalisableString BACKBEAT_PREVIOUS = new BmsLocalisableString("上一页", "Previous page");
        public static readonly LocalisableString BACKBEAT_NEXT = new BmsLocalisableString("下一页", "Next page");
        public static readonly LocalisableString BACKBEAT_SDK_COMMIT = new BmsLocalisableString("SDK", "SDK");
        public static readonly LocalisableString BACKBEAT_RESULT_COUNT = new BmsLocalisableString("本页谱面", "Charts on page");
        public static readonly LocalisableString BACKBEAT_OFFSET = new BmsLocalisableString("偏移", "Offset");

        public static readonly LocalisableString SETTINGS_OPEN_DEDICATED_SONG_SELECT =
            new BmsLocalisableString("BMS 选歌（本地曲库 + Backbeat）", "BMS song select (local library + Backbeat)");

        public static readonly LocalisableString SETTINGS_OPEN_CAROUSEL_SONG_SELECT = new BmsLocalisableString("标准 BMS 选歌（Carousel）", "Standard BMS song select (Carousel)");
        public static readonly LocalisableString SETTINGS_SELECT_BACKBEAT_STORE = new BmsLocalisableString("选择 Backbeat 曲库", "Select Backbeat store");

        public static readonly LocalisableString SETTINGS_OPEN_TABLES_FOLDER =
            new BmsLocalisableString("打开难度表目录 (EzBMS/tables)", "Open difficulty tables folder (EzBMS/tables)");

        public static readonly LocalisableString SETTINGS_SYNC_BUILTIN_TABLES =
            new BmsLocalisableString("同步内置难度表", "Sync built-in difficulty tables");

        public static readonly LocalisableString SETTINGS_TABLES_HINT = new BmsLocalisableString(
            "难度表与收藏夹独立：可用「同步内置难度表」拉取常见表，或将 .bmt/.json 放入 EzBMS/tables，或在专用选歌页粘贴表 URL。刷新曲库后写入真实 MD5/SHA256 供匹配。未导入谱若有下载链接，可在选歌页打开下载页（不托管谱面本体）。",
            "Difficulty tables are independent of favorites. Sync the built-in catalog, drop .bmt/.json into EzBMS/tables, or paste a table URL in song select. Refresh library so content hashes match. Missing charts with a download URL can open the publisher page (charts are not redistributed).");

        public static readonly LocalisableString SETTINGS_BUILD_ANALYTICS_DATABASE = new BmsLocalisableString("构建 BMS 分析库", "Build BMS analytics database");

        public static readonly LocalisableString SETTINGS_OPEN_PATH_WIZARD = new BmsLocalisableString("打开 BMS 曲库设置向导", "Open BMS library setup wizard");

        public static readonly LocalisableString SETTINGS_REFRESH_LIBRARY =
            new BmsLocalisableString("刷新 BMS 曲库 / 重建索引", "Refresh BMS library / rebuild index");

        public static readonly LocalisableString SETTINGS_REFRESH_LIBRARY_TOOLTIP =
            new BmsLocalisableString("重新扫描当前已配置的 BMS 曲库目录，更新曲库索引并同步元数据（含内容 hash），无需重新打开曲库设置向导。", "Rescan the currently configured BMS library folders, update the library index and sync metadata, including content hashes, without reopening the library setup wizard.");

        public static readonly LocalisableString SETTINGS_LIBRARY_REFRESH_BUSY =
            new BmsLocalisableString("BMS 曲库正在扫描或同步，请等待当前操作完成后再试。", "The BMS library is currently being scanned or synchronised. Please wait for the current operation to finish and try again.");

        public static readonly LocalisableString SETTINGS_LIBRARY_PATH_UNAVAILABLE =
            new BmsLocalisableString("部分已配置的 BMS 曲库目录不存在或无法访问，请检查目录，或在曲库设置向导中修改路径。", "One or more configured BMS library folders do not exist or cannot be accessed. Check the folders or change the paths in the library setup wizard.");

        public static readonly LocalisableString SETTINGS_OPEN_CAROUSEL_SONG_SELECT_TOOLTIP =
            new BmsLocalisableString("打开标准 BMS 选歌界面，从歌曲轮播中选择并游玩 BMS 谱面。", "Open standard BMS song select to choose and play BMS charts from the song carousel.");

        public static readonly LocalisableString SETTINGS_OPEN_DEDICATED_SONG_SELECT_TOOLTIP =
            new BmsLocalisableString("打开 BMS 专用选歌界面，浏览、筛选曲库并使用难度表。", "Open dedicated BMS song select to browse and filter the library and use difficulty tables.");

        public static readonly LocalisableString SETTINGS_OPEN_TABLES_FOLDER_TOOLTIP =
            new BmsLocalisableString("在文件管理器中打开 EzBMS/tables 目录，可在此添加或管理难度表文件。", "Open the EzBMS/tables folder in the file manager to add or manage difficulty table files.");

        public static readonly LocalisableString SETTINGS_AUTO_PRELOAD_KEYSOUNDS_HINT =
            new BmsLocalisableString("开始游玩前预先加载谱面所需的音效，以减少游玩过程中的加载延迟。", "Preload the sounds required by a chart before playing to reduce loading delays during gameplay.");

        public static readonly LocalisableString SETTINGS_KEY_SOUND_VOLUME_HINT =
            new BmsLocalisableString("调整 BMS 谱面中按键音效的音量。", "Adjust the volume of key sounds in BMS charts.");

        public static readonly LocalisableString SETTINGS_PLAY_MODE =
            new BmsLocalisableString("BMS 模式", "BMS Mode");

        public static readonly LocalisableString SETTINGS_PLAY_MODE_HINT =
            new BmsLocalisableString("同时切换 BMS 的判定和血条规则。默认为 LR2。", "Switches BMS judgement and gauge together. LR2 is the default.");

        public static readonly LocalisableString SETTINGS_JUDGEMENT =
            new BmsLocalisableString("BMS 判定", "BMS Judgement");

        public static readonly LocalisableString SETTINGS_JUDGEMENT_HINT =
            new BmsLocalisableString("“Chart rank”使用谱面配置。其他选项仅覆盖 LR2 的判定窗口。IIDX 保持其固定的判定窗口。", "Chart rank uses the chart configuration. Other options override only the LR2 judgement windows. IIDX keeps its fixed judgement windows.");

        public static readonly LocalisableString SETTINGS_GAUGE =
            new BmsLocalisableString("BMS 血条", "BMS Gauge");

        public static readonly LocalisableString SETTINGS_GAUGE_HINT =
            new BmsLocalisableString("独立于谱面判定等级选择血条类型。", "Selects the health gauge independently from chart judgement rank.");

        public static readonly LocalisableString SETTINGS_LONG_NOTE_MODE =
            new BmsLocalisableString("BMS LN模式", "BMS Long Note Mode");

        public static readonly LocalisableString SETTINGS_LONG_NOTE_MODE_HINT =
            new BmsLocalisableString("适用于未指定类型的 BMS 长条（LN、CN 或 HCN）。BMSON 中明确指定的音符类型保持不变。", "Applies to unspecified BMS long notes (LN, CN, or HCN). Explicit BMSON note types are preserved.");

        public static readonly LocalisableString SETTINGS_ENUM_LR2 = new BmsLocalisableString("LR2", "LR2");
        public static readonly LocalisableString SETTINGS_ENUM_IIDX = new BmsLocalisableString("IIDX", "IIDX");
        public static readonly LocalisableString SETTINGS_ENUM_LONG_NOTE = new BmsLocalisableString("LN（经典）", "LN (Classic)");
        public static readonly LocalisableString SETTINGS_ENUM_CHARGE_NOTE = new BmsLocalisableString("CN（蓄力LN）", "CN (Charge Note)");
        public static readonly LocalisableString SETTINGS_ENUM_HELL_CHARGE_NOTE = new BmsLocalisableString("HCN（地狱蓄力LN）", "HCN (Hell Charge Note)");
        public static readonly LocalisableString SETTINGS_ENUM_MANIA_COMPATIBILITY = new BmsLocalisableString("Mania 兼容模式", "Mania compatibility");
        public static readonly LocalisableString SETTINGS_ENUM_BMS_NATIVE = new BmsLocalisableString("BMS 原生模式（实验性）", "BMS native (experimental)");
        public static string Settings_OpenTablesFolderFailed(string message) => settings_open_tables_folder_failed_template.Format(message);

        public static string Settings_TableSyncFailed(string message) => settings_table_sync_failed_template.Format(message);

        private static readonly BmsLocalisableString settings_open_tables_folder_failed_template =
            new BmsLocalisableString("无法打开 BMS 难度表目录：{0}", "Could not open the BMS difficulty tables folder: {0}");

        private static readonly BmsLocalisableString settings_table_sync_failed_template =
            new BmsLocalisableString("同步 BMS 内置难度表失败：{0}", "Failed to sync built-in BMS difficulty tables: {0}");

        public static readonly LocalisableString SETTINGS_AUTO_PRELOAD_KEYSOUNDS = new BmsLocalisableString("自动预加载 Key-sound", "Auto-preload key sounds");
        public static readonly LocalisableString SETTINGS_BACKBEAT_LIBRARY = new BmsLocalisableString("启动 Backbeat 曲库", "Start Backbeat library");

        public static readonly LocalisableString SETTINGS_BACKBEAT_LIBRARY_HINT = new BmsLocalisableString(
            "启用后，BMS 选歌里的「Backbeat」来源可浏览已安装的 Backbeat BMS 谱面。只读取 Backbeat 曲库，不复制谱面和素材；关闭时隐藏该来源并移除已同步的曲目。",
            "When enabled, the Backbeat source in BMS song select lists installed Backbeat BMS charts. Backbeat is read-only; charts and assets are not copied. Disabling hides the source and removes the synced charts.");

        public static readonly LocalisableString SETTINGS_REFRESH_BACKBEAT = new BmsLocalisableString("刷新 Backbeat 曲库", "Refresh Backbeat library");
        public static readonly LocalisableString SETTINGS_BACKBEAT_SYNCING = new BmsLocalisableString("正在同步 Backbeat 曲库...", "Syncing Backbeat library...");
        public static readonly LocalisableString SETTINGS_BACKBEAT_SYNC_COMPLETE = new BmsLocalisableString("Backbeat 曲库同步完成", "Backbeat library sync complete");
        public static readonly LocalisableString SETTINGS_BACKBEAT_ENABLE_FIRST = new BmsLocalisableString("请先启动 Backbeat 曲库", "Start the Backbeat library before refreshing");
        public static readonly LocalisableString SETTINGS_BACKBEAT_DIRECTORY = new BmsLocalisableString("Backbeat 曲库：", "Backbeat library:");
        public static readonly LocalisableString SETTINGS_BACKBEAT_DIRECTORY_NOT_FOUND = new BmsLocalisableString("未发现可用数据库", "No database found");

        public static readonly LocalisableString SETTINGS_BACKBEAT_DATABASE_INVALID =
            new BmsLocalisableString("所选文件不是有效的 backbeat.db", "The selected file is not a valid backbeat.db");

        public static readonly LocalisableString SETTINGS_BACKBEAT_FILE_SELECTOR_UNAVAILABLE =
            new BmsLocalisableString("当前环境无法打开文件选择器", "The file selector is unavailable on this system");

        public static string Settings_BackbeatSynced(int count) => backbeat_synced_template.Format(count);

        public static string Settings_BackbeatSyncFailed(string message) => backbeat_sync_failed_template.Format(message);

        public static string Settings_BackbeatDisabled() => backbeat_disabled_template.Format();

        private static readonly BmsLocalisableString backbeat_synced_template =
            new BmsLocalisableString("Backbeat 曲库：{0} 张谱面已同步", "Backbeat library: {0} charts synced");

        private static readonly BmsLocalisableString backbeat_sync_failed_template =
            new BmsLocalisableString("Backbeat 同步失败：{0}", "Backbeat sync failed: {0}");

        private static readonly BmsLocalisableString backbeat_disabled_template =
            new BmsLocalisableString("Backbeat 曲库已关闭", "Backbeat library disabled");

        public static readonly LocalisableString SETTINGS_KEY_SOUND_VOLUME = new BmsLocalisableString("Key-sound 音量", "Key sound volume");

        public static readonly LocalisableString SETTINGS_DP_STAGE_SPACING = new BmsLocalisableString("DP-Stage 间距", "DP stage spacing");

        public static readonly LocalisableString SETTINGS_DP_STAGE_SPACING_HINT =
            new BmsLocalisableString("DP模式(10k+)，控制左右面板之间的间距。", "DP mode (10k+): spacing between left and right stages.");

        public static readonly LocalisableString SETTINGS_GAMEPLAY_ROUTE = new BmsLocalisableString("Gameplay 路由", "Gameplay route");

        public static readonly LocalisableString SETTINGS_GAMEPLAY_ROUTE_HINT = new BmsLocalisableString(
            "ManiaCompatibility：复用 Mania 渲染与判定（推荐）。BmsNative：使用 BMS 原生流水线（实验性）。",
            "ManiaCompatibility: reuse Mania rendering and judgement (recommended). BmsNative: experimental native BMS pipeline.");

        public static readonly LocalisableString SETTINGS_MANIA_SCROLL_NOTE = new BmsLocalisableString("BMS 复用 mania 设置及快捷键（含 LAlt 加速步进）。",
            "BMS reuses mania scroll settings and shortcuts (including LAlt fast step).");

        public static readonly LocalisableString SETTINGS_SCANNING_NOTE = new BmsLocalisableString("正在扫描...", "Scanning...");

        public static readonly LocalisableString SETTINGS_CANNOT_OPEN_SONG_SELECT =
            new BmsLocalisableString("无法打开 BMS 选歌界面（未找到屏幕导航器）。", "Cannot open BMS song select (screen runner not found).");

        public static readonly LocalisableString SETTINGS_CANNOT_OPEN_WIZARD = new BmsLocalisableString("无法打开向导（未找到屏幕导航器）。", "Cannot open wizard (screen runner not found).");

        public static readonly LocalisableString SETTINGS_ADD_VALID_PATH_FIRST =
            new BmsLocalisableString("请先在向导中添加至少一个有效的 BMS 文件夹路径", "Add at least one valid BMS folder path in the wizard first.");

        public static readonly LocalisableString SETTINGS_SCANNING_LIBRARY = new BmsLocalisableString("正在扫描 BMS 歌曲库...", "Scanning BMS library...");

        public static readonly LocalisableString SETTINGS_CLEARING_LIBRARY = new BmsLocalisableString("正在清空 BMS 歌曲库...", "Clearing BMS library...");

        public static readonly LocalisableString SETTINGS_SCAN_COMPLETE = new BmsLocalisableString("BMS 歌曲库扫描完成!", "BMS library scan complete!");

        public static readonly LocalisableString SETTINGS_LIBRARY_CLEARED = new BmsLocalisableString("BMS 歌曲库已清空", "BMS library cleared");

        public static readonly LocalisableString SETTINGS_DEFAULT_COLLECTION_NAME = new BmsLocalisableString("BMS Collection", "BMS Collection");

        public static string Settings_CachedStatus(int songs, int charts) => settings_cached_status_template.Format(songs, charts);

        public static string Settings_ScanCompleteStatus(int songs, int charts) => settings_scan_complete_status_template.Format(songs, charts);

        public static string Settings_ScanFailedStatus(string message) => settings_scan_failed_status_template.Format(message);

        public static string Settings_CollectionsSynced(int pathCount, int chartCount) => settings_collections_synced_template.Format(pathCount, chartCount);

        private static readonly BmsLocalisableString settings_cached_status_template =
            new BmsLocalisableString("已缓存 {0} 首歌曲, {1} 张谱面", "Cached {0} songs, {1} charts");

        private static readonly BmsLocalisableString settings_scan_complete_status_template =
            new BmsLocalisableString("扫描完成! {0} 首歌曲, {1} 张谱面", "Scan complete: {0} songs, {1} charts");

        private static readonly BmsLocalisableString settings_scan_failed_status_template = new BmsLocalisableString("扫描失败: {0}", "Scan failed: {0}");

        private static readonly BmsLocalisableString settings_collections_synced_template = new BmsLocalisableString("已同步 {0} 个路径收藏夹，共 {1} 张谱面",
            "Synced collections for {0} path(s), {1} chart(s).");

        #endregion

        #region Path wizard

        public static readonly LocalisableString PATH_WIZARD_TITLE = new BmsLocalisableString("BMS 曲库设置向导", "BMS library path wizard");

        public static readonly LocalisableString PATH_WIZARD_TOOLTIP = new BmsLocalisableString("BMS 曲库路径设置向导 - 用于配置 BMS 文件的扫描目录", "Configure folders scanned for BMS charts.");

        public static readonly LocalisableString PATH_WIZARD_INTRO = new BmsLocalisableString(
            "先添加任意数量的文件夹路径。应用会立即保存并重建扫描；清空全部路径后再应用可清空曲库。确定只关闭当前向导。",
            "Add folder paths, then Apply to save and rescan. Apply with an empty list clears the library. OK only closes this wizard.");

        public static readonly LocalisableString PATH_WIZARD_INTRO_TOOLTIP = new BmsLocalisableString(
            "在此处选择包含 BMS 文件的文件夹，然后点击'添加当前路径'按钮将其添加到曲库列表中。您可以添加多个文件夹，每个文件夹都会被扫描以查找 BMS 文件。",
            "Pick folders containing BMS files, then click Add current path. Multiple folders are supported.");

        public static readonly LocalisableString PATH_WIZARD_ADD_CURRENT_PATH = new BmsLocalisableString("添加当前路径", "Add current path");

        public static readonly LocalisableString PATH_WIZARD_CLEAR_LIST = new BmsLocalisableString("清空列表", "Clear list");

        public static readonly LocalisableString PATH_WIZARD_ADDED_PATHS_HEADER = new BmsLocalisableString("已添加的路径", "Added paths");

        public static readonly LocalisableString PATH_WIZARD_CONFIRM = new BmsLocalisableString("确定", "OK");

        public static readonly LocalisableString PATH_WIZARD_APPLY = new BmsLocalisableString("应用", "Apply");

        public static readonly LocalisableString PATH_WIZARD_NO_PATHS_YET = new BmsLocalisableString("暂未添加路径。", "No paths added yet.");

        public static readonly LocalisableString PATH_WIZARD_REMOVE = new BmsLocalisableString("移除", "Remove");

        public static readonly LocalisableString PATH_WIZARD_REMOVE_DIALOG_HEADER = new BmsLocalisableString("移除曲库路径", "Remove library path");

        public static string PathWizard_RemoveDialogBody(string path) => path_wizard_remove_dialog_body_template.Format(path);

        private static readonly BmsLocalisableString path_wizard_remove_dialog_body_template =
            new BmsLocalisableString("该操作将从列表移除以下路径：\n{0}", "This will remove the following path from the list:\n{0}");

        #endregion

        #region Song select (shared)

        public static readonly LocalisableString SONG_SELECT_REFRESH_LIBRARY = new BmsLocalisableString("刷新曲库", "Refresh library");

        public static readonly LocalisableString SONG_SELECT_BUILD_ANALYTICS_SHORT = new BmsLocalisableString("构建分析库", "Build analytics");

        public static readonly LocalisableString SONG_SELECT_BACK = new BmsLocalisableString("退出", "Exit");

        public static readonly LocalisableString SONG_SELECT_ADD_LIBRARY_PATH_FIRST =
            new BmsLocalisableString("请先在 BMS 设置中添加曲库路径", "Add BMS library paths in Settings -> BMS first.");

        public static readonly LocalisableString SONG_SELECT_SCANNING_LIBRARY = new BmsLocalisableString("正在扫描 BMS 曲库...", "Scanning BMS library...");

        public static readonly LocalisableString SONG_SELECT_SELECT_CHART_FIRST = new BmsLocalisableString("请先选择一个 BMS 谱面", "Select a BMS chart first.");

        public static readonly LocalisableString SONG_SELECT_SELECT_CHART_TO_PLAY = new BmsLocalisableString("请选择一个 BMS 谱面", "Select a BMS chart.");

        public static readonly LocalisableString SONG_SELECT_EMPTY_INDEX = new BmsLocalisableString(
            "BMS 曲库索引为空，请在设置中添加路径或点「刷新曲库」扫描",
            "BMS library index is empty. Add paths in settings or tap Refresh library.");

        public static readonly LocalisableString SONG_SELECT_SOURCE_FILE_NOT_FOUND =
            new BmsLocalisableString("未能定位 BMS 源文件，请刷新曲库", "Could not locate BMS source file. Refresh library.");

        public static readonly LocalisableString SONG_SELECT_ADD_TABLE_URL =
            new BmsLocalisableString("添加表 URL", "Add table URL");

        public static readonly LocalisableString SONG_SELECT_OPEN_TABLES_FOLDER =
            new BmsLocalisableString("打开表目录", "Open tables folder");

        public static readonly LocalisableString SONG_SELECT_TABLE_URL_HINT = new BmsLocalisableString(
            "在右上角搜索框粘贴难度表 URL（http…）后再点「添加表 URL」。也可把 .bmt/.json 直接放入 EzBMS/tables。",
            "Paste a difficulty table URL (http…) into the search box, then tap Add table URL. Or drop .bmt/.json into EzBMS/tables.");

        public static readonly LocalisableString SONG_SELECT_TABLE_IMPORTING =
            new BmsLocalisableString("正在导入难度表…", "Importing difficulty table…");

        public static readonly LocalisableString SONG_SELECT_TABLE_IMPORT_FAILED =
            new BmsLocalisableString("难度表导入失败，请检查 URL 或网络。", "Difficulty table import failed. Check the URL or network.");

        public static readonly LocalisableString SONG_SELECT_SYNC_BUILTIN_TABLES =
            new BmsLocalisableString("同步内置表", "Sync built-in tables");

        public static readonly LocalisableString SONG_SELECT_OPEN_CHART_DOWNLOAD =
            new BmsLocalisableString("打开下载", "Open download");

        public static readonly LocalisableString SONG_SELECT_EXIT_TOOLTIP =
            new BmsLocalisableString("返回上一级；无处可返回时退出 BMS 选歌", "Go back; exit BMS song select when there is nowhere to return to");

        public static readonly LocalisableString SONG_SELECT_REFRESH_LIBRARY_TOOLTIP =
            new BmsLocalisableString("重新扫描 BMS 曲库并同步元数据（含内容 hash）", "Rescan the BMS library and sync metadata, including content hashes");

        public static readonly LocalisableString SONG_SELECT_BUILD_ANALYTICS_TOOLTIP =
            new BmsLocalisableString("为曲库生成 / 更新分析数据：星级、sunnySR、KPS 等", "Build or update analytics data for the library: stars, sunnySR, KPS, and more");

        public static readonly LocalisableString SONG_SELECT_SYNC_BUILTIN_TABLES_TOOLTIP =
            new BmsLocalisableString("下载并同步内置难度表目录", "Download and sync the built-in difficulty table catalog");

        public static readonly LocalisableString SONG_SELECT_ADD_TABLE_URL_TOOLTIP =
            new BmsLocalisableString("从右上角搜索框的 URL 导入难度表", "Import a difficulty table from the URL in the search box");

        public static readonly LocalisableString SONG_SELECT_OPEN_CHART_DOWNLOAD_TOOLTIP =
            new BmsLocalisableString("打开选中未导入谱面的下载页", "Open the download page of the selected missing chart");

        public static readonly LocalisableString SONG_SELECT_OPEN_TABLES_FOLDER_TOOLTIP =
            new BmsLocalisableString("打开 EzBMS/tables 目录", "Open the EzBMS/tables directory");

        public static readonly LocalisableString SONG_SELECT_TABLE_SYNCING =
            new BmsLocalisableString("正在同步内置难度表…", "Syncing built-in difficulty tables…");

        public static readonly LocalisableString SONG_SELECT_NO_DOWNLOAD_URL =
            new BmsLocalisableString("当前曲目没有可用的下载链接。", "No download URL is available for this chart.");

        public static string SongSelect_TableSyncComplete(int ok, int fail, int skip) =>
            song_select_table_sync_complete_template.Format(ok, fail, skip);

        public static string SongSelect_TableImported(string name) => song_select_table_imported_template.Format(name);

        public static string SongSelect_RefreshFailed(string message) => song_select_refresh_failed_template.Format(message);

        public static string SongSelect_LoadBeatmapFailed(string message) => song_select_load_beatmap_failed_template.Format(message);

        private static readonly BmsLocalisableString song_select_table_imported_template =
            new BmsLocalisableString("已导入难度表：{0}", "Imported difficulty table: {0}");

        private static readonly BmsLocalisableString song_select_table_sync_complete_template =
            new BmsLocalisableString("内置表同步完成：成功 {0}，失败 {1}，跳过 {2}", "Built-in table sync done: {0} ok, {1} failed, {2} skipped");

        private static readonly BmsLocalisableString song_select_refresh_failed_template = new BmsLocalisableString("刷新失败：{0}", "Refresh failed: {0}");

        private static readonly BmsLocalisableString song_select_load_beatmap_failed_template =
            new BmsLocalisableString("加载谱面失败：{0}", "Failed to load beatmap: {0}");

        #endregion

        #region Dedicated BMS song select

        public static readonly LocalisableString SONG_SELECT_SORT_TITLE = new BmsLocalisableString("标题", "Title");
        public static readonly LocalisableString SONG_SELECT_SORT_ARTIST = new BmsLocalisableString("艺术家", "Artist");
        public static readonly LocalisableString SONG_SELECT_SORT_FOLDER = new BmsLocalisableString("文件夹", "Folder");
        public static readonly LocalisableString SONG_SELECT_SORT_PLAY_COUNT = new BmsLocalisableString("游玩次数", "Play Count");
        public static readonly LocalisableString SONG_SELECT_SORT_LAST_PLAYED = new BmsLocalisableString("上次游玩", "Last Played");
        public static readonly LocalisableString SONG_SELECT_SORT_TIME = new BmsLocalisableString("时长", "Time");
        public static readonly LocalisableString SONG_SELECT_SORT_DIFFICULTY = new BmsLocalisableString("难度", "Difficulty");
        public static readonly LocalisableString SONG_SELECT_SORT_NPS_AVG = new BmsLocalisableString("平均 NPS", "NPS Avg.");
        public static readonly LocalisableString SONG_SELECT_SORT_NPS_PEAK = new BmsLocalisableString("峰值 NPS", "NPS Peak");
        public static readonly LocalisableString SONG_SELECT_SORT_HP_TOTAL = new BmsLocalisableString("HP 总量", "HP Total");
        public static readonly LocalisableString SONG_SELECT_SORT_NOTE = new BmsLocalisableString("音符数", "Note");
        public static readonly LocalisableString SONG_SELECT_SORT_BPM = new BmsLocalisableString("BPM", "BPM");
        public static readonly LocalisableString SONG_SELECT_SORT_CLEAR_LAMP = new BmsLocalisableString("通关灯", "Clear Lamp");
        public static readonly LocalisableString SONG_SELECT_SORT_STAR_RATING = new BmsLocalisableString("星级", "Star Rating");

        public static readonly LocalisableString SONG_SELECT_GROUP_NONE = new BmsLocalisableString("不分组", "None");
        public static readonly LocalisableString SONG_SELECT_GROUP_KEY_MODE = new BmsLocalisableString("键数", "Key Mode");

        public static readonly LocalisableString SONG_SELECT_OWNERSHIP_ALL = new BmsLocalisableString("全部", "All");
        public static readonly LocalisableString SONG_SELECT_OWNERSHIP_OWNED = new BmsLocalisableString("已拥有", "Owned");
        public static readonly LocalisableString SONG_SELECT_OWNERSHIP_UNOWNED = new BmsLocalisableString("未拥有", "Unowned");

        public static readonly LocalisableString SONG_SELECT_SORT_DROPDOWN_TOOLTIP =
            new BmsLocalisableString("选择谱面列表的排序与分组方式", "Choose how the chart list is sorted and grouped");

        public static readonly LocalisableString SONG_SELECT_TABLE_POPUP_TOOLTIP = new BmsLocalisableString("打开难度表设置", "Open difficulty table settings");

        public static readonly LocalisableString SONG_SELECT_TABLE_POPUP_TITLE = new BmsLocalisableString("难度表设置", "Difficulty Table Settings");
        public static readonly LocalisableString SONG_SELECT_TABLE_LEVELS_HEADER = new BmsLocalisableString("等级", "Levels");
        public static readonly LocalisableString SONG_SELECT_TABLE_POPUP_TITLE_TOOLTIP = new BmsLocalisableString("管理难度表分组、导入与等级勾选", "Manage difficulty table grouping, import, and level selection");
        public static readonly LocalisableString SONG_SELECT_TABLE_CLOSE_TOOLTIP = new BmsLocalisableString("关闭难度表设置", "Close difficulty table settings");
        public static readonly LocalisableString SONG_SELECT_TABLE_GROUPING_TOGGLE_TOOLTIP = new BmsLocalisableString("是否启用表分组：开启后，已勾选的难度表会显示在专用选歌列表中", "Enable table grouping: when on, selected difficulty tables appear in the dedicated song-select list");
        public static readonly LocalisableString SONG_SELECT_TABLE_ADD_URL_TOOLTIP = new BmsLocalisableString("从 URL 添加难度表", "Add a difficulty table from a URL");
        public static readonly LocalisableString SONG_SELECT_TABLE_ADD_FILE_TOOLTIP = new BmsLocalisableString("从本地文件添加难度表", "Add a difficulty table from a local file");
        public static readonly LocalisableString SONG_SELECT_TABLE_DROPDOWN_TOOLTIP = new BmsLocalisableString("选择要查看和勾选等级的难度表", "Choose the difficulty table whose levels are shown");
        public static readonly LocalisableString SONG_SELECT_TABLE_DROPDOWN_EMPTY = new BmsLocalisableString("没有难度表", "No difficulty tables");
        public static readonly LocalisableString SONG_SELECT_TABLE_REFRESH_TOOLTIP = new BmsLocalisableString("重新加载当前难度表", "Reload the current difficulty table");
        public static readonly LocalisableString SONG_SELECT_TABLE_DELETE_TOOLTIP = new BmsLocalisableString("删除当前难度表", "Delete the current difficulty table");
        public static readonly LocalisableString SONG_SELECT_TABLE_SELECT_ALL = new BmsLocalisableString("全选", "Select all");
        public static readonly LocalisableString SONG_SELECT_TABLE_DESELECT_ALL = new BmsLocalisableString("取消全选", "Deselect all");
        public static readonly LocalisableString SONG_SELECT_TABLE_SELECT_ALL_TOOLTIP = new BmsLocalisableString("勾选当前难度表的全部等级", "Select every level of the current difficulty table");
        public static readonly LocalisableString SONG_SELECT_TABLE_DESELECT_ALL_TOOLTIP = new BmsLocalisableString("取消勾选当前难度表的全部等级", "Deselect every level of the current difficulty table");
        public static readonly LocalisableString SONG_SELECT_TABLE_LEVEL_TOOLTIP = new BmsLocalisableString("勾选后，该等级会载入专用选歌列表", "When checked, this level is loaded into the dedicated song-select list");
        public static readonly LocalisableString SONG_SELECT_TABLE_ITEM_TOOLTIP = new BmsLocalisableString("打开该难度表的等级列表", "Open this difficulty table's level list");
        public static readonly LocalisableString SONG_SELECT_TABLE_KEY_GROUP_TOOLTIP = new BmsLocalisableString("按键型分组的难度表", "Difficulty tables grouped by key mode");
        public static readonly LocalisableString SONG_SELECT_TABLE_KEY_OTHER = new BmsLocalisableString("其他", "Other");
        public static readonly LocalisableString SONG_SELECT_TABLE_URL_PROMPT = new BmsLocalisableString("输入难度表 URL", "Enter a difficulty table URL");
        public static readonly LocalisableString SONG_SELECT_TABLE_URL_PLACEHOLDER = new BmsLocalisableString("https://", "https://");
        public static readonly LocalisableString SONG_SELECT_TABLE_URL_CONFIRM = new BmsLocalisableString("导入", "Import");
        public static readonly LocalisableString SONG_SELECT_TABLE_URL_CONFIRM_TOOLTIP = new BmsLocalisableString("从该 URL 导入难度表", "Import a difficulty table from this URL");
        public static readonly LocalisableString SONG_SELECT_TABLE_FILE_SELECTOR_UNAVAILABLE = new BmsLocalisableString("当前环境无法打开文件选择器。", "A file selector is not available in this environment.");
        public static readonly LocalisableString SONG_SELECT_TABLE_REFRESHING = new BmsLocalisableString("正在刷新难度表…", "Refreshing difficulty table…");
        public static readonly LocalisableString SONG_SELECT_TABLE_REFRESH_FAILED = new BmsLocalisableString("难度表刷新失败。", "Difficulty table refresh failed.");
        public static readonly LocalisableString SONG_SELECT_TABLE_DELETE_FAILED = new BmsLocalisableString("无法删除该难度表。", "Could not delete this difficulty table.");
        public static readonly LocalisableString SONG_SELECT_ROOT_FOLDERS = new BmsLocalisableString("── 曲库文件夹 ──", "── Library folders ──");
        public static readonly LocalisableString SONG_SELECT_BACKBEAT_LIBRARY_FOLDER = new BmsLocalisableString("全部谱面", "All charts");
        public static readonly LocalisableString SONG_SELECT_ROOT_TABLES = new BmsLocalisableString("── 难度表 ──", "── Difficulty tables ──");
        public static readonly LocalisableString SONG_SELECT_ROOT_MISC = new BmsLocalisableString("── 过滤 / 收藏 ──", "── Filters / favourites ──");
        public static readonly LocalisableString SONG_SELECT_ROOT_SEARCH_HISTORY = new BmsLocalisableString("── 搜索历史 ──", "── Search history ──");

        public static string SongSelect_TableDeleted(string name) => song_select_table_deleted_template.Format(name);

        private static readonly BmsLocalisableString song_select_table_deleted_template = new BmsLocalisableString("已删除难度表：{0}", "Deleted difficulty table: {0}");

        public static readonly LocalisableString SONG_SELECT_FILTER_POPUP_TOOLTIP = new BmsLocalisableString("打开分类筛选弹窗", "Open the classification filter popup");

        public static readonly LocalisableString SONG_SELECT_FILTER_POPUP_TITLE = new BmsLocalisableString("分类设置", "Classification settings");

        public static readonly LocalisableString SONG_SELECT_FILTER_POPUP_TITLE_TOOLTIP = new BmsLocalisableString("按来源、通关灯、键型和数值范围筛选谱面列表", "Filter the chart list by source, clear lamp, key mode and numeric ranges");

        public static readonly LocalisableString SONG_SELECT_FILTER_CLOSE_TOOLTIP = new BmsLocalisableString("关闭分类设置", "Close classification settings");

        public static readonly LocalisableString SONG_SELECT_FILTER_SOURCE_GROUP = new BmsLocalisableString("来源", "Source");

        public static readonly LocalisableString SONG_SELECT_FILTER_KEY_MODE_GROUP = new BmsLocalisableString("键型", "Key Mode");

        public static readonly LocalisableString SONG_SELECT_FILTER_SELECT_ALL = new BmsLocalisableString("全选", "Select all");

        public static readonly LocalisableString SONG_SELECT_FILTER_DESELECT_ALL = new BmsLocalisableString("取消全选", "Deselect all");

        public static readonly LocalisableString SONG_SELECT_FILTER_SELECT_ALL_TOOLTIP = new BmsLocalisableString("选中本组全部选项", "Select every option in this group");

        public static readonly LocalisableString SONG_SELECT_FILTER_DESELECT_ALL_TOOLTIP = new BmsLocalisableString("取消本组全部选项", "Clear every option in this group");

        public static readonly LocalisableString SONG_SELECT_FILTER_SOURCE_BMS_TOOLTIP = new BmsLocalisableString("显示 BMS / BME / BML / PMS 谱面", "Show BMS / BME / BML / PMS charts");

        public static readonly LocalisableString SONG_SELECT_FILTER_SOURCE_BMSON_TOOLTIP = new BmsLocalisableString("显示 BMSON 谱面", "Show BMSON charts");

        public static readonly LocalisableString SONG_SELECT_FILTER_SOURCE_COURSE_TOOLTIP = new BmsLocalisableString("显示 Course 谱面", "Show Course charts");

        public static readonly LocalisableString SONG_SELECT_FILTER_SOURCE_BACKBEAT_TOOLTIP = new BmsLocalisableString("显示 Backbeat 曲库谱面", "Show Backbeat library charts");

        public static readonly LocalisableString SONG_SELECT_FILTER_LAMP_TOOLTIP = new BmsLocalisableString("按该通关灯筛选谱面", "Filter charts by this clear lamp");

        public static readonly LocalisableString SONG_SELECT_FILTER_KEY_TOOLTIP = new BmsLocalisableString("按该键型筛选谱面", "Filter charts by this key mode");

        public static readonly LocalisableString SONG_SELECT_KEY_MODE_NONE = new BmsLocalisableString("无", "None");

        public static readonly LocalisableString SONG_SELECT_KEY_MODE_MIXED = new BmsLocalisableString("混合", "Mixed");

        public static readonly BmsLocalisableString SONG_SELECT_BAR_RENDERER_STATUS =
            new BmsLocalisableString("KEY: {0} | 排序: {1} | {2} 项", "KEY: {0} | Sort: {1} | {2} items");

        public static LocalisableString SongSelect_BarRendererStatus(LocalisableString keyMode, LocalisableString sortMode, int count)
            => LocalisableString.Format(SONG_SELECT_BAR_RENDERER_STATUS, keyMode, sortMode, count);

        public static readonly BmsLocalisableString SONG_SELECT_SHELL_STATUS =
            new BmsLocalisableString("{0}  ·  {1}  ·  KEY {2}  ·  {3}", "{0}  ·  {1}  ·  KEY {2}  ·  {3}");

        public static LocalisableString SongSelect_ShellStatus(LocalisableString library, LocalisableString source, LocalisableString keyMode, LocalisableString sortMode)
            => LocalisableString.Format(SONG_SELECT_SHELL_STATUS, library, source, keyMode, sortMode);

        public static readonly BmsLocalisableString SONG_SELECT_SHELL_STATUS_PAGE =
            new BmsLocalisableString("{0}  ·  第 {1} 页", "{0}  ·  Page {1}");

        public static LocalisableString SongSelect_ShellStatusWithPage(LocalisableString status, int page)
            => LocalisableString.Format(SONG_SELECT_SHELL_STATUS_PAGE, status, page);

        public static readonly BmsLocalisableString SONG_SELECT_SHELL_STATUS_PROGRESS =
            new BmsLocalisableString("{0}  ·  {1}", "{0}  ·  {1}");

        public static LocalisableString SongSelect_ShellStatusWithProgress(LocalisableString status, string progress)
            => LocalisableString.Format(SONG_SELECT_SHELL_STATUS_PROGRESS, status, progress);

        public static readonly BmsLocalisableString SONG_SELECT_ITEM_COUNT = new BmsLocalisableString("{0} 项", "{0} items");

        public static LocalisableString SongSelect_ItemCount(int count) => LocalisableString.Format(SONG_SELECT_ITEM_COUNT, count);

        public static readonly BmsLocalisableString SONG_SELECT_CHART_COUNT = new BmsLocalisableString("{0} 张谱面", "{0} charts");

        public static LocalisableString SongSelect_ChartCount(int count) => LocalisableString.Format(SONG_SELECT_CHART_COUNT, count);

        public static readonly LocalisableString SONG_SELECT_MISSING_CHART = new BmsLocalisableString("未导入", "Not imported");

        public static readonly BmsLocalisableString SONG_SELECT_LAMP_SCORE = new BmsLocalisableString("{0} {1}", "{0} {1}");

        public static LocalisableString SongSelect_LampScore(object mode, string lamp) => LocalisableString.Format(SONG_SELECT_LAMP_SCORE, mode, lamp);

        public static readonly BmsLocalisableString SONG_SELECT_LAMP_SCORE_EX = new BmsLocalisableString("{0} {1} EX {2}", "{0} {1} EX {2}");

        public static LocalisableString SongSelect_LampScoreEx(object mode, string lamp, int exScore)
            => LocalisableString.Format(SONG_SELECT_LAMP_SCORE_EX, mode, lamp, exScore);

        public static readonly LocalisableString SONG_SELECT_SOURCE_TABLES_ROOT = new BmsLocalisableString("难度表", "Tables");
        public static readonly LocalisableString SONG_SELECT_SOURCE_TABLE = new BmsLocalisableString("难度表", "Table");
        public static readonly LocalisableString SONG_SELECT_SOURCE_TABLE_LEVEL = new BmsLocalisableString("表等级", "Table level");
        public static readonly LocalisableString SONG_SELECT_SOURCE_FOLDER_ROOT = new BmsLocalisableString("文件夹", "Folders");
        public static readonly LocalisableString SONG_SELECT_SOURCE_FOLDER = new BmsLocalisableString("文件夹", "Folder");
        public static readonly LocalisableString SONG_SELECT_SOURCE_FILTER_ROOT = new BmsLocalisableString("筛选", "Filters");
        public static readonly LocalisableString SONG_SELECT_SOURCE_FILTER = new BmsLocalisableString("筛选", "Filter");
        public static readonly LocalisableString SONG_SELECT_SOURCE_SEARCH = new BmsLocalisableString("搜索", "Search");
        public static readonly LocalisableString SONG_SELECT_SOURCE_BACKBEAT = new BmsLocalisableString("Backbeat", "Backbeat");

        public static readonly LocalisableString SONG_SELECT_HUD_TITLE = new BmsLocalisableString("标题", "Title");
        public static readonly LocalisableString SONG_SELECT_HUD_SONG_LIST = new BmsLocalisableString("曲目列表", "Song list");
        public static readonly LocalisableString SONG_SELECT_HUD_FILTER = new BmsLocalisableString("筛选", "Filter");
        public static readonly LocalisableString SONG_SELECT_HUD_GRADE_LAMP = new BmsLocalisableString("段位 / 通关灯", "Grade / Lamp");
        public static readonly LocalisableString SONG_SELECT_HUD_SCORE_DATA = new BmsLocalisableString("成绩数据", "Score data");
        public static readonly LocalisableString SONG_SELECT_HUD_LEADERBOARD = new BmsLocalisableString("排行榜", "Leaderboard");
        public static readonly LocalisableString SONG_SELECT_HUD_SKILL_AXIS = new BmsLocalisableString("技能轴", "Skill axis");
        public static readonly LocalisableString SONG_SELECT_HUD_BOTTOM_BAR = new BmsLocalisableString("底部栏", "Bottom bar");

        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_TITLE = new BmsLocalisableString("多维筛选", "Multi-dimensional filter");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_RESET = new BmsLocalisableString("重置", "Reset");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_CLOSE = new BmsLocalisableString("关闭", "Close");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_SAVE_PRESET = new BmsLocalisableString("保存预设", "Save preset");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_PRESET_NAME = new BmsLocalisableString("预设名称…", "Preset name...");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_MIN_SR = new BmsLocalisableString("最低 SR", "Min SR");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_MAX_SR = new BmsLocalisableString("最高 SR", "Max SR");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_MIN_BPM = new BmsLocalisableString("最低 BPM", "Min BPM");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_MAX_BPM = new BmsLocalisableString("最高 BPM", "Max BPM");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_MIN_NOTES = new BmsLocalisableString("最低音符数", "Min notes");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_MAX_NOTES = new BmsLocalisableString("最高音符数", "Max notes");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_STAR = new BmsLocalisableString("星级", "Star");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_BPM = new BmsLocalisableString("BPM", "BPM");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_NOTES = new BmsLocalisableString("音符", "Notes");
        public static readonly LocalisableString SONG_SELECT_FILTER_OVERLAY_ANY = new BmsLocalisableString("不限", "Any");
        public static readonly BmsLocalisableString SONG_SELECT_FILTER_OVERLAY_OWN = new BmsLocalisableString("拥有: {0}", "OWN: {0}");
        public static readonly BmsLocalisableString SONG_SELECT_FILTER_OVERLAY_LAMP = new BmsLocalisableString("通关灯: {0}", "LAMP: {0}");
        public static readonly BmsLocalisableString SONG_SELECT_FILTER_OVERLAY_KEY = new BmsLocalisableString("键位: {0}", "KEY: {0}");
        public static readonly BmsLocalisableString SONG_SELECT_FILTER_OVERLAY_SORT = new BmsLocalisableString("排序: {0}", "SORT: {0}");
        public static readonly BmsLocalisableString SONG_SELECT_FILTER_OVERLAY_GROUP = new BmsLocalisableString("分组: {0}", "GROUP: {0}");

        public static LocalisableString SongSelect_FilterOverlayOwn(LocalisableString value) => LocalisableString.Format(SONG_SELECT_FILTER_OVERLAY_OWN, value);

        public static LocalisableString SongSelect_FilterOverlayLamp(LocalisableString value) => LocalisableString.Format(SONG_SELECT_FILTER_OVERLAY_LAMP, value);

        public static LocalisableString SongSelect_FilterOverlayKey(LocalisableString value) => LocalisableString.Format(SONG_SELECT_FILTER_OVERLAY_KEY, value);

        public static LocalisableString SongSelect_FilterOverlaySort(LocalisableString value) => LocalisableString.Format(SONG_SELECT_FILTER_OVERLAY_SORT, value);

        public static LocalisableString SongSelect_FilterOverlayGroup(LocalisableString value) => LocalisableString.Format(SONG_SELECT_FILTER_OVERLAY_GROUP, value);

        public static readonly LocalisableString SONG_SELECT_FILTER_LEVEL_RANGE = new BmsLocalisableString("难度范围", "Difficulty range");
        public static readonly LocalisableString SONG_SELECT_FILTER_BPM_RANGE = new BmsLocalisableString("BPM 范围", "BPM range");
        public static readonly LocalisableString SONG_SELECT_FILTER_NPS_RANGE = new BmsLocalisableString("NPS 范围", "NPS range");
        public static readonly LocalisableString SONG_SELECT_FILTER_PEAK_NPS_RANGE = new BmsLocalisableString("峰值 NPS 范围", "Peak NPS range");
        public static readonly LocalisableString SONG_SELECT_FILTER_LEVEL_RANGE_TOOLTIP = new BmsLocalisableString("启用后按谱面等级筛选", "When enabled, filter charts by play level");

        public static readonly LocalisableString SONG_SELECT_FILTER_BPM_RANGE_TOOLTIP = new BmsLocalisableString("启用后按 BPM 筛选", "When enabled, filter charts by BPM");

        public static readonly LocalisableString SONG_SELECT_FILTER_NPS_RANGE_TOOLTIP = new BmsLocalisableString("启用后按平均 NPS 筛选", "When enabled, filter charts by average NPS");

        public static readonly LocalisableString SONG_SELECT_FILTER_PEAK_NPS_RANGE_TOOLTIP = new BmsLocalisableString("启用后按峰值 NPS 筛选", "When enabled, filter charts by peak NPS");

        public static readonly LocalisableString SONG_SELECT_FILTER_RANGE_MIN_TOOLTIP = new BmsLocalisableString("范围下限", "Lower bound of the range");

        public static readonly LocalisableString SONG_SELECT_FILTER_RANGE_MAX_TOOLTIP = new BmsLocalisableString("范围上限", "Upper bound of the range");

        public static readonly LocalisableString SONG_SELECT_FILTER_RANGE_INCREMENT_TOOLTIP = new BmsLocalisableString("增大数值", "Increase the value");

        public static readonly LocalisableString SONG_SELECT_FILTER_RANGE_DECREMENT_TOOLTIP = new BmsLocalisableString("减小数值", "Decrease the value");

        public static readonly LocalisableString SONG_SELECT_FILTER_LEVEL_UNIT = new BmsLocalisableString("LV", "LV");
        public static readonly LocalisableString SONG_SELECT_FILTER_BPM_UNIT = new BmsLocalisableString("BPM", "BPM");
        public static readonly LocalisableString SONG_SELECT_FILTER_NPS_UNIT = new BmsLocalisableString("/s", "/s");

        public static readonly LocalisableString SONG_SELECT_SORT_DIRECTION_TOOLTIP =
            new BmsLocalisableString("切换正序或倒序", "Toggle ascending or descending order");

        public static readonly LocalisableString SONG_SELECT_TABLE_BUTTON = new BmsLocalisableString("难度表", "Difficulty Table");
        public static readonly LocalisableString SONG_SELECT_FILTER_BUTTON = new BmsLocalisableString("筛选", "Filter");

        public static readonly LocalisableString SONG_SELECT_HUD_SLOT_1 = new BmsLocalisableString("快捷按钮 1", "Quick button 1");
        public static readonly LocalisableString SONG_SELECT_HUD_SLOT_2 = new BmsLocalisableString("快捷按钮 2", "Quick button 2");
        public static readonly LocalisableString SONG_SELECT_HUD_SLOT_3 = new BmsLocalisableString("快捷按钮 3", "Quick button 3");
        public static readonly LocalisableString SONG_SELECT_HUD_SLOT_4 = new BmsLocalisableString("快捷按钮 4", "Quick button 4");
        public static readonly LocalisableString SONG_SELECT_HUD_SLOT_5 = new BmsLocalisableString("快捷按钮 5", "Quick button 5");

        public static readonly LocalisableString SONG_SELECT_HUD_SLOT_TOOLTIP =
            new BmsLocalisableString("选择该快捷按钮对应的排序与分组方式", "Choose the sort and group option bound to this quick button");

        public static readonly LocalisableString BMS_SELECT_TITLE = new BmsLocalisableString("BMS 选曲", "BMS SELECT");

        public static readonly LocalisableString BMS_SELECT_SEARCH_PLACEHOLDER = new BmsLocalisableString("搜索曲目 (Enter)", "Search charts (Enter)");

        public static readonly LocalisableString BMS_SELECT_ROOT_LABEL = new BmsLocalisableString("全部来源", "ALL SOURCES");

        public static readonly LocalisableString BMS_SELECT_LIBRARY = new BmsLocalisableString("曲库", "LIBRARY");

        public static readonly LocalisableString BMS_SELECT_CHARTS = new BmsLocalisableString("谱面", "CHARTS");

        public static readonly LocalisableString BMS_SELECT_DIFFICULTIES = new BmsLocalisableString("难度", "DIFFICULTIES");

        public static readonly LocalisableString BMS_SELECT_KEY_HINTS = new BmsLocalisableString(
            "↑↓ 移动 | Enter 进入/开始 | Esc/← 返回 | 1=KEY 2=排序 8=同文件夹",
            "↑↓ Move | Enter open/play | Esc/← Back | 1=KEY 2=Sort | 8=Same folder");

        public static readonly LocalisableString BMS_SELECT_SELECTION_DETAIL = new BmsLocalisableString("谱面信息", "CHART INFO");

        public static readonly LocalisableString BMS_SELECT_PLACEHOLDER_DASH = new BmsLocalisableString("—", "—");

        public static readonly LocalisableString BMS_SELECT_CHART_FOR_ANALYTICS = new BmsLocalisableString("选择谱面以查看灯位与分析", "Select a chart to view lamp and analytics");

        public static readonly LocalisableString BMS_SELECT_EMPTY_LIST = new BmsLocalisableString("这里还没有谱面", "No charts here yet");

        public static readonly LocalisableString BMS_SELECT_DIRECTORY_ENTER_HINT = new BmsLocalisableString("目录 — 按 Enter 进入", "Folder — press Enter to open");

        public static readonly LocalisableString BMS_SELECT_DIFFICULTY_LIST_HEADER = new BmsLocalisableString("同曲难度", "SAME SONG");

        public static readonly LocalisableString BMS_SELECT_ANALYTICS_NONE = new BmsLocalisableString("尚无分析数据", "No analytics yet");

        // #417 step 7: bottom control bar.
        public static readonly LocalisableString BMS_SELECT_BAR_SELECT = new BmsLocalisableString("选择", "Select");

        public static readonly LocalisableString BMS_SELECT_BAR_SORT = new BmsLocalisableString("排序", "Sort");

        public static readonly LocalisableString BMS_SELECT_BAR_CONFIRM = new BmsLocalisableString("确认", "Confirm");

        public static readonly LocalisableString BMS_SELECT_BAR_GAME_OPTIONS = new BmsLocalisableString("游戏选项", "Change Game Options");

        public static readonly LocalisableString BMS_SELECT_BAR_KEY_MODE = new BmsLocalisableString("键数", "Key Mode");

        public static readonly LocalisableString BMS_SELECT_BAR_CHANGE_DIFFICULTY = new BmsLocalisableString("切换难度", "Change Difficulty");

        // #417 step 3: score leaderboard.
        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_LOCAL = new BmsLocalisableString("本地", "Local");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_ONLINE = new BmsLocalisableString("在线", "Online");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_MOD_SCORES = new BmsLocalisableString("显示mod成绩", "Mod Scores");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_SELECT_CHART = new BmsLocalisableString("选择谱面", "Select a chart");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_NO_SCORES = new BmsLocalisableString("暂无成绩", "No scores yet");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_LOADING = new BmsLocalisableString("正在读取成绩", "Loading scores");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_NOT_LOGGED_IN = new BmsLocalisableString("请登录后查看在线排行榜", "Sign in to view online leaderboards");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_ONLINE_UNAVAILABLE = new BmsLocalisableString("该谱面没有在线排行榜", "No online leaderboard for this chart");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_RULESET_UNAVAILABLE =
            new BmsLocalisableString("该规则集没有在线排行榜", "Online leaderboards are not available for this ruleset");

        public static readonly LocalisableString BMS_SELECT_LEADERBOARD_FETCH_FAILED = new BmsLocalisableString("无法获取成绩", "Couldn't fetch scores");

        public static readonly LocalisableString BMS_SELECT_SAME_FOLDER_FILTER_TITLE = new BmsLocalisableString("同文件夹", "SAME FOLDER");

        public static string BmsSelect_DetailArtist(string artist) => bms_select_detail_artist_template.Format(artist);

        public static string BmsSelect_DetailLevel(int level, int keyCount, string fileName) => bms_select_detail_level_template.Format(level, keyCount, fileName);

        public static string BmsSelect_DetailBpm(double bpm, int notes) => bms_select_detail_bpm_template.Format(bpm, notes);

        public static string BmsSelect_DetailPath(string path) => bms_select_detail_path_template.Format(path);

        public static string BmsSelect_DetailAnalytics(double pp, double sunnySR, double avgKps, double maxKps, double star) =>
            bms_select_detail_analytics_template.Format(pp, sunnySR, avgKps, maxKps, star);

        public static string BmsSelect_RowAnalyticsSuffix(double pp, double sunnySR, double avgKps) => bms_select_row_analytics_suffix_template.Format(pp, sunnySR, avgKps);

        private static readonly BmsLocalisableString bms_select_detail_artist_template = new BmsLocalisableString("艺术家: {0}", "Artist: {0}");

        private static readonly BmsLocalisableString bms_select_detail_level_template =
            new BmsLocalisableString("等级: Lv.{0} | {1}K | {2}", "Level: Lv.{0} | {1}K | {2}");

        private static readonly BmsLocalisableString bms_select_detail_bpm_template = new BmsLocalisableString("BPM: {0:0.#} | 音符: {1}",
            "BPM: {0:0.#} | Notes: {1}");

        private static readonly BmsLocalisableString bms_select_detail_path_template = new BmsLocalisableString("路径: {0}", "Path: {0}");

        private static readonly BmsLocalisableString bms_select_detail_analytics_template =
            new BmsLocalisableString("PP {0:0.#} | sunnySR {1:0.##} | KPS {2:0.#}/{3:0.#} | ★ {4:0.##}", "PP {0:0.#} | sunnySR {1:0.##} | KPS {2:0.#}/{3:0.#} | ★ {4:0.##}");

        private static readonly BmsLocalisableString bms_select_row_analytics_suffix_template =
            new BmsLocalisableString("PP{0:0.#} SR{1:0.##} KPS{2:0.#}", "PP{0:0.#} SR{1:0.##} KPS{2:0.#}");

        #endregion

        #region Analytics

        public static readonly LocalisableString ANALYTICS_LIBRARY_EMPTY = new BmsLocalisableString("BMS 曲库为空，请先扫描曲库", "BMS library is empty. Scan the library first.");

        public static readonly LocalisableString ANALYTICS_BUILDING = new BmsLocalisableString("正在构建 BMS 分析库...", "Building BMS analytics database...");

        public static readonly LocalisableString ANALYTICS_BUILD_COMPLETE = new BmsLocalisableString("BMS 分析库构建完成", "BMS analytics database build complete");

        public static readonly LocalisableString ANALYTICS_CANCELLED = new BmsLocalisableString("BMS 分析已取消", "BMS analytics cancelled");

        public static readonly LocalisableString ANALYTICS_PREPARING = new BmsLocalisableString("准备分析…", "Preparing analytics…");

        public static readonly LocalisableString ANALYTICS_COMPLETE = new BmsLocalisableString("分析完成", "Analytics complete");

        public static readonly LocalisableString ANALYTICS_CANCELLED_SHORT = new BmsLocalisableString("分析已取消", "Analytics cancelled");

        public static string Analytics_BuildFailed(string message) => analytics_build_failed_template.Format(message);

        public static string Analytics_ChartStarted(int index, int total, string title) => analytics_chart_started_template.Format(index, total, title);

        public static string Analytics_ChartFinished(int index, int total, string title) => analytics_chart_finished_template.Format(index, total, title);

        public static string Analytics_ChartParsing(int index, int total, string title) => analytics_chart_parsing_template.Format(index, total, title);

        private static readonly BmsLocalisableString analytics_build_failed_template =
            new BmsLocalisableString("分析库构建失败：{0}", "Analytics build failed: {0}");

        private static readonly BmsLocalisableString analytics_chart_started_template =
            new BmsLocalisableString("[{0}/{1}] 开始: {2}", "[{0}/{1}] Started: {2}");

        private static readonly BmsLocalisableString analytics_chart_finished_template =
            new BmsLocalisableString("[{0}/{1}] 完成: {2}", "[{0}/{1}] Done: {2}");

        private static readonly BmsLocalisableString analytics_chart_parsing_template =
            new BmsLocalisableString("[{0}/{1}] 解析中: {2}", "[{0}/{1}] Parsing: {2}");

        #endregion

        #region Library scan / import

        public static readonly LocalisableString SCAN_SCANNING_FOLDERS = new BmsLocalisableString("正在扫描文件夹...", "Scanning folders...");

        public static readonly LocalisableString SCAN_CLEARING_LIBRARY = new BmsLocalisableString("正在清空 BMS 曲库...", "Clearing BMS library...");

        public static readonly LocalisableString SCAN_NO_VALID_PATHS = new BmsLocalisableString("错误: 没有可用的路径", "Error: no valid paths");

        public static readonly LocalisableString SCAN_NO_BMS_FILES = new BmsLocalisableString("未找到 BMS 文件", "No BMS files found");

        public static string Scan_FoundFiles(int count) => scan_found_files_template.Format(count);

        public static string Scan_ParsingFolders(int done, int total) => scan_parsing_folders_template.Format(done, total);

        public static string Scan_Complete(int songs, int charts) => scan_complete_template.Format(songs, charts);

        public static readonly LocalisableString SCAN_CANCELLED = new BmsLocalisableString("扫描已取消", "Scan cancelled");

        public static string Scan_Error(string message) => scan_error_template.Format(message);

        public static string Scan_LoadedFromIndex(int songs, int charts) => scan_loaded_from_index_template.Format(songs, charts);

        public static readonly LocalisableString IMPORT_INDEXING = new BmsLocalisableString("正在索引 BMS 曲库...", "Indexing BMS library...");

        public static readonly LocalisableString IMPORT_WRITING_CATALOG = new BmsLocalisableString("正在写入 osu 曲库...", "Writing osu library catalog...");

        public static string Import_Complete(int songs, int charts) => import_complete_template.Format(songs, charts);

        private static readonly BmsLocalisableString scan_found_files_template = new BmsLocalisableString("找到 {0} 个 BMS 文件，正在解析...",
            "Found {0} BMS file(s), parsing...");

        private static readonly BmsLocalisableString scan_parsing_folders_template =
            new BmsLocalisableString("正在解析... {0}/{1} 文件夹", "Parsing... {0}/{1} folders");

        private static readonly BmsLocalisableString scan_complete_template = new BmsLocalisableString("扫描完成: {0} 首歌曲, {1} 张谱面",
            "Scan complete: {0} songs, {1} charts");

        private static readonly BmsLocalisableString scan_error_template = new BmsLocalisableString("扫描错误: {0}", "Scan error: {0}");

        private static readonly BmsLocalisableString scan_loaded_from_index_template =
            new BmsLocalisableString("已加载 {0} 首歌曲, {1} 张谱面", "Loaded {0} songs, {1} charts");

        private static readonly BmsLocalisableString import_complete_template = new BmsLocalisableString("完成: {0} 首歌曲, {1} 张谱面",
            "Done: {0} songs, {1} charts");

        #endregion

        #region Player loader

        public static readonly LocalisableString LOADER_LOADING = new BmsLocalisableString("加载中...", "Loading...");

        public static readonly LocalisableString LOADER_PARSING_BMS_FILE = new BmsLocalisableString("正在解析 BMS 文件...", "Parsing BMS file...");

        public static readonly LocalisableString LOADER_PARSING_BEATMAP = new BmsLocalisableString("正在解析谱面...", "Parsing beatmap...");

        public static readonly LocalisableString LOADER_LOAD_FAILED = new BmsLocalisableString("错误: 谱面加载失败或没有音符", "Error: failed to load beatmap or chart has no notes");

        public static string Loader_LoadComplete(int noteCount) => loader_load_complete_template.Format(noteCount);

        public static string Loader_LoadError(string message) => loader_load_error_template.Format(message);

        public static string Loader_LaunchFailed(string message) => loader_launch_failed_template.Format(message);

        private static readonly BmsLocalisableString
            loader_load_complete_template = new BmsLocalisableString("加载完成! {0} 个音符", "Load complete! {0} notes");

        private static readonly BmsLocalisableString loader_load_error_template = new BmsLocalisableString("加载失败: {0}", "Load failed: {0}");

        private static readonly BmsLocalisableString loader_launch_failed_template =
            new BmsLocalisableString("启动游戏失败: {0}", "Failed to start gameplay: {0}");

        #endregion
    }
}
