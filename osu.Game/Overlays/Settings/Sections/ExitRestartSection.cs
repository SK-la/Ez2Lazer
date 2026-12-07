// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;

namespace osu.Game.Overlays.Settings.Sections
{
    public partial class ExitRestartSection : SettingsSection
    {
        public override LocalisableString Header => EzSettingsStrings.EXIT_RESTART_SECTION_HEADER;

        public override Drawable CreateIcon() => new SpriteIcon
        {
            Icon = FontAwesome.Solid.Sync
        };

        [BackgroundDependencyLoader]
        private void load(OsuGameBase game)
        {
            Add(new SettingsButtonV2
            {
                Text = EzSettingsStrings.SOFT_RESTART_BUTTON,
                Keywords = new[] { "restart", "relaunch", "重启", "软重启" },
                Action = game.RequestSoftRestart
            });

            Add(new SettingsButtonV2
            {
                Text = EzSettingsStrings.EXIT_GAME_BUTTON,
                Keywords = new[] { "exit", "quit", "close", "退出", "关闭" },
                Action = game.AttemptExit
            });
        }
    }
}
