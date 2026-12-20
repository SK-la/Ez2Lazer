// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Tracks the latest asynchronous results load so cancelled work cannot overwrite newer content.
    /// </summary>
    public sealed class EzResultsV2LoadGate
    {
        private int generation;

        public int Current => generation;

        public int Begin() => ++generation;

        public bool IsCurrent(int token) => token == generation;

        public void Invalidate() => ++generation;
    }
}
