// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using Moq;
using osu.Framework.Audio.Sample;
using NUnit.Framework;
using osu.Game.Audio;

namespace osu.Game.Tests.Audio
{
    [TestFixture]
    public class PreviewAudioTimelineTest
    {
        [Test]
        public void TestEventsAdvanceInTimeAndSourceOrder()
        {
            var timeline = new PreviewAudioTimeline();
            timeline.SetEvents(new[]
            {
                new PreviewAudioEvent(20, new SampleInfo("late"), PreviewAudioVolume.Hitsound, 1),
                new PreviewAudioEvent(10, new SampleInfo("first-at-time"), PreviewAudioVolume.Hitsound, 1),
                new PreviewAudioEvent(10, new SampleInfo("second-at-time"), PreviewAudioVolume.Hitsound, 1),
            });

            var played = new List<string>();

            Assert.That(timeline.AdvanceTo(9, _ => Assert.Fail("Delivered an event before its time.")), Is.Zero);
            Assert.That(played, Is.Empty);

            int due = timeline.AdvanceTo(20, e =>
            {
                played.Add(e.SampleInfos[0].LookupNames.First());
            });

            Assert.That(due, Is.EqualTo(3));
            Assert.That(played, Is.EqualTo(new[] { "first-at-time", "second-at-time", "late" }));
            Assert.That(timeline.AdvanceTo(100, _ => Assert.Fail("Delivered an event twice.")), Is.Zero);
        }

        [Test]
        public void TestSeekSkipsPastEventsAndReplaysFromNewPosition()
        {
            var timeline = new PreviewAudioTimeline();
            timeline.SetEvents(new[]
            {
                new PreviewAudioEvent(5, new SampleInfo("before"), PreviewAudioVolume.Hitsound, 1),
                new PreviewAudioEvent(10, new SampleInfo("at-seek"), PreviewAudioVolume.Hitsound, 1),
                new PreviewAudioEvent(15, new SampleInfo("after-seek"), PreviewAudioVolume.Hitsound, 1),
            });

            timeline.Seek(10);

            var played = new List<string>();
            timeline.AdvanceTo(10, e =>
            {
                played.Add(e.SampleInfos[0].LookupNames.First());
            });

            Assert.That(played, Is.EqualTo(new[] { "at-seek" }));

            timeline.Seek(5);
            timeline.AdvanceTo(15, e =>
            {
                played.Add(e.SampleInfos[0].LookupNames.First());
            });

            Assert.That(played, Is.EqualTo(new[] { "at-seek", "before", "at-seek", "after-seek" }));
        }

        [Test]
        public void TestAdvanceDeliversDenseTimelinesWithoutAnEventCap()
        {
            const int event_count = 512;
            var events = new PreviewAudioEvent[event_count];

            for (int i = 0; i < event_count; i++)
                events[i] = new PreviewAudioEvent(i, new SampleInfo($"sample-{i}"), PreviewAudioVolume.Hitsound, 1);

            var timeline = new PreviewAudioTimeline();
            timeline.SetEvents(events);

            int delivered = timeline.AdvanceTo(double.MaxValue, _ => { });

            Assert.That(delivered, Is.EqualTo(event_count));
        }

        [Test]
        public void TestSessionResolvesAllSampleDefinitionsAtTheSameEventTime()
        {
            var attempted = new List<string>();
            using var session = new PreviewAudioSession();

            session.SetTimeline(new[]
            {
                new PreviewAudioEvent(10, new[]
                {
                    new SampleInfo("first"),
                    new SampleInfo("second"),
                }, PreviewAudioVolume.Hitsound, 1)
            }, sampleInfo =>
            {
                attempted.Add(sampleInfo.LookupNames.First());
                return null;
            });

            Assert.That(session.AdvanceTo(9), Is.Zero);
            Assert.That(session.AdvanceTo(10), Is.EqualTo(1));
            Assert.That(attempted, Is.EqualTo(new[] { "first", "second" }));
        }

        [Test]
        public void TestStoppingSamplesPreservesTheTimelineCursor()
        {
            using var session = new PreviewAudioSession();

            session.SetTimeline(new[]
            {
                new PreviewAudioEvent(10, new SampleInfo("sample"), PreviewAudioVolume.Hitsound, 1),
            }, _ => null);

            Assert.That(session.AdvanceTo(10), Is.EqualTo(1));
            session.StopSamples();
            Assert.That(session.AdvanceTo(10), Is.Zero);
        }

        [Test]
        public void TestSessionTracksLoadedSampleEndTime()
        {
            var channel = new Mock<SampleChannel>("test-sample");
            channel.SetupGet(sampleChannel => sampleChannel.Playing).Returns(true);
            channel.Setup(sampleChannel => sampleChannel.Play());

            var sample = new Mock<ISample>();
            sample.SetupGet(s => s.IsLoaded).Returns(true);
            sample.SetupGet(s => s.Length).Returns(5000);
            sample.Setup(s => s.GetChannel()).Returns(channel.Object);

            using var session = new PreviewAudioSession();
            session.SetTimeline(new[]
            {
                new PreviewAudioEvent(10, new SampleInfo("sample"), PreviewAudioVolume.Hitsound, 1),
            }, _ => sample.Object);

            session.AdvanceTo(10);

            Assert.That(session.LatestSampleEndTime, Is.EqualTo(5010));
        }
    }
}
