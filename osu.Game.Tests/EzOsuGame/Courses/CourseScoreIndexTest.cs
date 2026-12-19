// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseScoreIndexTest
    {
        [Test]
        public void ReloadIncludesPassedAndRealmPresentPendingOrphansOnly()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseScoreIndexTest)}-{nameof(ReloadIncludesPassedAndRealmPresentPendingOrphansOnly)}");
            using var db = new CourseDatabase(storage);
            var store = new CourseSqliteStore(db);

            Guid passedScore1 = Guid.NewGuid();
            Guid passedScore2 = Guid.NewGuid();
            Guid failedScore3 = Guid.NewGuid();
            Guid passedScore4 = Guid.NewGuid();
            Guid pendingInRealm = Guid.NewGuid();
            Guid pendingOrphanMissingInRealm = Guid.NewGuid();

            var run1 = new CourseRunResult
            {
                RunId = Guid.NewGuid(),
                CourseId = Guid.NewGuid(),
                CourseName = "皆传",
                Status = CourseRunStatus.Cleared,
                TrackResults =
                {
                    new CourseTrackResult { Order = 1, BeatmapMd5 = "m1", ScoreId = passedScore1, ScoreHash = "h1", State = CourseTrackState.Passed },
                    new CourseTrackResult { Order = 2, BeatmapMd5 = "m2", ScoreId = passedScore2, ScoreHash = "h2", State = CourseTrackState.Passed },
                    new CourseTrackResult { Order = 3, BeatmapMd5 = "m3", ScoreId = failedScore3, ScoreHash = "h3", State = CourseTrackState.Failed },
                    new CourseTrackResult { Order = 4, BeatmapMd5 = "m4", ScoreId = passedScore4, ScoreHash = "h4", State = CourseTrackState.Passed },
                },
            };
            store.SaveRunResult(run1);

            var crashRun = new CourseRunResult
            {
                RunId = Guid.NewGuid(),
                CourseId = Guid.NewGuid(),
                CourseName = "崩溃中断段位",
                Status = CourseRunStatus.InProgress,
                TrackResults =
                {
                    new CourseTrackResult { Order = 1, BeatmapMd5 = "c1", ScoreId = pendingInRealm, ScoreHash = "ch1", State = CourseTrackState.Pending },
                    new CourseTrackResult { Order = 2, BeatmapMd5 = "c2", ScoreId = pendingOrphanMissingInRealm, ScoreHash = "ch2", State = CourseTrackState.Pending },
                },
            };
            store.SaveRunResult(crashRun);

            var index = new CourseScoreIndex(store);
            int changedEvents = 0;
            index.IndexChanged += () => changedEvents++;

            var realmExistingScores = new HashSet<Guid> { pendingInRealm };
            index.Reload(id => realmExistingScores.Contains(id));

            Assert.That(changedEvents, Is.EqualTo(1));
            Assert.That(index.IsCourseScore(passedScore1), Is.True);
            Assert.That(index.IsCourseScore(passedScore2), Is.True);
            Assert.That(index.IsCourseScore(failedScore3), Is.False);
            Assert.That(index.IsCourseScore(passedScore4), Is.True);
            Assert.That(index.IsCourseScore(pendingInRealm), Is.True);
            Assert.That(index.IsCourseScore(pendingOrphanMissingInRealm), Is.False);

            Assert.That(index.TryGetBadge(passedScore2, out var badge), Is.True);
            Assert.That(badge.RunId, Is.EqualTo(run1.RunId));
            Assert.That(badge.DanHash, Is.EqualTo(run1.DanHash));
            Assert.That(badge.TrackOrder, Is.EqualTo(2));
            Assert.That(badge.StatusMask, Is.EqualTo("⭕⭕❌⭕"));
        }

        [Test]
        public void UpsertAndRemoveFireIndexChangedAndSupportConcurrentReads()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseScoreIndexTest)}-{nameof(UpsertAndRemoveFireIndexChangedAndSupportConcurrentReads)}");
            using var db = new CourseDatabase(storage);
            var store = new CourseSqliteStore(db);
            var index = new CourseScoreIndex(store);

            Guid scoreId = Guid.NewGuid();
            var run = new CourseRunResult
            {
                RunId = Guid.NewGuid(),
                CourseId = Guid.NewGuid(),
                CourseName = "并发测试",
                DanHash = "DANHASH1",
                TrackResults =
                {
                    new CourseTrackResult { Order = 1, ScoreId = scoreId, ScoreHash = "h1", State = CourseTrackState.Passed },
                },
            };

            int events = 0;
            index.IndexChanged += () => events++;

            var readTask = Task.Run(() =>
            {
                for (int i = 0; i < 500; i++)
                {
                    index.IsCourseScore(scoreId);
                    index.TryGetBadge(scoreId, out _);
                }
            });

            for (int i = 0; i < 50; i++)
            {
                index.UpsertRun(run);
                index.RemoveRun(run.RunId);
            }

            readTask.GetAwaiter().GetResult();

            Assert.That(events, Is.EqualTo(100));
            Assert.That(index.IsCourseScore(scoreId), Is.False);
        }

        [Test]
        public void RemoveRunsRemovesMultipleRunsWithSingleEvent()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseScoreIndexTest)}-{nameof(RemoveRunsRemovesMultipleRunsWithSingleEvent)}");
            using var db = new CourseDatabase(storage);
            var store = new CourseSqliteStore(db);
            var index = new CourseScoreIndex(store);

            Guid s1 = Guid.NewGuid();
            Guid s2 = Guid.NewGuid();
            Guid s3 = Guid.NewGuid();

            var run1 = new CourseRunResult
            {
                RunId = Guid.NewGuid(),
                CourseId = Guid.NewGuid(),
                CourseName = "段位A",
                TrackResults = { new CourseTrackResult { Order = 1, ScoreId = s1, ScoreHash = "h1", State = CourseTrackState.Passed } },
            };
            var run2 = new CourseRunResult
            {
                RunId = Guid.NewGuid(),
                CourseId = run1.CourseId,
                CourseName = "段位A",
                TrackResults = { new CourseTrackResult { Order = 1, ScoreId = s2, ScoreHash = "h2", State = CourseTrackState.Passed } },
            };
            var run3 = new CourseRunResult
            {
                RunId = Guid.NewGuid(),
                CourseId = Guid.NewGuid(),
                CourseName = "段位B",
                TrackResults = { new CourseTrackResult { Order = 1, ScoreId = s3, ScoreHash = "h3", State = CourseTrackState.Passed } },
            };

            index.UpsertRun(run1);
            index.UpsertRun(run2);
            index.UpsertRun(run3);

            int events = 0;
            index.IndexChanged += () => events++;

            index.RemoveRuns(new[] { run1.RunId, run2.RunId });

            Assert.That(events, Is.EqualTo(1));
            Assert.That(index.IsCourseScore(s1), Is.False);
            Assert.That(index.IsCourseScore(s2), Is.False);
            Assert.That(index.IsCourseScore(s3), Is.True);

            // 移除不存在的 ID 与空集合均不触发额外事件。
            index.RemoveRuns(new[] { Guid.NewGuid() });
            index.RemoveRuns(Array.Empty<Guid>());
            Assert.That(events, Is.EqualTo(1));
        }
    }
}
