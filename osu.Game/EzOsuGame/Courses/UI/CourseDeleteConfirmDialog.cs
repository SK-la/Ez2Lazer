// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Overlays.Dialog;

namespace osu.Game.EzOsuGame.Courses.UI
{
    /// <summary>
    /// Confirmation dialog shown before deleting a Course or Dan definition.
    /// </summary>
    public partial class CourseDeleteConfirmDialog : DangerousActionDialog
    {
        public CourseDeleteConfirmDialog(string courseName, Action onConfirm)
        {
            HeaderText = EzCourseStrings.DELETE_CONFIRM_HEADER;
            BodyText = string.IsNullOrWhiteSpace(courseName)
                ? EzCourseStrings.DELETE_CONFIRM_BODY
                : LocalisableString.Interpolate($"{courseName}\n{EzCourseStrings.DELETE_CONFIRM_BODY}");
            DangerousAction = onConfirm;
        }
    }
}
