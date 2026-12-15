// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BackbeatContentServicePathTest
    {
        [Test]
        public void TestChangingManualPathDisposesCurrentReaderAndUsesNewFactoryArgument()
        {
            var openedDirectories = new List<string?>();
            var disposableReaders = new List<TrackingReader>();
            Assert.That(BackbeatContentService.TrySetReaderFactory(directory =>
            {
                openedDirectories.Add(directory);
                var reader = new TrackingReader();
                disposableReaders.Add(reader);
                return reader;
            }), Is.True);

            BackbeatContentService.SetManualStoreDirectory(Path.Combine(Path.GetTempPath(), "manual-store-a"));
            Assert.That(BackbeatContentService.INSTANCE.TryGetReader(out _, out _), Is.True);
            BackbeatContentService.SetManualStoreDirectory(Path.Combine(Path.GetTempPath(), "manual-store-b"));
            Assert.That(disposableReaders[0].Disposed, Is.True);
            Assert.That(BackbeatContentService.INSTANCE.TryGetReader(out _, out _), Is.True);

            Assert.That(openedDirectories, Has.Count.EqualTo(2));
            Assert.That(openedDirectories[0], Does.EndWith("manual-store-a"));
            Assert.That(openedDirectories[1], Does.EndWith("manual-store-b"));

            BackbeatContentService.SetManualStoreDirectory(null);
            foreach (TrackingReader reader in disposableReaders)
                reader.Dispose();
        }

        private sealed class TrackingReader : IBackbeatStoreReader
        {
            public bool Disposed { get; private set; }
            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => Array.Empty<BackbeatBundleEntry>();
            public BackbeatBmsChart? TryOpenChart(string bundleId) => null;
            public IReadOnlyList<BackbeatCollectionSummary> ListPacks(IReadOnlyDictionary<string, string>? filters = null) => Array.Empty<BackbeatCollectionSummary>();
            public BackbeatPack? GetPack(string url) => null;
            public IReadOnlyList<BackbeatCollectionSummary> ListCourses(IReadOnlyDictionary<string, string>? filters = null) => Array.Empty<BackbeatCollectionSummary>();
            public BackbeatCourse? GetCourse(string url) => null;
            public IReadOnlyList<BackbeatCollectionSummary> ListDifficultyTables(IReadOnlyDictionary<string, string>? filters = null) => Array.Empty<BackbeatCollectionSummary>();
            public BackbeatDifficultyTable? GetDifficultyTable(string url) => null;
            public void Dispose() => Disposed = true;
        }
    }
}
