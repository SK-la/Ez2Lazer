// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseScoreIndexTest
    {
        [Test]
        public void Reload_only_indexes_currently_verified_dan_score_relations()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseScoreIndexTest)}-{nameof(Reload_only_indexes_currently_verified_dan_score_relations)}-{Guid.NewGuid():N}");
            var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            Guid runId = Guid.NewGuid();
            Guid validScore = Guid.NewGuid();
            Guid deletedScore = Guid.NewGuid();

            relationStore.SaveRun(new DanCourseRunRelation
            {
                RunId = runId,
                CourseId = Guid.NewGuid(),
                CourseContentHash = "course-v1",
                Status = DanCourseRunStatus.Cleared,
                StartedAtMs = 10,
                CompletedAtMs = 20,
                Tracks = new[]
                {
                    new DanCourseTrackRelation
                    {
                        RunId = runId,
                        Order = 1,
                        BeatmapMd5 = "valid-md5",
                        ScoreId = validScore,
                        ScoreHash = "valid-hash",
                        StartHealth = 1,
                        EndHealth = 0.8,
                        Status = DanCourseTrackStatus.Passed,
                    },
                    new DanCourseTrackRelation
                    {
                        RunId = runId,
                        Order = 2,
                        BeatmapMd5 = "deleted-md5",
                        ScoreId = deletedScore,
                        ScoreHash = "deleted-hash",
                        StartHealth = 0.8,
                        EndHealth = 0.6,
                        Status = DanCourseTrackStatus.Passed,
                    },
                },
            }, id => id == validScore
                ? new DanCourseScoreIdentity { ScoreHash = "valid-hash", BeatmapMd5 = "valid-md5", DanMode = true }
                : new DanCourseScoreIdentity { ScoreHash = "deleted-hash", BeatmapMd5 = "deleted-md5", DanMode = true });

            var index = new CourseScoreIndex(relationStore);
            index.Reload(track => track.ScoreId == validScore);

            Assert.That(index.Count, Is.EqualTo(1));
            Assert.That(index.IsCourseScore(validScore), Is.True);
            Assert.That(index.IsCourseScore(deletedScore), Is.False);
        }

        [Test]
        public void Reload_and_remove_support_concurrent_reads_and_single_event_per_change()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseScoreIndexTest)}-{nameof(Reload_and_remove_support_concurrent_reads_and_single_event_per_change)}-{Guid.NewGuid():N}");
            var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            Guid runId = Guid.NewGuid();
            Guid scoreId = Guid.NewGuid();
            relationStore.SaveRun(createRun(runId, scoreId), _ => new DanCourseScoreIdentity
            {
                ScoreHash = "hash",
                BeatmapMd5 = "md5",
                DanMode = true,
            });

            var index = new CourseScoreIndex(relationStore);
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
                index.Reload(_ => true);
                index.RemoveRun(runId);
            }

            readTask.GetAwaiter().GetResult();
            Assert.That(events, Is.EqualTo(100));
            Assert.That(index.IsCourseScore(scoreId), Is.False);
        }

        [Test]
        public void RemoveRuns_removes_multiple_runs_with_single_event()
        {
            using var storage = new TemporaryNativeStorage($"{nameof(CourseScoreIndexTest)}-{nameof(RemoveRuns_removes_multiple_runs_with_single_event)}-{Guid.NewGuid():N}");
            var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            Guid run1 = Guid.NewGuid();
            Guid run2 = Guid.NewGuid();
            Guid run3 = Guid.NewGuid();
            Guid score1 = Guid.NewGuid();
            Guid score2 = Guid.NewGuid();
            Guid score3 = Guid.NewGuid();
            DanCourseScoreIdentity? resolve(Guid id) => id switch
            {
                var value when value == score1 => identity("hash", "md5"),
                var value when value == score2 => identity("hash", "md5"),
                var value when value == score3 => identity("hash", "md5"),
                _ => null,
            };

            relationStore.SaveRun(createRun(run1, score1), resolve);
            relationStore.SaveRun(createRun(run2, score2), resolve);
            relationStore.SaveRun(createRun(run3, score3), resolve);

            var index = new CourseScoreIndex(relationStore);
            index.Reload(_ => true);
            int events = 0;
            index.IndexChanged += () => events++;

            index.RemoveRuns(new[] { run1, run2 });

            Assert.That(events, Is.EqualTo(1));
            Assert.That(index.IsCourseScore(score1), Is.False);
            Assert.That(index.IsCourseScore(score2), Is.False);
            Assert.That(index.IsCourseScore(score3), Is.True);

            index.RemoveRuns(new[] { Guid.NewGuid() });
            index.RemoveRuns(Array.Empty<Guid>());
            Assert.That(events, Is.EqualTo(1));
        }

        private static DanCourseRunRelation createRun(Guid runId, Guid scoreId)
            => new DanCourseRunRelation
            {
                RunId = runId,
                CourseId = Guid.NewGuid(),
                CourseContentHash = "course-v1",
                Status = DanCourseRunStatus.Cleared,
                StartedAtMs = 10,
                CompletedAtMs = 20,
                Tracks = new[]
                {
                    new DanCourseTrackRelation
                    {
                        RunId = runId,
                        Order = 1,
                        BeatmapMd5 = "md5",
                        ScoreId = scoreId,
                        ScoreHash = "hash",
                        StartHealth = 1,
                        EndHealth = 0.8,
                        Status = DanCourseTrackStatus.Passed,
                    },
                },
            };

        private static DanCourseScoreIdentity identity(string hash, string md5)
            => new DanCourseScoreIdentity { ScoreHash = hash, BeatmapMd5 = md5, DanMode = true };
    }
}
