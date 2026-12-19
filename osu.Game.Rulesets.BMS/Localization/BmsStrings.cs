// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.Rulesets.BMS.Localization
{
    public static class BmsStrings
    {
        #region Settings

        public static readonly LocalisableString SETTINGS_OPEN_BACKBEAT = new BmsLocalizationManager.BmsLocalisableString("打开 Backbeat 曲库（测试）", "Open Backbeat library (test)");
        public static readonly LocalisableString BACKBEAT_TITLE = new BmsLocalizationManager.BmsLocalisableString("Backbeat BMS 曲库", "Backbeat BMS library");
        public static readonly LocalisableString BACKBEAT_PREVIOUS = new BmsLocalizationManager.BmsLocalisableString("上一页", "Previous page");
        public static readonly LocalisableString BACKBEAT_NEXT = new BmsLocalizationManager.BmsLocalisableString("下一页", "Next page");
        public static readonly LocalisableString BACKBEAT_SDK_COMMIT = new BmsLocalizationManager.BmsLocalisableString("SDK", "SDK");
        public static readonly LocalisableString BACKBEAT_RESULT_COUNT = new BmsLocalizationManager.BmsLocalisableString("本页谱面", "Charts on page");
        public static readonly LocalisableString BACKBEAT_OFFSET = new BmsLocalizationManager.BmsLocalisableString("偏移", "Offset");

        public static readonly LocalisableString SETTINGS_OPEN_RAJA_SONG_SELECT =
            new BmsLocalizationManager.BmsLocalisableString("BMS 选歌（本地曲库 + Backbeat）", "BMS song select (local library + Backbeat)");

        public static readonly LocalisableString SETTINGS_OPEN_TABLES_FOLDER =
            new BmsLocalizationManager.BmsLocalisableString("打开难度表目录 (EzBMS/tables)", "Open difficulty tables folder (EzBMS/tables)");

        public static readonly LocalisableString SETTINGS_SYNC_BUILTIN_TABLES =
            new BmsLocalizationManager.BmsLocalisableString("同步内置难度表", "Sync built-in difficulty tables");

        public static readonly LocalisableString SETTINGS_TABLES_HINT = new BmsLocalizationManager.BmsLocalisableString(
            "难度表与收藏夹独立：可用「同步内置难度表」拉取常见表，或将 .bmt/.json 放入 EzBMS/tables，或在专用选歌页粘贴表 URL。刷新曲库后写入真实 MD5/SHA256 供匹配。未导入谱若有下载链接，可在选歌页打开下载页（不托管谱面本体）。",
            "Difficulty tables are independent of favorites. Sync the built-in catalog, drop .bmt/.json into EzBMS/tables, or paste a table URL in song select. Refresh library so content hashes match. Missing charts with a download URL can open the publisher page (charts are not redistributed).");

        public static readonly LocalisableString SETTINGS_BUILD_ANALYTICS_DATABASE = new BmsLocalizationManager.BmsLocalisableString("构建 BMS 分析库", "Build BMS analytics database");

        public static readonly LocalisableString SETTINGS_OPEN_PATH_WIZARD = new BmsLocalizationManager.BmsLocalisableString("打开 BMS 曲库设置向导", "Open BMS library setup wizard");

        public static readonly LocalisableString SETTINGS_AUTO_PRELOAD_KEYSOUNDS = new BmsLocalizationManager.BmsLocalisableString("自动预加载 Key-sound", "Auto-preload key sounds");
        public static readonly LocalisableString SETTINGS_BACKBEAT_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("启动 Backbeat 曲库", "Start Backbeat library");

        public static readonly LocalisableString SETTINGS_BACKBEAT_LIBRARY_HINT = new BmsLocalizationManager.BmsLocalisableString(
            "启用后，BMS 选歌里的「Backbeat」来源可浏览已安装的 Backbeat BMS 谱面。只读取 Backbeat 曲库，不复制谱面和素材；关闭时隐藏该来源并移除已同步的曲目。",
            "When enabled, the Backbeat source in BMS song select lists installed Backbeat BMS charts. Backbeat is read-only; charts and assets are not copied. Disabling hides the source and removes the synced charts.");

        public static readonly LocalisableString SETTINGS_REFRESH_BACKBEAT = new BmsLocalizationManager.BmsLocalisableString("刷新 Backbeat 曲库", "Refresh Backbeat library");
        public static readonly LocalisableString SETTINGS_BACKBEAT_SYNCING = new BmsLocalizationManager.BmsLocalisableString("正在同步 Backbeat 曲库...", "Syncing Backbeat library...");
        public static readonly LocalisableString SETTINGS_BACKBEAT_SYNC_COMPLETE = new BmsLocalizationManager.BmsLocalisableString("Backbeat 曲库同步完成", "Backbeat library sync complete");
        public static readonly LocalisableString SETTINGS_BACKBEAT_ENABLE_FIRST = new BmsLocalizationManager.BmsLocalisableString("请先启动 Backbeat 曲库", "Start the Backbeat library before refreshing");
        public static readonly LocalisableString SETTINGS_BACKBEAT_DIRECTORY = new BmsLocalizationManager.BmsLocalisableString("Backbeat 曲库：", "Backbeat library:");
        public static readonly LocalisableString SETTINGS_BACKBEAT_DIRECTORY_NOT_FOUND = new BmsLocalizationManager.BmsLocalisableString("未发现可用数据库", "No database found");

        public static readonly LocalisableString SETTINGS_BACKBEAT_DATABASE_INVALID =
            new BmsLocalizationManager.BmsLocalisableString("所选文件不是有效的 backbeat.db", "The selected file is not a valid backbeat.db");

        public static readonly LocalisableString SETTINGS_BACKBEAT_FILE_SELECTOR_UNAVAILABLE =
            new BmsLocalizationManager.BmsLocalisableString("当前环境无法打开文件选择器", "The file selector is unavailable on this system");

        public static string Settings_BackbeatSynced(int count) => backbeat_synced_template.Format(count);

        public static string Settings_BackbeatSyncFailed(string message) => backbeat_sync_failed_template.Format(message);

        public static string Settings_BackbeatDisabled() => backbeat_disabled_template.Format();

        private static readonly BmsLocalizationManager.BmsLocalisableString backbeat_synced_template =
            new BmsLocalizationManager.BmsLocalisableString("Backbeat 曲库：{0} 张谱面已同步", "Backbeat library: {0} charts synced");

        private static readonly BmsLocalizationManager.BmsLocalisableString backbeat_sync_failed_template =
            new BmsLocalizationManager.BmsLocalisableString("Backbeat 同步失败：{0}", "Backbeat sync failed: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString backbeat_disabled_template =
            new BmsLocalizationManager.BmsLocalisableString("Backbeat 曲库已关闭", "Backbeat library disabled");

        public static readonly LocalisableString SETTINGS_KEY_SOUND_VOLUME = new BmsLocalizationManager.BmsLocalisableString("Key-sound 音量", "Key sound volume");

        public static readonly LocalisableString SETTINGS_DP_STAGE_SPACING = new BmsLocalizationManager.BmsLocalisableString("DP-Stage 间距", "DP stage spacing");

        public static readonly LocalisableString SETTINGS_DP_STAGE_SPACING_HINT =
            new BmsLocalizationManager.BmsLocalisableString("DP模式(10k+)，控制左右面板之间的间距。", "DP mode (10k+): spacing between left and right stages.");

        public static readonly LocalisableString SETTINGS_GAMEPLAY_ROUTE = new BmsLocalizationManager.BmsLocalisableString("Gameplay 路由", "Gameplay route");

        public static readonly LocalisableString SETTINGS_GAMEPLAY_ROUTE_HINT = new BmsLocalizationManager.BmsLocalisableString(
            "ManiaCompatibility：复用 Mania 渲染与判定（推荐）。BmsNative：使用 BMS 原生流水线（实验性）。",
            "ManiaCompatibility: reuse Mania rendering and judgement (recommended). BmsNative: experimental native BMS pipeline.");

        public static readonly LocalisableString SETTINGS_MANIA_SCROLL_NOTE = new BmsLocalizationManager.BmsLocalisableString("BMS 复用 mania 设置及快捷键（含 LAlt 加速步进）。",
            "BMS reuses mania scroll settings and shortcuts (including LAlt fast step).");

        public static readonly LocalisableString SETTINGS_SCANNING_NOTE = new BmsLocalizationManager.BmsLocalisableString("正在扫描...", "Scanning...");

        public static readonly LocalisableString SETTINGS_CANNOT_OPEN_SONG_SELECT =
            new BmsLocalizationManager.BmsLocalisableString("无法打开 BMS 选歌界面（未找到屏幕导航器）。", "Cannot open BMS song select (screen runner not found).");

        public static readonly LocalisableString SETTINGS_CANNOT_OPEN_WIZARD = new BmsLocalizationManager.BmsLocalisableString("无法打开向导（未找到屏幕导航器）。", "Cannot open wizard (screen runner not found).");

        public static readonly LocalisableString SETTINGS_ADD_VALID_PATH_FIRST =
            new BmsLocalizationManager.BmsLocalisableString("请先在向导中添加至少一个有效的 BMS 文件夹路径", "Add at least one valid BMS folder path in the wizard first.");

        public static readonly LocalisableString SETTINGS_SCANNING_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("正在扫描 BMS 歌曲库...", "Scanning BMS library...");

        public static readonly LocalisableString SETTINGS_CLEARING_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("正在清空 BMS 歌曲库...", "Clearing BMS library...");

        public static readonly LocalisableString SETTINGS_SCAN_COMPLETE = new BmsLocalizationManager.BmsLocalisableString("BMS 歌曲库扫描完成!", "BMS library scan complete!");

        public static readonly LocalisableString SETTINGS_LIBRARY_CLEARED = new BmsLocalizationManager.BmsLocalisableString("BMS 歌曲库已清空", "BMS library cleared");

        public static readonly LocalisableString SETTINGS_DEFAULT_COLLECTION_NAME = new BmsLocalizationManager.BmsLocalisableString("BMS Collection", "BMS Collection");

        public static string Settings_CachedStatus(int songs, int charts) => settings_cached_status_template.Format(songs, charts);

        public static string Settings_ScanCompleteStatus(int songs, int charts) => settings_scan_complete_status_template.Format(songs, charts);

        public static string Settings_ScanFailedStatus(string message) => settings_scan_failed_status_template.Format(message);

        public static string Settings_CollectionsSynced(int pathCount, int chartCount) => settings_collections_synced_template.Format(pathCount, chartCount);

        private static readonly BmsLocalizationManager.BmsLocalisableString settings_cached_status_template =
            new BmsLocalizationManager.BmsLocalisableString("已缓存 {0} 首歌曲, {1} 张谱面", "Cached {0} songs, {1} charts");

        private static readonly BmsLocalizationManager.BmsLocalisableString settings_scan_complete_status_template =
            new BmsLocalizationManager.BmsLocalisableString("扫描完成! {0} 首歌曲, {1} 张谱面", "Scan complete: {0} songs, {1} charts");

        private static readonly BmsLocalizationManager.BmsLocalisableString settings_scan_failed_status_template = new BmsLocalizationManager.BmsLocalisableString("扫描失败: {0}", "Scan failed: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString settings_collections_synced_template = new BmsLocalizationManager.BmsLocalisableString("已同步 {0} 个路径收藏夹，共 {1} 张谱面",
            "Synced collections for {0} path(s), {1} chart(s).");

        #endregion

        #region Path wizard

        public static readonly LocalisableString PATH_WIZARD_TITLE = new BmsLocalizationManager.BmsLocalisableString("BMS 曲库设置向导", "BMS library path wizard");

        public static readonly LocalisableString PATH_WIZARD_TOOLTIP = new BmsLocalizationManager.BmsLocalisableString("BMS 曲库路径设置向导 - 用于配置 BMS 文件的扫描目录", "Configure folders scanned for BMS charts.");

        public static readonly LocalisableString PATH_WIZARD_INTRO = new BmsLocalizationManager.BmsLocalisableString(
            "先添加任意数量的文件夹路径。应用会立即保存并重建扫描；清空全部路径后再应用可清空曲库。确定只关闭当前向导。",
            "Add folder paths, then Apply to save and rescan. Apply with an empty list clears the library. OK only closes this wizard.");

        public static readonly LocalisableString PATH_WIZARD_INTRO_TOOLTIP = new BmsLocalizationManager.BmsLocalisableString(
            "在此处选择包含 BMS 文件的文件夹，然后点击'添加当前路径'按钮将其添加到曲库列表中。您可以添加多个文件夹，每个文件夹都会被扫描以查找 BMS 文件。",
            "Pick folders containing BMS files, then click Add current path. Multiple folders are supported.");

        public static readonly LocalisableString PATH_WIZARD_ADD_CURRENT_PATH = new BmsLocalizationManager.BmsLocalisableString("添加当前路径", "Add current path");

        public static readonly LocalisableString PATH_WIZARD_CLEAR_LIST = new BmsLocalizationManager.BmsLocalisableString("清空列表", "Clear list");

        public static readonly LocalisableString PATH_WIZARD_ADDED_PATHS_HEADER = new BmsLocalizationManager.BmsLocalisableString("已添加的路径", "Added paths");

        public static readonly LocalisableString PATH_WIZARD_CONFIRM = new BmsLocalizationManager.BmsLocalisableString("确定", "OK");

        public static readonly LocalisableString PATH_WIZARD_APPLY = new BmsLocalizationManager.BmsLocalisableString("应用", "Apply");

        public static readonly LocalisableString PATH_WIZARD_NO_PATHS_YET = new BmsLocalizationManager.BmsLocalisableString("暂未添加路径。", "No paths added yet.");

        public static readonly LocalisableString PATH_WIZARD_REMOVE = new BmsLocalizationManager.BmsLocalisableString("移除", "Remove");

        public static readonly LocalisableString PATH_WIZARD_REMOVE_DIALOG_HEADER = new BmsLocalizationManager.BmsLocalisableString("移除曲库路径", "Remove library path");

        public static string PathWizard_RemoveDialogBody(string path) => path_wizard_remove_dialog_body_template.Format(path);

        private static readonly BmsLocalizationManager.BmsLocalisableString path_wizard_remove_dialog_body_template =
            new BmsLocalizationManager.BmsLocalisableString("该操作将从列表移除以下路径：\n{0}", "This will remove the following path from the list:\n{0}");

        #endregion

        #region Song select (shared)

        public static readonly LocalisableString SONG_SELECT_REFRESH_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("刷新曲库", "Refresh library");

        public static readonly LocalisableString SONG_SELECT_BUILD_ANALYTICS_SHORT = new BmsLocalizationManager.BmsLocalisableString("构建分析库", "Build analytics");

        public static readonly LocalisableString SONG_SELECT_BACK = new BmsLocalizationManager.BmsLocalisableString("退出", "Exit");

        public static readonly LocalisableString SONG_SELECT_ADD_LIBRARY_PATH_FIRST =
            new BmsLocalizationManager.BmsLocalisableString("请先在 BMS 设置中添加曲库路径", "Add BMS library paths in Settings -> BMS first.");

        public static readonly LocalisableString SONG_SELECT_SCANNING_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("正在扫描 BMS 曲库...", "Scanning BMS library...");

        public static readonly LocalisableString SONG_SELECT_SELECT_CHART_FIRST = new BmsLocalizationManager.BmsLocalisableString("请先选择一个 BMS 谱面", "Select a BMS chart first.");

        public static readonly LocalisableString SONG_SELECT_SELECT_CHART_TO_PLAY = new BmsLocalizationManager.BmsLocalisableString("请选择一个 BMS 谱面", "Select a BMS chart.");

        public static readonly LocalisableString SONG_SELECT_EMPTY_INDEX = new BmsLocalizationManager.BmsLocalisableString(
            "BMS 曲库索引为空，请在设置中添加路径或点「刷新曲库」扫描",
            "BMS library index is empty. Add paths in settings or tap Refresh library.");

        public static readonly LocalisableString SONG_SELECT_SOURCE_FILE_NOT_FOUND =
            new BmsLocalizationManager.BmsLocalisableString("未能定位 BMS 源文件，请刷新曲库", "Could not locate BMS source file. Refresh library.");

        public static readonly LocalisableString SONG_SELECT_ADD_TABLE_URL =
            new BmsLocalizationManager.BmsLocalisableString("添加表 URL", "Add table URL");

        public static readonly LocalisableString SONG_SELECT_OPEN_TABLES_FOLDER =
            new BmsLocalizationManager.BmsLocalisableString("打开表目录", "Open tables folder");

        public static readonly LocalisableString SONG_SELECT_TABLE_URL_HINT = new BmsLocalizationManager.BmsLocalisableString(
            "在右上角搜索框粘贴难度表 URL（http…）后再点「添加表 URL」。也可把 .bmt/.json 直接放入 EzBMS/tables。",
            "Paste a difficulty table URL (http…) into the search box, then tap Add table URL. Or drop .bmt/.json into EzBMS/tables.");

        public static readonly LocalisableString SONG_SELECT_TABLE_IMPORTING =
            new BmsLocalizationManager.BmsLocalisableString("正在导入难度表…", "Importing difficulty table…");

        public static readonly LocalisableString SONG_SELECT_TABLE_IMPORT_FAILED =
            new BmsLocalizationManager.BmsLocalisableString("难度表导入失败，请检查 URL 或网络。", "Difficulty table import failed. Check the URL or network.");

        public static readonly LocalisableString SONG_SELECT_SYNC_BUILTIN_TABLES =
            new BmsLocalizationManager.BmsLocalisableString("同步内置表", "Sync built-in tables");

        public static readonly LocalisableString SONG_SELECT_OPEN_CHART_DOWNLOAD =
            new BmsLocalizationManager.BmsLocalisableString("打开下载", "Open download");

        public static readonly LocalisableString SONG_SELECT_EXIT_TOOLTIP =
            new BmsLocalizationManager.BmsLocalisableString("返回上一级；无处可返回时退出 BMS 选歌", "Go back; exit BMS song select when there is nowhere to return to");

        public static readonly LocalisableString SONG_SELECT_REFRESH_LIBRARY_TOOLTIP =
            new BmsLocalizationManager.BmsLocalisableString("重新扫描 BMS 曲库并同步元数据（含内容 hash）", "Rescan the BMS library and sync metadata, including content hashes");

        public static readonly LocalisableString SONG_SELECT_BUILD_ANALYTICS_TOOLTIP =
            new BmsLocalizationManager.BmsLocalisableString("为曲库生成 / 更新分析数据：星级、sunnySR、KPS 等", "Build or update analytics data for the library: stars, sunnySR, KPS, and more");

        public static readonly LocalisableString SONG_SELECT_SYNC_BUILTIN_TABLES_TOOLTIP =
            new BmsLocalizationManager.BmsLocalisableString("下载并同步内置难度表目录", "Download and sync the built-in difficulty table catalog");

        public static readonly LocalisableString SONG_SELECT_ADD_TABLE_URL_TOOLTIP =
            new BmsLocalizationManager.BmsLocalisableString("从右上角搜索框的 URL 导入难度表", "Import a difficulty table from the URL in the search box");

        public static readonly LocalisableString SONG_SELECT_OPEN_CHART_DOWNLOAD_TOOLTIP =
            new BmsLocalizationManager.BmsLocalisableString("打开选中未导入谱面的下载页", "Open the download page of the selected missing chart");

        public static readonly LocalisableString SONG_SELECT_OPEN_TABLES_FOLDER_TOOLTIP =
            new BmsLocalizationManager.BmsLocalisableString("打开 EzBMS/tables 目录", "Open the EzBMS/tables directory");

        public static readonly LocalisableString SONG_SELECT_TABLE_SYNCING =
            new BmsLocalizationManager.BmsLocalisableString("正在同步内置难度表…", "Syncing built-in difficulty tables…");

        public static readonly LocalisableString SONG_SELECT_NO_DOWNLOAD_URL =
            new BmsLocalizationManager.BmsLocalisableString("当前曲目没有可用的下载链接。", "No download URL is available for this chart.");

        public static string SongSelect_TableSyncComplete(int ok, int fail, int skip) =>
            song_select_table_sync_complete_template.Format(ok, fail, skip);

        public static string SongSelect_TableImported(string name) => song_select_table_imported_template.Format(name);

        public static string SongSelect_RefreshFailed(string message) => song_select_refresh_failed_template.Format(message);

        public static string SongSelect_LoadBeatmapFailed(string message) => song_select_load_beatmap_failed_template.Format(message);

        private static readonly BmsLocalizationManager.BmsLocalisableString song_select_table_imported_template =
            new BmsLocalizationManager.BmsLocalisableString("已导入难度表：{0}", "Imported difficulty table: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString song_select_table_sync_complete_template =
            new BmsLocalizationManager.BmsLocalisableString("内置表同步完成：成功 {0}，失败 {1}，跳过 {2}", "Built-in table sync done: {0} ok, {1} failed, {2} skipped");

        private static readonly BmsLocalizationManager.BmsLocalisableString song_select_refresh_failed_template = new BmsLocalizationManager.BmsLocalisableString("刷新失败：{0}", "Refresh failed: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString song_select_load_beatmap_failed_template =
            new BmsLocalizationManager.BmsLocalisableString("加载谱面失败：{0}", "Failed to load beatmap: {0}");

        #endregion

        #region Raja song select UI

        public static readonly LocalisableString RAJA_SEARCH_PLACEHOLDER = new BmsLocalizationManager.BmsLocalisableString("搜索标题、艺术家…", "Search title, artist…");

        public static readonly LocalisableString RAJA_BRAND_TITLE = new BmsLocalizationManager.BmsLocalisableString("BMS / RAJA", "BMS / RAJA");
        public static readonly LocalisableString RAJA_BRAND_SUBTITLE = new BmsLocalizationManager.BmsLocalisableString("选歌界面", "Song select");
        public static readonly LocalisableString RAJA_TOPBAR_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("曲库入口", "Library");
        public static readonly LocalisableString RAJA_SOURCE_SECTION = new BmsLocalizationManager.BmsLocalisableString("入口 SOURCES", "SOURCES");
        public static readonly LocalisableString RAJA_FILTER_KEYS = new BmsLocalizationManager.BmsLocalisableString("键数", "Keys");
        public static readonly LocalisableString RAJA_FILTER_SORT = new BmsLocalizationManager.BmsLocalisableString("排序", "Sort");
        public static readonly LocalisableString RAJA_FILTER_ANY = new BmsLocalizationManager.BmsLocalisableString("任意", "Any");
        public static readonly LocalisableString RAJA_LIST_SETTINGS = new BmsLocalizationManager.BmsLocalisableString("当前列表设置", "List settings");
        public static readonly LocalisableString RAJA_SETTING_KEY_FILTER = new BmsLocalizationManager.BmsLocalisableString("键数筛选", "Key filter");
        public static readonly LocalisableString RAJA_SETTING_SORT_MODE = new BmsLocalizationManager.BmsLocalisableString("排序方式", "Sort mode");
        public static readonly LocalisableString RAJA_SETTING_PAGE_SIZE = new BmsLocalizationManager.BmsLocalisableString("每页谱面", "Per page");
        public static readonly LocalisableString RAJA_RECENT_BROWSE = new BmsLocalizationManager.BmsLocalisableString("最近浏览", "Recent");
        public static readonly LocalisableString RAJA_CURRENT_FOCUS = new BmsLocalizationManager.BmsLocalisableString("当前焦点", "Focus");
        public static readonly LocalisableString RAJA_FOCUS_LIST = new BmsLocalizationManager.BmsLocalisableString("浏览列表", "Browse list");
        public static readonly LocalisableString RAJA_FOCUS_HINT = new BmsLocalizationManager.BmsLocalisableString("上下移动会即时更新右侧详情；Esc 逐层返回。", "Moving updates details; Esc goes back.");
        public static readonly LocalisableString RAJA_KEYS_BROWSE = new BmsLocalizationManager.BmsLocalisableString("浏览", "Browse");
        public static readonly LocalisableString RAJA_KEYS_OPEN = new BmsLocalizationManager.BmsLocalisableString("打开", "Open");
        public static readonly LocalisableString RAJA_KEYS_BACK = new BmsLocalizationManager.BmsLocalisableString("返回", "Back");
        public static readonly LocalisableString RAJA_KEYS_PLAY_OR_OPEN = new BmsLocalizationManager.BmsLocalisableString("游玩 / 打开", "Play / open");
        public static readonly LocalisableString RAJA_PAGE_LABEL = new BmsLocalizationManager.BmsLocalisableString("PAGE", "PAGE");
        public static readonly LocalisableString RAJA_PAGE_PREV = new BmsLocalizationManager.BmsLocalisableString("‹ 上一页", "‹ Prev");
        public static readonly LocalisableString RAJA_PAGE_NEXT = new BmsLocalizationManager.BmsLocalisableString("下一页 ›", "Next ›");
        public static readonly LocalisableString RAJA_STATS_NOTES = new BmsLocalizationManager.BmsLocalisableString("NOTES", "NOTES");
        public static readonly LocalisableString RAJA_STATS_LEVEL = new BmsLocalizationManager.BmsLocalisableString("LEVEL", "LEVEL");
        public static readonly LocalisableString RAJA_STATS_KEYS = new BmsLocalizationManager.BmsLocalisableString("KEYS", "KEYS");
        public static readonly LocalisableString RAJA_DIFFICULTY_SELECT = new BmsLocalizationManager.BmsLocalisableString("难度选择", "Difficulties");
        public static readonly LocalisableString RAJA_DOUBLE_CLICK_PLAY = new BmsLocalizationManager.BmsLocalisableString("双击游玩", "Double-click to play");
        public static readonly LocalisableString RAJA_RECORD_LAMP = new BmsLocalizationManager.BmsLocalisableString("LAMP", "LAMP");
        public static readonly LocalisableString RAJA_RECORD_BEST = new BmsLocalizationManager.BmsLocalisableString("BEST", "BEST");
        public static readonly LocalisableString RAJA_RECORD_SOURCE = new BmsLocalizationManager.BmsLocalisableString("SOURCE", "SOURCE");
        public static readonly LocalisableString RAJA_PLAY = new BmsLocalizationManager.BmsLocalisableString("开始游玩", "Play");
        public static readonly LocalisableString RAJA_OPEN_DIRECTORY = new BmsLocalizationManager.BmsLocalisableString("打开目录", "Open folder");
        public static readonly LocalisableString RAJA_PREVIEW = new BmsLocalizationManager.BmsLocalisableString("试听", "Preview");
        public static readonly LocalisableString RAJA_PREVIEWING = new BmsLocalizationManager.BmsLocalisableString("试听中", "Previewing");
        public static readonly LocalisableString RAJA_PREVIEW_PAUSED = new BmsLocalizationManager.BmsLocalisableString("试听已暂停", "Preview paused");
        public static readonly LocalisableString RAJA_DIRECTORY_NO_PREVIEW = new BmsLocalizationManager.BmsLocalisableString("目录不提供试听", "No preview for folders");
        public static readonly LocalisableString RAJA_CURRENT_ENTRY = new BmsLocalizationManager.BmsLocalisableString("当前入口", "Current entry");
        public static readonly LocalisableString RAJA_CURRENT_SELECTION = new BmsLocalizationManager.BmsLocalisableString("CURRENT SELECTION", "CURRENT SELECTION");
        public static readonly LocalisableString RAJA_NO_SELECTION = new BmsLocalizationManager.BmsLocalisableString("选择一个条目", "Select an item");
        public static readonly LocalisableString RAJA_NO_SELECTION_HINT = new BmsLocalizationManager.BmsLocalisableString("当前筛选没有结果。", "No items match the current filter.");
        public static readonly LocalisableString RAJA_NO_MATCH = new BmsLocalizationManager.BmsLocalisableString("没有匹配的条目", "No matching items");
        public static readonly LocalisableString RAJA_SORT_TITLE = new BmsLocalizationManager.BmsLocalisableString("标题", "Title");
        public static readonly LocalisableString RAJA_SORT_LEVEL = new BmsLocalizationManager.BmsLocalisableString("等级", "Level");
        public static readonly LocalisableString RAJA_SORT_ARTIST = new BmsLocalizationManager.BmsLocalisableString("艺术家", "Artist");
        public static readonly LocalisableString RAJA_SORT_FOLDER = new BmsLocalizationManager.BmsLocalisableString("文件夹", "Folder");
        public static string Raja_SelectedIndex(int index) => new BmsLocalizationManager.BmsLocalisableString($"已选中第 {index} 项", $"Selected item {index}").ToString();
        public static string Raja_ItemCount(int count) => new BmsLocalizationManager.BmsLocalisableString($"{count:N0} 个条目", $"{count:N0} items").ToString();
        public static string Raja_SubtitleCount(int count, int page) => new BmsLocalizationManager.BmsLocalisableString($"{count:N0} 个条目 · 第 {page} 页", $"{count:N0} items · page {page}").ToString();

        public static readonly LocalisableString RAJA_ROOT_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("曲库", "Library");
        public static readonly LocalisableString RAJA_ROOT_BACKBEAT = new BmsLocalizationManager.BmsLocalisableString("Backbeat 曲库", "Backbeat library");
        public static readonly LocalisableString RAJA_ROOT_TABLES = new BmsLocalizationManager.BmsLocalisableString("难度表集合", "Difficulty tables");
        public static readonly LocalisableString RAJA_ROOT_COLLECTIONS = new BmsLocalizationManager.BmsLocalisableString("收藏夹集合", "Collections");
        public static readonly LocalisableString RAJA_LIBRARY_PATHS_EMPTY = new BmsLocalizationManager.BmsLocalisableString("请先在设置中添加 BMS 曲库路径", "Add a BMS library path in Settings first.");
        public static readonly LocalisableString RAJA_BACKBEAT_DISABLED = new BmsLocalizationManager.BmsLocalisableString("请在设置中启用 Backbeat 曲库", "Enable the Backbeat library in Settings.");
        public static readonly LocalisableString RAJA_TABLES_EMPTY = new BmsLocalizationManager.BmsLocalisableString("将 .bmt/.json 放入 EzBMS/tables，或使用设置中的表管理", "Add .bmt/.json files to EzBMS/tables, or manage tables in Settings.");
        public static readonly LocalisableString RAJA_COLLECTIONS_EMPTY = new BmsLocalizationManager.BmsLocalisableString("暂无收藏夹；可在 BMS 设置中同步路径收藏夹", "No collections yet. Sync library-path collections in BMS Settings.");
        public static readonly LocalisableString RAJA_DETAIL_CHART = new BmsLocalizationManager.BmsLocalisableString("谱面", "Chart");
        public static readonly LocalisableString RAJA_DETAIL_ARTIST = new BmsLocalizationManager.BmsLocalisableString("艺术家", "Artist");
        public static readonly LocalisableString RAJA_DETAIL_LEVEL = new BmsLocalizationManager.BmsLocalisableString("难度", "Difficulty");
        public static readonly LocalisableString RAJA_DETAIL_BPM_LABEL = new BmsLocalizationManager.BmsLocalisableString("BPM", "BPM");
        public static readonly LocalisableString RAJA_DETAIL_OBJECTS = new BmsLocalizationManager.BmsLocalisableString("对象数", "Objects");
        public static readonly LocalisableString RAJA_DETAIL_LAMP = new BmsLocalizationManager.BmsLocalisableString("Lamp", "Lamp");
        public static readonly LocalisableString RAJA_DETAIL_STATUS = new BmsLocalizationManager.BmsLocalisableString("状态", "Status");
        public static readonly LocalisableString RAJA_DETAIL_TABLE_LEVEL = new BmsLocalizationManager.BmsLocalisableString("表级", "Table level");
        public static readonly LocalisableString RAJA_DETAIL_CATEGORY = new BmsLocalizationManager.BmsLocalisableString("分类", "Category");
        public static readonly LocalisableString RAJA_DETAIL_DESCRIPTION = new BmsLocalizationManager.BmsLocalisableString("说明", "Description");
        public static readonly LocalisableString RAJA_DETAIL_ANALYTICS = new BmsLocalizationManager.BmsLocalisableString("分析", "Analytics");
        public static readonly LocalisableString RAJA_MISSING = new BmsLocalizationManager.BmsLocalisableString("未导入", "Not imported");
        public static readonly LocalisableString RAJA_MISSING_DOWNLOAD = new BmsLocalizationManager.BmsLocalisableString("未导入 · 可下载", "Not imported · downloadable");
        public static LocalisableString RAJA_LOCAL_SONGS(int count) => new BmsLocalizationManager.BmsLocalisableString($"{count:N0} 首本地歌曲", $"{count:N0} local songs");
        public static LocalisableString RAJA_TABLE_COUNT(int count) => new BmsLocalizationManager.BmsLocalisableString($"{count} 张难度表", $"{count} difficulty tables");
        public static LocalisableString RAJA_COLLECTION_COUNT(int count) => new BmsLocalizationManager.BmsLocalisableString($"{count} 个收藏夹", $"{count} collections");
        public static LocalisableString RAJA_CHART_COUNT(int count) => new BmsLocalizationManager.BmsLocalisableString($"{count:N0} 张谱面", $"{count:N0} charts");
        public static readonly LocalisableString RAJA_BACKBEAT_READ_ONLY = new BmsLocalizationManager.BmsLocalisableString("只读同步曲库", "Read-only synced library");
        public static readonly LocalisableString RAJA_NOT_ENABLED = new BmsLocalizationManager.BmsLocalisableString("未启用", "Not enabled");
        public static readonly LocalisableString RAJA_HEADER_INPUT_HINT = new BmsLocalizationManager.BmsLocalisableString("Enter 游玩 / 打开   ·   Esc 返回   ·   ↑↓ 浏览", "Enter play/open   ·   Esc back   ·   ↑↓ browse");
        public static readonly LocalisableString RAJA_SOURCE_LOCAL = new BmsLocalizationManager.BmsLocalisableString("本地", "Local");
        public static readonly LocalisableString RAJA_SOURCE_BACKBEAT = new BmsLocalizationManager.BmsLocalisableString("Backbeat", "Backbeat");

        public static readonly LocalisableString RAJA_ROOT_LABEL = new BmsLocalizationManager.BmsLocalisableString("ROOT", "ROOT");

        public static readonly LocalisableString RAJA_KEY_HINTS = new BmsLocalizationManager.BmsLocalisableString(
            "↑↓ 移动 | Enter 进入/开始 | Esc/← 返回 | 1=KEY 2=排序 8=同文件夹",
            "↑↓ Move | Enter open/play | Esc/← Back | 1=KEY 2=Sort 8=Same folder");

        public static readonly LocalisableString RAJA_SELECTION_DETAIL = new BmsLocalizationManager.BmsLocalisableString("选中项详情", "Selection details");

        public static readonly LocalisableString RAJA_PLACEHOLDER_DASH = new BmsLocalizationManager.BmsLocalisableString("—", "—");

        public static readonly LocalisableString RAJA_SELECT_CHART_FOR_ANALYTICS = new BmsLocalizationManager.BmsLocalisableString("选择曲目以预览分析数据", "Select a chart to preview analytics");

        public static readonly LocalisableString RAJA_EMPTY_LIST = new BmsLocalizationManager.BmsLocalisableString("(空)", "(empty)");

        public static readonly LocalisableString RAJA_DIRECTORY_ENTER_HINT = new BmsLocalizationManager.BmsLocalisableString("目录 — 按 Enter 进入", "Folder — press Enter to open");

        public static readonly LocalisableString RAJA_DIFFICULTY_LIST_HEADER = new BmsLocalizationManager.BmsLocalisableString("难度（滚动选择）", "Difficulties (scroll)");

        public static readonly LocalisableString RAJA_ANALYTICS_NONE = new BmsLocalizationManager.BmsLocalisableString("分析: —", "Analytics: —");

        public static readonly LocalisableString RAJA_SAME_FOLDER_FILTER_TITLE = new BmsLocalizationManager.BmsLocalisableString("SAME FOLDER", "SAME FOLDER");

        public static string Raja_DetailArtist(string artist) => raja_detail_artist_template.Format(artist);

        public static string Raja_DetailLevel(int level, int keyCount, string fileName) => raja_detail_level_template.Format(level, keyCount, fileName);

        public static string Raja_DetailBpm(double bpm, int notes) => raja_detail_bpm_template.Format(bpm, notes);

        public static string Raja_DetailPath(string path) => raja_detail_path_template.Format(path);

        public static string Raja_DetailAnalytics(double pp, double sunnySR, double avgKps, double maxKps, double star) => raja_detail_analytics_template.Format(pp, sunnySR, avgKps, maxKps, star);

        public static string Raja_RowAnalyticsSuffix(double pp, double sunnySR, double avgKps) => raja_row_analytics_suffix_template.Format(pp, sunnySR, avgKps);

        private static readonly BmsLocalizationManager.BmsLocalisableString raja_detail_artist_template = new BmsLocalizationManager.BmsLocalisableString("艺术家: {0}", "Artist: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString raja_detail_level_template =
            new BmsLocalizationManager.BmsLocalisableString("等级: Lv.{0} | {1}K | {2}", "Level: Lv.{0} | {1}K | {2}");

        private static readonly BmsLocalizationManager.BmsLocalisableString raja_detail_bpm_template = new BmsLocalizationManager.BmsLocalisableString("BPM: {0:0.#} | 音符: {1}",
            "BPM: {0:0.#} | Notes: {1}");

        private static readonly BmsLocalizationManager.BmsLocalisableString raja_detail_path_template = new BmsLocalizationManager.BmsLocalisableString("路径: {0}", "Path: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString raja_detail_analytics_template =
            new BmsLocalizationManager.BmsLocalisableString("PP {0:0.#} | sunnySR {1:0.##} | KPS {2:0.#}/{3:0.#} | ★ {4:0.##}", "PP {0:0.#} | sunnySR {1:0.##} | KPS {2:0.#}/{3:0.#} | ★ {4:0.##}");

        private static readonly BmsLocalizationManager.BmsLocalisableString raja_row_analytics_suffix_template =
            new BmsLocalizationManager.BmsLocalisableString("PP{0:0.#} SR{1:0.##} KPS{2:0.#}", "PP{0:0.#} SR{1:0.##} KPS{2:0.#}");

        #endregion

        #region Analytics

        public static readonly LocalisableString ANALYTICS_LIBRARY_EMPTY = new BmsLocalizationManager.BmsLocalisableString("BMS 曲库为空，请先扫描曲库", "BMS library is empty. Scan the library first.");

        public static readonly LocalisableString ANALYTICS_BUILDING = new BmsLocalizationManager.BmsLocalisableString("正在构建 BMS 分析库...", "Building BMS analytics database...");

        public static readonly LocalisableString ANALYTICS_BUILD_COMPLETE = new BmsLocalizationManager.BmsLocalisableString("BMS 分析库构建完成", "BMS analytics database build complete");

        public static readonly LocalisableString ANALYTICS_CANCELLED = new BmsLocalizationManager.BmsLocalisableString("BMS 分析已取消", "BMS analytics cancelled");

        public static readonly LocalisableString ANALYTICS_PREPARING = new BmsLocalizationManager.BmsLocalisableString("准备分析…", "Preparing analytics…");

        public static readonly LocalisableString ANALYTICS_COMPLETE = new BmsLocalizationManager.BmsLocalisableString("分析完成", "Analytics complete");

        public static readonly LocalisableString ANALYTICS_CANCELLED_SHORT = new BmsLocalizationManager.BmsLocalisableString("分析已取消", "Analytics cancelled");

        public static string Analytics_BuildFailed(string message) => analytics_build_failed_template.Format(message);

        public static string Analytics_ChartStarted(int index, int total, string title) => analytics_chart_started_template.Format(index, total, title);

        public static string Analytics_ChartFinished(int index, int total, string title) => analytics_chart_finished_template.Format(index, total, title);

        public static string Analytics_ChartParsing(int index, int total, string title) => analytics_chart_parsing_template.Format(index, total, title);

        private static readonly BmsLocalizationManager.BmsLocalisableString analytics_build_failed_template =
            new BmsLocalizationManager.BmsLocalisableString("分析库构建失败：{0}", "Analytics build failed: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString analytics_chart_started_template =
            new BmsLocalizationManager.BmsLocalisableString("[{0}/{1}] 开始: {2}", "[{0}/{1}] Started: {2}");

        private static readonly BmsLocalizationManager.BmsLocalisableString analytics_chart_finished_template =
            new BmsLocalizationManager.BmsLocalisableString("[{0}/{1}] 完成: {2}", "[{0}/{1}] Done: {2}");

        private static readonly BmsLocalizationManager.BmsLocalisableString analytics_chart_parsing_template =
            new BmsLocalizationManager.BmsLocalisableString("[{0}/{1}] 解析中: {2}", "[{0}/{1}] Parsing: {2}");

        #endregion

        #region Library scan / import

        public static readonly LocalisableString SCAN_SCANNING_FOLDERS = new BmsLocalizationManager.BmsLocalisableString("正在扫描文件夹...", "Scanning folders...");

        public static readonly LocalisableString SCAN_CLEARING_LIBRARY = new BmsLocalizationManager.BmsLocalisableString("正在清空 BMS 曲库...", "Clearing BMS library...");

        public static readonly LocalisableString SCAN_NO_VALID_PATHS = new BmsLocalizationManager.BmsLocalisableString("错误: 没有可用的路径", "Error: no valid paths");

        public static readonly LocalisableString SCAN_NO_BMS_FILES = new BmsLocalizationManager.BmsLocalisableString("未找到 BMS 文件", "No BMS files found");

        public static string Scan_FoundFiles(int count) => scan_found_files_template.Format(count);

        public static string Scan_ParsingFolders(int done, int total) => scan_parsing_folders_template.Format(done, total);

        public static string Scan_Complete(int songs, int charts) => scan_complete_template.Format(songs, charts);

        public static readonly LocalisableString SCAN_CANCELLED = new BmsLocalizationManager.BmsLocalisableString("扫描已取消", "Scan cancelled");

        public static string Scan_Error(string message) => scan_error_template.Format(message);

        public static string Scan_LoadedFromIndex(int songs, int charts) => scan_loaded_from_index_template.Format(songs, charts);

        public static readonly LocalisableString IMPORT_INDEXING = new BmsLocalizationManager.BmsLocalisableString("正在索引 BMS 曲库...", "Indexing BMS library...");

        public static readonly LocalisableString IMPORT_WRITING_CATALOG = new BmsLocalizationManager.BmsLocalisableString("正在写入 osu 曲库...", "Writing osu library catalog...");

        public static string Import_Complete(int songs, int charts) => import_complete_template.Format(songs, charts);

        private static readonly BmsLocalizationManager.BmsLocalisableString scan_found_files_template = new BmsLocalizationManager.BmsLocalisableString("找到 {0} 个 BMS 文件，正在解析...",
            "Found {0} BMS file(s), parsing...");

        private static readonly BmsLocalizationManager.BmsLocalisableString scan_parsing_folders_template =
            new BmsLocalizationManager.BmsLocalisableString("正在解析... {0}/{1} 文件夹", "Parsing... {0}/{1} folders");

        private static readonly BmsLocalizationManager.BmsLocalisableString scan_complete_template = new BmsLocalizationManager.BmsLocalisableString("扫描完成: {0} 首歌曲, {1} 张谱面",
            "Scan complete: {0} songs, {1} charts");

        private static readonly BmsLocalizationManager.BmsLocalisableString scan_error_template = new BmsLocalizationManager.BmsLocalisableString("扫描错误: {0}", "Scan error: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString scan_loaded_from_index_template =
            new BmsLocalizationManager.BmsLocalisableString("已加载 {0} 首歌曲, {1} 张谱面", "Loaded {0} songs, {1} charts");

        private static readonly BmsLocalizationManager.BmsLocalisableString import_complete_template = new BmsLocalizationManager.BmsLocalisableString("完成: {0} 首歌曲, {1} 张谱面",
            "Done: {0} songs, {1} charts");

        #endregion

        #region Player loader

        public static readonly LocalisableString LOADER_LOADING = new BmsLocalizationManager.BmsLocalisableString("加载中...", "Loading...");

        public static readonly LocalisableString LOADER_PARSING_BMS_FILE = new BmsLocalizationManager.BmsLocalisableString("正在解析 BMS 文件...", "Parsing BMS file...");

        public static readonly LocalisableString LOADER_PARSING_BEATMAP = new BmsLocalizationManager.BmsLocalisableString("正在解析谱面...", "Parsing beatmap...");

        public static readonly LocalisableString LOADER_LOAD_FAILED = new BmsLocalizationManager.BmsLocalisableString("错误: 谱面加载失败或没有音符", "Error: failed to load beatmap or chart has no notes");

        public static string Loader_LoadComplete(int noteCount) => loader_load_complete_template.Format(noteCount);

        public static string Loader_LoadError(string message) => loader_load_error_template.Format(message);

        public static string Loader_LaunchFailed(string message) => loader_launch_failed_template.Format(message);

        private static readonly BmsLocalizationManager.BmsLocalisableString
            loader_load_complete_template = new BmsLocalizationManager.BmsLocalisableString("加载完成! {0} 个音符", "Load complete! {0} notes");

        private static readonly BmsLocalizationManager.BmsLocalisableString loader_load_error_template = new BmsLocalizationManager.BmsLocalisableString("加载失败: {0}", "Load failed: {0}");

        private static readonly BmsLocalizationManager.BmsLocalisableString loader_launch_failed_template =
            new BmsLocalizationManager.BmsLocalisableString("启动游戏失败: {0}", "Failed to start gameplay: {0}");

        #endregion
    }
}
