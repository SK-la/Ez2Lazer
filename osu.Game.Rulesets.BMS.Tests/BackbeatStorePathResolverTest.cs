// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BackbeatStorePathResolverTest
    {
        private string root = null!;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "backbeat-path-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(root, recursive: true); }
            catch { }
        }

        [Test]
        public void TestDiscoversStoreFromApplicationDataConfig()
        {
            string appData = Path.Combine(root, "appdata");
            string configDirectory = Path.Combine(appData, "backbeat");
            string storeDirectory = Path.Combine(root, "shared", "store");
            Directory.CreateDirectory(configDirectory);
            Directory.CreateDirectory(storeDirectory);
            File.WriteAllText(Path.Combine(configDirectory, "backbeat.toml"), $"[store]\npath = '{storeDirectory}'\n");
            File.WriteAllBytes(Path.Combine(storeDirectory, "backbeat.db"), Array.Empty<byte>());

            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(applicationDataDirectory: appData);

            Assert.That(location, Is.Not.Null);
            Assert.That(location!.Source, Is.EqualTo(BackbeatStorePathSource.Automatic));
            Assert.That(location.DatabasePath, Is.EqualTo(Path.Combine(storeDirectory, "backbeat.db")));
        }

        [Test]
        public void TestManualDirectoryWorksWithoutConfig()
        {
            Directory.CreateDirectory(Path.Combine(root, ".assets"));
            File.WriteAllBytes(Path.Combine(root, "backbeat.db"), new byte[] { 1 });

            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(root, applicationDataDirectory: Path.Combine(root, "missing-appdata"));

            Assert.That(location, Is.Not.Null);
            Assert.That(location!.Source, Is.EqualTo(BackbeatStorePathSource.Manual));
            Assert.That(location.StoreDirectory, Is.EqualTo(Path.GetFullPath(root)));
        }

        [Test]
        public void TestManualDirectoryHonoursConfigStorePath()
        {
            string storeDirectory = Path.Combine(root, "nested-store");
            Directory.CreateDirectory(storeDirectory);
            File.WriteAllText(Path.Combine(root, "backbeat.toml"), "[store]\npath = 'nested-store'\n");
            File.WriteAllBytes(Path.Combine(storeDirectory, "backbeat.db"), new byte[] { 1 });

            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(root);

            Assert.That(location, Is.Not.Null);
            Assert.That(location!.StoreDirectory, Is.EqualTo(Path.GetFullPath(storeDirectory)));
            Assert.That(location.ConfigPath, Is.EqualTo(Path.Combine(root, "backbeat.toml")));
        }

        [Test]
        public void TestManualDirectoryCanBeConfigDirectoryWhenStoreIsElsewhere()
        {
            string configDirectory = Path.Combine(root, "config", "backbeat");
            string storeDirectory = Path.Combine(root, "actual-store");
            Directory.CreateDirectory(configDirectory);
            Directory.CreateDirectory(storeDirectory);
            File.WriteAllText(Path.Combine(configDirectory, "backbeat.toml"), $"[store]\npath = '{storeDirectory}'\n");
            File.WriteAllBytes(Path.Combine(storeDirectory, "backbeat.db"), new byte[] { 4 });

            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(configDirectory);

            Assert.That(location, Is.Not.Null);
            Assert.That(location!.ConfigPath, Is.EqualTo(Path.Combine(configDirectory, "backbeat.toml")));
            Assert.That(location.StoreDirectory, Is.EqualTo(Path.GetFullPath(storeDirectory)));
        }

        [Test]
        public void TestManualBackbeatTomlFileSelectsContainingConfigurationDirectory()
        {
            string configDirectory = Path.Combine(root, "config", "backbeat");
            Directory.CreateDirectory(configDirectory);
            File.WriteAllText(Path.Combine(configDirectory, "backbeat.toml"), "[store]\npath = '.'\n");
            File.WriteAllBytes(Path.Combine(configDirectory, "backbeat.db"), new byte[] { 4 });

            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(Path.Combine(configDirectory, "backbeat.toml"));

            Assert.That(location, Is.Not.Null);
            Assert.That(location!.StoreDirectory, Is.EqualTo(Path.GetFullPath(configDirectory)));
        }

        [Test]
        public void TestSelectedDatabaseFileResolvesItsContainingStoreDirectory()
        {
            string storeDirectory = Path.Combine(root, "selected-store");
            Directory.CreateDirectory(storeDirectory);
            string databasePath = Path.Combine(storeDirectory, "backbeat.db");
            File.WriteAllBytes(databasePath, new byte[] { 1 });

            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(databasePath);

            Assert.That(location, Is.Not.Null);
            Assert.That(location!.Source, Is.EqualTo(BackbeatStorePathSource.Manual));
            Assert.That(location.StoreDirectory, Is.EqualTo(Path.GetFullPath(storeDirectory)));
            Assert.That(location.DatabasePath, Is.EqualTo(Path.GetFullPath(databasePath)));
        }

        [Test]
        public void TestMissingConfigAndDatabaseReturnsNullWithoutFallback()
        {
            Assert.That(BackbeatStorePathResolver.Resolve(applicationDataDirectory: root), Is.Null);

            string appData = Path.Combine(root, "appdata");
            string configDirectory = Path.Combine(appData, "backbeat");
            Directory.CreateDirectory(configDirectory);
            File.WriteAllText(Path.Combine(configDirectory, "backbeat.toml"), "[store]\npath = 'missing-store'\n");

            Assert.That(BackbeatStorePathResolver.Resolve(applicationDataDirectory: appData), Is.Null);
        }

        [Test]
        public void TestManualDirectoryTakesPrecedenceOverAutomaticDiscovery()
        {
            string appData = Path.Combine(root, "appdata");
            string autoStore = Path.Combine(appData, "store");
            string manualStore = Path.Combine(root, "manual");
            Directory.CreateDirectory(Path.Combine(appData, "backbeat"));
            Directory.CreateDirectory(autoStore);
            Directory.CreateDirectory(manualStore);
            File.WriteAllText(Path.Combine(appData, "backbeat", "backbeat.toml"), $"[store]\npath = '{autoStore}'\n");
            File.WriteAllBytes(Path.Combine(autoStore, "backbeat.db"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(manualStore, "backbeat.db"), new byte[] { 2 });

            BackbeatStoreLocation? location = BackbeatStorePathResolver.Resolve(manualStore, appData);

            Assert.That(location, Is.Not.Null);
            Assert.That(location!.Source, Is.EqualTo(BackbeatStorePathSource.Manual));
            Assert.That(location.StoreDirectory, Is.EqualTo(Path.GetFullPath(manualStore)));
        }
    }
}
