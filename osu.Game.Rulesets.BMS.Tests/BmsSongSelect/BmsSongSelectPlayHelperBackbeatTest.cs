// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.UI.SongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongSelectPlayHelperBackbeatTest
    {
        private const string bundle_id = "b-0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        private string root = string.Empty;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), $"bms-play-helper-{Guid.NewGuid():N}");
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
            catch
            {
                // SQLite handles can outlive the fixture on Windows; the temp folder is disposable either way.
            }
        }

        [Test]
        public void TestBundleWithoutRealmProjectionResolvesThroughDetachedIdentity()
        {
            var chart = new BackbeatBmsChart(bundle_id, "Chart", "bms", System.Text.Encoding.UTF8.GetBytes("#TITLE Shared\n#00111:01\n"), _ => null);
            var manager = new BMSBeatmapManager(root);

            bool resolved = BmsSongSelectPlayHelper.TryResolveBackbeatSource(
                bundle_id,
                null,
                manager,
                new BMSRuleset().RulesetInfo,
                "Chart",
                new StubSource(chart),
                out BeatmapInfo? beatmapInfo,
                out string chartPath,
                out IBmsChartResourceProvider? resourceProvider);

            Assert.Multiple(() =>
            {
                Assert.That(resolved, Is.True);
                Assert.That(beatmapInfo, Is.Not.Null);
                Assert.That(beatmapInfo!.BeatmapSet, Is.Null, "Backbeat rows stay standalone");
                Assert.That(beatmapInfo.ID, Is.EqualTo(BackbeatVirtualLibrary.CreateBeatmapId(bundle_id)));
                Assert.That(beatmapInfo.Hash, Is.EqualTo(BmsContentHash.ComputeBytes(chart.ChartData.Span).PreferredScoreHash));
                Assert.That(beatmapInfo.MD5Hash, Is.Empty, "the bundle id is a source identity, never an MD5");
                Assert.That(BackbeatVirtualLibrary.IsBackbeatBeatmap(beatmapInfo), Is.True);
                Assert.That(chartPath, Is.EqualTo(BackbeatVirtualLibrary.GetVirtualChartPath(bundle_id, "bms")));
                Assert.That(resourceProvider, Is.SameAs(chart));
            });
        }

        [Test]
        public void TestMissingBundleFailsWithoutThrowing()
        {
            var manager = new BMSBeatmapManager(root);

            bool resolved = BmsSongSelectPlayHelper.TryResolveBackbeatSource(
                bundle_id,
                null,
                manager,
                new BMSRuleset().RulesetInfo,
                "Chart",
                new StubSource(null),
                out BeatmapInfo? beatmapInfo,
                out string chartPath,
                out IBmsChartResourceProvider? resourceProvider);

            Assert.Multiple(() =>
            {
                Assert.That(resolved, Is.False);
                Assert.That(beatmapInfo?.ID, Is.EqualTo(BackbeatVirtualLibrary.CreateBeatmapId(bundle_id)));
                Assert.That(chartPath, Is.Empty);
                Assert.That(resourceProvider, Is.Null);
            });
        }

        private sealed class StubSource : IBackbeatContentSource
        {
            private readonly BackbeatBmsChart? chart;

            public StubSource(BackbeatBmsChart? chart)
            {
                this.chart = chart;
            }

            public IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles() => Array.Empty<BackbeatBundleEntry>();

            public BackbeatBmsChart? TryOpenChart(string bundleId) => chart;
        }
    }
}
