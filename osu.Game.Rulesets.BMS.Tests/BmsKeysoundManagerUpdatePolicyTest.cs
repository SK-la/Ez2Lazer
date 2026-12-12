// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsKeysoundManagerUpdatePolicyTest
    {
        [Test]
        public void TestUpdateCapsTriggeredEventsPerFrame()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();
            var events = new List<BmsBackgroundSoundEvent>();

            for (int i = 0; i < 100; i++)
                events.Add(new BmsBackgroundSoundEvent(0, string.Empty));

            manager.SetBackgroundSoundEvents(events);
            manager.Update(0);

            int nextIndex = TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex");
            Assert.That(nextIndex, Is.EqualTo(32), "update should cap background triggers to 32 per frame");
        }

        [Test]
        public void TestUpdateDropsStaleEvents()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();

            manager.SetBackgroundSoundEvents(new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(0, string.Empty),
                new BmsBackgroundSoundEvent(50, string.Empty),
                new BmsBackgroundSoundEvent(100, string.Empty),
            });

            manager.Update(1000);

            int nextIndex = TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex");
            Assert.That(nextIndex, Is.EqualTo(3), "all events should be discarded as stale when far behind current time");
        }

        [Test]
        public void TestUpdateRewindResetsIndexFromCurrentTime()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();

            manager.SetBackgroundSoundEvents(new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(100, string.Empty),
                new BmsBackgroundSoundEvent(200, string.Empty),
                new BmsBackgroundSoundEvent(300, string.Empty),
            });

            manager.Update(350);
            manager.Update(150);

            int nextIndex = TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex");
            Assert.That(nextIndex, Is.EqualTo(1), "rewind should reposition index based on current time and then progress");
        }

        [Test]
        public void TestPrepareRegistersBackgroundTimeline()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();

            var events = new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(100, string.Empty),
                new BmsBackgroundSoundEvent(200, string.Empty),
            };

            manager.Prepare(Array.Empty<HitObject>(), events);

            Assert.That(manager.IsPrepared, Is.True);

            manager.Update(100);

            int nextIndex = TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex");
            Assert.That(nextIndex, Is.EqualTo(1), "Prepare should install background events for Update to consume");
        }

        [Test]
        public void TestEnsureBackgroundSoundEventsInstallsTimelineWhenPreloadingWasSkipped()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();

            // Mirrors PrepareAudio(preloadKeysounds: false): no Prepare, only the timeline gets installed.
            manager.EnsureBackgroundSoundEvents(new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(100, string.Empty),
                new BmsBackgroundSoundEvent(200, string.Empty),
            });

            Assert.That(manager.IsPrepared, Is.False, "installing the BGM timeline must not pretend samples were preloaded");

            manager.Update(100);

            int nextIndex = TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex");
            Assert.That(nextIndex, Is.EqualTo(1), "the installed timeline must be consumable by Update without Prepare");
        }

        [Test]
        public void TestEnsureBackgroundSoundEventsNeverRewindsAnInstalledTimeline()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();
            var events = new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(100, string.Empty),
                new BmsBackgroundSoundEvent(200, string.Empty),
                new BmsBackgroundSoundEvent(300, string.Empty),
            };

            manager.SetBackgroundSoundEvents(events);
            manager.Update(200);

            Assert.That(TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex"), Is.EqualTo(2));

            manager.EnsureBackgroundSoundEvents(events);

            Assert.That(TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex"), Is.EqualTo(2),
                "a repeated install must not reset playback to the start of the chart");
        }

        [Test]
        public void TestLatePrimaryBgmEventIsNotDroppedAsStale()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();
            var sample = new TrackingSample();
            var cache = TestReflectionHelpers.GetField<Dictionary<string, ISample>>(manager, "keysoundCache");
            cache["long-floor.ogg"] = sample;

            manager.SetBackgroundSoundEvents(new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(0, "long-floor.ogg", isPrimaryBgm: true),
            });

            // The BGM event is at chart start, but loader/fade-in can make the driver first update later.
            manager.Update(1000);

            Assert.That(sample.ChannelsCreated, Is.EqualTo(1), "the long channel-01 backing track must still start when gameplay initialization is late");
            Assert.That(TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex"), Is.EqualTo(1));
        }

        [Test]
        public void TestLateNonPrimaryBackgroundEventIsStillDropped()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();
            var sample = new TrackingSample();
            var cache = TestReflectionHelpers.GetField<Dictionary<string, ISample>>(manager, "keysoundCache");
            cache["late.wav"] = sample;

            manager.SetBackgroundSoundEvents(new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(0, "late.wav"),
            });

            manager.Update(1000);

            Assert.That(sample.ChannelsCreated, Is.Zero, "late one-shot effects should keep the stale-event policy");
        }

        [Test]
        public void TestUpdatePlaysInstalledBackgroundSamples()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();
            var sample = new TrackingSample();
            var cache = TestReflectionHelpers.GetField<Dictionary<string, ISample>>(manager, "keysoundCache");
            cache["intro.wav"] = sample;

            manager.EnsureBackgroundSoundEvents(new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(0, "intro.wav"),
            });

            manager.Update(0);

            Assert.That(sample.ChannelsCreated, Is.EqualTo(1), "Update must dispatch the BGM event to its resolved sample");
        }

        private sealed class TrackingSample : Sample
        {
            public TrackingSample()
                : base("tracking")
            {
            }

            public int ChannelsCreated { get; private set; }

            public override double Length => 0;

            protected override SampleChannel CreateChannel()
            {
                ChannelsCreated++;
                return new TrackingChannel(Name);
            }
        }

        private sealed class TrackingChannel : SampleChannel
        {
            public TrackingChannel(string name)
                : base(name)
            {
            }

            public override bool Playing => true;
        }
    }
}
