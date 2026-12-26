// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    public partial class BMSBeatmapDecoder
    {
        /// <summary>
        /// Internal category for an object stored on a decoded timeline lane.
        /// </summary>
        private enum TimelineNoteKind
        {
            /// <summary>Ordinary playable note.</summary>
            Normal,
            /// <summary>Long-note start or end event.</summary>
            Long,
            /// <summary>Invisible note that does not become a playable hit object.</summary>
            Hidden,
            /// <summary>Mine event that is stored separately from playable hit objects.</summary>
            Mine,
        }
    }
}
