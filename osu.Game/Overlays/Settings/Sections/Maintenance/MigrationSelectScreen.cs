// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.IO;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.Localisation;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Overlays.Settings.Sections.Maintenance
{
    public partial class MigrationSelectScreen : DirectorySelectScreen
    {
        private static readonly string[] client_realm_filenames = new[]
        {
            RealmAccess.GetVersionedRealmFilename(OsuGameBase.CLIENT_DATABASE_FILENAME, RealmAccess.EzFileSchemaVersion)
        }.Concat(RealmAccess.EnumerateSidecarPredecessorFilenames(OsuGameBase.CLIENT_DATABASE_FILENAME, RealmSchemaMode.Ez)).ToArray();

        [Resolved]
        private Storage storage { get; set; }

        [Resolved]
        private OsuGameBase game { get; set; }

        [Resolved(canBeNull: true)]
        private IDialogOverlay dialogOverlay { get; set; }

        protected override DirectoryInfo InitialPath => new DirectoryInfo(storage.GetFullPath(string.Empty)).Parent;

        public override bool AllowExternalScreenChange => false;

        public override bool DisallowExternalBeatmapRulesetChanges => true;

        public override bool HideOverlaysOnEnter => true;

        public override LocalisableString HeaderText => MaintenanceSettingsStrings.SelectNewLocation;

        protected override void OnSelection(DirectoryInfo directory)
        {
            var target = directory;

            try
            {
                var directoryInfos = target.GetDirectories();
                var fileInfos = target.GetFiles();

                if (directoryInfos.Length > 0 || fileInfos.Length > 0 || target.Parent == null)
                {
                    // Quick test for whether there's already an osu! install at the target path.
                    if (containsClientRealm(fileInfos))
                    {
                        showExistingInstallDialog(target);
                        return;
                    }

                    // Not using CreateSubDirectory as it throws unexpectedly when attempting to create a directory when already at the root of a disk.
                    // See https://cs.github.com/dotnet/runtime/blob/f1bdd5a6182f43f3928b389b03f7bc26f826c8bc/src/libraries/System.Private.CoreLib/src/System/IO/DirectoryInfo.cs#L88-L94
                    target = Directory.CreateDirectory(Path.Combine(target.FullName, @"osu-lazer"));
                }

                var targetFiles = target.GetFiles();
                var targetDirectories = target.GetDirectories();

                if (containsClientRealm(targetFiles))
                {
                    showExistingInstallDialog(target);
                    return;
                }

                if (targetFiles.Length > 0 || targetDirectories.Length > 0)
                {
                    dialogOverlay.Push(new MigrationTargetNotEmptyDialog());
                    return;
                }
            }
            catch (Exception e)
            {
                Logger.Log($"Error during migration: {e.Message}", level: LogLevel.Error);
                return;
            }

            ValidForResume = false;
            BeginMigration(target);
        }

        private void showExistingInstallDialog(DirectoryInfo target)
        {
            dialogOverlay.Push(new ConfirmDialog(MaintenanceSettingsStrings.TargetDirectoryAlreadyInstalledOsu, () =>
                {
                    (storage as OsuStorage)?.ChangeDataPath(target.FullName);
                    game.RestartAppWhenExited();
                    game.Exit();
                },
                () => { }));
        }

        private static bool containsClientRealm(System.IO.FileInfo[] files) => files.Any(f => client_realm_filenames.Contains(f.Name, StringComparer.OrdinalIgnoreCase));

        protected virtual void BeginMigration(DirectoryInfo target) => this.Push(new MigrationRunScreen(target));

        private partial class MigrationTargetNotEmptyDialog : PopupDialog
        {
            public MigrationTargetNotEmptyDialog()
            {
                HeaderText = DialogStrings.CautionHeaderText;
                BodyText = MaintenanceSettingsStrings.MIGRATION_TARGET_NOT_EMPTY;
                Icon = FontAwesome.Solid.ExclamationTriangle;
                Buttons = new PopupDialogButton[]
                {
                    new PopupDialogOkButton
                    {
                        Text = CommonStrings.Back,
                    },
                };
            }
        }
    }
}
