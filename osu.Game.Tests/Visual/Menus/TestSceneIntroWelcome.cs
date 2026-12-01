// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.Video;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Screens.Menu;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.Menus
{
    [TestFixture]
    public partial class TestSceneIntroWelcome : IntroTestScene
    {
        protected override bool IntroReliesOnTrack => false;
        protected override IntroScreen CreateScreen() => new IntroWelcome();

        private const string welcome_video_path = "EzResources/Modify/Intro/welcome.mp4";

        public override void TestPlayIntro()
        {
            base.TestPlayIntro();

            AddUntilStep("wait for load", () => MusicController.TrackLoaded);
            AddAssert("correct track", () => Precision.AlmostEquals(MusicController.CurrentTrack.Length, 48000, 1));
            AddAssert("check if menu music loops", () => MusicController.CurrentTrack.Looping);
        }

        [Test]
        public void CustomVideoIsDisposedWhenMenuLoads()
        {
            AddStep("write custom welcome video", () =>
            {
                using var source = TestResources.OpenResource("Videos/test-video.mp4");
                using var destination = LocalStorage.GetStream(welcome_video_path, FileAccess.Write);
                source.CopyTo(destination);
            });

            RestartIntro();

            AddUntilStep("wait for custom video", () => Intro.ChildrenOfType<Video>().Any());
            WaitForMenu();

            AddUntilStep("remove custom video", () => !Intro.ChildrenOfType<Video>().Any());
            AddUntilStep("release custom video file", canOpenWelcomeVideoExclusively);
        }

        private bool canOpenWelcomeVideoExclusively()
        {
            try
            {
                using var stream = new FileStream(LocalStorage.GetFullPath(welcome_video_path), FileMode.Open, FileAccess.Read, FileShare.None);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }
}
