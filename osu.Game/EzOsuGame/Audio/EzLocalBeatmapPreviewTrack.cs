// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Audio.Track;
using osu.Game.Audio;
using osu.Game.Beatmaps;

namespace osu.Game.EzOsuGame.Audio
{
    /// <summary>
    /// Preview track backed by a local <see cref="IWorkingBeatmap"/> instead of the online preview CDN.
    /// </summary>
    public partial class EzLocalBeatmapPreviewTrack : PreviewTrack
    {
        private readonly IWorkingBeatmap workingBeatmap;
        private Track? borrowedTrack;

        public EzLocalBeatmapPreviewTrack(IWorkingBeatmap workingBeatmap)
        {
            this.workingBeatmap = workingBeatmap;

            Stopped += () =>
            {
                if (Track != null)
                    Track.Looping = false;
            };
        }

        protected override Track? GetTrack()
        {
            workingBeatmap.LoadTrack();
            workingBeatmap.PrepareTrackForPreview(true);
            Track? track = workingBeatmap.Track;
            borrowedTrack = track;
            return track;
        }

        public void ForceStopBorrowedTrack()
        {
            if (borrowedTrack == null)
                return;

            borrowedTrack.Stop();
            borrowedTrack.Seek(0);
            borrowedTrack.Looping = false;
        }

        /// <summary>
        /// The preview borrows the gameplay <see cref="IWorkingBeatmap"/> track; disposing it would break song select / replay.
        /// </summary>
        protected override bool DisposeTrack => false;

        protected override void Dispose(bool isDisposing)
        {
            if (Track != null)
                Track.Completed -= Stop;

            base.Dispose(isDisposing);
        }
    }
}
