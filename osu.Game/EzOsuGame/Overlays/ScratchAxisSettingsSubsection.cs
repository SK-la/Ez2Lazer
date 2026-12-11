// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Overlays.Settings;

namespace osu.Game.EzOsuGame.Overlays
{
    public partial class ScratchAxisSettingsSubsection : SettingsSubsection
    {
        protected override LocalisableString Header => EzSettingsStrings.SCRATCH_AXIS_SETTINGS_HEADER;

        public ScratchAxisSettingsSubsection()
        {
            Children = new Drawable[]
            {
                new EzScratchAxisSettings(),
            };
        }
    }
}
