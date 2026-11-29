// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Skills;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.Dan;
using osu.Game.EzOsuGame.Skills.Mina;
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

                store.WriteBeatmapMsd(stored_hash, new EzMinaSkillAxisData(10, 1, 2, 3, 4, 5, 6, 7));

                var first = provider.GetBeatmapSkillsForHashes([stored_hash, initially_missing_hash], EzAnalysisSystem.Mina);

                Assert.That(first.Keys, Is.EquivalentTo(new[] { stored_hash }));
                Assert.That(first[stored_hash][EzMinaSkillAxis.Overall.ToMetaId()], Is.EqualTo(10).Within(1e-9));

                store.WriteBeatmapMsd(initially_missing_hash, new EzMinaSkillAxisData(12, 2, 3, 4, 5, 6, 7, 8));

                var stillCached = provider.GetBeatmapSkillsForHashes([stored_hash, initially_missing_hash], EzAnalysisSystem.Mina);
                Assert.That(stillCached.Keys, Is.EquivalentTo(new[] { stored_hash }));

                provider.InvalidateSongSelectSkillFilters();
                var refreshed = provider.GetBeatmapSkillsForHashes([stored_hash, initially_missing_hash], EzAnalysisSystem.Mina);

                Assert.That(refreshed.Keys, Is.EquivalentTo(new[] { stored_hash, initially_missing_hash }));
                Assert.That(refreshed[initially_missing_hash][EzMinaSkillAxis.Overall.ToMetaId()], Is.EqualTo(12).Within(1e-9));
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
