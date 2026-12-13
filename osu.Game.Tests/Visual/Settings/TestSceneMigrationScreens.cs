// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings.Sections.Maintenance;

namespace osu.Game.Tests.Visual.Settings
{
    public partial class TestSceneMigrationScreens : ScreenTestScene
    {
        [Cached(typeof(INotificationOverlay))]
        private readonly NotificationOverlay notifications;

        public TestSceneMigrationScreens()
        {
            Children = new Drawable[]
            {
                notifications = new NotificationOverlay
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                }
            };
        }

        [Test]
        public void TestDeleteSuccess()
        {
            AddStep("Push screen", () => Stack.Push(new TestMigrationSelectScreen(true)));
        }

        [Test]
        public void TestDeleteFails()
        {
            AddStep("Push screen", () => Stack.Push(new TestMigrationSelectScreen(false)));
        }

        [Test]
        public void TestNonEmptyNestedDestinationDoesNotStartMigration()
        {
            string selectedPath = Path.Combine(Path.GetTempPath(), $"migration-{Guid.NewGuid():N}");
            var screen = new TestMigrationSelectScreen(false);

            AddStep("Create non-empty nested destination", () =>
            {
                var destination = Directory.CreateDirectory(Path.Combine(selectedPath, "osu-lazer"));
                File.WriteAllText(Path.Combine(destination.FullName, "existing-file"), string.Empty);
            });
            AddStep("Push screen", () => Stack.Push(screen));
            AddUntilStep("wait for loaded", () => screen.IsLoaded);
            AddStep("Select parent directory", () => screen.SelectDirectory(new DirectoryInfo(selectedPath)));
            AddAssert("Migration did not start", () => !screen.MigrationStarted);
            AddAssert("Destination warning was shown", () => DialogOverlay.CurrentDialog != null);
            AddStep("Dismiss destination warning", () => DialogOverlay.CurrentDialog?.Hide());
            AddStep("Delete test directory", () => Directory.Delete(selectedPath, true));
        }

        [Test]
        public void TestVersionedRealmInSelectedDirectoryUsesExistingInstall()
        {
            string selectedPath = Path.Combine(Path.GetTempPath(), $"migration-{Guid.NewGuid():N}");
            string realmFilename = RealmAccess.GetVersionedRealmFilename(OsuGameBase.CLIENT_DATABASE_FILENAME, RealmAccess.EzFileSchemaVersion);
            var screen = new TestMigrationSelectScreen(false);

            AddStep("Create versioned Realm data directory", () =>
            {
                Directory.CreateDirectory(Path.Combine(selectedPath, "files"));
                File.WriteAllText(Path.Combine(selectedPath, realmFilename), string.Empty);
            });
            AddStep("Push screen", () => Stack.Push(screen));
            AddUntilStep("wait for loaded", () => screen.IsLoaded);
            AddStep("Select existing data directory", () => screen.SelectDirectory(new DirectoryInfo(selectedPath)));
            AddAssert("Migration did not start", () => !screen.MigrationStarted);
            AddAssert("Existing install dialog was shown", () => DialogOverlay.CurrentDialog != null);
            AddAssert("No nested migration directory was created", () => !Directory.Exists(Path.Combine(selectedPath, "osu-lazer")));
            AddStep("Dismiss existing install dialog", () => DialogOverlay.CurrentDialog?.Hide());
            AddStep("Delete test directory", () => Directory.Delete(selectedPath, true));
        }

        private partial class TestMigrationSelectScreen : MigrationSelectScreen
        {
            private readonly bool deleteSuccess;

            public bool MigrationStarted { get; private set; }

            public TestMigrationSelectScreen(bool deleteSuccess)
            {
                this.deleteSuccess = deleteSuccess;
            }

            public void SelectDirectory(DirectoryInfo directory) => OnSelection(directory);

            protected override void BeginMigration(DirectoryInfo target)
            {
                MigrationStarted = true;
                this.Push(new TestMigrationRunScreen(deleteSuccess));
            }

            private partial class TestMigrationRunScreen : MigrationRunScreen
            {
                private readonly bool success;

                public TestMigrationRunScreen(bool success)
                    : base(null)
                {
                    this.success = success;
                }

                protected override bool PerformMigration()
                {
                    Thread.Sleep(3000);
                    return success;
                }
            }
        }
    }
}
