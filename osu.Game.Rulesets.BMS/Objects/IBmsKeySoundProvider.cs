// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Audio;

namespace osu.Game.Rulesets.BMS.Objects
{
    /// <summary>
    /// Provides keySound samples for BMS objects.
    /// </summary>
    public interface IBmsKeySoundProvider
    {
        IReadOnlyList<HitSampleInfo> KeySoundSamples { get; }
    }
}
