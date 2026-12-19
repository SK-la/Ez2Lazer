// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Tests.Database;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class DanCourseRelationStoreTest : RealmTest
    {
        private static readonly Guid runId = Guid.Parse("a0f299bd-2524-47e8-99cf-b239e5ff99e4");
        private static readonly Guid courseId = Guid.Parse("2823d3ae-bcf9-4a91-9c59-4d21d8bd2457");
        private static readonly Guid scoreId = Guid.Parse("a5f4a6db-cf36-421f-9b72-29f4d72cb643");

        [Test]
        public void Save_valid_score_relationship_is_idempotent_and_indexable()
        {
            using var storage = createStorage(nameof(Save_valid_score_relationship_is_idempotent_and_indexable));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            var run = createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") });
            DanCourseScoreIdentity? resolve(Guid id) => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null;

            Assert.That(store.SaveRun(run, resolve), Is.True);
            Assert.That(store.SaveRun(run, resolve), Is.False);

            var savedTrack = store.LoadTracks(runId).Single();
            Assert.That(savedTrack.Status, Is.EqualTo(DanCourseTrackStatus.Passed));
            Assert.That(savedTrack.DanMode, Is.True);

            var index = new CourseScoreIndex(store);
            index.Reload(track => resolve(track.ScoreId!.Value) is { } actual
                                  && actual.ScoreHash == track.ScoreHash
                                  && actual.DanMode
                                  && actual.BeatmapMd5 == track.BeatmapMd5);
            Assert.That(index.IsCourseScore(scoreId), Is.True);
        }

        [Test]
        public void CourseStore_verifies_score_identity_against_realm_before_persisting_relationship()
        {
            RunTestWithRealm((realm, storage) =>
            {
                string beatmapMd5 = "course-relation-md5";
                Guid scoreId = Guid.Empty;
                const string scoreHash = "course-relation-score-hash";
                realm.Run(r =>
                {
                    r.Write(() =>
                    {
                        var ruleset = r.All<RulesetInfo>().FirstOrDefault();
                        if (ruleset == null)
                        {
                            ruleset = CreateRuleset();
                            r.Add(ruleset);
                        }

                        var beatmap = new BeatmapInfo(ruleset)
                        {
                            Hash = "course-relation-beatmap-hash",
                            MD5Hash = beatmapMd5,
                        };
                        r.Add(beatmap);
                        var score = new ScoreInfo(beatmap, ruleset)
                        {
                            Hash = scoreHash,
                            DanMode = true,
                        };
                        r.Add(score);
                        scoreId = score.ID;
                    });
                });

                var relationStore = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
                using var courseDatabase = new CourseDatabase(storage);
                using var courseStore = new CourseStore(storage, courseDatabase, null, relationStore, realm);
                var run = new CourseRunResult
                {
                    RunId = runId,
                    CourseId = courseId,
                    CourseName = "Course fixture",
                    ContentHash = "course-v1",
                    Date = DateTimeOffset.FromUnixTimeMilliseconds(200),
                    Status = CourseRunStatus.Cleared,
                    TrackResults =
                    {
                        new CourseTrackResult
                        {
                            Order = 1,
                            BeatmapMd5 = beatmapMd5,
                            ScoreId = scoreId,
                            ScoreHash = scoreHash,
                            State = CourseTrackState.Passed,
                            StartHealth = 1,
                            EndHealth = 0.75,
                            Date = DateTimeOffset.FromUnixTimeMilliseconds(150),
                        },
                    },
                };

                courseStore.SaveRunResult(run);

                var saved = relationStore.LoadTracks(runId).Single();
                Assert.That(saved.ScoreId, Is.EqualTo(scoreId));
                Assert.That(saved.ScoreHash, Is.EqualTo(scoreHash));
                Assert.That(saved.DanMode, Is.True);
                Assert.That(saved.Status, Is.EqualTo(DanCourseTrackStatus.Passed));
            });
        }

        [Test]
        public void In_progress_run_appends_tracks_idempotently_then_transitions_once()
        {
            using var storage = createStorage(nameof(In_progress_run_appends_tracks_idempotently_then_transitions_once));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            Guid secondScoreId = Guid.NewGuid();
            DanCourseScoreIdentity? resolve(Guid id) => id switch
            {
                var value when value == scoreId => identity("score-hash", "map-md5", danMode: true),
                var value when value == secondScoreId => identity("second-hash", "second-md5", danMode: true),
                _ => null,
            };

            var firstPass = createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.InProgress, completedAtMs: null);
            var bothPasses = createRun(new[]
            {
                createTrack(scoreId, "score-hash", "map-md5"),
                createTrack(secondScoreId, "second-hash", "second-md5", 2),
            }, status: DanCourseRunStatus.InProgress, completedAtMs: null);
            var completed = createRun(bothPasses.Tracks, status: DanCourseRunStatus.Cleared, completedAtMs: 300);

            Assert.That(store.SaveRun(firstPass, resolve), Is.True);
            Assert.That(store.SaveRun(bothPasses, resolve), Is.True);
            Assert.That(store.SaveRun(bothPasses, resolve), Is.False);
            Assert.That(store.LoadTracks(runId), Has.Count.EqualTo(2));

            Assert.That(store.SaveRun(completed, resolve), Is.True);
            Assert.That(store.SaveRun(completed, resolve), Is.False);

            var savedRun = store.LoadRuns(courseId).Single();
            Assert.That(savedRun.Status, Is.EqualTo(DanCourseRunStatus.Cleared));
            Assert.That(savedRun.CompletedAtMs, Is.EqualTo(300));
            Assert.That(savedRun.Tracks, Has.Count.EqualTo(2));

            var index = new CourseScoreIndex(store);
            index.Reload(track => track.ScoreId.HasValue && resolve(track.ScoreId.Value) is { } actual
                                  && actual.ScoreHash == track.ScoreHash
                                  && actual.DanMode
                                  && actual.BeatmapMd5 == track.BeatmapMd5);
            Assert.That(index.Count, Is.EqualTo(2));
        }

        [Test]
        public void In_progress_score_not_found_can_advance_to_terminal_diagnostic_run()
        {
            using var storage = createStorage(nameof(In_progress_score_not_found_can_advance_to_terminal_diagnostic_run));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            var firstPass = createRun(
                new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.InProgress,
                completedAtMs: null);
            var completed = createRun(
                new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.Aborted,
                completedAtMs: 300);

            Assert.That(store.SaveRun(firstPass, _ => null), Is.True);
            var invalid = store.LoadRuns(courseId).Single();
            Assert.That(invalid.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
            Assert.That(invalid.CompletedAtMs, Is.Null);
            Assert.That(invalid.InvalidReason, Is.EqualTo("score_not_found"));

            Assert.That(store.SaveRun(completed, id => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null), Is.True);

            var recovered = store.LoadRuns(courseId).Single();
            Assert.That(recovered.Status, Is.EqualTo(DanCourseRunStatus.Aborted));
            Assert.That(recovered.CompletedAtMs, Is.EqualTo(300));
            Assert.That(recovered.InvalidReason, Is.Empty);
            Assert.That(recovered.Tracks.Single().Status, Is.EqualTo(DanCourseTrackStatus.Passed));
            Assert.That(recovered.Tracks.Single().InvalidReason, Is.Empty);
        }

        [Test]
        public void Failed_terminal_transition_keeps_previously_passed_relationships()
        {
            using var storage = createStorage(nameof(Failed_terminal_transition_keeps_previously_passed_relationships));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            DanCourseScoreIdentity? resolve(Guid id) => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null;
            var passedTrack = createTrack(scoreId, "score-hash", "map-md5");
            var inProgress = createRun(new[] { passedTrack }, status: DanCourseRunStatus.InProgress, completedAtMs: null);
            var failed = createRun(new[] { passedTrack }, status: DanCourseRunStatus.Failed, completedAtMs: 300);

            Assert.That(store.SaveRun(inProgress, resolve), Is.True);
            Assert.That(store.SaveRun(failed, resolve), Is.True);
            Assert.That(store.SaveRun(failed, resolve), Is.False);

            var saved = store.LoadRuns(courseId).Single();
            Assert.That(saved.Status, Is.EqualTo(DanCourseRunStatus.Failed));
            Assert.That(saved.Tracks.Single().Status, Is.EqualTo(DanCourseTrackStatus.Passed));
            Assert.That(saved.Tracks.Single().ScoreId, Is.EqualTo(scoreId));

            var conflictingTerminal = createRun(new[]
            {
                passedTrack,
                createTrack(Guid.NewGuid(), "new-hash", "new-md5", 2),
            }, status: DanCourseRunStatus.Failed, completedAtMs: 300);
            store.SaveRun(conflictingTerminal, _ => identity("new-hash", "new-md5", danMode: true));

            Assert.That(store.LoadRuns(courseId).Single().Status, Is.EqualTo(DanCourseRunStatus.Invalid));
            Assert.That(store.LoadTracks(runId).Select(t => t.InvalidReason), Is.All.EqualTo("run_id_conflict"));
        }

        [Test]
        public void Conflicting_payload_for_existing_track_order_invalidates_run()
        {
            using var storage = createStorage(nameof(Conflicting_payload_for_existing_track_order_invalidates_run));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            DanCourseScoreIdentity? resolve(Guid id) => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null;
            var firstPass = createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.InProgress, completedAtMs: null);
            var changedTrack = new DanCourseTrackRelation
            {
                RunId = runId,
                Order = 1,
                BeatmapMd5 = "map-md5",
                ScoreId = scoreId,
                ScoreHash = "score-hash",
                DanMode = true,
                StartHealth = 1,
                EndHealth = 0.5,
                Status = DanCourseTrackStatus.Passed,
                EvidenceJson = """{"environment":"fixture"}""",
            };
            var conflictingPass = createRun(new[] { changedTrack },
                status: DanCourseRunStatus.InProgress, completedAtMs: null);

            Assert.That(store.SaveRun(firstPass, resolve), Is.True);
            Assert.That(store.SaveRun(conflictingPass, resolve), Is.False);

            var savedRun = store.LoadRuns(courseId).Single();
            Assert.That(savedRun.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
            Assert.That(savedRun.InvalidReason, Is.EqualTo("run_id_conflict"));
            Assert.That(savedRun.Tracks.Single().Status, Is.EqualTo(DanCourseTrackStatus.Invalid));
        }

        [Test]
        public void Reusing_run_id_with_different_definition_identity_invalidates_run()
        {
            using var storage = createStorage(nameof(Reusing_run_id_with_different_definition_identity_invalidates_run));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            Guid definitionId = Guid.NewGuid();
            Guid otherDefinitionId = Guid.NewGuid();
            DanCourseScoreIdentity? resolve(Guid id) => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null;

            store.SaveRun(createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.InProgress, completedAtMs: null, definitionId: definitionId, definitionVersion: 1), resolve);
            store.SaveRun(createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.InProgress, completedAtMs: null, definitionId: otherDefinitionId, definitionVersion: 1), resolve);

            var savedRun = store.LoadRuns(courseId).Single();
            Assert.That(savedRun.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
            Assert.That(savedRun.InvalidReason, Is.EqualTo("run_id_conflict"));
            Assert.That(savedRun.Tracks.Single().Status, Is.EqualTo(DanCourseTrackStatus.Invalid));
        }

        [Test]
        public void Reusing_run_id_with_different_start_time_invalidates_run()
        {
            using var storage = createStorage(nameof(Reusing_run_id_with_different_start_time_invalidates_run));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            DanCourseScoreIdentity? resolve(Guid id) => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null;

            store.SaveRun(createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.InProgress, completedAtMs: null), resolve);
            store.SaveRun(createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") },
                status: DanCourseRunStatus.InProgress, completedAtMs: null, startedAtMs: 101), resolve);

            var savedRun = store.LoadRuns(courseId).Single();
            Assert.That(savedRun.Status, Is.EqualTo(DanCourseRunStatus.Invalid));
            Assert.That(savedRun.InvalidReason, Is.EqualTo("run_id_conflict"));
        }

        [Test]
        public void Missing_or_mismatched_scores_are_invalid_and_never_indexed()
        {
            using var storage = createStorage(nameof(Missing_or_mismatched_scores_are_invalid_and_never_indexed));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            Guid hashMismatchId = Guid.NewGuid();
            Guid modeMismatchId = Guid.NewGuid();
            Guid beatmapMismatchId = Guid.NewGuid();
            var run = createRun(new[]
            {
                createTrack(null, string.Empty, "missing-map", 1),
                createTrack(hashMismatchId, "expected-hash", "hash-map", 2),
                createTrack(modeMismatchId, "mode-hash", "mode-map", 3),
                createTrack(beatmapMismatchId, "beatmap-hash", "expected-map", 4),
            });

            DanCourseScoreIdentity? resolve(Guid id) => id switch
            {
                var value when value == hashMismatchId => identity("different-hash", "hash-map", danMode: true),
                var value when value == modeMismatchId => identity("mode-hash", "mode-map", danMode: false),
                var value when value == beatmapMismatchId => identity("beatmap-hash", "different-map", danMode: true),
                _ => null,
            };

            Assert.That(store.SaveRun(run, resolve), Is.True);
            var saved = store.LoadTracks(runId).OrderBy(t => t.Order).ToArray();

            var relationsByOrder = saved.Select(t => (t.Order, t.ScoreId, t.Status, t.InvalidReason)).ToArray();
            Assert.That(relationsByOrder, Is.EqualTo(new (int Order, Guid? ScoreId, DanCourseTrackStatus Status, string InvalidReason)[]
            {
                (1, null, DanCourseTrackStatus.Invalid, "missing_score_id"),
                (2, hashMismatchId, DanCourseTrackStatus.Invalid, "score_hash_mismatch"),
                (3, modeMismatchId, DanCourseTrackStatus.Invalid, "dan_mode_false"),
                (4, beatmapMismatchId, DanCourseTrackStatus.Invalid, "beatmap_identity_mismatch"),
            }));

            var index = new CourseScoreIndex(store);
            index.Reload(_ => true);
            Assert.That(index.Count, Is.Zero);
        }

        [Test]
        public void Reusing_RunId_for_different_content_invalidates_original_record()
        {
            using var storage = createStorage(nameof(Reusing_RunId_for_different_content_invalidates_original_record));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            DanCourseScoreIdentity? resolve(Guid id) => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null;

            store.SaveRun(createRun(new[] { createTrack(scoreId, "score-hash", "map-md5") }), resolve);
            store.SaveRun(createRun(new[] { createTrack(scoreId, "score-hash", "changed-map") }, "changed-course-hash"), resolve);

            var savedTrack = store.LoadTracks(runId).Single();
            Assert.That(savedTrack.Status, Is.EqualTo(DanCourseTrackStatus.Invalid));
            Assert.That(savedTrack.InvalidReason, Is.EqualTo("run_id_conflict"));

            var index = new CourseScoreIndex(store);
            index.Reload(_ => true);
            Assert.That(index.IsCourseScore(scoreId), Is.False);
        }

        [Test]
        public void Duplicate_score_identity_is_ambiguous_and_cannot_grant_progress()
        {
            using var storage = createStorage(nameof(Duplicate_score_identity_is_ambiguous_and_cannot_grant_progress));
            var store = new DanCourseRelationStore(new EzLocalProfileDatabase(storage));
            DanCourseScoreIdentity? resolve(Guid id) => id == scoreId ? identity("score-hash", "map-md5", danMode: true) : null;
            var run = createRun(new[]
            {
                createTrack(scoreId, "score-hash", "map-md5", 1),
                createTrack(scoreId, "score-hash", "map-md5", 2),
            });

            store.SaveRun(run, resolve);

            Assert.That(store.LoadTracks(runId).Select(t => t.InvalidReason), Is.All.EqualTo("ambiguous_score_id"));
            var index = new CourseScoreIndex(store);
            index.Reload(_ => true);
            Assert.That(index.Count, Is.Zero);
        }

        private static DanCourseRunRelation createRun(
            IEnumerable<DanCourseTrackRelation> tracks,
            string contentHash = "course-v1",
            DanCourseRunStatus status = DanCourseRunStatus.Cleared,
            long? completedAtMs = 200,
            Guid? definitionId = null,
            int definitionVersion = 0,
            long startedAtMs = 100)
            => new DanCourseRunRelation
            {
                RunId = runId,
                CourseId = courseId,
                CourseContentHash = contentHash,
                DefinitionId = definitionId,
                DefinitionVersion = definitionVersion,
                Status = status,
                StartedAtMs = startedAtMs,
                CompletedAtMs = completedAtMs,
                Tracks = tracks.ToArray(),
            };

        private static TemporaryNativeStorage createStorage(string testName)
            => new TemporaryNativeStorage($"{nameof(DanCourseRelationStoreTest)}-{testName}-{Guid.NewGuid():N}");

        private static DanCourseTrackRelation createTrack(Guid? id, string scoreHash, string beatmapMd5, int order = 1)
            => new DanCourseTrackRelation
            {
                RunId = runId,
                Order = order,
                BeatmapMd5 = beatmapMd5,
                ScoreId = id,
                ScoreHash = scoreHash,
                StartHealth = 1,
                EndHealth = 0.75,
                Status = DanCourseTrackStatus.Passed,
                EvidenceJson = """{"environment":"fixture"}""",
            };

        private static DanCourseScoreIdentity identity(string hash, string md5, bool danMode)
            => new DanCourseScoreIdentity
            {
                ScoreHash = hash,
                BeatmapMd5 = md5,
                DanMode = danMode,
            };
    }
}
