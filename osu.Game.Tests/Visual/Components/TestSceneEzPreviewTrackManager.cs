// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Audio;
using osu.Game.Rulesets.Osu;
using osu.Game.Storyboards;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.Visual.Components
{
    public partial class TestSceneEzPreviewTrackManager : OsuTestScene
    {
        private EzPreviewTrackManager previewManager;

        [BackgroundDependencyLoader]
        private void load()
        {
            Add(previewManager = new EzPreviewTrackManager
            {
                AlwaysPresent = true,
                Clock = new FramedClock(),
                EnabledBindable = { Value = true },
            });
        }

        [Test]
        public void TestStoryboardTimelineRunsWithoutMainTrack()
        {
            double pausedTime = 0;

            AddStep("start storyboard-only preview", () =>
            {
                var beatmap = CreateBeatmap(new OsuRuleset().RulesetInfo);
                beatmap.BeatmapInfo.Metadata.PreviewTime = 0;
                var storyboard = new Storyboard();
                storyboard.GetLayer("Background").Add(new StoryboardSampleInfo(StoryboardElementSource.Beatmap, "missing.wav", 0, 100));

                var working = CreateWorkingBeatmap(beatmap, storyboard);
                Assert.That(previewManager.EnabledBindable.Value, Is.True);
                Assert.That(working.Storyboard.GetLayer("Background").Elements.Count, Is.EqualTo(1));
                Assert.That(previewManager.StartPreview(working), Is.True);
            });

            AddWaitStep("allow the logical preview clock to advance", 100);
            AddAssert("logical preview clock advances", () => previewManager.CurrentTime, () => Is.GreaterThan(0));
            AddStep("pause preview", () =>
            {
                previewManager.SetPlaying(false);
                pausedTime = previewManager.CurrentTime;
            });
            AddAssert("paused position is held", () => previewManager.CurrentTime, () => Is.EqualTo(pausedTime));
            AddStep("resume preview", () => previewManager.SetPlaying(true));
            AddUntilStep("logical preview clock resumes", () => previewManager.CurrentTime > pausedTime);
        }

        protected override WorkingBeatmap CreateWorkingBeatmap(IBeatmap beatmap, Storyboard storyboard = null)
            => new NoMainAudioWorkingBeatmap(beatmap, storyboard, Audio);

        private class NoMainAudioWorkingBeatmap : TestWorkingBeatmap
        {
            private readonly TrackVirtual track = new TrackVirtual(60000);

            public NoMainAudioWorkingBeatmap(IBeatmap beatmap, Storyboard storyboard, AudioManager audio)
                : base(beatmap, storyboard, audio)
            {
                LoadTrack();
            }

            protected override Track GetBeatmapTrack() => track;
        }
    }
}
