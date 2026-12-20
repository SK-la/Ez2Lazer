// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Audio;

namespace osu.Game.Rulesets.Mania.Edit.Extension
{
    /// <summary>
    /// An extension note. Its placement is session-level; its samples are also persisted through the beatmap storyboard.
    /// </summary>
    /// <remarks>
    /// Selection is not stored here. The dock's blueprint container owns it, the same way the composer's container owns the
    /// selection of playfield objects.
    /// </remarks>
    public class ExtensionNote
    {
        /// <summary>
        /// The owning column. Maintained by <see cref="ExtensionColumnSet"/>; <see cref="ExtensionColumn.Notes"/> is the
        /// authoritative storage.
        /// </summary>
        public ExtensionColumn? Column { get; internal set; }

        public double Time { get; set; }

        /// <summary>
        /// Length in milliseconds. Zero for a tap note.
        /// </summary>
        public double Duration { get; set; }

        /// <summary>
        /// Samples carried by this note when moving between the extension columns and playfield.
        /// </summary>
        public List<HitSampleInfo> Samples { get; } = new List<HitSampleInfo>();

        public ExtensionNote(double time, double duration = 0)
        {
            Time = time;
            Duration = duration;
        }
    }
}
