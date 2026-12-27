// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Audio
{
    /// <summary>
    /// Provides playback position and seeking for previews whose audio is not driven by the global music track.
    /// </summary>
    public interface IExternalPreviewPlaybackSource
    {
        /// <summary>
        /// Whether this source currently owns the global preview transport.
        /// </summary>
        bool IsActive => true;

        /// <summary>
        /// Whether this source owns hit-object sample playback while it is active.
        /// </summary>
        bool HandlesHitObjectSamples => false;

        /// <summary>
        /// Whether this source owns storyboard sample playback while it is active.
        /// </summary>
        bool HandlesStoryboardSamples => false;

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

        /// <summary>
        /// Moves playback to the source's configured preview start position.
        /// </summary>
        void Restart() => Seek(0);

        /// <summary>
        /// Starts or pauses playback while retaining the current position.
        /// </summary>
        void SetPlaying(bool playing);
    }
}
