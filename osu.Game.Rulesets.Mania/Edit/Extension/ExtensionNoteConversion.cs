// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Game.Audio;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Storyboards;

namespace osu.Game.Rulesets.Mania.Edit.Extension
{
    /// <summary>
    /// Converts notes between the extension note model (<see cref="ExtensionNote"/>) and the playfield model.
    /// </summary>
    /// <remarks>
    /// Extension columns have no playfield column. Conversions preserve timing and samples while leaving the destination
    /// column to the caller.
    /// </remarks>
    public static class ExtensionNoteConversion
    {
        /// <summary>
        /// Creates the playfield object an extension note maps to.
        /// </summary>
        public static ManiaHitObject ToPlayfieldObject(ExtensionNote note, int column, double startTime)
        {
            ManiaHitObject hitObject = note.Duration > 0
                ? new HoldNote { Column = column, StartTime = startTime, Duration = note.Duration }
                : new Note { Column = column, StartTime = startTime };

            hitObject.Samples.Clear();

            foreach (var sample in note.Samples)
                hitObject.Samples.Add(sample);

            return hitObject;
        }

        /// <summary>
        /// Creates the extension note a playfield object maps to, keeping the object's start time and length.
        /// </summary>
        public static ExtensionNote ToExtensionNote(ManiaHitObject hitObject)
        {
            var note = new ExtensionNote(hitObject.StartTime, hitObject is HoldNote hold ? hold.Duration : 0);
            note.Samples.AddRange(hitObject.Samples);
            return note;
        }

        /// <summary>
        /// Creates an extension note from a beatmap storyboard sample.
        /// </summary>
        public static ExtensionNote ToExtensionNote(StoryboardSampleInfo sample)
        {
            var note = new ExtensionNote(sample.StartTime);
            note.Samples.Add(new ConvertHitObjectParser.FileHitSampleInfo(sample.Path, sample.Volume));
            return note;
        }

        /// <summary>
        /// Gets the legacy path used to persist a sample event.
        /// </summary>
        public static string ToStoryboardPath(HitSampleInfo sample) => sample.LookupNames.FirstOrDefault() ?? string.Empty;
    }
}
