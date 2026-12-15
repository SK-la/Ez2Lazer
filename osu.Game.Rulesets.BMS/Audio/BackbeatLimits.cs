// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Audio
{
    internal static class BackbeatLimits
    {
        public const long MAX_CHART_BYTES = 64L * 1024 * 1024;
        public const long MAX_COMPRESSED_CHART_BYTES = 64L * 1024 * 1024;
        public const long MAX_ASSET_BYTES = 1L << 30;
    }
}
