// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Screens;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Localization;
using osu.Game.Screens;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI
{
    public partial class BmsBackbeatStoreSelectScreen : OsuScreen
    {
        private readonly BMSRulesetConfigManager config;
        private readonly Action<string>? onSelected;
        private OsuDirectorySelector directorySelector = null!;

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notifications { get; set; }

        public BmsBackbeatStoreSelectScreen(BMSRulesetConfigManager config, Action<string>? onSelected = null)
        {
            this.config = config;
            this.onSelected = onSelected;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            string initialPath = config.Get<string>(BMSRulesetSetting.BackbeatStorePath);

            InternalChild = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
                Size = new Vector2(0.76f, 0.82f),
                Masking = true,
                CornerRadius = 8,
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
                        Padding = new MarginPadding(12),
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 4),
                                    Children = new Drawable[]
                                    {
                                        new OsuSpriteText
                                        {
                                            Text = BmsStrings.BACKBEAT_STORE_TITLE,
                                            Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                                        },
                                        new OsuSpriteText
                                        {
                                            Text = BmsStrings.BACKBEAT_STORE_HINT,
                                            Font = OsuFont.Default.With(size: 12),
                                            Colour = Colour4.Gray,
                                            RelativeSizeAxes = Axes.X,
                                        },
                                    },
                                },
                            },
                            new Drawable[]
                            {
                                directorySelector = new OsuDirectorySelector(string.IsNullOrWhiteSpace(initialPath) ? null : initialPath)
                                {
                                    RelativeSizeAxes = Axes.Both,
                                },
                            },
                            new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Horizontal,
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Spacing = new Vector2(8, 0),
                                    Children = new Drawable[]
                                    {
                                        new RoundedButton
                                        {
                                            Width = 100,
                                            Text = BmsStrings.PATH_WIZARD_CONFIRM,
                                            Action = this.Exit,
                                        },
                                        new RoundedButton
                                        {
                                            Width = 120,
                                            Text = BmsStrings.PATH_WIZARD_APPLY,
                                            Action = apply,
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private void apply()
        {
            string? selectedPath = directorySelector.CurrentPath.Value?.FullName;

            if (string.IsNullOrWhiteSpace(selectedPath) || !File.Exists(Path.Combine(selectedPath, "backbeat.db")))
            {
                notifications?.Post(new SimpleErrorNotification { Text = BmsStrings.BACKBEAT_STORE_INVALID });
                return;
            }

            config.SetValue(BMSRulesetSetting.BackbeatStorePath, selectedPath);
            onSelected?.Invoke(selectedPath);
            notifications?.Post(new SimpleNotification { Text = BmsStrings.BACKBEAT_STORE_SAVED });
            this.Exit();
        }
    }
}
