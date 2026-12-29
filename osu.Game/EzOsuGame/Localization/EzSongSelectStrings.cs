// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.EzOsuGame.Localization
{
    public static class EzSongSelectStrings
    {
        public static readonly LocalisableString SOLO_SCREEN_SOURCE = new EzLocalizationManager.EzLocalisableString("单人选歌界面来源", "Solo song select source");
        public static readonly LocalisableString SOLO_SCREEN_SOURCE_DESCRIPTION = new EzLocalizationManager.EzLocalisableString(
            "对所有规则集生效。脚本皮肤或规则集未提供对应界面时，将回退到可用的标准选歌界面。",
            "Applies to all rulesets. If the skin or ruleset does not provide the selected screen, the available standard screen is used.");
        public static readonly LocalisableString SOLO_SCREEN_SOURCE_GENERIC = new EzLocalizationManager.EzLocalisableString("标准选歌界面", "Standard song select");
        public static readonly LocalisableString SOLO_SCREEN_SOURCE_SCRIPT = new EzLocalizationManager.EzLocalisableString("脚本皮肤选歌界面", "Scripted skin song select");
        public static readonly LocalisableString SOLO_SCREEN_SOURCE_DEDICATED = new EzLocalizationManager.EzLocalisableString("规则集专用选歌界面", "Ruleset-specific song select");

        public static readonly LocalisableString SEARCH_HISTORY_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "搜索历史。搜索变化后及进入时自动保存。",
            "Search history. Searches are saved after edits and when starting a beatmap.");
        public static readonly LocalisableString SEARCH_HISTORY_EMPTY = new EzLocalizationManager.EzLocalisableString("暂无搜索历史", "No search history");
        public static readonly LocalisableString PIN_SEARCH_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "固定此搜索。固定项不会被清理。",
            "Pin this search. Pinned searches are kept indefinitely.");
        public static readonly LocalisableString UNPIN_SEARCH_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "固定项不会被清理。点击取消固定。",
            "Pinned searches are kept indefinitely. Click to unpin.");

        public static readonly EzLocalizationManager.EzLocalisableString SCORE_BONUS_JUDGE = new EzLocalizationManager.EzLocalisableString("判定加成", "Timing bonus");
        public static readonly EzLocalizationManager.EzLocalisableString SCORE_BONUS_ERROR = new EzLocalizationManager.EzLocalisableString("失误罚分", "Error malus");
        public static readonly EzLocalizationManager.EzLocalisableString SCORE_BONUS_TOTAL = new EzLocalizationManager.EzLocalisableString("含附加分", "With bonus");
        public static readonly EzLocalizationManager.EzLocalisableString SCORE_BONUS_PENDING = new EzLocalizationManager.EzLocalisableString("附加分补算中", "Calculating bonus");
        public static readonly EzLocalizationManager.EzLocalisableString SCORE_BONUS_UNAVAILABLE = new EzLocalizationManager.EzLocalisableString("无回放，无法计算附加分", "No replay, bonus unavailable");

        public static readonly EzLocalizationManager.EzLocalisableString SAVE_TO_COLLECTION = new EzLocalizationManager.EzLocalisableString(
            "将当前过滤结果保存到收藏夹",
            "Add all visible beatmaps to collection");

        public static readonly EzLocalizationManager.EzLocalisableString REMOVE_FROM_COLLECTION = new EzLocalizationManager.EzLocalisableString(
            "从收藏夹移除当前过滤结果",
            "Remove current filter result from collection");

        public static readonly EzLocalizationManager.EzLocalisableString REMOVE_FROM_COLLECTION_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "收藏夹已包含所有筛选结果，是否从收藏夹中移除这些谱面？",
            "The collection already contains all the filtered results, do you want to remove these beatmaps from the collection?");

        public static readonly EzLocalizationManager.EzLocalisableString PARTIALLY_OVERLAPPED = new EzLocalizationManager.EzLocalisableString(
            "筛选结果与收藏夹部分重",
            "The visible beatmaps is partially overlapped with the collection");

        public static readonly EzLocalizationManager.EzLocalisableString SELECT_ACTION_FOR_OVERLAP = new EzLocalizationManager.EzLocalisableString(
            " 个谱面已存在。请选择要执行的操作：",
            " beatmaps already exist. Please select the action to perform:");

        public static readonly EzLocalizationManager.EzLocalisableString ADD_DIFFERENCE = new EzLocalizationManager.EzLocalisableString(
            "添加差集",
            "Add difference");

        public static readonly EzLocalizationManager.EzLocalisableString REMOVE_INTERSECTION = new EzLocalizationManager.EzLocalisableString(
            "移除交集",
            "Remove intersection");

        public static readonly LocalisableString SORT_DIRECTION = new EzLocalizationManager.EzLocalisableString("排序方向", "Sort direction");

        public static readonly LocalisableString SORT_DIRECTION_ASCENDING = new EzLocalizationManager.EzLocalisableString("升序", "Ascending");

        public static readonly LocalisableString SORT_DIRECTION_DESCENDING = new EzLocalizationManager.EzLocalisableString("降序", "Descending");

        public static readonly LocalisableString PREVENT_ESCAPE_SEARCH_CLEAR = new EzLocalizationManager.EzLocalisableString(
            "按 Esc 时不清空搜索框",
            "Prevent Esc from clearing the search box");

        public static readonly LocalisableString LEADERBOARD_MOD_FILTER = new EzLocalizationManager.EzLocalisableString("高差异模组类别", "High-difference mod categories");
        public static readonly LocalisableString LEADERBOARD_MOD_FILTER_EXACT = new EzLocalizationManager.EzLocalisableString("原版匹配", "Original matching");
        public static readonly LocalisableString LEADERBOARD_MOD_FILTER_RATE = new EzLocalizationManager.EzLocalisableString("变速", "Rate");
        public static readonly LocalisableString LEADERBOARD_MOD_FILTER_DIFFICULTY = new EzLocalizationManager.EzLocalisableString("难度", "Difficulty");
        public static readonly LocalisableString LEADERBOARD_MOD_FILTER_CONVERSION = new EzLocalizationManager.EzLocalisableString("谱面转换", "Conversion");
        public static readonly LocalisableString LEADERBOARD_MOD_FILTER_ALL = new EzLocalizationManager.EzLocalisableString("全部已选模组", "All selected mods");
        public static readonly LocalisableString LEADERBOARD_FILTERED_ONLINE_SAMPLE = new EzLocalizationManager.EzLocalisableString(
            "在线筛选仅覆盖服务器返回的成绩样本，且无法筛选判定模式。",
            "Online filtering only applies to the returned score sample, and cannot filter by judgement mode.");
        public static readonly LocalisableString LEADERBOARD_NO_MATCHING_SAMPLE_SCORES = new EzLocalizationManager.EzLocalisableString(
            "返回的成绩样本中没有符合条件的成绩。",
            "No matching scores were found in the returned sample.");

        public static readonly LocalisableString SKILL_AXIS = new EzLocalizationManager.EzLocalisableString(
            "技能轴",
            "Skill axis");

        public static readonly LocalisableString SKILL_AXIS_SORT = new EzLocalizationManager.EzLocalisableString(
            "排序轴",
            "Sort axis");

        public static readonly LocalisableString SKILL_AXIS_GROUP = new EzLocalizationManager.EzLocalisableString(
            "分组轴",
            "Group axis");

        public static readonly LocalisableString EZ_ANALYSIS_FILTER = new EzLocalizationManager.EzLocalisableString(
            "Ez分析过滤",
            "Ez analysis filter");

        public static readonly LocalisableString EZ_ANALYSIS_FILTER_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "分支曲库激活时：开启后，所选分析系统为 Sunny 时，排序/分组/筛选改用分支库 sqlite 中的 ssr（含 mod 变体），替代 Realm 基线。"
            + "\n其它分析系统始终读各自基线，不受此开关影响。",
            "When a songs branch is active: if the selected analysis system is Sunny, sort/group/star filter use branch sqlite ssr(incl. mod variants) instead of the Realm baseline."
            + "\nOther systems always read their own baseline and ignore this switch.");

        public static readonly LocalisableString KEY_SOUND_PREVIEW_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "按键音预览：\n0 关闭; \n1 蓝灯开启 (全量音效预览); \n2 黄灯开启 (全量音效预览, 游戏中自动播放 note 音效, 按键不再触发样本播放) ",
            "Key sound preview: \n0 Off; \n1 BlueLight (keypress triggers samples); "
            + "\n2 GoldLight (preserve preview in song select; in gameplay auto-play note samples, keypresses no longer trigger sample playback)");

        public static readonly LocalisableString CLEAR_SELECTION = new EzLocalizationManager.EzLocalisableString(
            "点此处可清除过滤选择。\n(CS: cs ±0.5)",
            "Click here to clear the filter selection.\n(CS: cs ±0.5)");

        public static readonly LocalisableString MULTI_SELECT_BUTTON_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "多选模式",
            "Multi-select mode");

        public static readonly LocalisableString SELECTION_EZ_ANALYSIS = new EzLocalizationManager.EzLocalisableString(
            "Ez分析",
            "EzAnalysis");

        public static readonly LocalisableString EZ_ANALYSIS_PLAYER = new EzLocalizationManager.EzLocalisableString(
            "玩家",
            "Player");

        public static readonly LocalisableString EZ_ANALYSIS_RADAR_LEFT = new EzLocalizationManager.EzLocalisableString(
            "雷达 L",
            "Radar L");

        public static readonly LocalisableString EZ_ANALYSIS_RADAR_RIGHT = new EzLocalizationManager.EzLocalisableString(
            "雷达 R",
            "Radar R");

        public static readonly LocalisableString RESTORE_MOD_SELECTION = new EzLocalizationManager.EzLocalisableString(
            "恢复上一次选择",
            "Restore previous selection");

        public static readonly LocalisableString MOD_CLEAR_RESTORE_HINT = new EzLocalizationManager.EzLocalisableString(
            "清空 / 恢复 Mod",
            "Clear / restore mods");

        public static readonly LocalisableString MOD_CLEAR_RESTORE_HINT_SUB = new EzLocalizationManager.EzLocalisableString(
            "切换",
            "Toggle");

        public static readonly LocalisableString RECALCULATE_SCORE = new EzLocalizationManager.EzLocalisableString(
            "重算成绩",
            "Recalculate score");

        public static readonly LocalisableString RECALCULATE_SCORE_ORIGINAL_ENV = new EzLocalizationManager.EzLocalisableString(
            "重算成绩（原始环境）",
            "Recalculate score (original environment)");

        public static readonly LocalisableString RECALCULATE_SCORE_CURRENT_ENV = new EzLocalizationManager.EzLocalisableString(
            "重算成绩（当前环境）",
            "Recalculate score (current environment)");

        public static readonly LocalisableString RENAME_PLAYER = new EzLocalizationManager.EzLocalisableString(
            "玩家重命名",
            "Rename player");

        public static readonly LocalisableString RENAME_PLAYER_HEADER = new EzLocalizationManager.EzLocalisableString(
            "修改玩家名称",
            "Rename player");

        public static readonly LocalisableString RENAME_PLAYER_PLACEHOLDER = new EzLocalizationManager.EzLocalisableString(
            "输入新的玩家名称",
            "Enter new player name");
    }
}
