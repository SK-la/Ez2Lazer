// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Screens.Select;

namespace osu.Game.Tests.EzOsuGame.Screens.Select
{
    [TestFixture]
    public class EzSongSelectQueryPipelineTest
    {
        private sealed record TestEntry(
            string Title,
            string Artist,
            string GroupPath,
            int PlayLevel,
            int KeyCount,
            bool IsOwned,
            bool HasDownloadSource,
            bool IsDirectory,
            EzSongSelectMetrics Metrics,
            EzSongSelectClearStatus ClearStatus) : IEzSongSelectEntry;

        private sealed class TestProviders : IEzSongSelectMetricsProvider<TestEntry>, IEzSongSelectClearStatusProvider<TestEntry>
        {
            public EzSongSelectMetrics GetMetrics(TestEntry item) => item.Metrics;

            public EzSongSelectClearStatus GetClearStatus(TestEntry item) => item.ClearStatus;
        }

        [Test]
        public void Pipeline_filters_by_keyword_ownership_clear_rank_metrics_and_custom_dimensions()
        {
            var providers = new TestProviders();
            var entries = new[]
            {
                new TestEntry("Dir", string.Empty, "/", 0, 0, true, false, true, default, EzSongSelectClearStatus.UNPLAYED),
                new TestEntry("Alpha", "Composer A", "/a", 10, 7, true, false, false,
                    new EzSongSelectMetrics(8.2, 310, 180, 1200, 120_000),
                    new EzSongSelectClearStatus(4, "Hard", true)),
                new TestEntry("Beta", "Composer B", "/b", 5, 4, true, false, false,
                    new EzSongSelectMetrics(3.5, 90, 125, 450, 90_000),
                    new EzSongSelectClearStatus(1, "Failed", false)),
                new TestEntry("Gamma", "Composer C", "/c", 11, 7, false, true, false,
                    default, EzSongSelectClearStatus.UNPLAYED),
            };

            var state = new EzSongSelectFilterState
            {
                Ownership = EzSongSelectOwnershipFilter.UnownedOnly,
            };

            var unowned = EzSongSelectQueryPipeline.Filter(entries, state, providers, providers);
            Assert.That(unowned.Where(e => !e.IsDirectory).Select(e => e.Title), Is.EqualTo(new[] { "Gamma" }));

            state.Clear();
            state.Keyword = "composer";
            state.MinClearRank = 3;
            state.Metrics.MinStar = 7.0;
            state.Metrics.MinBpm = 160;
            state.Metrics.MinNoteCount = 1000;

            var key7Dim = new EzSongSelectFilterDimension<TestEntry>("key7", "7K", e => e.KeyCount == 7);
            var matched = EzSongSelectQueryPipeline.Filter(entries, state, providers, providers, new[] { key7Dim });

            Assert.That(matched.Where(e => !e.IsDirectory).Select(e => e.Title), Is.EqualTo(new[] { "Alpha" }));
        }

        [Test]
        public void Pipeline_sorts_and_groups_entries_keeping_directories_first()
        {
            var entries = new[]
            {
                new TestEntry("Zeta", "B", "/z", 4, 7, true, false, false, new EzSongSelectMetrics(3.0, null, 120, 300), new EzSongSelectClearStatus(2, "Clear", true)),
                new TestEntry("Folder", string.Empty, "/", 0, 0, true, false, true, default, EzSongSelectClearStatus.UNPLAYED),
                new TestEntry("Alpha", "A", "/a", 11, 7, true, false, false, new EzSongSelectMetrics(9.5, null, 200, 1500), new EzSongSelectClearStatus(5, "Full Combo", true)),
            };

            var byStarDesc = EzSongSelectSortDescriptor<TestEntry>.ByNumber("sr", "Star Rating", e => e.Metrics.StarRating ?? -1, descending: true);
            var sorted = EzSongSelectQueryPipeline.Sort(entries, byStarDesc);

            Assert.That(sorted.Select(e => e.Title), Is.EqualTo(new[] { "Folder", "Alpha", "Zeta" }));

            var byClear = new EzSongSelectGroupDescriptor<TestEntry>("clear", "Clear", e => (-e.ClearStatus.Rank, e.ClearStatus.Label));
            var groups = EzSongSelectQueryPipeline.Group(entries, byClear);

            Assert.That(groups.Select(g => g.Label), Is.EqualTo(new[] { "Full Combo", "Clear" }));
        }

        [Test]
        public void Collection_progress_summary_computes_ownership_and_clear_ratios()
        {
            var providers = new TestProviders();
            var entries = new[]
            {
                new TestEntry("A", "A", "/", 10, 7, true, false, false, default, new EzSongSelectClearStatus(4, "Hard", true)),
                new TestEntry("B", "B", "/", 10, 7, true, false, false, default, new EzSongSelectClearStatus(1, "Failed", false)),
                new TestEntry("C", "C", "/", 10, 7, false, true, false, default, EzSongSelectClearStatus.UNPLAYED),
                new TestEntry("D", "D", "/", 10, 7, false, false, false, default, EzSongSelectClearStatus.UNPLAYED),
            };

            var summary = EzCollectionProgressSummary.Compute(entries, providers);

            Assert.Multiple(() =>
            {
                Assert.That(summary.TotalEntries, Is.EqualTo(4));
                Assert.That(summary.OwnedCount, Is.EqualTo(2));
                Assert.That(summary.MissingCount, Is.EqualTo(2));
                Assert.That(summary.DownloadableMissingCount, Is.EqualTo(1));
                Assert.That(summary.ClearedCount, Is.EqualTo(1));
                Assert.That(summary.OwnershipRatio, Is.EqualTo(0.5).Within(1e-6));
                Assert.That(summary.ClearRatio, Is.EqualTo(0.5).Within(1e-6));
                Assert.That(summary.FormatCompactBadge(), Does.Contain("2/4 owned"));
                Assert.That(summary.FormatCompactBadge(), Does.Contain("1/2 clear (50%)"));
                Assert.That(summary.FormatCompactBadge(), Does.Contain("1 dl"));
            });
        }

        [Test]
        public void Generic_filter_preset_store_persists_and_restores_state_with_extension()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"ez-select-presets-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var store = new EzSongSelectFilterPresetStore<string>(Path.Combine(tempDir, "presets.json"));
                var state = new EzSongSelectFilterState
                {
                    Keyword = "boss",
                    Ownership = EzSongSelectOwnershipFilter.OwnedOnly,
                    MinClearRank = 3,
                    Metrics =
                    {
                        MinStar = 8.0,
                        MaxBpm = 220,
                    },
                };

                store.Save(EzSongSelectFilterPreset<string>.Capture("Boss Charts", state, "7K"));

                var loaded = store.LoadAll();
                Assert.That(loaded.Count, Is.EqualTo(1));
                Assert.That(loaded[0].Extension, Is.EqualTo("7K"));

                var restored = new EzSongSelectFilterState();
                loaded[0].ApplyTo(restored);

                Assert.Multiple(() =>
                {
                    Assert.That(restored.Keyword, Is.EqualTo("boss"));
                    Assert.That(restored.Ownership, Is.EqualTo(EzSongSelectOwnershipFilter.OwnedOnly));
                    Assert.That(restored.MinClearRank, Is.EqualTo(3));
                    Assert.That(restored.Metrics.MinStar, Is.EqualTo(8.0));
                    Assert.That(restored.Metrics.MaxBpm, Is.EqualTo(220));
                });

                Assert.That(store.Delete("Boss Charts"), Is.True);
                Assert.That(store.LoadAll(), Is.Empty);
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void Corrupt_filter_preset_file_is_not_wiped_by_save_or_delete()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ez-select-presets-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string path = Path.Combine(tempDir, "presets.json");
                var store = new EzSongSelectFilterPresetStore<string>(path);
                store.Save(EzSongSelectFilterPreset<string>.Capture("Keep", new EzSongSelectFilterState { Keyword = "keep" }, "7K"));

                string[] leftovers = Directory.GetFiles(tempDir, "*.tmp");
                Assert.That(leftovers, Is.Empty);
                Assert.That(store.LoadAll().Count, Is.EqualTo(1));

                const string corrupt = "{ not json";
                File.WriteAllText(path, corrupt);

                Assert.That(store.LoadAll(), Is.Empty);
                Assert.Throws<InvalidDataException>(() => store.Save(EzSongSelectFilterPreset<string>.Capture("Other", new EzSongSelectFilterState(), "5K")));
                Assert.That(File.ReadAllText(path), Is.EqualTo(corrupt));

                Assert.Throws<InvalidDataException>(() => store.Delete("Keep"));
                Assert.That(File.ReadAllText(path), Is.EqualTo(corrupt));
                Assert.That(Directory.GetFiles(tempDir, "*.tmp"), Is.Empty);

                File.WriteAllText(path, "null");
                Assert.Throws<InvalidDataException>(() => store.Save(EzSongSelectFilterPreset<string>.Capture("Other", new EzSongSelectFilterState(), "5K")));
                Assert.That(File.ReadAllText(path), Is.EqualTo("null"));
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch
                {
                }
            }
        }
    }
}
