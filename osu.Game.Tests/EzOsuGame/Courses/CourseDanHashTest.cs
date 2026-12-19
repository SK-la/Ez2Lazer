// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseDanHashTest
    {
        [Test]
        public void ComputeIsDeterministicAndIndependentOfInputOrder()
        {
            Guid runId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
            var t1 = new CourseDanHashTrackInput(1, "AABB", "HASH1", 1.0, 0.8);
            var t2 = new CourseDanHashTrackInput(2, "CCDD", "HASH2", 0.8, 0.5);

            string forward = CourseDanHash.Compute(runId, "content-1", "{\"judge\":\"IIDX\"}", "[]", new[] { t1, t2 });
            string reversed = CourseDanHash.Compute(runId, "content-1", "{\"judge\":\"IIDX\"}", "[]", new[] { t2, t1 });

            Assert.That(forward, Is.EqualTo(reversed));
            Assert.That(forward, Has.Length.EqualTo(64));
        }

        [Test]
        public void DualHashVerificationDetectsScoreOrRunTampering()
        {
            Guid scoreId = Guid.NewGuid();
            var run = new CourseRunResult
            {
                RunId = Guid.NewGuid(),
                CourseId = Guid.NewGuid(),
                ContentHash = "course-v1",
                EnvironmentSnapshotJson = "{\"health\":\"IIDX_HD\"}",
                ModsJson = "[{\"acronym\":\"MR\"}]",
                TrackResults =
                {
                    new CourseTrackResult
                    {
                        Order = 1,
                        BeatmapMd5 = "md5-1",
                        ScoreId = scoreId,
                        ScoreHash = "abc123realmhash",
                        StartHealth = 1.0,
                        EndHealth = 0.75,
                    },
                },
            };

            string danHash = CourseDanHash.Compute(run);
            run.DanHash = danHash;
            run.TrackResults[0].DanHash = danHash;

            Assert.That(CourseDanHash.VerifyScore(run, scoreId, "ABC123REALMHASH"), Is.True);
            Assert.That(CourseDanHash.VerifyScore(run, scoreId, "tampered-score-hash"), Is.False);
            Assert.That(CourseDanHash.VerifyScore(run, scoreId, string.Empty), Is.False);

            // 篡改单曲血量导致 dan_hash 重算不一致。
            run.TrackResults[0].EndHealth = 0.99;
            Assert.That(CourseDanHash.VerifyScore(run, scoreId, "abc123realmhash"), Is.False);

            // 恢复血量后，篡改单曲 dan_hash 也会被拦截。
            run.TrackResults[0].EndHealth = 0.75;
            run.TrackResults[0].DanHash = "FORGED";
            Assert.That(CourseDanHash.VerifyScore(run, scoreId, "abc123realmhash"), Is.False);
        }
    }
}
