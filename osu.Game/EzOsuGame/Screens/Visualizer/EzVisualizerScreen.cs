// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD.MusicPlayer;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics;
using osu.Game.Input.Bindings;
using osu.Game.Overlays.Music;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Screens.Visualizer
{
    [Cached]
    public partial class EzVisualizerScreen : ScreenWithBeatmapBackground, IKeyBindingHandler<GlobalAction>
    {
        public override bool HideOverlaysOnEnter => true;

        public override bool? AllowGlobalTrackControl => true;

        public EzVisualizerScreen()
        {
            FooterContent.Value = ScreenFooterContent.Legacy(showBackButton: true);
        }

        private readonly Bindable<WorkingBeatmap> beatmap = new Bindable<WorkingBeatmap>();
        private readonly Bindable<Visibility> playlistVisibility = new Bindable<Visibility>();

        private PlaylistOverlay? playlist;

        [Resolved(canBeNull: true)]
        private EzLayoutLayer? layoutLayer { get; set; }

        public IBindable<Visibility> PlaylistState => playlistVisibility;

        [BackgroundDependencyLoader]
        private void load()
        {
            // HUD lives on EzLayoutLayer.MusicPlayerContainer, which is attached after this screen
            // is current. Do not build a second stage here or every visit stacks another copy.
            if (layoutLayer != null)
                return;

            InternalChildren = new Drawable[]
            {
                new EzVisualizerStage(),
                new EzVisualizerPlaylist
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Margin = new MarginPadding { Right = 24 },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            beatmap.BindTo(Beatmap);
            beatmap.BindValueChanged(b =>
            {
                if (!this.IsCurrentScreen()) return;

                ApplyToBackground(bg => bg.Beatmap = b.NewValue);
            });
        }

        public void AttachPlaylist(PlaylistOverlay overlay)
        {
            playlist = overlay;
            playlistVisibility.UnbindBindings();
            playlistVisibility.BindTo(overlay.State);
        }

        public void TogglePlaylist()
        {
            if (Beatmap.Disabled)
                return;

            playlist?.ToggleVisibility();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            FooterContent.Value = FooterContent.Value with { BackButton = true };

            ApplyToBackground(b =>
            {
                b.Beatmap = Beatmap.Value;
                b.IgnoreUserSettings.Value = false;
                b.DimWhenUserSettingsIgnored.Value = 0.3f;
                b.FadeColour(OsuColour.Gray(0.4f), 250, Easing.OutQuint);
            });

            this.FadeInFromZero(400, Easing.OutQuint);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            playlist?.Hide();
            FooterContent.Value = FooterContent.Value with { BackButton = false };

            this.FadeOut(250, Easing.OutQuint);

            ApplyToBackground(b => b.FadeColour(Color4.White, 250, Easing.OutQuint));

            return base.OnExiting(e);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.Back:
                    if (playlist?.State.Value == Visibility.Visible)
                    {
                        playlist.Hide();
                        return true;
                    }

                    this.Exit();
                    return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }
    }
}
