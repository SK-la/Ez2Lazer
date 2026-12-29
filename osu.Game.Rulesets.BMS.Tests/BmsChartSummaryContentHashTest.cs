// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsChartSummaryContentHashTest
    {
        [Test]
        public void TestChartSummaryIncludesStableContentHash()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"bms-index-content-hash-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var repository = new BmsLibraryIndexRepository(Path.Combine(tempDir, BmsStoragePaths.INDEX_DATABASE_FILE));
                var chart = new BMSChartCache
                {
                    FolderPath = tempDir,
                    FileName = "content.bms",
                    Title = "Content Hash Chart",
                    ContentMd5 = "0123456789abcdef0123456789abcdef",
                    ContentSha256 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                    KeyCount = 7,
                    TotalNotes = 100,
                    Bpm = 150,
                };
                BmsChartIdentity identity = BmsChartIdentity.Create(chart.FullPath, chart.FolderPath);
                repository.UpsertChart(chart, identity.BeatmapId, identity.PathKey);

                BmsChartSummaryPage page = repository.GetChartSummaries(new BmsChartQuery(), null, 10);

                Assert.That(page.Items, Has.Count.EqualTo(1));
                Assert.That(page.Items[0].ContentHash, Is.EqualTo(chart.ContentSha256));
                Assert.That(repository.TryGetChartSummaryByPathKey(identity.PathKey, out var byPath), Is.True);
                Assert.That(byPath.ContentHash, Is.EqualTo(chart.ContentSha256));
                Assert.That(repository.TryGetChartSummaryByContentHash(chart.ContentSha256, out var byHash), Is.True);
                Assert.That(byHash.ContentHash, Is.EqualTo(chart.ContentSha256));
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
