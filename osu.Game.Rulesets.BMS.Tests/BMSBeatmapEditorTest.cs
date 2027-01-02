// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Edit;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Storyboards;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BMSBeatmapEditorTest
    {
        [Test]
        public void TestComposerUsesManiaEditor()
        {
            Assert.That(new BMSRuleset().CreateHitObjectComposer(), Is.TypeOf<ManiaHitObjectComposer>());
        }

        [Test]
        public void TestEditorConversionPreservesBmsColumnsNotesAndSamples()
        {
            var noteSample = new HitSampleInfo("key1");
            var holdSample = new HitSampleInfo("key2");
            var source = new BMSBeatmap
            {
                TotalColumns = 8,
                HitObjects =
                {
                    new BMSNote
                    {
                        StartTime = 1000,
                        Column = 2,
                        IsScratch = true,
                        Samples = { noteSample },
                    },
                    new BMSHoldNote
                    {
                        StartTime = 2000,
                        Duration = 500,
                        Column = 7,
                        Samples = { holdSample },
                    },
                },
            };
            var converter = new BMSRuleset().CreateBeatmapConverter(source);
            var convertedEvents = new List<(HitObject source, IEnumerable<HitObject> converted)>();
            converter.ObjectConverted += (sourceObject, convertedObjects) => convertedEvents.Add((sourceObject, convertedObjects.ToArray()));

            Assert.That(converter.CanConvert(), Is.True);

            ManiaBeatmap converted = (ManiaBeatmap)converter.Convert();

            Assert.That(converted.TotalColumns, Is.EqualTo(8));
            Assert.That(converted.HitObjects[0], Is.TypeOf<BmsManiaNote>());
            Assert.That(converted.HitObjects[1], Is.TypeOf<BmsManiaHoldNote>());
            Assert.That(converted.HitObjects.Select(hitObject => hitObject.Column), Is.EqualTo(new[] { 2, 7 }));
            Assert.That(converted.HitObjects[0].StartTime, Is.EqualTo(1000));
            Assert.That(((HoldNote)converted.HitObjects[1]).Duration, Is.EqualTo(500));
            Assert.That(((BmsManiaNote)converted.HitObjects[0]).IsScratch, Is.True);
            Assert.That(((BmsManiaNote)converted.HitObjects[0]).KeySoundSamples.Single(), Is.SameAs(noteSample));
            Assert.That(((BmsManiaHoldNote)converted.HitObjects[1]).KeySoundSamples.Single(), Is.SameAs(holdSample));
            Assert.That(converted.BeatmapInfo, Is.Not.SameAs(source.BeatmapInfo));
            Assert.That(converted.ControlPointInfo, Is.Not.SameAs(source.ControlPointInfo));
            Assert.That(convertedEvents.Select(entry => entry.source), Is.EqualTo(source.HitObjects));
            Assert.That(convertedEvents.SelectMany(entry => entry.converted), Is.EqualTo(converted.HitObjects));
        }

        [Test]
        public void TestEditorStoryboardReceivesBackgroundEventsAtOriginalTimes()
        {
            var source = new BMSBeatmap
            {
                BackgroundSoundEvents =
                {
                    new BmsBackgroundSoundEvent(1250, "bg/first.wav"),
                    new BmsBackgroundSoundEvent(1250, "bg/first.wav"),
                    new BmsBackgroundSoundEvent(2500, "bg/second.wav"),
                },
            };
            var storyboard = new Storyboard();

            new BMSRuleset().AugmentEditorStoryboard(storyboard, source);
            new BMSRuleset().AugmentEditorStoryboard(storyboard, source);

            StoryboardSampleInfo[] samples = storyboard.GetLayer(BmsStoryboardPreviewAugment.SAMPLE_LAYER_NAME).Elements.OfType<StoryboardSampleInfo>().ToArray();

            Assert.That(samples.Select(sample => sample.StartTime), Is.EqualTo(new[] { 1250, 1250, 2500 }));
            Assert.That(samples.Select(sample => sample.Path), Is.EqualTo(new[] { "bg/first.wav", "bg/first.wav", "bg/second.wav" }));
        }

        [Test]
        public void TestNativeRulesetKeepsBmsConverter()
        {
            var nativeRuleset = new BMSNativeRuleset();

            Assert.That(nativeRuleset.CreateBeatmapConverter(new BMSBeatmap()), Is.TypeOf<BMSBeatmapConverter>());
            Assert.That(nativeRuleset.CreateHitObjectComposer(), Is.Null);
        }
    }
}
