// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Mods
{
    internal partial class AspireSongProgress : SongProgress
    {
        private readonly AspireSongProgressBar progressBar;

        private Player? player;
        private HUDOverlay? hudOverlay;
        private bool hasHitObjects;
        private double firstHitTime;
        private double lastHitTime;
        private double trackLength;

        public AspireSongProgress()
        {
            RelativeSizeAxes = Axes.X;
            Height = 12;
            Anchor = Anchor.BottomLeft;
            Origin = Anchor.BottomLeft;
            Y = -5;

            InternalChildren = new Drawable[]
            {
                progressBar = new AspireSongProgressBar
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                }
            };
        }

        [BackgroundDependencyLoader]
        private void loadAspireProgress(Player? player, HUDOverlay overlay)
        {
            this.player = player;
            hudOverlay = overlay;
            trackLength = Math.Max(0, player?.Beatmap.Value.Track.Length ?? 0);

            progressBar.StartTime = 0;
            progressBar.EndTime = trackLength;
            progressBar.OnSeek = time =>
            {
                if (this.player != null && trackLength > 0)
                    this.player.Seek(AspireGameplayProgress.ClampSeekTime(time, trackLength));
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            hudOverlay!.ShowHud.BindValueChanged(visibility => this.FadeTo(visibility.NewValue ? 1 : 0, HUDOverlay.FADE_DURATION, HUDOverlay.FADE_EASING), true);
            Interactive.BindValueChanged(value => progressBar.Interactive = value.NewValue, true);
        }

        protected override void UpdateObjects(IEnumerable<HitObject> objects)
        {
            HitObject[] hitObjects = objects.ToArray();
            hasHitObjects = hitObjects.Length > 0;

            if (!hasHitObjects)
            {
                firstHitTime = 0;
                lastHitTime = 0;
                return;
            }

            firstHitTime = hitObjects.Min(hitObject => hitObject.StartTime);
            lastHitTime = hitObjects.Max(hitObject => hitObject.GetEndTime());
        }

        protected override void UpdateProgress(double progress, bool isIntro)
        {
        }

        protected override void Update()
        {
            base.Update();

            if (hasHitObjects)
                progressBar.Progress = AspireGameplayProgress.Calculate(FrameStableClock.CurrentTime, firstHitTime, lastHitTime, GameplayClock.StartTime);
        }
    }

    internal static class AspireGameplayProgress
    {
        public static float Calculate(double currentTime, double firstHitTime, double lastHitTime, double gameplayStartTime)
        {
            int first = unchecked((int)firstHitTime);
            int last = unchecked((int)lastHitTime);
            int leadInTime = Math.Max(0, unchecked((int)-gameplayStartTime));
            float time = (float)currentTime;

            float progress = time <= first
                ? -1 + (time + leadInTime) / unchecked(leadInTime + first)
                : (time - first) / unchecked(last - first);

            return Math.Clamp(progress, -2, 1);
        }

        public static double ClampSeekTime(double time, double trackLength)
            => Math.Clamp(time, 0, Math.Max(0, trackLength));
    }

    internal partial class AspireSongProgressBar : SongProgressBar
    {
        private readonly Box fill;
        private readonly Box handle;

        public float Progress { get; set; }

        public AspireSongProgressBar()
        {
            Height = 12;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Height = 4,
                    Colour = new Color4(1, 1, 1, 0.08f),
                },
                fill = new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Height = 4,
                    Colour = new Color4(1, 1, 0.5f, 0.5f),
                },
                handle = new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Width = 2,
                    RelativeSizeAxes = Axes.Y,
                    Alpha = 0,
                }
            };
        }

        public override bool ReceivePositionalInputAt(osuTK.Vector2 screenSpacePos) => true;

        public override bool Interactive
        {
            get => base.Interactive;
            set
            {
                base.Interactive = value;
                handle.FadeTo(value ? 1 : 0, 200);
            }
        }

        protected override void Update()
        {
            base.Update();

            float progressWidth = Math.Clamp(Progress, 0, 1) * DrawWidth;
            fill.Width = progressWidth;
            handle.X = (float)Math.Clamp(AudioProgress, 0, 1) * DrawWidth;
        }
    }
}
