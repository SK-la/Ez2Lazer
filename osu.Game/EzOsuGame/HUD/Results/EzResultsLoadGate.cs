// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Tracks the latest asynchronous results load so cancelled work cannot overwrite newer content.
    /// </summary>
    public sealed class EzResultsLoadGate
    {
        public int Current { get; private set; }

        public int Begin() => ++Current;

        public bool IsCurrent(int token) => token == Current;

        public void Invalidate() => ++Current;
    }
}
