// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Toolbar;
using osuTK;
using osuTK.Input;

namespace osu.Game.EzOsuGame.Overlays
{
    /// <summary>
    /// Ez toolbar music controls with the original player button retained as style A.
    /// </summary>
    public partial class EzToolbarMusicButton : ToolbarMusicButton
    {
        private const float progress_width = 88;
        private const float progress_area_width = 100;

        private Bindable<EzToolbarMusicPlayerStyle> style = new Bindable<EzToolbarMusicPlayerStyle>(EzToolbarMusicPlayerStyle.C);
        private Bindable<bool> allowTrackControl = null!;
        private Bindable<WorkingBeatmap> beatmap = null!;
        private MusicController musicController = null!;

        [Resolved(canBeNull: true)]
        private VolumeOverlay? volumeOverlay { get; set; }

        private FillFlowContainer directControls = null!;
        private Container progressArea = null!;
        private ToolbarProgressBar progressBar = null!;
        private MusicControlButton previousButton = null!;
        private MusicControlButton playButton = null!;
        private MusicControlButton nextButton = null!;
        private MusicControlButton styleButton = null!;
        private MusicControlButton expandButton = null!;
        private bool? lastIsRunning;
        private double? lastSeekTime;
        private double? lastSeekPosition;

        /// <summary>
        /// Gets the currently selected toolbar player style.
        /// </summary>
        public EzToolbarMusicPlayerStyle CurrentStyle => style.Value;

        [BackgroundDependencyLoader(permitNulls: true)]
        private void load(Ez2ConfigManager? ezConfig, MusicController musicController, Bindable<WorkingBeatmap> beatmap, OsuColour colours)
        {
            this.musicController = musicController;
            this.beatmap = beatmap;

            if (ezConfig != null)
                style = ezConfig.GetBindable<EzToolbarMusicPlayerStyle>(Ez2Setting.ToolbarMusicPlayerStyle);

            progressBar = new ToolbarProgressBar
            {
                Name = "Progress",
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = progress_width / progress_area_width,
                Height = 0.25f,
                RelativeSizeAxes = Axes.Both,
                CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                Masking = true,
                FillColour = EzUIStyleV1.FORE,
                BackgroundColour = EzUIStyleV1.BACKGROUND1,
                OnSeek = onSeek,
                OnCommit = onCommit,
            };

            progressArea = new Container
            {
                Name = "Progress area",
                Width = progress_area_width,
                RelativeSizeAxes = Axes.Y,
                Child = progressBar,
            };

            previousButton = new MusicControlButton(this, "Previous track", FontAwesome.Solid.StepBackward, EzMusicStrings.PREVIOUS_TRACK, () => musicController.PreviousTrack());
            playButton = new MusicControlButton(this, "Play or pause", FontAwesome.Regular.PlayCircle, EzMusicStrings.PLAY_PAUSE, () => musicController.TogglePause());
            nextButton = new MusicControlButton(this, "Next track", FontAwesome.Solid.StepForward, EzMusicStrings.NEXT_TRACK, () => musicController.NextTrack());
            styleButton = new MusicControlButton(this, "Switch style", FontAwesome.Solid.CircleNotch, EzMusicStrings.SWITCH_PLAYER_STYLE, cycleStyle);
            expandButton = new MusicControlButton(this, "Expand player", FontAwesome.Solid.AngleDown, EzMusicStrings.OPEN_PLAYER, () => StateContainer?.ToggleVisibility());

            directControls = new FillFlowContainer
            {
                Name = "Direct music controls",
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Direction = FillDirection.Horizontal,
                RelativeSizeAxes = Axes.Y,
                AutoSizeAxes = Axes.X,
                Children = new Drawable[]
                {
                    progressArea,
                    previousButton,
                    playButton,
                    nextButton,
                    expandButton,
                },
            };

            MusicButtonFlow.Add(directControls);
            styleButton.Anchor = Anchor.CentreLeft;
            styleButton.Origin = Anchor.CentreLeft;
            MusicButtonFlow.Add(styleButton);

            style.BindValueChanged(_ => updateStyle(), true);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            allowTrackControl = musicController.AllowTrackControl.GetBoundCopy();
            allowTrackControl.BindValueChanged(_ => Scheduler.AddOnce(updateEnabledStates), true);
            beatmap.BindDisabledChanged(_ => Scheduler.AddOnce(updateEnabledStates));

            musicController.TrackChanged += trackChanged;
            musicController.PreviewPlaybackSourceChanged += onPreviewPlaybackSourceChanged;
            updateEnabledStates();
        }

        protected override void Update()
        {
            base.Update();

            var track = musicController.CurrentTrack;
            var preview = musicController.PreviewPlaybackSource;
            bool isRunning = preview?.IsRunning ?? (!track.IsDummyDevice && track.IsRunning);

            if (lastIsRunning != isRunning)
            {
                playButton.SetControlIcon(isRunning ? FontAwesome.Regular.PauseCircle : FontAwesome.Regular.PlayCircle);
                lastIsRunning = isRunning;
            }

            if (CurrentStyle == EzToolbarMusicPlayerStyle.C && !progressBar.Seeking)
            {
                double previewEndTime = preview == null ? 1 : Math.Max(1, preview.EndTime);
                progressBar.EndTime = preview != null ? previewEndTime : track.IsDummyDevice ? 1 : Math.Max(1, track.Length);
                progressBar.CurrentTime = preview != null ? Math.Clamp(preview.CurrentTime, 0, previewEndTime) : track.IsDummyDevice ? 0 : track.CurrentTime;
            }
        }

        private void cycleStyle()
        {
            style.Value = style.Value switch
            {
                EzToolbarMusicPlayerStyle.A => EzToolbarMusicPlayerStyle.B,
                EzToolbarMusicPlayerStyle.B => EzToolbarMusicPlayerStyle.C,
                _ => EzToolbarMusicPlayerStyle.A,
            };
        }

        private void updateStyle()
        {
            bool isOriginalStyle = style.Value == EzToolbarMusicPlayerStyle.A;

            if (isOriginalStyle)
            {
                Flow.Show();
                directControls.Hide();
            }
            else
            {
                Flow.Hide();
                directControls.Show();
            }

            if (style.Value == EzToolbarMusicPlayerStyle.C)
                progressArea.Show();
            else
                progressArea.Hide();

            LocalisableString currentStyle = style.Value switch
            {
                EzToolbarMusicPlayerStyle.A => EzMusicStrings.PLAYER_STYLE_A,
                EzToolbarMusicPlayerStyle.C => EzMusicStrings.PLAYER_STYLE_C,
                _ => EzMusicStrings.PLAYER_STYLE_B,
            };

            styleButton.TooltipSub = currentStyle;
        }

        private void updateEnabledStates()
        {
            bool beatmapDisabled = beatmap.Disabled;
            bool trackControlDisabled = !allowTrackControl.Value;
            bool previewAvailable = musicController.PreviewPlaybackSource != null;

            previousButton.Enabled.Value = !beatmapDisabled && !trackControlDisabled;
            nextButton.Enabled.Value = !beatmapDisabled && !trackControlDisabled;
            playButton.Enabled.Value = !trackControlDisabled || previewAvailable;
            progressBar.InteractionEnabled = !beatmapDisabled && (!trackControlDisabled || previewAvailable) && (previewAvailable || !musicController.CurrentTrack.IsDummyDevice);
        }

        private void trackChanged(WorkingBeatmap _, TrackChangeDirection __)
        {
            Scheduler.AddOnce(updateEnabledStates);
        }

        private void onPreviewPlaybackSourceChanged() => Scheduler.AddOnce(updateEnabledStates);

        private void onSeek(double position)
        {
            if (!musicController.IsPlaying || lastSeekTime == null || Time.Current - lastSeekTime.Value > NowPlayingOverlay.TRACK_DRAG_SEEK_DEBOUNCE)
            {
                musicController.SeekTo(position);
                lastSeekTime = Time.Current;
                lastSeekPosition = position;
            }
        }

        private void onCommit(double position)
        {
            if (position != lastSeekPosition)
                musicController.SeekTo(position);

            lastSeekTime = null;
            lastSeekPosition = null;
        }

        private bool adjustVolumeFromControl(KeyDownEvent e)
        {
            if (volumeOverlay == null)
                return false;

            GlobalAction action;

            switch (e.Key)
            {
                case Key.Up:
                    action = GlobalAction.IncreaseVolume;
                    break;

                case Key.Down:
                    action = GlobalAction.DecreaseVolume;
                    break;

                default:
                    return false;
            }

            volumeOverlay.FocusMasterVolume();
            volumeOverlay.Adjust(action);
            return true;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (!IsLoaded)
                return;

            musicController.TrackChanged -= trackChanged;
            musicController.PreviewPlaybackSourceChanged -= onPreviewPlaybackSourceChanged;
        }

        private partial class MusicControlButton : ToolbarButton
        {
            private readonly EzToolbarMusicButton owner;

            public MusicControlButton(EzToolbarMusicButton owner, string name, IconUsage icon, LocalisableString tooltip, Action action)
            {
                this.owner = owner;
                Name = name;
                ButtonContent.Width = 30;
                ButtonContent.Padding = new MarginPadding(2);
                Flow.Padding = new MarginPadding();
                IconContainer.Size = new Vector2(18);
                SetIcon(icon);
                TooltipMain = tooltip;
                Action = action;
            }

            public void SetControlIcon(IconUsage icon) => SetIcon(icon);

            protected override bool OnKeyDown(KeyDownEvent e) => (IsHovered && owner.adjustVolumeFromControl(e)) || base.OnKeyDown(e);
        }

        private partial class ToolbarProgressBar : ProgressBar
        {
            public bool InteractionEnabled { get; set; } = true;

            public ToolbarProgressBar()
                : base(true)
            {
            }

            public override bool HandlePositionalInput => InteractionEnabled && base.HandlePositionalInput;
            public override bool HandleNonPositionalInput => InteractionEnabled && base.HandleNonPositionalInput;
        }
    }
}
