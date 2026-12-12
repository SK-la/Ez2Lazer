// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps.Persistence;
using osu.Game.Scoring;
using osu.Game.Tests.Database;

namespace osu.Game.Rulesets.BMS.Tests.Backbeat
{
    [TestFixture]
    public class BmsBackbeatRealmBeatmapStoreTest : RealmTest
    {
        [Test]
        public void TestVirtualBeatmapAnchorsStandardLocalScoreWithoutCreatingBeatmapSet()
        {
            RunTestWithRealm((realm, _) =>
            {
                var bmsRuleset = new BMSRuleset().RulesetInfo;
                realm.Write(r => r.Add(bmsRuleset, update: true));

                var bundle = new BmsBackbeatBundle(
                    "bundle-score",
                    "12" + new string('3', 62),
                    "assets-score",
                    "chart.bms",
                    "bms",
                    "Score anchor");
                BmsChartSummary summary = BmsBackbeatChartSummaryFactory.FromBundle(bundle);
                BeatmapInfo detached = BmsBackbeatRealmBeatmapStore.Ensure(realm, summary, bmsRuleset, "content-md5");

                Assert.That(detached.BeatmapSet, Is.Null);

                realm.Write(r =>
                {
                    BeatmapInfo managedBeatmap = r.Find<BeatmapInfo>(summary.BeatmapId)!;
                    RulesetInfo managedRuleset = r.Find<RulesetInfo>(bmsRuleset.ShortName)!;
                    r.Add(new ScoreInfo(managedBeatmap, managedRuleset)
                    {
                        BeatmapHash = detached.Hash,
                    });
                });

                realm.Run(r =>
                {
                    BeatmapInfo managedBeatmap = r.Find<BeatmapInfo>(summary.BeatmapId)!;
                    ScoreInfo score = r.All<ScoreInfo>().Single();
                    List<BeatmapSetInfo> sets = r.All<BeatmapSetInfo>().ToList();

                    Assert.Multiple(() =>
                    {
                        Assert.That(managedBeatmap.BeatmapSet, Is.Null);
                        Assert.That(score.BeatmapInfo?.ID, Is.EqualTo(summary.BeatmapId));
                        Assert.That(score.BeatmapHash, Is.EqualTo(summary.Source!.ScoreHash));
                        Assert.That(sets.SelectMany(set => set.Beatmaps).Any(beatmap => beatmap.ID == summary.BeatmapId), Is.False);
                    });
                });
            });
        }
    }
}
