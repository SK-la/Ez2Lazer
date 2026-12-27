// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Game.Audio;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.Objects.Legacy;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Guards the preloading-disabled path: note keysounds may load lazily, but the BGM timeline must
    /// still be installed and every gameplay working-beatmap wrapper must keep its keysound manager.
    /// </summary>
    [TestFixture]
    public class BmsWorkingBeatmapAudioPreparationTest
    {
        private const string chart_with_bgm = """
                                              #TITLE BGM
                                              #WAV01 bgm.wav
                                              #WAV02 hit.wav
                                              #00101:01
                                              #00111:02
                                              """;

        private string directory = null!;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "ez2lazer-bms-audio-prep-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "test.bms"), chart_with_bgm, Encoding.UTF8);
        }

        [TearDown]
        public void TearDown()
        {
            BmsRuntimeAudioContext.Clear();

            try
            {
                Directory.Delete(directory, true);
            }
            catch
            {
                // not important for the test outcome
            }
        }

        [Test]
        public void TestPrepareAudioWithoutPreloadInstallsBackgroundTimeline()
        {
            var (working, manager) = createWorkingBeatmapWithManager();

            working.PrepareAudio(preloadKeysounds: false);

            Assert.That(manager.PreloadTask, Is.Null, "disabling preload must not start sample decoding");
            Assert.That(BmsRuntimeAudioContext.KeysoundManager, Is.SameAs(manager), "the manager must be visible to the sample skin");

            var bgmEvents = TestReflectionHelpers.GetField<List<BmsBackgroundSoundEvent>>(manager, "backgroundEvents");
            Assert.That(bgmEvents, Has.Count.EqualTo(1), "the chart's BGM channel must be installed even when keysound preloading is disabled");

            manager.Update(bgmEvents[0].Time);

            Assert.That(TestReflectionHelpers.GetField<int>(manager, "nextBackgroundIndex"), Is.EqualTo(1),
                "Update must consume the installed BGM timeline");
        }

        [Test]
        public void TestPreviewEventsIncludeBackgroundAndNoteSamplesWithoutPreloading()
        {
            var (working, manager) = createWorkingBeatmapWithManager();

            PreviewAudioEvent[] events = working.GetPreviewAudioEvents(working.Beatmap).ToArray();
            string[] filenames = events.SelectMany(audioEvent => audioEvent.SampleInfos)
                                       .OfType<ConvertHitObjectParser.FileHitSampleInfo>()
                                       .Select(sampleInfo => sampleInfo.Filename)
                                       .ToArray();

            Assert.That(filenames, Does.Contain("bgm.wav").And.Contain("hit.wav"));
            Assert.That(manager.PreloadTask, Is.Null, "building preview events must not decode the chart's entire sample set");
        }

        [Test]
        public void TestPrepareAudioWithPreloadMarksPreparedAndStartsDecode()
        {
            var (working, manager) = createWorkingBeatmapWithManager();

            working.PrepareAudio();

            Assert.That(manager.IsPrepared, Is.True, "the default path must prepare the chart");
            Assert.That(manager.PreloadTask, Is.Not.Null, "a chart with keysounds must start the background decode");
        }

        [Test]
        public void TestManiaConversionKeepsKeysoundManagerWhenPreloadIsDisabled()
        {
            var (working, manager) = createWorkingBeatmapWithManager();
            working.PrepareAudio(preloadKeysounds: false);

            var converted = new ManiaConvertedWorkingBeatmap(working, createUninitialisedAudioManager(), preloadKeysounds: false);

            Assert.That(converted.KeysoundManager, Is.SameAs(manager),
                "the mania wrapper must keep the source manager so BmsPlayer can drive BGM and the skin can resolve keysounds");
            Assert.That(converted.Skin, Is.TypeOf<BMSExternalSampleSkin>());
        }

        private (BMSWorkingBeatmap working, BmsKeysoundManager manager) createWorkingBeatmapWithManager()
        {
            var working = new BMSWorkingBeatmap(Path.Combine(directory, "test.bms"), createUninitialisedAudioManager());
            var manager = TestReflectionHelpers.CreateUninitialisedBmsKeysoundManager();

            // Skip BmsKeysoundManager's audio-store construction, which needs a live AudioManager.
            // The manager behaviour under test starts at PrepareAudio / ManiaConvertedWorkingBeatmap.
            TestReflectionHelpers.SetField(working, "<KeysoundManager>k__BackingField", manager);

            return (working, manager);
        }

        private static AudioManager createUninitialisedAudioManager()
        {
#pragma warning disable SYSLIB0050
            return (AudioManager)FormatterServices.GetUninitializedObject(typeof(AudioManager));
#pragma warning restore SYSLIB0050
        }
    }
}
