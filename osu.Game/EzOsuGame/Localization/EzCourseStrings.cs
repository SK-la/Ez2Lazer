// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.EzOsuGame.Localization
{
    /// <summary>
    /// Localisation strings for the Course / Dan system.
    /// </summary>
    public static class EzCourseStrings
    {
        public static readonly LocalisableString DEFINITION_KIND_COURSE = new EzLocalizationManager.EzLocalisableString("组曲 (Course)", "Course");
        public static readonly LocalisableString DEFINITION_KIND_DAN = new EzLocalizationManager.EzLocalisableString("段位考级 (Dan)", "Dan");

        public static readonly LocalisableString INTERMISSION_MANUAL = new EzLocalizationManager.EzLocalisableString("手动继续", "Manual Continue");
        public static readonly LocalisableString INTERMISSION_MANUAL_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "每首曲目结束后停留于中间界面，等待玩家手动确认后进入下一首",
            "Pause at the intermission screen after each track until the player manually continues.");

        public static readonly LocalisableString INTERMISSION_AUTO_COUNTDOWN = new EzLocalizationManager.EzLocalisableString("倒计时自动继续", "Auto-Continue Countdown");
        public static readonly LocalisableString INTERMISSION_AUTO_COUNTDOWN_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "每首曲目结束后按规定倒计时自动进入下一首",
            "Automatically advance to the next track after the configured countdown expires.");

        public static readonly LocalisableString RUN_STATUS_IN_PROGRESS = new EzLocalizationManager.EzLocalisableString("进行中", "In Progress");
        public static readonly LocalisableString RUN_STATUS_CLEARED = new EzLocalizationManager.EzLocalisableString("已通关", "Cleared");
        public static readonly LocalisableString RUN_STATUS_FAILED = new EzLocalizationManager.EzLocalisableString("未通过", "Failed");
        public static readonly LocalisableString RUN_STATUS_ABORTED = new EzLocalizationManager.EzLocalisableString("已中止", "Aborted");
        public static readonly LocalisableString RUN_STATUS_INVALID = new EzLocalizationManager.EzLocalisableString("无效记录", "Invalid");

        public static readonly LocalisableString TRACK_STATUS_PENDING = new EzLocalizationManager.EzLocalisableString("待考评", "Pending");
        public static readonly LocalisableString TRACK_STATUS_PASSED = new EzLocalizationManager.EzLocalisableString("达标", "Passed");
        public static readonly LocalisableString TRACK_STATUS_FAILED = new EzLocalizationManager.EzLocalisableString("未达标", "Failed");
        public static readonly LocalisableString TRACK_STATUS_INVALID = new EzLocalizationManager.EzLocalisableString("无效", "Invalid");

        public static readonly LocalisableString BADGE_STATE_LOCKED = new EzLocalizationManager.EzLocalisableString("未解锁", "Locked");
        public static readonly LocalisableString BADGE_STATE_UNLOCKED = new EzLocalizationManager.EzLocalisableString("已解锁", "Unlocked");
        public static readonly LocalisableString BADGE_STATE_EQUIPPED = new EzLocalizationManager.EzLocalisableString("展示中", "Equipped");

        public static readonly LocalisableString DELETED_DEFINITION_FALLBACK = new EzLocalizationManager.EzLocalisableString("已删除的定义", "Deleted Definition");
        public static readonly LocalisableString MISSING_SCORE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "关联的单曲成绩已不存在或无法验证",
            "The linked single-track score is no longer available or could not be verified.");

        public static readonly LocalisableString RETRY_DISABLED_IN_COURSE = new EzLocalizationManager.EzLocalisableString(
            "组曲与段位考级进行中禁止重试单曲",
            "Retrying individual tracks is disabled during a Course or Dan run.");

        public static readonly LocalisableString MOD_BLOCKED_IN_COURSE = new EzLocalizationManager.EzLocalisableString(
            "当前启用了组曲/段位考级不允许的 Mod",
            "One or more active mods are not allowed for this Course or Dan run.");

        public static readonly LocalisableString MOD_BLOCKED_IN_COURSE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "影响血量判定、自动游玩或不在允许列表中的 Mod 无法用于组曲/段位考级",
            "Mods that alter fail/health semantics, automate play, or fall outside the allowed list cannot be used in Course or Dan runs.");

        public static readonly LocalisableString INTERMISSION_WAITING_MANUAL = new EzLocalizationManager.EzLocalisableString(
            "等待手动继续下一首",
            "Waiting for manual confirmation to continue to the next track.");

        public static readonly LocalisableString INTERMISSION_COUNTDOWN_ACTIVE = new EzLocalizationManager.EzLocalisableString(
            "倒计时结束后自动进入下一首",
            "Automatically advancing to the next track when the countdown finishes.");

        public static readonly LocalisableString PERSISTENCE_ERROR_NOTICE = new EzLocalizationManager.EzLocalisableString(
            "组曲成绩保存失败，单曲成绩已保留",
            "Failed to save Course run record; completed single-track scores were preserved.");

        public static readonly LocalisableString DAN_EVALUATION_PASSED = new EzLocalizationManager.EzLocalisableString(
            "段位考评通过",
            "Dan evaluation passed");

        public static readonly LocalisableString DAN_EVALUATION_FAILED = new EzLocalizationManager.EzLocalisableString(
            "段位考评未通过",
            "Dan evaluation failed");

        public static readonly LocalisableString DAN_EVALUATION_INVALID = new EzLocalizationManager.EzLocalisableString(
            "段位考评无效（一致性校验未通过）",
            "Dan evaluation invalid (consistency check failed)");

        public static readonly LocalisableString MENU_COURSE_DEBUG = new EzLocalizationManager.EzLocalisableString(
            "组曲 (DEBUG)",
            "Course (DEBUG)");

        // --- Select / Lobby Screen ---
        public static readonly LocalisableString SELECT_HEADER = new EzLocalizationManager.EzLocalisableString(
            "组曲与段位大厅",
            "Course & Dan Lobby");

        public static readonly LocalisableString SELECT_SUBTITLE = new EzLocalizationManager.EzLocalisableString(
            "按固定顺序连打多首谱面，继承跨曲余血并记录段位考评进度",
            "Play ordered multi-track sets with cross-track health carryover and Dan evaluation progress");

        public static readonly LocalisableString CREATE_COURSE_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "新建组曲",
            "New Course");

        public static readonly LocalisableString CREATE_COURSE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "打开组曲编组器创建新的组曲或段位定义",
            "Open the builder to create a new Course or Dan definition");

        public static readonly LocalisableString EDIT_COURSE_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "编辑",
            "Edit");

        public static readonly LocalisableString EDIT_COURSE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "编辑当前选中的组曲曲目顺序与环境参数",
            "Edit tracks, ordering, and environment settings for the selected course");

        public static readonly LocalisableString DELETE_COURSE_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "删除",
            "Delete");

        public static readonly LocalisableString DELETE_COURSE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "删除当前选中的组曲定义（需要二次确认）",
            "Delete the selected course definition (requires confirmation)");

        public static readonly LocalisableString DELETE_CONFIRM_HEADER = new EzLocalizationManager.EzLocalisableString(
            "确认删除此组曲？",
            "Delete this course?");

        public static readonly LocalisableString DELETE_CONFIRM_BODY = new EzLocalizationManager.EzLocalisableString(
            "删除后无法恢复该组曲定义，但已导入的单曲成绩将保留。",
            "This removes the course definition permanently. Imported single-track scores will be preserved.");

        public static readonly LocalisableString START_RUN_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "进入舞台",
            "Enter Stage");

        public static readonly LocalisableString START_RUN_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "打开该组曲的连打舞台并查看曲目与历史记录",
            "Open the stage screen for this course to play or inspect history");

        public static readonly LocalisableString EMPTY_COURSES_HINT = new EzLocalizationManager.EzLocalisableString(
            "暂无组曲定义，请点击「新建组曲」创建。",
            "No courses yet. Click 'New Course' to create one.");

        public static readonly LocalisableString MISSING_BEATMAPS_BADGE = new EzLocalizationManager.EzLocalisableString(
            "缺少本地谱面",
            "Missing Beatmaps");

        public static readonly LocalisableString MISSING_BEATMAPS_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "该组曲包含本地曲库中未找到的谱面，暂无法直接开始连打",
            "One or more tracks in this course are missing from the local beatmap library");

        public static readonly LocalisableString DAN_PROGRESS_LABEL = new EzLocalizationManager.EzLocalisableString(
            "段位进度",
            "Dan Progress");

        public static readonly LocalisableString DAN_BADGE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "勋章",
            "Badge");

        public static readonly LocalisableString RECENT_HISTORY_HEADER = new EzLocalizationManager.EzLocalisableString(
            "近期记录",
            "Recent History");

        public static readonly LocalisableString NO_HISTORY_HINT = new EzLocalizationManager.EzLocalisableString(
            "暂无连打历史记录",
            "No run history yet");

        public static readonly LocalisableString BACK_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "返回",
            "Back");

        public static readonly LocalisableString BACK_BUTTON_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "返回上一界面",
            "Return to the previous screen");

        // --- Builder Screen ---
        public static readonly LocalisableString BUILDER_HEADER_NEW = new EzLocalizationManager.EzLocalisableString(
            "新建组曲",
            "Create Course");

        public static readonly LocalisableString BUILDER_HEADER_EDIT = new EzLocalizationManager.EzLocalisableString(
            "编辑组曲",
            "Edit Course");

        public static readonly LocalisableString COURSE_NAME_LABEL = new EzLocalizationManager.EzLocalisableString(
            "组曲名称",
            "Course Name");

        public static readonly LocalisableString COURSE_NAME_PLACEHOLDER = new EzLocalizationManager.EzLocalisableString(
            "输入组曲或段位名称...",
            "Enter course or Dan name...");

        public static readonly LocalisableString COURSE_DESC_LABEL = new EzLocalizationManager.EzLocalisableString(
            "简介说明",
            "Description");

        public static readonly LocalisableString COURSE_DESC_PLACEHOLDER = new EzLocalizationManager.EzLocalisableString(
            "可选：填写组曲说明或考级备注...",
            "Optional description or notes...");

        public static readonly LocalisableString COURSE_KIND_LABEL = new EzLocalizationManager.EzLocalisableString(
            "定义类型",
            "Definition Kind");

        public static readonly LocalisableString INTERMISSION_POLICY_LABEL = new EzLocalizationManager.EzLocalisableString(
            "切歌策略",
            "Intermission Policy");

        public static readonly LocalisableString INTERMISSION_COUNTDOWN_LABEL = new EzLocalizationManager.EzLocalisableString(
            "自动继续倒计时（秒）",
            "Auto-continue Countdown (s)");

        public static readonly LocalisableString ENVIRONMENT_HEADER = new EzLocalizationManager.EzLocalisableString(
            "冻结游玩环境预设",
            "Frozen Environment Preset");

        public static readonly LocalisableString ENV_HIT_MODE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "判定模式",
            "Hit Mode");

        public static readonly LocalisableString ENV_HEALTH_MODE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "血量模式",
            "Health Mode");

        public static readonly LocalisableString ENV_RATE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "固定倍率",
            "Fixed Rate");

        public static readonly LocalisableString BEATMAP_SEARCH_PLACEHOLDER = new EzLocalizationManager.EzLocalisableString(
            "搜索本地 Mania 谱面（标题/曲师/难度）...",
            "Search local Mania beatmaps (title / artist / difficulty)...");

        public static readonly LocalisableString ADD_TRACK_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "添加",
            "Add");

        public static readonly LocalisableString ADD_TRACK_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "将该谱面追加到组曲末尾",
            "Append this beatmap to the end of the course");

        public static readonly LocalisableString MOVE_UP_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "上移",
            "Up");

        public static readonly LocalisableString MOVE_UP_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "将该曲目在播放顺序中前移一位",
            "Move this track earlier in the course order");

        public static readonly LocalisableString MOVE_DOWN_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "下移",
            "Down");

        public static readonly LocalisableString MOVE_DOWN_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "将该曲目在播放顺序中后移一位",
            "Move this track later in the course order");

        public static readonly LocalisableString REMOVE_TRACK_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "移除",
            "Remove");

        public static readonly LocalisableString REMOVE_TRACK_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "从组曲中移除该曲目",
            "Remove this track from the course");

        public static readonly LocalisableString SELECTED_TRACKS_HEADER = new EzLocalizationManager.EzLocalisableString(
            "已选曲目顺序",
            "Ordered Track List");

        public static readonly LocalisableString EMPTY_TRACKS_HINT = new EzLocalizationManager.EzLocalisableString(
            "尚未添加曲目，请从左侧曲库列表添加（支持任意曲数）",
            "No tracks added yet. Add beatmaps from the library (arbitrary track count supported)");

        public static readonly LocalisableString SAVE_COURSE_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "保存组曲",
            "Save Course");

        public static readonly LocalisableString SAVE_COURSE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "保存当前组曲定义到本地档案数据库",
            "Save this course definition to the local profile database");

        public static readonly LocalisableString CANCEL_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "取消",
            "Cancel");

        public static readonly LocalisableString CANCEL_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "放弃未保存的修改并返回大厅",
            "Discard unsaved changes and return to the lobby");

        public static readonly LocalisableString VALIDATION_NAME_REQUIRED = new EzLocalizationManager.EzLocalisableString(
            "请填写组曲名称",
            "Course name is required");

        public static readonly LocalisableString VALIDATION_TRACKS_REQUIRED = new EzLocalizationManager.EzLocalisableString(
            "请至少添加一首谱面",
            "At least one track is required");

        public static readonly LocalisableString VALIDATION_COUNTDOWN_INVALID = new EzLocalizationManager.EzLocalisableString(
            "自动继续倒计时须大于 0 秒",
            "Auto-continue countdown must be greater than 0 seconds");

        // --- Stage / Intermission / Results Screen ---
        public static readonly LocalisableString STAGE_HEADER = new EzLocalizationManager.EzLocalisableString(
            "组曲舞台",
            "Course Stage");

        public static readonly LocalisableString HEALTH_CARRYOVER_LABEL = new EzLocalizationManager.EzLocalisableString(
            "继承血量",
            "Carryover Health");

        public static readonly LocalisableString PLAY_CURRENT_TRACK_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "开始当前曲目",
            "Play Current Track");

        public static readonly LocalisableString PLAY_CURRENT_TRACK_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "以冻结环境和当前继承血量启动下一首谱面（禁止重试）",
            "Launch the next track with frozen environment and carryover health (retry disabled)");

        public static readonly LocalisableString START_NEW_RUN_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "开始新一轮连打",
            "Start New Run");

        public static readonly LocalisableString START_NEW_RUN_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "从第一首曲目开始新的连打并重置初始血量",
            "Start a fresh sequential run from Track 1 with reset initial health");

        public static readonly LocalisableString INTERMISSION_HEADER = new EzLocalizationManager.EzLocalisableString(
            "曲间过渡",
            "Intermission");

        public static readonly LocalisableString CONTINUE_NEXT_TRACK_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "继续下一首",
            "Continue to Next Track");

        public static readonly LocalisableString CONTINUE_NEXT_TRACK_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "立即开始下一首曲目（单次推进保护）",
            "Proceed immediately to the next track");

        public static readonly LocalisableString ABORT_RUN_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "中止本轮",
            "Abort Run");

        public static readonly LocalisableString ABORT_RUN_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "中止当前组曲连打并立即重置跨曲血量状态",
            "Abort the active run and reset carryover health immediately");

        public static readonly LocalisableString SUMMARY_HEADER = new EzLocalizationManager.EzLocalisableString(
            "本轮总成绩",
            "Run Summary");

        public static readonly LocalisableString OVERALL_ACCURACY_LABEL = new EzLocalizationManager.EzLocalisableString(
            "综合准确率",
            "Overall Accuracy");

        public static readonly LocalisableString FINAL_HEALTH_LABEL = new EzLocalizationManager.EzLocalisableString(
            "最终血量",
            "Final Health");

        public static readonly LocalisableString ACHIEVED_GRADE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "段位评级",
            "Dan Grade");

        public static readonly LocalisableString WATCH_REPLAY_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "观看回放",
            "Watch Replay");

        public static readonly LocalisableString WATCH_REPLAY_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "以该曲目当时的起始血量与冻结环境播放回放",
            "Watch replay restoring the track's start health and frozen environment");

        public static readonly LocalisableString VIEW_RESULTS_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "单曲结算",
            "Track Results");

        public static readonly LocalisableString VIEW_RESULTS_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "查看该单曲的完整结算界面（不可重试）",
            "View full single-track results screen (retry disabled)");

        public static readonly LocalisableString SCORE_MISSING_FALLBACK = new EzLocalizationManager.EzLocalisableString(
            "关联成绩已删除",
            "Linked score deleted");

        public static readonly LocalisableString BEATMAP_MISSING_FALLBACK = new EzLocalizationManager.EzLocalisableString(
            "关联谱面已删除",
            "Linked beatmap deleted");

        public static readonly LocalisableString REPLAY_UNAVAILABLE_FALLBACK = new EzLocalizationManager.EzLocalisableString(
            "回放不可用",
            "Replay unavailable");

        public static readonly LocalisableString TRACK_CURRENT_BADGE = new EzLocalizationManager.EzLocalisableString(
            "当前曲目",
            "Current");

        public static readonly LocalisableString TRACK_UPCOMING_BADGE = new EzLocalizationManager.EzLocalisableString(
            "待游玩",
            "Upcoming");

        public static readonly LocalisableString RETURN_TO_LOBBY_BUTTON = new EzLocalizationManager.EzLocalisableString(
            "返回大厅",
            "Return to Lobby");

        public static readonly LocalisableString RETURN_TO_LOBBY_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "退出组曲舞台并返回组曲大厅",
            "Exit the stage and return to the Course Lobby");

        public static LocalisableString TrackCount(int count) => new EzLocalizationManager.EzLocalisableString(
            $"{count} 首曲目",
            count == 1 ? "1 Track" : $"{count} Tracks");

        public static LocalisableString TrackOrderHeader(int oneBasedOrder, int total) => new EzLocalizationManager.EzLocalisableString(
            $"第 {oneBasedOrder} / {total} 首",
            $"Track {oneBasedOrder} / {total}");

        public static LocalisableString AutoContinueCountdown(int remainingSeconds) => new EzLocalizationManager.EzLocalisableString(
            $"{remainingSeconds} 秒后自动进入下一首...",
            $"Continuing automatically in {remainingSeconds}s...");
    }
}
