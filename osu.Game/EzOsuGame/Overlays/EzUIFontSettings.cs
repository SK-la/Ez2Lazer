// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Overlays.Settings;

namespace osu.Game.EzOsuGame.Overlays
{
    public partial class EzUIFontSettings : SettingsSubsection
    {
        protected override LocalisableString Header => EzSettingsStrings.UI_FONT_SUBSECTION_HEADER;

        [Resolved(CanBeNull = true)]
        private EzFontSettingsOverlay? fontOverlay { get; set; }

        [BackgroundDependencyLoader]
        private void load()
        {
            Add(new SettingsButtonV2
            {
                Text = EzSettingsStrings.UI_FONT_MODIFY,
                TooltipText = EzSettingsStrings.UI_FONT_MODIFY_TOOLTIP,
                Action = () => fontOverlay?.ShowFromSettings(),
                Keywords = new[] { "font", "typeface", "ui", "system", "字体" }
            });
        }
    }
}
