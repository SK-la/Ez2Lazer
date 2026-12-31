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
    }
}
