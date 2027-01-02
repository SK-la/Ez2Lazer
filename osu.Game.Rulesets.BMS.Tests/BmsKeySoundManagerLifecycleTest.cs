// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsKeySoundManagerLifecycleTest
    {
        [Test]
        public void TestDisposedManagerGuardsAllPublicOperations()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeySoundManager();

            Assert.DoesNotThrow(manager.Dispose);
            Assert.That(manager.IsDisposed, Is.True);
            Assert.DoesNotThrow(manager.Dispose);

            Assert.DoesNotThrow(() => manager.SetOffset(12));
            Assert.DoesNotThrow(() => manager.SetVolume(0.5));
            Assert.DoesNotThrow(() => manager.SetBackgroundSoundEvents(new List<BmsBackgroundSoundEvent>
            {
                new BmsBackgroundSoundEvent(100, "a.wav"),
            }));
            Assert.DoesNotThrow(() => manager.Update(1000));
            Assert.DoesNotThrow(() => manager.TriggerKeySound("a.wav"));
            Assert.DoesNotThrow(() => manager.Prepare(Array.Empty<HitObject>()));
        }

        [Test]
        public void TestStopSoundsStopsTrackedChannelsAndKeepsSampleCache()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeySoundManager();
            var (sample, firstChannel) = createPlayableSample();
            var secondChannel = createPlayableChannel();
            sample.SetupSequence(s => s.GetChannel()).Returns(firstChannel.Object).Returns(secondChannel.Object);
            var cache = TestReflectionHelpers.GetField<Dictionary<string, ISample>>(manager, "keySoundCache");
            cache["bgm.ogg"] = sample.Object;

            manager.TriggerKeySound("bgm.ogg");

            firstChannel.Verify(c => c.Play(), Times.Once, "the BGM event should start its sample channel");

            manager.StopSounds();

            firstChannel.Verify(c => c.Stop(), Times.Once, "exiting gameplay must stop the still-playing BGM channel");
            Assert.That(TestReflectionHelpers.GetField<List<SampleChannel>>(manager, "activeChannels"), Is.Empty,
                "stopped channels must not stay tracked");
            Assert.That(cache.ContainsKey("bgm.ogg"), Is.True, "stopping playback must keep the decoded sample cached");

            manager.TriggerKeySound("bgm.ogg");
            secondChannel.Verify(c => c.Play(), Times.Once, "a later attempt should be able to replay the cached sample");
        }

        [Test]
        public void TestDisposeStopsTrackedChannels()
        {
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeySoundManager();
            var (sample, channel) = createPlayableSample();
            var cache = TestReflectionHelpers.GetField<Dictionary<string, ISample>>(manager, "keySoundCache");
            cache["bgm.ogg"] = sample.Object;

            manager.TriggerKeySound("bgm.ogg");
            manager.Dispose();

            channel.Verify(c => c.Stop(), Times.Once);
        }

        private static (Mock<ISample> sample, Mock<SampleChannel> channel) createPlayableSample()
        {
            var channel = createPlayableChannel();

            var sample = new Mock<ISample>();
            sample.Setup(s => s.GetChannel()).Returns(channel.Object);

            return (sample, channel);
        }

        private static Mock<SampleChannel> createPlayableChannel()
        {
            var channel = new Mock<SampleChannel>("bgm.ogg") { CallBase = false };
            channel.SetupGet(c => c.Playing).Returns(true);
            channel.Setup(c => c.Play());
            return channel;
        }
    }
}
