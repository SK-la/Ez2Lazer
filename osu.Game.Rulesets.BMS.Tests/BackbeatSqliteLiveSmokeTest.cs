// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BackbeatSqliteLiveSmokeTest
    {
        [Test]
        public void TestConfiguredStoreCanBeReadWithoutWriting()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("EZ2LAZER_BACKBEAT_SQLITE_SMOKE"), "1", StringComparison.Ordinal))
                Assert.Ignore("Set EZ2LAZER_BACKBEAT_SQLITE_SMOKE=1 to run the opt-in live Backbeat SQLite smoke test.");

            string configDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "backbeat");
            string configPath = Path.Combine(configDirectory, "backbeat.toml");
            Assert.That(File.Exists(configPath), Is.True, "Backbeat configuration should exist before running this opt-in test.");

            using BackbeatSqliteStoreReader reader = BackbeatSqliteStoreReader.OpenFromEnvironment();
            IReadOnlyList<BackbeatBundleEntry> bundles = reader.EnumerateBmsBundles();
            Assert.That(bundles, Is.Not.Empty, "the configured store should contain at least one BMS-family bundle");

            BackbeatBmsChart? chart = reader.TryOpenChart(bundles[0].BundleId);
            Assert.That(chart, Is.Not.Null);
            Assert.That(chart!.ChartData.Length, Is.GreaterThan(0));

            string[] sampleIds = bundles.Take(50).Select(bundle => bundle.BundleId).ToArray();
            IReadOnlyDictionary<string, BmsChartMetadata> metadata = reader.ReadChartMetadata(sampleIds);
            Assert.That(metadata, Is.Not.Empty);

            TestContext.Out.WriteLine($"C# read-only Backbeat smoke test: {bundles.Count} BMS bundles, first chart {bundles[0].BundleId}, {chart.ChartData.Length} chart bytes, {metadata.Count}/50 metadata rows.");
            BmsChartMetadata firstMetadata = metadata[bundles[0].BundleId];

            TestContext.Out.WriteLine($"first metadata: title={firstMetadata.Title}, artist={firstMetadata.Artist}, level={firstMetadata.PlayLevel}, bpm={firstMetadata.Bpm}, notes={firstMetadata.TotalNotes}, keys={firstMetadata.KeyCount}, preview={firstMetadata.PreviewTime}, stage='{firstMetadata.StageFile}', back='{firstMetadata.BackBmpFile}'");
        }
    }
}
