// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Audio;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Mania.Edit.Extension;
using osu.Game.Storyboards;

namespace osu.Game.Rulesets.Mania.Tests.Editor
{
    /// <summary>
    /// Locks the dock's undo block to a self-contained round trip, so an editor snapshot can carry it without touching the
    /// beatmap side of the state.
    /// </summary>
    [TestFixture]
    public class TestExtensionColumnSetStateContributor
    {
        [Test]
        public void TestRestoreRebuildsColumnsAndNotes()
        {
            var original = new ExtensionColumnSet();
            original.Append();
            original.Append();
            original.Append();

            original.AddNote(original.Columns[0], 1000);
            original.AddNote(original.Columns[2], 2000, 500);

            byte[] state = write(original);

            var restored = new ExtensionColumnSet();
            new ExtensionColumnSetStateContributor(restored).Restore(state, state);

            Assert.That(restored.Columns.Count, Is.EqualTo(3));
            Assert.That(restored.Columns[0].Notes.Single().Time, Is.EqualTo(1000));
            Assert.That(restored.Columns[1].Notes, Is.Empty);

            var hold = restored.Columns[2].Notes.Single();
            Assert.That(hold.Time, Is.EqualTo(2000));
            Assert.That(hold.Duration, Is.EqualTo(500));
        }

        [Test]
        public void TestRestoreReplacesCurrentState()
        {
            var source = new ExtensionColumnSet();
            source.Append();
            source.AddNote(source.Columns[0], 4000);

            byte[] state = write(source);

            // The target starts from a different shape, so restoring has to drop columns and notes rather than append.
            var target = new ExtensionColumnSet();
            target.Append();
            target.Append();
            target.AddNote(target.Columns[0], 1000);
            target.AddNote(target.Columns[1], 2000, 100);

            new ExtensionColumnSetStateContributor(target).Restore(state, state);

            Assert.That(target.Columns.Count, Is.EqualTo(1));
            Assert.That(target.Columns[0].Notes.Single().Time, Is.EqualTo(4000));
            Assert.That(target.Columns[0].Notes.Single().Duration, Is.EqualTo(0));
        }

        [Test]
        public void TestRestorePreservesSamples()
        {
            var original = new ExtensionColumnSet();
            original.Append();
            var note = original.AddNote(original.Columns[0], 1000, 500);
            note.Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo("sample.wav", 65));
            note.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_FINISH, HitSampleInfo.BANK_DRUM, volume: 80));

            byte[] state = write(original);
            var restored = new ExtensionColumnSet();
            new ExtensionColumnSetStateContributor(restored).Restore(state, state);

            var samples = restored.Columns.Single().Notes.Single().Samples;
            Assert.That(restored.Columns.Single().Notes.Single().Duration, Is.EqualTo(500));
            Assert.That(samples.Count, Is.EqualTo(2));
            Assert.That(samples[0], Is.TypeOf<ConvertHitObjectParser.FileHitSampleInfo>());
            Assert.That(((ConvertHitObjectParser.FileHitSampleInfo)samples[0]).Filename, Is.EqualTo("sample.wav"));
            Assert.That(samples[0].Volume, Is.EqualTo(65));
            Assert.That(samples[1].Name, Is.EqualTo(HitSampleInfo.HIT_FINISH));
            Assert.That(samples[1].Bank, Is.EqualTo(HitSampleInfo.BANK_DRUM));
            Assert.That(samples[1].Volume, Is.EqualTo(80));
        }

        [Test]
        public void TestStoryboardSamplesLoadAndResaveDeterministically()
        {
            var storyboard = new Storyboard();
            storyboard.GetLayer("Background").Add(new StoryboardSampleInfo(StoryboardElementSource.Beatmap, "first.wav", 1000, 75));
            storyboard.GetLayer("Background").Add(new StoryboardSampleInfo(StoryboardElementSource.Beatmap, "second.wav", 1000, 60));
            var foregroundSample = new StoryboardSampleInfo(StoryboardElementSource.Beatmap, "foreground.wav", 500, 90);
            storyboard.GetLayer("Foreground").Add(foregroundSample);
            var customLayerSample = new StoryboardSampleInfo(StoryboardElementSource.Beatmap, "custom.wav", 250, 85);
            storyboard.GetLayer("Custom").Add(customLayerSample);

            var set = new ExtensionColumnSet();
            var contributor = new ExtensionColumnSetStateContributor(set, storyboard);
            contributor.LoadStoryboardSamples();

            Assert.That(set.Columns.Count, Is.EqualTo(3));
            Assert.That(set.Columns[0].Number.Value, Is.EqualTo(1));
            Assert.That(set.Columns[0].Notes, Is.Empty);
            Assert.That(set.Columns[1].Notes.Single().Time, Is.EqualTo(1000));
            Assert.That(set.Columns[2].Notes.Single().Time, Is.EqualTo(1000));
            Assert.That(((ConvertHitObjectParser.FileHitSampleInfo)set.Columns[1].Notes.Single().Samples.Single()).Filename, Is.EqualTo("first.wav"));

            contributor.PrepareForWrite();

            var savedSamples = storyboard.GetLayer("Background").Elements.OfType<StoryboardSampleInfo>()
                                         .Where(sample => sample.Source == StoryboardElementSource.Beatmap)
                                         .ToArray();

            Assert.That(savedSamples.Select(sample => sample.Path), Is.EqualTo(new[] { "first.wav", "second.wav" }));
            Assert.That(savedSamples.Select(sample => sample.StartTime), Is.EqualTo(new[] { 1000, 1000 }));
            Assert.That(storyboard.GetLayer("Foreground").Elements.OfType<StoryboardSampleInfo>().Single(), Is.SameAs(foregroundSample));
            Assert.That(storyboard.GetLayer("Custom").Elements.OfType<StoryboardSampleInfo>().Single(), Is.SameAs(customLayerSample));
        }

        [Test]
        public void TestStoryboardProjectionSkipsSamplelessNotesAndNonFileSamples()
        {
            var storyboard = new Storyboard();
            var set = new ExtensionColumnSet();
            set.Append();
            set.AddNote(set.Columns[0], 1000);
            var noteWithSamples = set.AddNote(set.Columns[0], 2000);
            noteWithSamples.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_CLAP, HitSampleInfo.BANK_SOFT, volume: 80));
            noteWithSamples.Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo("sample.wav", 65));
            noteWithSamples.Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo(string.Empty, 100));

            new ExtensionColumnSetStateContributor(set, storyboard).PrepareForWrite();

            var savedSamples = storyboard.GetLayer("Background").Elements.OfType<StoryboardSampleInfo>()
                                         .Where(sample => sample.Source == StoryboardElementSource.Beatmap)
                                         .ToArray();

            Assert.That(savedSamples.Select(sample => sample.Path), Is.EqualTo(new[] { "sample.wav", string.Empty }));
            Assert.That(savedSamples.Select(sample => sample.StartTime), Is.EqualTo(new[] { 2000, 2000 }));
        }

        [Test]
        public void TestConversionPreservesPlayfieldSamples()
        {
            var hitObject = new Note { Column = 1, StartTime = 1000 };
            hitObject.Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo("sample.wav", 65));
            hitObject.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_CLAP, HitSampleInfo.BANK_SOFT, volume: 80));

            var extensionNote = ExtensionNoteConversion.ToExtensionNote(hitObject);
            var converted = ExtensionNoteConversion.ToPlayfieldObject(extensionNote, 2, 2000);

            Assert.That(converted.Column, Is.EqualTo(2));
            Assert.That(converted.StartTime, Is.EqualTo(2000));
            Assert.That(converted.Samples.Count, Is.EqualTo(2));
            Assert.That(converted.Samples[0], Is.SameAs(hitObject.Samples[0]));
            Assert.That(converted.Samples[1], Is.SameAs(hitObject.Samples[1]));
        }

        private static byte[] write(ExtensionColumnSet set)
        {
            using (var stream = new MemoryStream())
            {
                new ExtensionColumnSetStateContributor(set).Write(stream);
                return stream.ToArray();
            }
        }
    }
}
