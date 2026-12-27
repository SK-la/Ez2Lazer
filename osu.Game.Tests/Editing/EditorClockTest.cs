// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Screens.Edit;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class EditorClockTest
    {
        [Test]
        public void TestPreviewEventsExtendClockEndTime()
        {
            using var clock = new EditorClock(new Beatmap());

            Assert.That(clock.TrackLength, Is.EqualTo(60000));

            clock.PreviewEventEndTime = 120000;

            Assert.That(clock.TrackLength, Is.EqualTo(120000));
        }
    }
}
