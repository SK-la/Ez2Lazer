// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Audio;
using osu.Game.Rulesets.Mania;

namespace osu.Game.Tests.Visual.EzOsuGame.Courses
{
    public partial class TestSceneCourseStagePreview : OsuTestScene
    {
        private EzLocalBeatmapPreviewTrack preview = null!;

        [Test]
        public void TestForceStopBorrowedTrackIsSafeBeforePlayback()
        {
            AddStep("create local preview", () =>
            {
                preview = new EzLocalBeatmapPreviewTrack(CreateWorkingBeatmap(new ManiaRuleset().RulesetInfo));
            });

            AddStep("force stop before playback", () =>
            {
                preview.ForceStopBorrowedTrack();
            });

            AddAssert("preview is not running", () => !preview.IsRunning);
        }
    }
}
