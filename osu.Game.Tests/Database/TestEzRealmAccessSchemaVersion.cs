// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Models;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using Realms;
using Realms.Schema;

namespace osu.Game.Tests.Database
{
    [TestFixture]
    public class TestEzRealmAccessSchemaVersion : RealmTest
    {
        [Test]
        public void TestOpensWithEzFileSchemaVersion()
        {
            RunTestWithRealm((realm, _) =>
            {
                realm.Run(r =>
                {
                    Assert.That(r.Config.SchemaVersion, Is.EqualTo(RealmAccess.EzFileSchemaVersion));
                    var ruleset = CreateRuleset();
                    var beatmap = new BeatmapInfo(ruleset) { Hash = "dan-mode-default-fixture" };
                    var defaultScore = new ScoreInfo(beatmap, ruleset);
                    var danScore = new ScoreInfo(beatmap, ruleset) { DanMode = true };
                    r.Write(() =>
                    {
                        r.Add(ruleset);
                        r.Add(beatmap);
                        r.Add(defaultScore);
                        r.Add(danScore);
                    });
                    Assert.That(r.Find<ScoreInfo>(defaultScore.ID)?.DanMode, Is.False);
                    Assert.That(r.Find<ScoreInfo>(danScore.ID)?.DanMode, Is.True);
                });
            });
        }

        [Test]
        public void Upgrading_v12_score_keeps_dan_mode_default_false()
        {
            RunTestWithRealm((_, storage) =>
            {
                const string filename = "synthetic-v12-score-fixture";
                ulong v12SchemaVersion = (ulong)(RealmAccess.UpstreamSchemaVersion * 1000 + 12);
                Guid scoreId = Guid.Empty;
                string path = storage.GetFullPath($"{filename}.realm", true);

                var schema = new RealmSchema.Builder();
                foreach (Type type in scoreSchemaTypes())
                    schema.Add(type);
                var previousSchema = removeDanMode(schema);

                var previousConfiguration = new RealmConfiguration(path)
                {
                    SchemaVersion = v12SchemaVersion,
                    Schema = previousSchema,
                };

                using (var previous = Realm.GetInstance(previousConfiguration))
                {
                    previous.Write(() =>
                    {
                        var ruleset = new RulesetInfo("osu", "osu!", string.Empty, 0);
                        var beatmap = new BeatmapInfo(ruleset)
                        {
                            Hash = "v12-beatmap-hash",
                            MD5Hash = "v12-beatmap-md5",
                        };
                        var score = new ScoreInfo(beatmap, ruleset)
                        {
                            Hash = "v12-score-hash",
                            TotalScore = 123456,
                        };
                        scoreId = score.ID;
                        previous.Add(ruleset);
                        previous.Add(beatmap);
                        previous.Add(score);
                    });
                }

                using var migrated = new RealmAccess(storage, filename, useDevelopmentVersionedFilenames: false);
                migrated.Run(r =>
                {
                    Assert.That(r.Config.SchemaVersion, Is.EqualTo(RealmAccess.EzFileSchemaVersion));
                    var score = r.Find<ScoreInfo>(scoreId);
                    Assert.That(score, Is.Not.Null);
                    Assert.That(score!.DanMode, Is.False);
                    Assert.That(score.Hash, Is.EqualTo("v12-score-hash"));
                    Assert.That(score.TotalScore, Is.EqualTo(123456));
                });
            });
        }

        private static IEnumerable<Type> scoreSchemaTypes()
        {
            yield return typeof(ScoreInfo);
            yield return typeof(BeatmapInfo);
            yield return typeof(BeatmapSetInfo);
            yield return typeof(BeatmapDifficulty);
            yield return typeof(BeatmapMetadata);
            yield return typeof(BeatmapUserSettings);
            yield return typeof(EzRatingData);
            yield return typeof(RulesetInfo);
            yield return typeof(RealmNamedFileUsage);
            yield return typeof(RealmFile);
            yield return typeof(RealmUser);
        }

        private static RealmSchema removeDanMode(RealmSchema.Builder schema)
        {
            var score = schema["Score"].GetBuilder();

            Assert.That(score.Remove(nameof(ScoreInfo.DanMode)), Is.True);
            Assert.That(schema.Remove("Score"), Is.True);
            schema.Add(score.Build());
            return schema.Build();
        }

        /// <summary>
        /// ez v11 重排：旧枚举值（0..9）必须映射到重排后的新值，负值（未设置）保持。
        /// </summary>
        [TestCase(-1, -1)]
        [TestCase(0, (int)EzEnumJudgeMode.Lazer)]
        [TestCase(1, (int)EzEnumJudgeMode.EZ2AC)]
        [TestCase(2, (int)EzEnumJudgeMode.O2Jam)]
        [TestCase(3, (int)EzEnumJudgeMode.IIDX_HD)]
        [TestCase(4, (int)EzEnumJudgeMode.LR2_HD)]
        [TestCase(5, (int)EzEnumJudgeMode.Raja_NM)]
        [TestCase(6, (int)EzEnumJudgeMode.Malody_E)]
        [TestCase(7, (int)EzEnumJudgeMode.Malody_B)]
        [TestCase(8, RealmAccess.LEGACY_CLASSIC_JUDGE_MODE)]
        [TestCase(9, (int)EzEnumJudgeMode.StableClassic)]
        public void TestRemapEzJudgeMode(int oldValue, int expected) => Assert.That(RealmAccess.RemapEzJudgeMode(oldValue), Is.EqualTo(expected));

        /// <summary>
        /// ez v11 重排：血量档旧枚举值（0..7）→ 新值，负值保持。
        /// </summary>
        [TestCase(-1, -1)]
        [TestCase(0, (int)EzEnumHealthMode.Lazer)]
        [TestCase(1, (int)EzEnumHealthMode.O2JamEasy)]
        [TestCase(2, (int)EzEnumHealthMode.O2JamNormal)]
        [TestCase(3, (int)EzEnumHealthMode.O2JamHard)]
        [TestCase(4, (int)EzEnumHealthMode.Ez2Ac)]
        [TestCase(5, (int)EzEnumHealthMode.IIDX_HD)]
        [TestCase(6, (int)EzEnumHealthMode.LR2_HD)]
        [TestCase(7, (int)EzEnumHealthMode.Raja_HD)]
        public void TestRemapEzHealthMode(int oldValue, int expected) => Assert.That(RealmAccess.RemapEzHealthMode(oldValue), Is.EqualTo(expected));
    }
}
