// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.EzOsuGame.UI;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.Toolbar;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Resources.Localisation.Web;
using osuTK;
using osuTK.Graphics;
using NotificationsStrings = osu.Game.Localisation.NotificationsStrings;

namespace osu.Game.Overlays
{
    public partial class NotificationOverlay : OsuFocusedOverlayContainer, INamedOverlayComponent, INotificationOverlay
    {
        public IconUsage Icon => OsuIcon.Notification;
        public LocalisableString Title => NotificationsStrings.HeaderTitle;
        public LocalisableString Description => NotificationsStrings.HeaderDescription;

        protected override double PopInOutSampleBalance => OsuGameBase.SFX_STEREO_STRENGTH;

        public const float WIDTH = 320;

        public const float TRANSITION_LENGTH = 600;

        public IEnumerable<Notification> AllNotifications =>
            IsLoaded ? toastTray.Notifications.Concat(sections.SelectMany(s => s.Notifications)) : Array.Empty<Notification>();

        private FlowContainer<NotificationSection> sections = null!;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        [Resolved]
        private OsuGame? game { get; set; }

        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            if (State.Value == Visibility.Visible)
                return base.ReceivePositionalInputAt(screenSpacePos);

            if (toastTray.IsDisplayingToasts)
                return toastTray.ReceivePositionalInputAt(screenSpacePos);

            return false;
        }

        public override bool PropagatePositionalInputSubTree => base.PropagatePositionalInputSubTree || toastTray.IsDisplayingToasts;

        private NotificationOverlayToastTray toastTray = null!;

        private Container mainContent = null!;

        private Container notificationPage = null!;
        private Container shortcutsPage = null!;
        private FillFlowContainer shortcutGrid = null!;
        private OsuClickableContainer notificationTab = null!;
        private OsuClickableContainer shortcutsTab = null!;
        private OsuClickableContainer editButton = null!;
        private SpriteIcon editIcon = null!;
        private Bindable<string> dockedButtons = null!;
        private IBindable<double> masterVolume = null!;
        private IBindable<double> musicVolume = null!;
        private IBindable<double> effectVolume = null!;
        private IBindable<double> hitsoundVolume = null!;
        private bool showingShortcuts;
        private bool editingToolbarButtons;

        [BackgroundDependencyLoader(permitNulls: true)]
        private void load(Ez2ConfigManager? ezConfig, AudioManager audioManager, OsuConfigManager config)
        {
            X = WIDTH;
            Width = WIDTH;
            RelativeSizeAxes = Axes.Y;

            dockedButtons = ezConfig?.GetBindable<string>(Ez2Setting.ToolbarDockedButtons) ?? new Bindable<string>("news,rankings");
            masterVolume = audioManager.Volume;
            musicVolume = audioManager.VolumeTrack;
            effectVolume = audioManager.VolumeSample;
            hitsoundVolume = config.GetBindable<double>(OsuSetting.HitsoundVolume);

            Children = new Drawable[]
            {
                toastTray = new NotificationOverlayToastTray
                {
                    ForwardNotificationToPermanentStore = addPermanently,
                    Origin = Anchor.TopRight,
                },
                mainContent = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Masking = true,
                    EdgeEffect = new EdgeEffectParameters
                    {
                        Colour = Color4.Black.Opacity(0),
                        Type = EdgeEffectType.Shadow,
                        Radius = 10,
                        Hollow = true,
                    },
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background4,
                        },
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            RowDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 44),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new[]
                                {
                                    createTabBar()
                                },
                                new Drawable[]
                                {
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Children = new Drawable[]
                                        {
                                            notificationPage = createNotificationPage(),
                                            shortcutsPage = createShortcutsPage(),
                                        }
                                    }
                                }
                            }
                        }
                    }
                },
            };

            dockedButtons.BindValueChanged(_ => Scheduler.AddOnce(rebuildShortcutGrid));
            setPage(false);
        }

        private Drawable createTabBar() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background3,
                },
                new FillFlowContainer
                {
                    Direction = FillDirection.Horizontal,
                    RelativeSizeAxes = Axes.Y,
                    AutoSizeAxes = Axes.X,
                    Children = new Drawable[]
                    {
                        notificationTab = createTab(NotificationsStrings.HeaderTitle, () => setPage(false)),
                        shortcutsTab = createTab(EzToolbarStrings.CONTROL, () => setPage(true)),
                    }
                },
            }
        };

        private OsuClickableContainer createTab(LocalisableString text, Action action) => new OsuClickableContainer
        {
            Width = 104,
            RelativeSizeAxes = Axes.Y,
            Action = action,
            Child = new OsuSpriteText
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Text = text,
                Font = OsuFont.UiDefault.With(size: 14, weight: FontWeight.SemiBold),
            }
        };

        private Container createNotificationPage() => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Child = new OsuScrollContainer
            {
                Masking = true,
                RelativeSizeAxes = Axes.Both,
                Children = new[]
                {
                    sections = new FillFlowContainer<NotificationSection>
                    {
                        Direction = FillDirection.Vertical,
                        AutoSizeAxes = Axes.Y,
                        RelativeSizeAxes = Axes.X,
                        Children = new[]
                        {
                            new NotificationSection(AccountsStrings.NotificationsTitle),
                            new NotificationSection(NotificationsStrings.RunningTasks, new[] { typeof(ProgressNotification) }),
                        }
                    }
                }
            }
        };

        private Container createShortcutsPage()
        {
            var page = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding(8),
                Child = new FillFlowContainer
                {
                    Direction = FillDirection.Vertical,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Spacing = new Vector2(0, 4),
                    Children = new Drawable[]
                    {
                        shortcutGrid = new FillFlowContainer
                        {
                            Direction = FillDirection.Vertical,
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Spacing = new Vector2(0, 4),
                        },
                        createVolumeControls(),
                    }
                }
            };

            rebuildShortcutGrid();
            page.Hide();
            return page;
        }

        private Drawable createVolumeControls()
        {
            var rows = new FillFlowContainer
            {
                Direction = FillDirection.Vertical,
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Spacing = new Vector2(0, 8),
                Margin = new MarginPadding { Top = 8 },
                Children = new Drawable[]
                {
                    createVolumeRow(AudioSettingsStrings.MasterVolume, masterVolume),
                    createVolumeRow(AudioSettingsStrings.MusicVolume, musicVolume),
                    createVolumeRow(AudioSettingsStrings.EffectVolume, effectVolume),
                    createVolumeRow(AudioSettingsStrings.HitsoundVolume, hitsoundVolume),
                }
            };

            return rows;
        }

        private static Drawable createVolumeRow(LocalisableString label, IBindable<double> volume) => new GridContainer
        {
            RelativeSizeAxes = Axes.X,
            Height = 24,
            ColumnDimensions = new[]
            {
                new Dimension(GridSizeMode.Absolute, 72),
                new Dimension(),
            },
            Content = new[]
            {
                new Drawable[]
                {
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Text = label,
                        Font = OsuFont.UiDefault.With(size: 11),
                    },
                    new ProgressBar(true)
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.X,
                        Height = 6,
                        CornerRadius = EzUIStyleV1.CORNER_RADIUS_CHIP,
                        Masking = true,
                        FillColour = EzUIStyleV1.FORE,
                        BackgroundColour = EzUIStyleV1.BACKGROUND1,
                        Current = { BindTarget = volume },
                    }
                }
            }
        };

        private void rebuildShortcutGrid()
        {
            shortcutGrid.Clear();

            string[] allIds = { "news", "changelog", "wiki", "rankings", "beatmap-listing", "chat", "social" };
            string[] visibleIds = allIds.Where(id => editingToolbarButtons || ToolbarButtonDocking.Contains(dockedButtons.Value, id)).ToArray();

            int buttonWidth = 44;
            int buttonsPerRow = Math.Max(1, (int)((WIDTH - 16) / buttonWidth));
            var row = createShortcutRow();
            int buttonsInRow = 0;

            editButton = createEditButton();
            row.Add(createShortcutCell(editButton, buttonWidth));
            buttonsInRow++;

            foreach (string id in visibleIds)
            {
                bool isDocked = ToolbarButtonDocking.Contains(dockedButtons.Value, id);
                var button = createToolbarButton(id);
                button.Alpha = isDocked ? 1 : 0.4f;
                row.Add(createShortcutCell(button, buttonWidth));
                buttonsInRow++;

                if (buttonsInRow == buttonsPerRow)
                {
                    shortcutGrid.Add(row);
                    row = createShortcutRow();
                    buttonsInRow = 0;
                }
            }

            if (buttonsInRow > 0)
                shortcutGrid.Add(row);
        }

        private FillFlowContainer createShortcutRow() => new FillFlowContainer
        {
            Direction = FillDirection.Horizontal,
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
        };

        private static Container createShortcutCell(Drawable button, int width) => new Container
        {
            Width = width,
            Height = width,
            Child = button.With(drawable =>
            {
                drawable.Anchor = Anchor.Centre;
                drawable.Origin = Anchor.Centre;
            }),
        };

        private OsuClickableContainer createEditButton() => new OsuClickableContainer
        {
            Size = new Vector2(44),
            Action = toggleEditing,
            TooltipText = editingToolbarButtons ? ToolbarStrings.FinishEditingToolbarButtons : ToolbarStrings.EditToolbarButtons,
            Child = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 6,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Highlight1,
                    },
                    editIcon = new SpriteIcon
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(20),
                        Icon = editingToolbarButtons ? FontAwesome.Solid.Check : FontAwesome.Solid.PencilAlt,
                    }
                }
            }
        };

        private static ToolbarOverlayToggleButton createToolbarButton(string id)
        {
            ToolbarOverlayToggleButton button = id switch
            {
                "news" => new ToolbarNewsButton(),
                "changelog" => new ToolbarChangelogButton(),
                "wiki" => new ToolbarWikiButton(),
                "rankings" => new ToolbarRankingsButton(),
                "beatmap-listing" => new ToolbarBeatmapListingButton(),
                "chat" => new ToolbarChatButton(),
                "social" => new ToolbarDashboardButton(),
                _ => throw new ArgumentOutOfRangeException(nameof(id)),
            };

            button.HotkeysEnabled = false;
            return button;
        }

        private void setPage(bool showShortcuts)
        {
            showingShortcuts = showShortcuts;

            if (showingShortcuts)
            {
                notificationPage.Hide();
                shortcutsPage.Show();
            }
            else
            {
                shortcutsPage.Hide();
                notificationPage.Show();
            }

            updateTabState();
            rebuildShortcutGrid();
        }

        private void toggleEditing()
        {
            editingToolbarButtons = !editingToolbarButtons;
            game?.Toolbar?.SetEditing(editingToolbarButtons);
            updateTabState();
            rebuildShortcutGrid();
        }

        private void updateTabState()
        {
            notificationTab.Alpha = showingShortcuts ? 0.6f : 1;
            shortcutsTab.Alpha = showingShortcuts ? 1 : 0.6f;
            if (editIcon != null)
                editIcon.Icon = editingToolbarButtons ? FontAwesome.Solid.Check : FontAwesome.Solid.PencilAlt;

            if (editButton != null)
                editButton.TooltipText = editingToolbarButtons ? ToolbarStrings.FinishEditingToolbarButtons : ToolbarStrings.EditToolbarButtons;
        }

        private ScheduledDelegate? notificationsEnabler;

        private void updateProcessingMode()
        {
            bool enabled = OverlayActivationMode.Value != OverlayActivation.Disabled || State.Value == Visibility.Visible;

            notificationsEnabler?.Cancel();

            if (enabled)
                // we want a slight delay before toggling notifications on to avoid the user becoming overwhelmed.
                notificationsEnabler = Scheduler.AddDelayed(() => processingPosts = true, State.Value == Visibility.Visible ? 0 : 250);
            else
            {
                processingPosts = false;
                toastTray.FlushAllToasts();
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            State.BindValueChanged(_ => updateProcessingMode());
            OverlayActivationMode.BindValueChanged(_ => updateProcessingMode(), true);
        }

        public IBindable<int> UnreadCount => unreadCount;

        public int ToastCount => toastTray.UnreadCount;

        private readonly BindableInt unreadCount = new BindableInt();

        private int runningDepth;

        private readonly Scheduler postScheduler = new Scheduler();
        private readonly Scheduler criticalPostScheduler = new Scheduler();

        public override bool IsPresent =>
            // Delegate presence as we need to consider the toast tray in addition to the main overlay.
            State.Value == Visibility.Visible || mainContent.IsPresent || toastTray.IsPresent || postScheduler.HasPendingTasks || criticalPostScheduler.HasPendingTasks;

        private bool processingPosts = true;

        private double? lastSamplePlayback;

        public void Post(Notification notification)
        {
            // Never discard: muted modes still store into history, only skip toast/sound/flash.
            bool mutePresentation = EzNotificationFilter.ShouldMutePresentation(game);

            (notification.IsCritical ? criticalPostScheduler : postScheduler).Add(() =>
            {
                ++runningDepth;

                Logger.Log($"⚠️ {notification.Text}");

                notification.Closed += () => notificationClosed(notification);

                if (notification is IHasCompletionTarget hasCompletionTarget)
                    hasCompletionTarget.CompletionTarget ??= Post;

                if (!mutePresentation)
                {
                    playDebouncedSample(notification.PopInSampleName);

                    if (notification.IsImportant)
                    {
                        game?.Window?.Flash();
                        notification.Closed += () => game?.Window?.CancelFlash();
                    }
                }

                // Muted: always park in the overlay list (no toast popup).
                // Unmuted + overlay hidden: toast tray as before.
                if (!mutePresentation && State.Value == Visibility.Hidden)
                {
                    notification.IsInToastTray = true;
                    toastTray.Post(notification);
                }
                else
                    addPermanently(notification);

                updateCounts();
            });
        }

        private void addPermanently(Notification notification)
        {
            notification.IsInToastTray = false;

            var ourType = notification.GetType();
            int depth = notification.DisplayOnTop ? -runningDepth : runningDepth;

            var section = sections.Children.FirstOrDefault(s => s.AcceptedNotificationTypes?.Any(accept => accept.IsAssignableFrom(ourType)) == true)
                          ?? sections.First();

            section.Add(notification, depth);

            updateCounts();
        }

        protected override void Update()
        {
            base.Update();

            criticalPostScheduler.Update();

            if (processingPosts)
                postScheduler.Update();
        }

        protected override void PopIn()
        {
            this.MoveToX(0, TRANSITION_LENGTH, Easing.OutQuint);
            mainContent.FadeTo(1, TRANSITION_LENGTH / 2, Easing.OutQuint);
            mainContent.FadeEdgeEffectTo(WaveContainer.SHADOW_OPACITY, WaveContainer.APPEAR_DURATION, Easing.Out);

            toastTray.FlushAllToasts(true);
        }

        protected override void PopOut()
        {
            base.PopOut();

            editingToolbarButtons = false;
            game?.Toolbar?.SetEditing(false);
            updateTabState();
            markAllRead();

            this.MoveToX(WIDTH, TRANSITION_LENGTH, Easing.OutQuint);
            mainContent.FadeTo(0, TRANSITION_LENGTH / 2, Easing.OutQuint);
            mainContent.FadeEdgeEffectTo(0, WaveContainer.DISAPPEAR_DURATION, Easing.In);
        }

        private void notificationClosed(Notification notification) => Schedule(() =>
        {
            updateCounts();

            // this debounce is currently shared between popin/popout sounds, which means one could potentially not play when the user is expecting it.
            // popout is constant across all notification types, and should therefore be handled using playback concurrency instead, but seems broken at the moment.
            playDebouncedSample(notification.PopOutSampleName);
        });

        private void playDebouncedSample(string sampleName)
        {
            if (string.IsNullOrEmpty(sampleName))
                return;

            if (lastSamplePlayback == null || Time.Current - lastSamplePlayback > OsuGameBase.SAMPLE_DEBOUNCE_TIME)
            {
                audio.Samples.Get(sampleName)?.Play();
                lastSamplePlayback = Time.Current;
            }
        }

        private void markAllRead()
        {
            sections.Children.ForEach(s => s.MarkAllRead());
            toastTray.MarkAllRead();
            updateCounts();
        }

        private void updateCounts()
        {
            unreadCount.Value = sections.Select(c => c.UnreadCount).Sum() + toastTray.UnreadCount;
        }
    }
}
