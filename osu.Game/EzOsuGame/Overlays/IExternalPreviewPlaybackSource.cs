// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Overlays
{
    /// <summary>
    /// Provides playback position and seeking for previews whose audio is not driven by the global music track.
    /// </summary>
    public interface IExternalPreviewPlaybackSource
    {
        /// <summary>
        /// The current playback position in milliseconds.
        /// </summary>
        double CurrentTime { get; }

        /// <summary>
        /// The end time of the playback timeline in milliseconds.
        /// </summary>
        double EndTime { get; }

        /// <summary>
        /// Whether playback is currently advancing.
        /// </summary>
        bool IsRunning { get; }

        /// <summary>
        /// Seeks playback to the specified time in milliseconds.
        /// </summary>
        void Seek(double time);
    }
}
