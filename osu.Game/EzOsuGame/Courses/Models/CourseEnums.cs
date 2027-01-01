// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;

namespace osu.Game.EzOsuGame.Courses.Models
{
    public enum CourseDefinitionKind
    {
        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.DEFINITION_KIND_COURSE))]
        Course = 0,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.DEFINITION_KIND_DAN))]
        Dan = 1,
    }

    public enum CourseIntermissionPolicy
    {
        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.INTERMISSION_MANUAL))]
        ManualContinue = 0,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.INTERMISSION_AUTO_COUNTDOWN))]
        AutoContinueCountdown = 1,
    }

    public enum CourseRunStatus
    {
        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.RUN_STATUS_IN_PROGRESS))]
        InProgress = 0,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.RUN_STATUS_CLEARED))]
        Cleared = 1,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.RUN_STATUS_FAILED))]
        Failed = 2,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.RUN_STATUS_ABORTED))]
        Aborted = 3,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.RUN_STATUS_INVALID))]
        Invalid = 4,
    }

    public enum CourseTrackEvaluationStatus
    {
        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.TRACK_STATUS_PENDING))]
        Pending = 0,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.TRACK_STATUS_PASSED))]
        Passed = 1,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.TRACK_STATUS_FAILED))]
        Failed = 2,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.TRACK_STATUS_INVALID))]
        Invalid = 3,
    }

    public enum DanBadgeDisplayState
    {
        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.BADGE_STATE_LOCKED))]
        Locked = 0,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.BADGE_STATE_UNLOCKED))]
        Unlocked = 1,

        [LocalisableDescription(typeof(EzCourseStrings), nameof(EzCourseStrings.BADGE_STATE_EQUIPPED))]
        Equipped = 2,
    }
}
