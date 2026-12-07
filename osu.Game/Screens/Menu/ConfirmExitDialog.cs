// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Screens.Menu
{
    public partial class ConfirmExitDialog : PopupDialog
    {
        private readonly Action onConfirm;
        private readonly Action? onCancel;
        private readonly bool softRestart;

        /// <summary>
        /// Construct a new exit confirmation dialog.
        /// </summary>
        /// <param name="onConfirm">An action to perform on confirmation.</param>
        /// <param name="onCancel">An optional action to perform on cancel.</param>
        public ConfirmExitDialog(Action onConfirm, Action? onCancel = null, bool softRestart = false)
        {
            this.onConfirm = onConfirm;
            this.onCancel = onCancel;
            this.softRestart = softRestart;
        }

        [BackgroundDependencyLoader]
        private void load(INotificationOverlay notifications)
        {
            Icon = softRestart ? FontAwesome.Solid.Sync : FontAwesome.Solid.ExclamationTriangle;
            HeaderText = softRestart ? EzSettingsStrings.SOFT_RESTART_CONFIRM_HEADER : DialogStrings.ConfirmExitHeaderText;

            if (notifications.HasOngoingOperations)
            {
                var ongoingOperations = notifications.OngoingOperations.ToArray();
                LocalisableString ongoingOperationsText = ongoingOperations.Take(10).Aggregate<ProgressNotification, LocalisableString>(string.Empty, (current, n) =>
                {
                    if (n.Progress > 0)
                        return LocalisableString.Interpolate($"{current}\n{n.Text} ({n.Progress:0%})");

                    return LocalisableString.Interpolate($"{current}\n{n.Text}");
                });

                var dialogText = ongoingOperations.Length > 10
                    ? DialogStrings.ConfirmExitBodyTextOtherOngoingOperations(ongoingOperationsText, ongoingOperations.Length - 10)
                    : DialogStrings.ConfirmExitBodyTextOngoingOperations(ongoingOperationsText);

                var confirmationText = softRestart ? EzSettingsStrings.SOFT_RESTART_CONFIRM_BODY : DialogStrings.ConfirmDialogBodyText;
                BodyText = LocalisableString.Interpolate($"{dialogText}\n\n{confirmationText}");
                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogDangerousButton
                    {
                        Text = softRestart ? EzSettingsStrings.SOFT_RESTART_CONFIRM_BUTTON : DialogStrings.ConfirmExitOkButton,
                        Action = onConfirm
                    },
                    new PopupDialogCancelButton
                    {
                        Text = softRestart ? EzSettingsStrings.CANCEL_BUTTON : CommonStrings.Back,
                        Action = onCancel
                    },
                };
            }
            else
            {
                BodyText = softRestart ? EzSettingsStrings.SOFT_RESTART_CONFIRM_BODY : DialogStrings.ConfirmDialogBodyText;
                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogOkButton
                    {
                        Text = softRestart ? EzSettingsStrings.SOFT_RESTART_CONFIRM_BUTTON : DialogStrings.ConfirmExitOkButton,
                        Action = onConfirm
                    },
                    new PopupDialogCancelButton
                    {
                        Text = softRestart ? EzSettingsStrings.CANCEL_BUTTON : DialogStrings.ConfirmExitCancelButton,
                        Action = onCancel
                    },
                };
            }
        }
    }
}
