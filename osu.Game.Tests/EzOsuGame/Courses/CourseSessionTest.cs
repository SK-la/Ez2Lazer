// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Courses.Gameplay;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mania.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Tests.EzOsuGame.Courses
{
    [TestFixture]
    public class CourseSessionTest
    {
        private static CourseDefinition createDefinition(int trackCount = 2, string contentHash = "hash") => new CourseDefinition
        {
            CourseId = Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Name = "会话卡组",
            ContentHash = contentHash,
            Tracks = Enumerable.Range(0, trackCount)
                               .Select(i => new CourseTrackEntry { BeatmapMd5 = $"md5-{i}" })
                               .ToList(),
        };

        private static CourseSession createSession(CourseDefinition? definition = null) => new CourseSession(
            definition ?? createDefinition(),
            new GameplayEnvironment { JudgeMode = EzEnumJudgeMode.Lazer, OffsetPlusMania = 0.25 },
            new Mod[] { new ManiaModDoubleTime() });

        [Test]
        public void InitialStateIsStageReadyWithFullHealth()
        {
            var session = createSession();

            Assert.That(session.State, Is.EqualTo(CourseSessionState.StageReady));
            Assert.That(session.CarriedHealth, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(session.CurrentTrackIndex, Is.EqualTo(0));
            Assert.That(session.CompletedTrackIndexes, Is.Empty);
            Assert.That(session.TrackResults, Is.Empty);
            Assert.That(session.IsAllTracksCompleted, Is.False);
        }

        [Test]
        public void ContentHashDelegatesToDefinition()
        {
            var session = createSession(createDefinition(contentHash: "abc"));

            Assert.That(session.ContentHash, Is.EqualTo("abc"));
        }

        [Test]
        public void CurrentTrackEntryResolvesByIndex()
        {
            var session = createSession();
            session.CurrentTrackIndex = 1;

            Assert.That(session.CurrentTrackEntry!.BeatmapMd5, Is.EqualTo("md5-1"));

            session.CurrentTrackIndex = session.Definition.Tracks.Count;

            Assert.That(session.CurrentTrackEntry, Is.Null);
        }

        [Test]
        public void AddTrackResultCollectsOrderAndCarriesEndHealth()
        {
            var session = createSession(createDefinition(trackCount: 2));

            session.AddTrackResult(createTrackResult(1, endHealth: 0.6));
            Assert.That(session.TrackResults, Has.Count.EqualTo(1));
            Assert.That(session.CompletedTrackIndexes, Does.Contain(0));
            Assert.That(session.CarriedHealth, Is.EqualTo(0.6).Within(1e-9));
            Assert.That(session.IsAllTracksCompleted, Is.False);

            session.AddTrackResult(createTrackResult(2, endHealth: 0.4));
            Assert.That(session.TrackResults, Has.Count.EqualTo(2));
            Assert.That(session.CompletedTrackIndexes, Does.Contain(1));
            Assert.That(session.CarriedHealth, Is.EqualTo(0.4).Within(1e-9));
            Assert.That(session.IsAllTracksCompleted, Is.True);
        }

        private static CourseTrackResult createTrackResult(int order, double endHealth) => new CourseTrackResult
        {
            Order = order,
            EndHealth = endHealth,
            Statistics = new Dictionary<HitResult, int> { { HitResult.Perfect, 10 } },
            MaximumStatistics = new Dictionary<HitResult, int> { { HitResult.Perfect, 10 } },
        };
    }
}
