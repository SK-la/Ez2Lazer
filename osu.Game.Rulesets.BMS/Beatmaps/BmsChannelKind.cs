// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Semantic category assigned to a raw BMS channel during decoding.
    /// </summary>
    public enum BmsChannelKind
    {
        /// <summary>Background audio on channel 01.</summary>
        BackgroundSound,
        /// <summary>Measure-length multiplier on channel 02.</summary>
        MeasureRate,
        /// <summary>Direct BPM change on channel 03.</summary>
        BpmChange,
        /// <summary>Base BGA image on channel 04.</summary>
        BgaBase,
        /// <summary>Poor-animation BGA sequence on channel 06.</summary>
        PoorBga,
        /// <summary>Overlay BGA image on channel 07.</summary>
        BgaLayer,
        /// <summary>Extended BPM change on channel 08.</summary>
        ExtendedBpm,
        /// <summary>Stop-duration event on channel 09.</summary>
        Stop,
        /// <summary>Scroll-speed change on channel SC.</summary>
        Scroll,
        /// <summary>Playable visible note on a mapped key or scratch lane.</summary>
        VisibleNote,
        /// <summary>Invisible note event on a mapped key or scratch lane.</summary>
        InvisibleNote,
        /// <summary>Long-note event on a mapped key or scratch lane.</summary>
        LongNote,
        /// <summary>Mine event on a mapped key or scratch lane.</summary>
        Mine,
    }
}
