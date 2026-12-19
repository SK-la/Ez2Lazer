// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Courses.Screens;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseSelectScreenTest
    {
        [Test]
        public void FailedRunsDoNotIncreaseClearCount()
        {
            var runs = new[]
            {
                new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    Status = CourseRunStatus.Cleared,
                    EnvironmentSnapshotJson = "{}",
                    TrackResults = { new CourseTrackResult { State = CourseTrackState.Passed, ScoreId = Guid.NewGuid() } },
                },
                new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    Status = CourseRunStatus.Cleared,
                    EnvironmentSnapshotJson = "{}",
                    TrackResults = { new CourseTrackResult { State = CourseTrackState.ImportFailed, ScoreId = Guid.NewGuid() } },
                },
                new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    Status = CourseRunStatus.Cleared,
                    TrackResults = { new CourseTrackResult { State = CourseTrackState.Passed, ScoreId = Guid.NewGuid() } },
                },
                new CourseRunResult
                {
                    RunId = Guid.NewGuid(),
                    Status = CourseRunStatus.Cleared,
                    RelationInvalid = true,
                    InvalidReason = "score_hash_mismatch",
                    EnvironmentSnapshotJson = "{}",
                    TrackResults = { new CourseTrackResult { State = CourseTrackState.Passed, ScoreId = Guid.NewGuid() } },
                },
                new CourseRunResult { RunId = Guid.NewGuid(), Status = CourseRunStatus.Failed },
                new CourseRunResult { RunId = Guid.NewGuid(), Status = CourseRunStatus.Aborted },
            };

            Assert.That(CourseSelectScreen.CountClearedRuns(runs), Is.EqualTo(1));
        }
    }
}
