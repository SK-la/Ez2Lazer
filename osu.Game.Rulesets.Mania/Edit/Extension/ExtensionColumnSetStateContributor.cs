// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using osu.Game.Audio;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Screens.Edit;
using osu.Game.Storyboards;

namespace osu.Game.Rulesets.Mania.Edit.Extension
{
    /// <summary>
    /// Stores the session-level extension columns in the editor's undo snapshots.
    /// </summary>
    /// <remarks>
    /// The contributor keeps column ownership and sample metadata in undo snapshots while projecting samples into the
    /// beatmap storyboard for the existing legacy encoder.
    /// </remarks>
    public class ExtensionColumnSetStateContributor : IEditorStateContributor, IEditorStatePreparer
    {
        private readonly ExtensionColumnSet columnSet;
        private readonly Storyboard? storyboard;

        public ExtensionColumnSetStateContributor(ExtensionColumnSet columnSet)
        {
            this.columnSet = columnSet;
        }

        public ExtensionColumnSetStateContributor(ExtensionColumnSet columnSet, Storyboard storyboard)
            : this(columnSet)
        {
            this.storyboard = storyboard;
        }

        public void LoadStoryboardSamples()
        {
            if (storyboard == null)
                return;

            if (columnSet.Columns.Count == 0)
                columnSet.Append();

            var orderedSamples = getBeatmapSamples(storyboard)
                                 .Select((sample, index) => (sample, index))
                                 .OrderBy(entry => entry.sample.StartTime)
                                 .ThenBy(entry => entry.index);

            foreach (var group in orderedSamples.GroupBy(entry => entry.sample.StartTime))
            {
                int simultaneousIndex = 0;

                foreach (var entry in group)
                {
                    int columnIndex = Math.Min(simultaneousIndex + 1, ExtensionColumnSet.MAX_COLUMN_COUNT - 1);

                    while (columnSet.Columns.Count <= columnIndex)
                        columnSet.Append();

                    columnSet.Add(columnSet.Columns[columnIndex], ExtensionNoteConversion.ToExtensionNote(entry.sample));
                    simultaneousIndex++;
                }
            }
        }

        public void PrepareForWrite() => syncStoryboardSamples();

        public void Write(MemoryStream stream)
        {
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(columnSet.Columns.Count);

                foreach (var column in columnSet.Columns)
                {
                    writer.Write(column.Notes.Count);

                    foreach (var note in column.Notes)
                    {
                        writer.Write(note.Time);
                        writer.Write(note.Duration);
                        writer.Write(note.Samples.Count);

                        foreach (var sample in note.Samples)
                            writeSample(writer, sample);
                    }
                }
            }
        }

        public void Restore(byte[] previous, byte[] current) => readInto(current);

        private void readInto(byte[] state)
        {
            var columns = new List<List<(double time, double duration, List<HitSampleInfo> samples)>>();

            try
            {
                using (var stream = new MemoryStream(state))
                using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
                {
                    if (stream.Length - stream.Position < sizeof(int))
                        return;

                    int columnCount = reader.ReadInt32();

                    if (columnCount < 0 || columnCount > ExtensionColumnSet.MAX_COLUMN_COUNT
                                        || (long)columnCount * sizeof(int) > stream.Length - stream.Position)
                        return;

                    for (int i = 0; i < columnCount; i++)
                    {
                        if (stream.Length - stream.Position < sizeof(int))
                            return;

                        int noteCount = reader.ReadInt32();

                        if (noteCount < 0 || (long)noteCount * (sizeof(double) * 2 + sizeof(int)) > stream.Length - stream.Position)
                            return;

                        var notes = new List<(double, double, List<HitSampleInfo>)>(noteCount);

                        for (int j = 0; j < noteCount; j++)
                        {
                            double time = reader.ReadDouble();
                            double duration = reader.ReadDouble();
                            int sampleCount = reader.ReadInt32();

                            if (sampleCount < 0 || sampleCount > (stream.Length - stream.Position) / 6)
                                return;

                            var samples = new List<HitSampleInfo>(sampleCount);

                            for (int k = 0; k < sampleCount; k++)
                            {
                                var sample = readSample(reader);

                                if (sample == null)
                                    return;

                                samples.Add(sample);
                            }

                            notes.Add((time, duration, samples));
                        }

                        columns.Add(notes);
                    }
                }
            }
            catch (EndOfStreamException)
            {
                return;
            }
            catch (IOException)
            {
                return;
            }

            // Redundant columns go before missing ones are added, so the surviving ones keep their identity and the
            // drawables they own.
            while (columnSet.Columns.Count > columns.Count)
                columnSet.RemoveLast();

            while (columnSet.Columns.Count < columns.Count)
                columnSet.Append();

            for (int i = 0; i < columns.Count; i++)
            {
                var column = columnSet.Columns[i];
                var notes = columns[i];

                column.Notes.Clear();

                foreach (var (time, duration, samples) in notes)
                {
                    var note = columnSet.AddNote(column, time, duration);
                    note.Samples.AddRange(samples);
                }
            }
        }

        private void syncStoryboardSamples()
        {
            if (storyboard == null)
                return;

            foreach (var layer in storyboard.Layers)
                layer.Elements.RemoveAll(element => element is StoryboardSampleInfo sample && sample.Source == StoryboardElementSource.Beatmap);

            var backgroundLayer = storyboard.GetLayer("Background");
            var notes = columnSet.Columns.SelectMany((column, columnIndex) =>
                                     column.Notes.Select((note, noteIndex) => (note, columnIndex, noteIndex)))
                                 .OrderBy(entry => entry.note.Time)
                                 .ThenBy(entry => entry.columnIndex)
                                 .ThenBy(entry => entry.noteIndex);

            foreach (var entry in notes)
            {
                if (entry.note.Samples.Count == 0)
                {
                    backgroundLayer.Add(new StoryboardSampleInfo(StoryboardElementSource.Beatmap, string.Empty, entry.note.Time, 100));
                    continue;
                }

                foreach (var sample in entry.note.Samples)
                {
                    backgroundLayer.Add(new StoryboardSampleInfo(
                        StoryboardElementSource.Beatmap,
                        ExtensionNoteConversion.ToStoryboardPath(sample),
                        entry.note.Time,
                        sample.Volume));
                }
            }
        }

        private static IEnumerable<StoryboardSampleInfo> getBeatmapSamples(Storyboard storyboard)
        {
            string[] legacyLayers = { "Background", "Fail", "Pass", "Foreground", "Overlay" };

            foreach (string layerName in legacyLayers)
            {
                foreach (var sample in storyboard.GetLayer(layerName).Elements.OfType<StoryboardSampleInfo>())
                {
                    if (sample.Source == StoryboardElementSource.Beatmap)
                        yield return sample;
                }
            }
        }

        private static void writeSample(BinaryWriter writer, HitSampleInfo sample)
        {
            switch (sample)
            {
                case ConvertHitObjectParser.FileHitSampleInfo fileSample:
                    writer.Write((byte)2);
                    writer.Write(fileSample.Filename);
                    writer.Write(fileSample.Volume);
                    break;

                case ConvertHitObjectParser.LegacyHitSampleInfo legacySample:
                    writer.Write((byte)1);
                    writer.Write(legacySample.Name);
                    writer.Write(legacySample.BankSpecified);
                    writer.Write(legacySample.Bank);
                    writer.Write(legacySample.Volume);
                    writer.Write(legacySample.EditorAutoBank);
                    writer.Write(legacySample.CustomSampleBank);
                    writer.Write(legacySample.IsLayered);
                    break;

                default:
                    writer.Write((byte)0);
                    writer.Write(sample.Name);
                    writer.Write(sample.Bank);
                    writer.Write(sample.Suffix != null);

                    if (sample.Suffix != null)
                        writer.Write(sample.Suffix);

                    writer.Write(sample.Volume);
                    writer.Write(sample.EditorAutoBank);
                    writer.Write(sample.UseBeatmapSamples);
                    break;
            }
        }

        private static HitSampleInfo? readSample(BinaryReader reader)
        {
            switch (reader.ReadByte())
            {
                case 0:
                {
                    string name = reader.ReadString();
                    string bank = reader.ReadString();
                    string? suffix = reader.ReadBoolean() ? reader.ReadString() : null;
                    int volume = reader.ReadInt32();
                    bool editorAutoBank = reader.ReadBoolean();
                    bool useBeatmapSamples = reader.ReadBoolean();

                    return new HitSampleInfo(name, bank, suffix, volume, editorAutoBank, useBeatmapSamples);
                }

                case 1:
                {
                    string name = reader.ReadString();
                    bool bankSpecified = reader.ReadBoolean();
                    string bank = reader.ReadString();
                    int volume = reader.ReadInt32();
                    bool editorAutoBank = reader.ReadBoolean();
                    int customSampleBank = reader.ReadInt32();
                    bool isLayered = reader.ReadBoolean();

                    return new ConvertHitObjectParser.LegacyHitSampleInfo(name, bankSpecified ? bank : null, volume, editorAutoBank, customSampleBank, isLayered)
                    {
                        BankSpecified = bankSpecified,
                    };
                }

                case 2:
                    return new ConvertHitObjectParser.FileHitSampleInfo(reader.ReadString(), reader.ReadInt32());

                default:
                    return null;
            }
        }
    }
}
