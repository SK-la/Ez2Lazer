// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Text;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect.Tables;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsLibrarySourceReviewFixTest
    {
        private const string chart_text = "#TITLE Fallback chart\n#WAV01 hit.wav\n#00111:01\n";
        private const string bundle_id = "b-0000000000000000000000000000000000000000000000000000000000000003";

        [Test]
        public void TestFallbackProjectionHitReturnsSummary()
        {
            var manager = new BMSBeatmapManager(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"bms-review-fix-{System.Guid.NewGuid():N}"));
            var source = new BmsBackbeatLibrarySource(manager, null, new EmptyBackbeatSource(), isEnabled: true);
            BmsContentHashes hashes = BmsContentHash.ComputeBytes(Encoding.UTF8.GetBytes(chart_text));
            source.SetFallbackProjectionsForTesting(new[]
            {
                new BmsBackbeatChartProjection(new BackbeatBundleEntry(bundle_id, "Fallback chart", "bms"), hashes.Sha256, hashes.Md5, 7),
            });

            bool found = source.HasChartForTableEntry(new BmsTableEntry { Sha256 = hashes.Sha256, Md5 = hashes.Md5 }, out BmsChartSummary? summary);

            Assert.That(found, Is.True);
            Assert.That(summary, Is.Not.Null, "a fallback projection hit must populate the summary");
            Assert.That(summary!.Title, Is.EqualTo("Fallback chart"));
            Assert.That(summary.KeyCount, Is.EqualTo(7));
        }

        [Test]
        public void TestBackbeatEnabledChangeOnlyRebuildsBackbeatSource()
        {
            Assert.That(BmsBmsSongSelect.ShouldRebuildForBackbeatEnabledChange(BmsLibrarySource.Local), Is.False);
            Assert.That(BmsBmsSongSelect.ShouldRebuildForBackbeatEnabledChange(BmsLibrarySource.Backbeat), Is.True);
        }

        [Test]
        public void TestBackbeatRefreshRebuildsOnlyUnavailableBackbeatSource()
        {
            Assert.That(BmsBmsSongSelect.ShouldRebuildUnavailableBackbeatOnRefresh(BmsLibrarySource.Backbeat, activeSourceAvailable: false), Is.True);
            Assert.That(BmsBmsSongSelect.ShouldRebuildUnavailableBackbeatOnRefresh(BmsLibrarySource.Backbeat, activeSourceAvailable: true), Is.False);
            Assert.That(BmsBmsSongSelect.ShouldRebuildUnavailableBackbeatOnRefresh(BmsLibrarySource.Local, activeSourceAvailable: false), Is.False);
        }

        [TestCase(false, false, false, false, false)]
        [TestCase(true, false, false, false, true)]
        [TestCase(true, false, true, false, true)]
        [TestCase(true, false, false, true, false)]
        [TestCase(true, false, true, true, true)]
        [TestCase(true, true, true, true, false)]
        public void TestDuplicateBackbeatSyncRequestsAreSkipped(bool running, bool cancelled, bool runningForced, bool requestedForce, bool expectedSkip)
        {
            Assert.That(BmsBmsSongSelect.ShouldSkipBackbeatSyncRequest(running, cancelled, runningForced, requestedForce), Is.EqualTo(expectedSkip));
        }

        private sealed class EmptyBackbeatSource : IBackbeatContentSource
        {
            public System.Collections.Generic.IReadOnlyList<BackbeatBundleEntry> EnumerateBmsBundles()
                => System.Array.Empty<BackbeatBundleEntry>();

            public BackbeatBmsChart? TryOpenChart(string bundleId) => null;
        }
    }
}
