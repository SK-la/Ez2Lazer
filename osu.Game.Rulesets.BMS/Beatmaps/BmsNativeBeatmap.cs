// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Playable BMS beatmap for the native route. The base converter produces a plain
    /// <see cref="Beatmap{T}"/>, which drops chart-level BMS events, so STOP intervals are copied here.
    /// </summary>
    internal class BmsNativeBeatmap : Beatmap<BMSHitObject>
    {
        public List<BmsStopEvent> StopEvents { get; } = new List<BmsStopEvent>();

        public List<BmsBgaEvent> BgaEvents { get; } = new List<BmsBgaEvent>();

        public List<BmsMineNote> MineNotes { get; } = new List<BmsMineNote>();

        public List<BmsHiddenNote> HiddenNotes { get; } = new List<BmsHiddenNote>();
    }
}
