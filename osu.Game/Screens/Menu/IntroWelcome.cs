// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.IO;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Video;
using osu.Game.Audio;
using osu.Game.EzOsuGame;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Menu
{
    public partial class IntroWelcome : IntroScreen
    {
        protected override string BeatmapHash => "64e00d7022195959bfa3109d09c2e2276c8f12f486b91fcf6175583e973b48f2";
        protected override string BeatmapFile => "welcome.osz";
        private const double delay_step_two = 2142;

        private SkinnableSound skinnableWelcome;
        private ISample welcome;

        private ISample pianoReverb;
        protected override string SeeyaSampleName => "Intro/Welcome/seeya";

        public IntroWelcome([CanBeNull] Func<MainMenu> createNextScreen = null)
            : base(createNextScreen)
        {
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            if (MenuVoice.Value)
            {
                // if (api.LocalUser.Value.IsSupporter)
                AddInternal(skinnableWelcome = new SkinnableSound(new SampleInfo(@"Intro/Welcome/welcome")));
                // else
                welcome = audio.Samples.Get(@"Intro/Welcome/welcome");
            }

            pianoReverb = audio.Samples.Get(@"Intro/Welcome/welcome_piano");
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            if (!resuming)
            {
                Track.Looping = true;

                LoadComponentAsync(new WelcomeIntroSequence
                {
                    RelativeSizeAxes = Axes.Both
                }, intro =>
                {
                    PrepareMenuLoad();

                    AddInternal(intro);

                    if (skinnableWelcome != null)
                        skinnableWelcome.Play();
                    else
                        welcome?.Play();

                    var reverbChannel = pianoReverb?.Play();
                    if (reverbChannel != null)
                        intro.LogoVisualisation.AddAmplitudeSource(reverbChannel);

                    if (!UsingThemedIntro)
                        StartTrack();

                    Scheduler.AddDelayed(() =>
                    {
                        if (UsingThemedIntro)
                        {
                            StartTrack();
                            // this classic intro loops forever.
                            Track.Looping = true;
                        }

                        const float fade_in_time = 200;

                        logo.ScaleTo(1);
                        logo.FadeIn(fade_in_time);

                        FadeInBackground(fade_in_time);

                        RemoveInternal(intro, disposeImmediately: true);
                        LoadMenu();
                    }, delay_step_two);
                });
            }
        }

        private partial class WelcomeIntroSequence : Container
        {
            private Drawable welcomeText;
            private Container scaleContainer;

            public LogoVisualisation LogoVisualisation { get; private set; }

            [BackgroundDependencyLoader]
            private void load(EzResourceStore resources)
            {
                Drawable customWelcome = IntroWelcomeMediaLoader.Load(resources);
                Video customVideo = customWelcome as Video;

                Origin = Anchor.Centre;
                Anchor = Anchor.Centre;

                Drawable logoVisualisation = LogoVisualisation = new LogoVisualisation
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Colour = Color4.DarkBlue,
                    Size = OsuLogo.SCALE_ADJUST,
                };

                Drawable[] overlayChildren = customVideo == null
                    ? new[]
                    {
                        logoVisualisation,
                        new Circle
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Size = new Vector2(480),
                            Colour = Color4.Black
                        }
                    }
                    : new[] { logoVisualisation };

                Children = new Drawable[]
                {
                    scaleContainer = new Container
                    {
                        AutoSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Children = overlayChildren
                    },
                };

                if (customVideo != null)
                {
                    customVideo.Depth = 1;
                    customVideo.Anchor = Anchor.Centre;
                    customVideo.Origin = Anchor.Centre;
                    AddInternal(customVideo);
                }
                else if (customWelcome != null)
                    scaleContainer.Add(welcomeText = customWelcome);
                else
                    scaleContainer.Add(welcomeText = new SkinnableSprite(@"Intro/Welcome/welcome_text"));
                // else
                //     scaleContainer.Add(welcomeText = new Sprite { Texture = resources.Get(@"Intro/Welcome/welcome_text", EzTextureUsage.Shell) });

                if (welcomeText != null)
                {
                    welcomeText.Anchor = Anchor.Centre;
                    welcomeText.Origin = Anchor.Centre;
                }
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                using (BeginDelayedSequence(0))
                {
                    scaleContainer.ScaleTo(0.9f).ScaleTo(1, delay_step_two).OnComplete(_ => Expire());
                    scaleContainer.FadeInFromZero(1800);

                    welcomeText?.ScaleTo(new Vector2(1, 0)).ScaleTo(Vector2.One, 400, Easing.Out);
                }
            }
        }
    }

    internal static partial class IntroWelcomeMediaLoader
    {
        private const string welcome_asset_path = @"Modify/Intro/welcome";

        [CanBeNull]
        public static Drawable Load(EzResourceStore resources)
        {
            Stream videoStream = GetVideoStream(resources);

            if (videoStream != null)
                return new IntroWelcomeVideo(videoStream);

            return resources.GetAnimation(welcome_asset_path);
        }

        [CanBeNull]
        public static Stream GetVideoStream(EzResourceStore resources)
        {
            foreach (string extension in SupportedExtensions.VIDEO_EXTENSIONS)
            {
                Stream videoStream = resources.GetEzResourceStream(welcome_asset_path + extension);

                if (videoStream != null)
                    return videoStream;
            }

            return null;
        }

        private partial class IntroWelcomeVideo : Video
        {
            public IntroWelcomeVideo(Stream stream)
                : base(stream, startAtCurrentTime: true)
            {
                RelativeSizeAxes = Axes.Both;
                FillMode = FillMode.Fill;
                Loop = false;
            }
        }
    }
}
