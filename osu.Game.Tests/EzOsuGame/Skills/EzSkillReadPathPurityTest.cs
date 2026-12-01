// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.PPP;
using osu.Game.Tests.Database;

namespace osu.Game.Tests.EzOsuGame.Skills
{
    /// <summary>
    /// The read paths must not persist. Durable rows are owned by BDSP, <see cref="BeatmapUpdater"/> and the
    /// manual recompute, so a HUD read that computes a value has to keep it in memory.
    /// </summary>
    [TestFixture]
    public class EzSkillReadPathPurityTest : RealmTest
    {
        [Test]
        public void Batch_skill_axis_reads_memoize_values_and_misses_until_invalidated()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var provider = new EzSkillProvider(store, new EzPlayerSkillStore(storage));
                const string stored_hash = "batch-axis-stored";
                const string initially_missing_hash = "batch-axis-missing";
                string axisId = EzMinaSkillAxis.Overall.ToMetaId();
                string[] hashes = [stored_hash, initially_missing_hash];

                store.WriteBeatmapMsd(stored_hash, new EzMinaSkillAxisData(10, 1, 2, 3, 4, 5, 6, 7));

                var first = provider.GetBeatmapSkillsForHashes(hashes, EzAnalysisSystem.Mina, 3, [axisId]);

                Assert.That(first.Keys, Is.EquivalentTo(new[] { stored_hash }));
                Assert.That(first[stored_hash][axisId], Is.EqualTo(10).Within(1e-9));

                store.WriteBeatmapMsd(initially_missing_hash, new EzMinaSkillAxisData(12, 2, 3, 4, 5, 6, 7, 8));

                var stillCached = provider.GetBeatmapSkillsForHashes(hashes, EzAnalysisSystem.Mina, 3, [axisId]);
                Assert.That(stillCached.Keys, Is.EquivalentTo(new[] { stored_hash }));

                provider.InvalidateSongSelectSkillFilters();
                var refreshed = provider.GetBeatmapSkillsForHashes(hashes, EzAnalysisSystem.Mina, 3, [axisId]);

                Assert.That(refreshed.Keys, Is.EquivalentTo(new[] { stored_hash, initially_missing_hash }));
                Assert.That(refreshed[initially_missing_hash][axisId], Is.EqualTo(12).Within(1e-9));
            });
        }

        [Test]
        public async Task Panel_tag_axis_reads_batch_per_system_ruleset_and_axis_set()
        {
            var batches = new List<(EzAnalysisSystem System, int RulesetOnlineId, string[] Hashes, string[] AxisIds)>();
            object batchLock = new object();
            var batcher = new EzSkillTagAxisReadBatcher((hashes, system, rulesetOnlineId, axisIds) =>
            {
                lock (batchLock)
                    batches.Add((system, rulesetOnlineId, hashes, axisIds));

                return hashes.ToDictionary(
                    static hash => hash,
                    hash => (IReadOnlyDictionary<string, double>)new Dictionary<string, double>
                    {
                        [axisIds[0]] = hash.Length,
                    },
                    StringComparer.Ordinal);
            }, batchWindowMilliseconds: 30);

            string minaAxis = EzMinaSkillAxis.Overall.ToMetaId();
            const string alternate_axis = "alternate-axis";
            var minaFirst = batcher.ReadAsync("tag-first", EzAnalysisSystem.Mina, 3, [minaAxis], CancellationToken.None);
            var minaSecond = batcher.ReadAsync("tag-second", EzAnalysisSystem.Mina, 3, [minaAxis], CancellationToken.None);
            var differentRuleset = batcher.ReadAsync("tag-other-ruleset", EzAnalysisSystem.Mina, 4, [minaAxis], CancellationToken.None);
            var differentAxisSet = batcher.ReadAsync("tag-other-axes", EzAnalysisSystem.Mina, 3, [alternate_axis], CancellationToken.None);
            var lnAxes = batcher.ReadAsync("tag-ln", EzAnalysisSystem.CSI, 3, [EzManiaLNAxis.Density.ToId()], CancellationToken.None);

            var results = await Task.WhenAll(minaFirst, minaSecond, differentRuleset, differentAxisSet, lnAxes);

            Assert.That(results[0][minaAxis], Is.EqualTo("tag-first".Length));
            Assert.That(results[1][minaAxis], Is.EqualTo("tag-second".Length));
            Assert.That(results[2][minaAxis], Is.EqualTo("tag-other-ruleset".Length));
            Assert.That(results[3][alternate_axis], Is.EqualTo("tag-other-axes".Length));
            Assert.That(batches, Has.Count.EqualTo(4));
            Assert.That(
                batches.Single(batch => batch.System == EzAnalysisSystem.Mina
                                        && batch.RulesetOnlineId == 3
                                        && batch.AxisIds.SequenceEqual(new[] { minaAxis })).Hashes,
                Is.EquivalentTo(new[] { "tag-first", "tag-second" }));
            Assert.That(
                batches.Single(batch => batch.System == EzAnalysisSystem.Mina && batch.RulesetOnlineId == 4).Hashes,
                Is.EquivalentTo(new[] { "tag-other-ruleset" }));
            Assert.That(
                batches.Single(batch => batch.System == EzAnalysisSystem.Mina
                                        && batch.AxisIds.SequenceEqual(new[] { alternate_axis })).Hashes,
                Is.EquivalentTo(new[] { "tag-other-axes" }));
            Assert.That(
                batches.Single(static batch => batch.System == EzAnalysisSystem.CSI).Hashes,
                Is.EquivalentTo(new[] { "tag-ln" }));
        }

        [Test]
        public async Task Cancelled_panel_tag_read_is_excluded_from_the_batch()
        {
            string[]? readHashes = null;
            var batcher = new EzSkillTagAxisReadBatcher((hashes, _, _, _) =>
            {
                readHashes = hashes;
                return hashes.ToDictionary(
                    static hash => hash,
                    static _ => (IReadOnlyDictionary<string, double>)new Dictionary<string, double>(),
                    StringComparer.Ordinal);
            }, batchWindowMilliseconds: 30);
            using var cancellationSource = new CancellationTokenSource();

            var cancelled = batcher.ReadAsync("tag-cancelled", EzAnalysisSystem.Mina, 3, [EzMinaSkillAxis.Overall.ToMetaId()], cancellationSource.Token);
            var active = batcher.ReadAsync("tag-active", EzAnalysisSystem.Mina, 3, [EzMinaSkillAxis.Overall.ToMetaId()], CancellationToken.None);
            await cancellationSource.CancelAsync();

            await Assert.ThrowsAsync<TaskCanceledException>(async () => { await cancelled; });
            await active;

            Assert.That(readHashes, Is.EqualTo(new[] { "tag-active" }));
        }

        [Test]
        public void Small_CSI_axis_reads_keep_misses_scoped_to_the_requested_axes()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var provider = new EzSkillProvider(store, new EzPlayerSkillStore(storage));
                const string hash = "partial-csi-axis-stored";
                const string regular_axis_id = "rc_ln";
                string lnAxisId = EzManiaLNAxis.Density.ToId();

                store.WriteBeatmapSystemSkills(hash, EzAnalysisSystem.CSI, new Dictionary<string, double>
                {
                    [regular_axis_id] = 0.95,
                }, rulesetOnlineId: 3);

                Assert.That(provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.CSI, 3, [lnAxisId]), Is.Empty);

                var regularAxes = provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.CSI, 3, [regular_axis_id]);
                Assert.That(regularAxes[hash].Keys, Is.EquivalentTo(new[] { regular_axis_id }));
                Assert.That(regularAxes[hash][regular_axis_id], Is.EqualTo(0.95).Within(1e-9));

                store.WriteBeatmapSystemSkills(hash, EzAnalysisSystem.CSI, new Dictionary<string, double>
                {
                    [regular_axis_id] = 0.95,
                    [lnAxisId] = 0.75,
                }, rulesetOnlineId: 3);

                Assert.That(provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.CSI, 3, [lnAxisId]), Is.Empty);

                provider.InvalidateSongSelectSkillFilters();

                var lnAxes = provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.CSI, 3, [lnAxisId]);
                Assert.That(lnAxes[hash].Keys, Is.EquivalentTo(new[] { lnAxisId }));
                Assert.That(lnAxes[hash][lnAxisId], Is.EqualTo(0.75).Within(1e-9));

                var both = provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.CSI, 3, [regular_axis_id, lnAxisId]);
                Assert.That(both[hash].Keys, Is.EquivalentTo(new[] { regular_axis_id, lnAxisId }));

                var cachedLnAxes = provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.CSI, 3, [lnAxisId]);
                Assert.That(cachedLnAxes[hash].Keys, Is.EquivalentTo(new[] { lnAxisId }));
            });
        }

        [Test]
        public void Backfilling_chart_axes_replaces_stale_values_and_invalidates_both_axis_caches()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var provider = new EzSkillProvider(store, new EzPlayerSkillStore(storage));
                const string hash = "backfilled-axes";
                const string stale_axis_id = "jump_aim";
                const string current_star_axis_id = "star_rating";
                const int osu_ruleset_id = 0;
                const int mania_ruleset_id = 3;
                Guid beatmapId = Guid.NewGuid();

                store.WriteBeatmapSystemSkills(hash, EzAnalysisSystem.PPP, new Dictionary<string, double>
                    {
                        [stale_axis_id] = 0.8,
                        [current_star_axis_id] = 4.2,
                    },
                    beatmapId,
                    skillVersions: new Dictionary<string, int>
                    {
                        [stale_axis_id] = EzPPPEngine.VERSION - 1,
                        [current_star_axis_id] = EzPPPEngine.VERSION,
                    },
                    rulesetOnlineId: osu_ruleset_id);

                realm.Write(r => r.Add(new EzBeatmapSkillValue
                {
                    BeatmapHash = hash,
                    BeatmapId = beatmapId,
                    SystemId = EzAnalysisSystem.PPP.ToStorageId(),
                    RulesetOnlineId = mania_ruleset_id,
                    SkillId = stale_axis_id,
                    Value = 8.8,
                    AlgorithmVersion = EzPPPEngine.VERSION,
                }));

                var beforeBatch = provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.PPP, osu_ruleset_id, [stale_axis_id, current_star_axis_id]);
                Assert.That(beforeBatch[hash].Keys, Is.EquivalentTo(new[] { current_star_axis_id }));
                Assert.That(provider.GetBeatmapSkillAxisForHashes([hash], EzAnalysisSystem.PPP, stale_axis_id, osu_ruleset_id), Is.Empty);

                var updated = store.BackfillBeatmapAnalysisAxes(hash, beatmapId, osu_ruleset_id, new Dictionary<EzAnalysisSystem, IReadOnlyDictionary<string, double>>
                {
                    [EzAnalysisSystem.PPP] = new Dictionary<string, double>
                    {
                        [stale_axis_id] = 1.5,
                    },
                });

                Assert.That(updated, Is.EquivalentTo(new[] { EzAnalysisSystem.PPP }));

                provider.InvalidateBeatmapSkillAxes(hash, osu_ruleset_id, [EzAnalysisSystem.PPP]);

                var refreshedBatch = provider.GetBeatmapSkillsForHashes([hash], EzAnalysisSystem.PPP, osu_ruleset_id, [stale_axis_id, current_star_axis_id]);
                Assert.That(refreshedBatch[hash][stale_axis_id], Is.EqualTo(1.5).Within(1e-9));
                Assert.That(refreshedBatch[hash][current_star_axis_id], Is.EqualTo(4.2).Within(1e-9));

                var refreshedAxis = provider.GetBeatmapSkillAxisForHashes([hash], EzAnalysisSystem.PPP, stale_axis_id, osu_ruleset_id);
                Assert.That(refreshedAxis[hash], Is.EqualTo(1.5).Within(1e-9));

                var otherRuleset = store.GetBeatmapSkills(hash, EzAnalysisSystem.PPP, mania_ruleset_id);
                Assert.That(otherRuleset[stale_axis_id], Is.EqualTo(8.8).Within(1e-9));
            });
        }

        [Test]
        public void Large_CSI_axis_read_batches_only_the_requested_LN_axes()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var provider = new EzSkillProvider(store, new EzPlayerSkillStore(storage));
                const string stored_hash = "large-csi-axis-stored";

                store.WriteBeatmapSystemSkills(stored_hash, EzAnalysisSystem.CSI, new Dictionary<string, double>
                {
                    [EzManiaLNAxis.Density.ToId()] = 0.75,
                    ["rc_ln"] = 0.95,
                }, rulesetOnlineId: 3);

                var hashes = Enumerable.Range(0, 1024).Select(static i => $"large-csi-axis-miss-{i}").Append(stored_hash);
                var result = provider.GetBeatmapSkillsForHashes(hashes, EzAnalysisSystem.CSI, 3, [EzManiaLNAxis.Density.ToId()]);

                Assert.That(result.Keys, Is.EquivalentTo(new[] { stored_hash }));
                Assert.That(result[stored_hash].Keys, Is.EquivalentTo(new[] { EzManiaLNAxis.Density.ToId() }));
                Assert.That(result[stored_hash][EzManiaLNAxis.Density.ToId()], Is.EqualTo(0.75).Within(1e-9));
            });
        }

        [Test]
        public void Computing_skillsets_on_a_read_does_not_write_verdicts()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var playerStore = new EzPlayerSkillStore(storage);
                var provider = new EzSkillProvider(store, playerStore);

                // No cached verdicts and no clears: the read computes a miss and must leave the table empty.
                var verdicts = provider.GetDanSkillsets("pure-read-user", 4, EzDanSide.Rc.ToId());

                Assert.That(verdicts, Is.Empty);
                Assert.That(playerStore.HasDanSkillsetCache("pure-read-user", 4, EzDanSide.Rc.ToId()), Is.False);
                Assert.That(playerStore.GetDanEstimate("pure-read-user", 4, EzDanSide.Rc.ToId()), Is.Null);
            });
        }

        [Test]
        public void Repeated_skillset_reads_use_the_session_memo_not_the_store()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var playerStore = new EzPlayerSkillStore(storage);
                var provider = new EzSkillProvider(store, playerStore);

                var first = provider.GetDanSkillsets("memo-user", 4, EzDanSide.Ln.ToId());
                var second = provider.GetDanSkillsets("memo-user", 4, EzDanSide.Ln.ToId());

                Assert.That(second, Is.SameAs(first));
                Assert.That(playerStore.HasDanSkillsetCache("memo-user", 4, EzDanSide.Ln.ToId()), Is.False);
            });
        }

        [Test]
        public void Invalidating_the_skillset_memo_forces_a_recompute()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var playerStore = new EzPlayerSkillStore(storage);
                var provider = new EzSkillProvider(store, playerStore);

                var first = provider.GetDanSkillsets("memo-invalidate-user", 6, EzDanSide.Rc.ToId());
                provider.InvalidateDanSkillsets();
                var second = provider.GetDanSkillsets("memo-invalidate-user", 6, EzDanSide.Rc.ToId());

                Assert.That(second, Is.Not.SameAs(first));
                Assert.That(second.Count, Is.EqualTo(first.Count));
            });
        }

        [Test]
        public void Session_skillset_memo_is_per_side_and_keycount()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var playerStore = new EzPlayerSkillStore(storage);
                var provider = new EzSkillProvider(store, playerStore);

                var rc4 = provider.GetDanSkillsets("memo-key-user", 4, EzDanSide.Rc.ToId());
                var ln4 = provider.GetDanSkillsets("memo-key-user", 4, EzDanSide.Ln.ToId());
                var rc7 = provider.GetDanSkillsets("memo-key-user", 7, EzDanSide.Rc.ToId());

                // Different keys must not share one dictionary instance.
                Assert.That(ln4, Is.Not.SameAs(rc4));
                Assert.That(rc7, Is.Not.SameAs(rc4));

                Assert.That(playerStore.HasDanSkillsetCache("memo-key-user", 4, EzDanSide.Rc.ToId()), Is.False);
                Assert.That(playerStore.HasDanSkillsetCache("memo-key-user", 4, EzDanSide.Ln.ToId()), Is.False);
                Assert.That(playerStore.HasDanSkillsetCache("memo-key-user", 7, EzDanSide.Rc.ToId()), Is.False);
            });
        }

        [Test]
        public void Reading_stored_skillsets_still_prefers_the_persisted_rows()
        {
            RunTestWithRealm((realm, storage) =>
            {
                var store = new EzChartSkillStore(realm);
                var playerStore = new EzPlayerSkillStore(storage);

                playerStore.WriteDanSkillsetVerdicts("persisted-user", 4, EzDanSide.Rc.ToId(), new Dictionary<string, EzDanSkillsetVerdict>
                {
                    [EzDanSkillsetBuckets.TECH] = new EzDanSkillsetVerdict(EzDanSkillsetBuckets.TECH, 8.0, "Dan", 3),
                });

                var provider = new EzSkillProvider(store, playerStore);
                var verdicts = provider.GetDanSkillsets("persisted-user", 4, EzDanSide.Rc.ToId());

                Assert.That(verdicts[EzDanSkillsetBuckets.TECH].RawDan, Is.EqualTo(8.0).Within(1e-9));
            });
        }
    }
}
