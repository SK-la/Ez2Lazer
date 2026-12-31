// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Storage;
using osu.Game.EzOsuGame.LocalProfile;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class EzCourseDanStoreTest
    {
        [Test]
        public void TestRealmSchemaVersionUnchanged()
        {
            Assert.That(RealmAccess.EZ_REALM_SCHEMA_VERSION, Is.EqualTo(12));
        }

        [Test]
        public void TestMigrationFromV4ToV5IsIdempotentAndPreservesExistingData()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestMigrationFromV4ToV5IsIdempotentAndPreservesExistingData));

            // Simulate a pre-existing v4 ez-local-profile.sqlite file.
            string dbPath = storage.GetFullPath(EzLocalProfileStore.DATABASE_FILENAME, true);

            using (var seed = new SqliteConnection($"Data Source={dbPath};Mode=ReadWriteCreate"))
            {
                seed.Open();
                using var cmd = seed.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE meta (
                                      key TEXT PRIMARY KEY NOT NULL,
                                      value TEXT NOT NULL
                                  );
                                  INSERT INTO meta (key, value) VALUES ('schema_version', '4');
                                  INSERT INTO meta (key, value) VALUES ('custom_marker', 'keep-me');
                                  """;
                cmd.ExecuteNonQuery();
            }

            SqliteConnection.ClearAllPools();

            using var database = new EzLocalProfileDatabase(storage);
            database.EnsureInitialised();
            // Second init must be idempotent.
            database.EnsureInitialised();

            Assert.That(EzLocalProfileStore.SCHEMA_VERSION, Is.EqualTo(5));

            database.Read(connection =>
            {
                using (var verCmd = connection.CreateCommand())
                {
                    verCmd.CommandText = "SELECT value FROM meta WHERE key = 'schema_version';";
                    Assert.That(verCmd.ExecuteScalar()?.ToString(), Is.EqualTo("5"));
                }

                using (var markerCmd = connection.CreateCommand())
                {
                    markerCmd.CommandText = "SELECT value FROM meta WHERE key = 'custom_marker';";
                    Assert.That(markerCmd.ExecuteScalar()?.ToString(), Is.EqualTo("keep-me"));
                }

                string[] expectedTables =
                {
                    "dan_definitions",
                    "dan_runs",
                    "dan_run_tracks",
                    "player_dan_progress",
                    "dan_badges",
                };

                foreach (string table in expectedTables)
                {
                    using var tableCmd = connection.CreateCommand();
                    tableCmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name;";
                    tableCmd.Parameters.AddWithValue("$name", table);
                    Assert.That(tableCmd.ExecuteScalar(), Is.Not.Null, $"Expected table {table} to exist after v4 -> v5 migration.");
                }

                return 0;
            });
        }

        [Test]
        public void TestDefinitionCrudMultiTrackAndContentVersionSemantics()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestDefinitionCrudMultiTrackAndContentVersionSemantics));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);

            Guid defId = Guid.NewGuid();
            var sixTracks = Enumerable.Range(0, 6)
                                      .Select(i => new CourseTrackEntry
                                      {
                                          Order = i,
                                          BeatmapMd5 = $"ABCDEF0123456789ABCDEF012345678{i}",
                                          BeatmapId = Guid.NewGuid(),
                                          RulesetShortName = "mania",
                                          TitleSnapshot = $"Track {i + 1}",
                                          ArtistSnapshot = "Artist",
                                          DifficultyNameSnapshot = $"Diff {i + 1}",
                                          MapperSnapshot = "Mapper",
                                          KeyCount = 7,
                                          MinAccuracy = 0.90 + i * 0.01,
                                      })
                                      .ToArray();

            var env = new CourseEnvironmentSnapshot
            {
                HitMode = "strict",
                HealthMode = "dan-gauge",
                InitialHealth = 1.0,
                TimingOffsetMs = -5.0,
                Rate = 1.0,
                AllowedModAcronyms = new[] { "MR", "RD" },
                RuleVersion = 2,
            };

            var saved = store.SaveDefinition(new CourseDefinition
            {
                Id = defId,
                Kind = CourseDefinitionKind.Dan,
                Name = "Six-Track Exam",
                Description = "Verify >4 tracks and environment snapshot round-trip.",
                Tracks = sixTracks,
                Environment = env,
                IntermissionPolicy = CourseIntermissionPolicy.AutoContinueCountdown,
                IntermissionCountdownSeconds = 8,
                RuleVersion = 2,
                CoverBeatmapMd5 = sixTracks[0].BeatmapMd5,
                CreatedAtMs = 1000,
                UpdatedAtMs = 1000,
            });

            Assert.That(saved.Tracks.Count, Is.EqualTo(6));
            Assert.That(saved.ContentVersion, Is.Not.Empty);

            var loaded = store.GetDefinition(defId);
            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded!.Kind, Is.EqualTo(CourseDefinitionKind.Dan));
            Assert.That(loaded.Tracks.Count, Is.EqualTo(6));
            Assert.That(loaded.IntermissionPolicy, Is.EqualTo(CourseIntermissionPolicy.AutoContinueCountdown));
            Assert.That(loaded.IntermissionCountdownSeconds, Is.EqualTo(8));
            Assert.That(loaded.Environment, Is.Not.Null);
            Assert.That(loaded.Environment!.AllowedModAcronyms, Is.EqualTo(new[] { "MR", "RD" }));

            // Metadata-only edit must keep ContentVersion unchanged.
            var renamed = store.SaveDefinition(new CourseDefinition
            {
                Id = defId,
                Kind = CourseDefinitionKind.Dan,
                Name = "Six-Track Exam (Renamed)",
                Description = "Updated description only",
                Tracks = sixTracks,
                Environment = env,
                IntermissionPolicy = CourseIntermissionPolicy.ManualContinue,
                RuleVersion = 2,
                CreatedAtMs = 1000,
                UpdatedAtMs = 2000,
            });

            Assert.That(renamed.ContentVersion, Is.EqualTo(saved.ContentVersion));

            // Reordering tracks must produce a new ContentVersion.
            var reorderedTracks = sixTracks.Reverse().Select((t, idx) => new CourseTrackEntry
            {
                Order = idx,
                BeatmapMd5 = t.BeatmapMd5,
                BeatmapId = t.BeatmapId,
                RulesetShortName = t.RulesetShortName,
                TitleSnapshot = t.TitleSnapshot,
            }).ToArray();

            var reordered = store.SaveDefinition(new CourseDefinition
            {
                Id = defId,
                Kind = CourseDefinitionKind.Dan,
                Name = "Six-Track Exam (Reordered)",
                Tracks = reorderedTracks,
                RuleVersion = 2,
                CreatedAtMs = 1000,
                UpdatedAtMs = 3000,
            });

            Assert.That(reordered.ContentVersion, Is.Not.EqualTo(saved.ContentVersion));

            // Filter by kind.
            Guid courseId = Guid.NewGuid();
            store.SaveDefinition(new CourseDefinition
            {
                Id = courseId,
                Kind = CourseDefinitionKind.Course,
                Name = "Regular Course",
                Tracks = new[] { new CourseTrackEntry { Order = 0, BeatmapMd5 = "00001111222233334444555566667777", RulesetShortName = "mania" } },
            });

            Assert.That(store.ListDefinitions().Count, Is.EqualTo(2));
            Assert.That(store.ListDefinitions(CourseDefinitionKind.Dan).Select(d => d.Id), Is.EqualTo(new[] { defId }));
            Assert.That(store.ListDefinitions(CourseDefinitionKind.Course).Select(d => d.Id), Is.EqualTo(new[] { courseId }));

            Assert.That(store.DeleteDefinition(courseId), Is.True);
            Assert.That(store.GetDefinition(courseId), Is.Null);
            Assert.That(store.DeleteDefinition(courseId), Is.False);
        }

        [Test]
        public void TestRunTrackPersistenceScoreAssociationAndDeletedFallbacks()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestRunTrackPersistenceScoreAssociationAndDeletedFallbacks));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);

            Guid defId = Guid.NewGuid();
            var def = store.SaveDefinition(new CourseDefinition
            {
                Id = defId,
                Kind = CourseDefinitionKind.Dan,
                Name = "Phase 1 Dan",
                Tracks = new[]
                {
                    new CourseTrackEntry { Order = 0, BeatmapMd5 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", RulesetShortName = "mania" },
                    new CourseTrackEntry { Order = 1, BeatmapMd5 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", RulesetShortName = "mania" },
                    new CourseTrackEntry { Order = 2, BeatmapMd5 = "cccccccccccccccccccccccccccccccc", RulesetShortName = "mania" },
                    new CourseTrackEntry { Order = 3, BeatmapMd5 = "dddddddddddddddddddddddddddddddd", RulesetShortName = "mania" },
                    new CourseTrackEntry { Order = 4, BeatmapMd5 = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", RulesetShortName = "mania" },
                },
            });

            Guid runId = Guid.NewGuid();
            Guid[] scoreIds = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
            Guid unrelatedScoreId = Guid.NewGuid();

            var tracks = Enumerable.Range(0, 5).Select(i => new CourseRunTrackRecord
            {
                RunId = runId,
                TrackOrder = i,
                BeatmapMd5 = def.Tracks[i].BeatmapMd5,
                RulesetShortName = "mania",
                ScoreId = scoreIds[i],
                ScoreHash = $"score-hash-{i}",
                StartHealth = 1.0 - i * 0.05,
                EndHealth = 0.95 - i * 0.05,
                Status = CourseTrackEvaluationStatus.Passed,
                Accuracy = 0.96 + i * 0.005,
                MaxCombo = 500 + i * 25,
                EvidenceJson = $"{{\"track\":{i}}}",
            }).ToArray();

            var savedRun = store.SaveRun(new CourseRunRecord
            {
                RunId = runId,
                DefinitionId = defId,
                DefinitionContentVersion = def.ContentVersion,
                RuleVersion = 1,
                Status = CourseRunStatus.Cleared,
                StartedAtMs = 10_000,
                CompletedAtMs = 20_000,
                CurrentTrackIndex = 5,
                InitialHealth = 1.0,
                FinalHealth = 0.75,
                OverallAccuracy = 0.97,
                AchievedGrade = "Dan-1-Clear",
                Tracks = tracks,
            });

            Assert.That(EzCourseDanStore.VerifyRunFingerprint(savedRun), Is.True);

            var loadedRun = store.GetRun(runId);
            Assert.That(loadedRun, Is.Not.Null);
            Assert.That(loadedRun!.Tracks.Count, Is.EqualTo(5));
            Assert.That(EzCourseDanStore.VerifyRunFingerprint(loadedRun), Is.True);

            // Tampered in-memory copy must fail fingerprint check.
            var tampered = new CourseRunRecord
            {
                RunId = loadedRun.RunId,
                DefinitionId = loadedRun.DefinitionId,
                DefinitionContentVersion = loadedRun.DefinitionContentVersion,
                RuleVersion = loadedRun.RuleVersion,
                Status = CourseRunStatus.Failed,
                StartedAtMs = loadedRun.StartedAtMs,
                CompletedAtMs = loadedRun.CompletedAtMs,
                CurrentTrackIndex = loadedRun.CurrentTrackIndex,
                InitialHealth = loadedRun.InitialHealth,
                FinalHealth = loadedRun.FinalHealth,
                OverallAccuracy = loadedRun.OverallAccuracy,
                AchievedGrade = loadedRun.AchievedGrade,
                RelationFingerprint = loadedRun.RelationFingerprint,
                Tracks = loadedRun.Tracks,
            };
            Assert.That(EzCourseDanStore.VerifyRunFingerprint(tampered), Is.False);

            // Pure-SQLite score association lookups (no Realm ScoreInfo.DanMode needed).
            Assert.That(store.IsDanScore(scoreIds[0]), Is.True);
            Assert.That(store.IsDanScore(scoreIds[4]), Is.True);
            Assert.That(store.IsDanScore(unrelatedScoreId), Is.False);

            var batch = store.GetDanScoreIds(new[] { scoreIds[1], scoreIds[3], unrelatedScoreId, Guid.Empty });
            Assert.That(batch, Is.EquivalentTo(new[] { scoreIds[1], scoreIds[3] }));

            var associations = store.GetScoreAssociations(scoreIds[2]);
            Assert.That(associations.Count, Is.EqualTo(1));
            Assert.That(associations[0].DefinitionName, Is.EqualTo("Phase 1 Dan"));
            Assert.That(associations[0].DefinitionDeleted, Is.False);
            Assert.That(associations[0].IsOutdatedVersion, Is.False);
            Assert.That(associations[0].TrackOrder, Is.EqualTo(2));

            // Reconcile against external score lookup: simulate track 0 valid, track 1 hash mismatch, track 2 deleted score, track 3 deleted beatmap.
            var verification = store.ReconcileScoreAvailability(runId, id =>
            {
                if (id == scoreIds[0])
                    return new CourseScoreLookupResult { ScoreId = id, ScoreHash = "score-hash-0", BeatmapMd5 = def.Tracks[0].BeatmapMd5, BeatmapExists = true };

                if (id == scoreIds[1])
                    return new CourseScoreLookupResult { ScoreId = id, ScoreHash = "wrong-hash", BeatmapMd5 = def.Tracks[1].BeatmapMd5, BeatmapExists = true };

                if (id == scoreIds[2])
                    return null; // Deleted score

                if (id == scoreIds[3])
                    return new CourseScoreLookupResult { ScoreId = id, ScoreHash = "score-hash-3", BeatmapMd5 = def.Tracks[3].BeatmapMd5, BeatmapExists = false };

                return new CourseScoreLookupResult { ScoreId = id, ScoreHash = "score-hash-4", BeatmapMd5 = def.Tracks[4].BeatmapMd5, BeatmapExists = true };
            });

            Assert.That(verification.RunExists, Is.True);
            Assert.That(verification.FingerprintValid, Is.True);
            Assert.That(verification.AllLinkedTracksVerified, Is.False);
            Assert.That(verification.Tracks[0].IsVerified, Is.True);
            Assert.That(verification.Tracks[1].HashMatches, Is.False);
            Assert.That(verification.Tracks[2].ScoreExists, Is.False);
            Assert.That(verification.Tracks[3].BeatmapExists, Is.False);
            Assert.That(verification.Tracks[4].IsVerified, Is.True);

            // Deleting the definition must preserve historical runs and return a clean deleted-definition fallback.
            Assert.That(store.DeleteDefinition(defId), Is.True);
            var afterDeleteAssociations = store.GetScoreAssociations(scoreIds[2]);
            Assert.That(afterDeleteAssociations.Count, Is.EqualTo(1));
            Assert.That(afterDeleteAssociations[0].DefinitionDeleted, Is.True);
            Assert.That(afterDeleteAssociations[0].IsOutdatedVersion, Is.True);
            Assert.That(afterDeleteAssociations[0].DefinitionName, Is.Empty);

            // Deleting the run cascades to dan_run_tracks via PRAGMA foreign_keys = ON.
            Assert.That(store.DeleteRun(runId), Is.True);
            Assert.That(store.GetRun(runId), Is.Null);
            Assert.That(store.IsDanScore(scoreIds[0]), Is.False);
            Assert.That(store.GetScoreAssociations(scoreIds[0]), Is.Empty);

            long remainingTrackRows = database.Read(connection =>
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM dan_run_tracks WHERE run_id = $run_id;";
                cmd.Parameters.AddWithValue("$run_id", runId.ToString("D"));
                return Convert.ToInt64(cmd.ExecuteScalar());
            });
            Assert.That(remainingTrackRows, Is.EqualTo(0));
        }

        [Test]
        public void TestRunValidationRejectsDuplicateTrackOrderOrScoreId()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestRunValidationRejectsDuplicateTrackOrderOrScoreId));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);

            Guid runId = Guid.NewGuid();
            Guid defId = Guid.NewGuid();
            Guid dupScore = Guid.NewGuid();

            Assert.Throws<ArgumentException>(() => store.SaveRun(new CourseRunRecord
            {
                RunId = runId,
                DefinitionId = defId,
                Tracks = new[]
                {
                    new CourseRunTrackRecord { RunId = runId, TrackOrder = 0, BeatmapMd5 = "aaa", ScoreId = Guid.NewGuid() },
                    new CourseRunTrackRecord { RunId = runId, TrackOrder = 0, BeatmapMd5 = "bbb", ScoreId = Guid.NewGuid() },
                },
            }));

            Assert.Throws<ArgumentException>(() => store.SaveRun(new CourseRunRecord
            {
                RunId = runId,
                DefinitionId = defId,
                Tracks = new[]
                {
                    new CourseRunTrackRecord { RunId = runId, TrackOrder = 0, BeatmapMd5 = "aaa", ScoreId = dupScore },
                    new CourseRunTrackRecord { RunId = runId, TrackOrder = 1, BeatmapMd5 = "bbb", ScoreId = dupScore },
                },
            }));
        }

        [Test]
        public void TestPlayerDanProgressAndBadgeCrud()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestPlayerDanProgressAndBadgeCrud));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);

            Guid dan1 = Guid.NewGuid();
            Guid dan2 = Guid.NewGuid();
            Guid bestRun = Guid.NewGuid();

            store.UpsertPlayerProgress(new PlayerDanProgressRecord
            {
                PlayerKey = "local-player",
                DefinitionId = dan1,
                RuleVersion = 1,
                Unlocked = true,
                HighestGrade = "Clear+",
                HighestGradeRank = 2,
                BestRunId = bestRun,
                UnlockedAtMs = 5000,
                UpdatedAtMs = 5000,
                BadgeId = "badge-dan-1",
            });

            store.UpsertPlayerProgress(new PlayerDanProgressRecord
            {
                PlayerKey = "local-player",
                DefinitionId = dan2,
                RuleVersion = 1,
                Unlocked = false,
                HighestGrade = string.Empty,
                HighestGradeRank = 0,
                UpdatedAtMs = 6000,
            });

            var p1 = store.GetPlayerProgress("local-player", dan1);
            Assert.That(p1, Is.Not.Null);
            Assert.That(p1!.Unlocked, Is.True);
            Assert.That(p1.HighestGrade, Is.EqualTo("Clear+"));
            Assert.That(p1.BestRunId, Is.EqualTo(bestRun));

            Assert.That(store.ListPlayerProgress("local-player").Count, Is.EqualTo(2));
            Assert.That(store.ListPlayerProgress("local-player", unlockedOnly: true).Select(p => p.DefinitionId), Is.EqualTo(new[] { dan1 }));

            store.UpsertBadge(new DanBadgeRecord
            {
                BadgeId = "badge-dan-1",
                PlayerKey = "local-player",
                DefinitionId = dan1,
                Grade = "Clear+",
                DisplayName = "Dan 1 Clear+",
                DisplayState = DanBadgeDisplayState.Unlocked,
                AwardedRunId = bestRun,
                AwardedAtMs = 5000,
                UpdatedAtMs = 5000,
            });

            // Upgrade badge to Equipped.
            store.UpsertBadge(new DanBadgeRecord
            {
                BadgeId = "badge-dan-1",
                PlayerKey = "local-player",
                DefinitionId = dan1,
                Grade = "Clear+",
                DisplayName = "Dan 1 Clear+",
                DisplayState = DanBadgeDisplayState.Equipped,
                AwardedRunId = bestRun,
                AwardedAtMs = 5000,
                UpdatedAtMs = 7000,
            });

            var badge = store.GetBadge("local-player", "badge-dan-1");
            Assert.That(badge, Is.Not.Null);
            Assert.That(badge!.DisplayState, Is.EqualTo(DanBadgeDisplayState.Equipped));
            Assert.That(store.ListBadges("local-player", dan1, DanBadgeDisplayState.Equipped).Count, Is.EqualTo(1));
            Assert.That(store.ListBadges("local-player", dan1, DanBadgeDisplayState.Locked).Count, Is.EqualTo(0));

            Assert.That(store.DeleteBadge("local-player", "badge-dan-1"), Is.True);
            Assert.That(store.GetBadge("local-player", "badge-dan-1"), Is.Null);
            Assert.That(store.DeletePlayerProgress("local-player", dan1), Is.True);
            Assert.That(store.GetPlayerProgress("local-player", dan1), Is.Null);
        }

        [Test]
        public void TestSaveDefinitionUpdateReturnsOriginalCreatedAtMs()
        {
            using var storage = new TemporaryNativeStorage(nameof(TestSaveDefinitionUpdateReturnsOriginalCreatedAtMs));
            using var database = new EzLocalProfileDatabase(storage);
            var store = new EzCourseDanStore(database);

            Guid id = Guid.NewGuid();
            var created = store.SaveDefinition(new CourseDefinition
            {
                Id = id,
                Kind = CourseDefinitionKind.Course,
                Name = "Initial Name",
                Tracks = new[] { new CourseTrackEntry { Order = 0, BeatmapMd5 = "aaa" } },
                CreatedAtMs = 123456,
                UpdatedAtMs = 123456,
            });
            Assert.That(created.CreatedAtMs, Is.EqualTo(123456));

            var updated = store.SaveDefinition(new CourseDefinition
            {
                Id = id,
                Kind = CourseDefinitionKind.Course,
                Name = "Renamed Course",
                Tracks = new[] { new CourseTrackEntry { Order = 0, BeatmapMd5 = "aaa" } },
                CreatedAtMs = 999999,
                UpdatedAtMs = 200000,
            });

            Assert.That(updated.CreatedAtMs, Is.EqualTo(123456));
            Assert.That(updated.UpdatedAtMs, Is.EqualTo(200000));

            var reloaded = store.GetDefinition(id);
            Assert.That(reloaded, Is.Not.Null);
            Assert.That(reloaded!.CreatedAtMs, Is.EqualTo(123456));
            Assert.That(reloaded.Name, Is.EqualTo("Renamed Course"));
        }
    }
}
