// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Configuration;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;

namespace osu.Game.EzOsuGame.Overlays
{
    public partial class EzUIFontSettings : SettingsSubsection
    {
        protected override LocalisableString Header => EzSettingsStrings.UI_FONT_SUBSECTION_HEADER;

        [Resolved(CanBeNull = true)]
        private EzFontSettingsOverlay? fontOverlay { get; set; }

        [BackgroundDependencyLoader]
        private void load(FrameworkConfigManager frameworkConfig)
        {
            Add(new SettingsButtonV2
            {
                Text = EzSettingsStrings.UI_FONT_MODIFY,
                TooltipText = EzSettingsStrings.UI_FONT_MODIFY_TOOLTIP,
                Action = () => fontOverlay?.ShowFromSettings(),
                Keywords = new[] { "font", "typeface", "ui", "system", "字体" }
            });

            Add(new SettingsItemV2(new GlyphRenderingModeDropdown
            {
                Caption = EzSettingsStrings.GLYPH_RENDERING_MODE,
                HintText = EzSettingsStrings.GLYPH_RENDERING_MODE_TOOLTIP,
                Current = frameworkConfig.GetBindable<GlyphRenderingMode>(FrameworkSetting.GlyphRenderingMode),
                Items = new[]
                {
                    GlyphRenderingMode.Automatic,
                    GlyphRenderingMode.RGBAGlyph,
                    GlyphRenderingMode.R8Glyph,
                },
            })
            {
                Keywords = new[] { "glyph", "rendering", "sprite", "text", "r8", "rgba", "字形", "渲染" }
            });
        }

        private partial class GlyphRenderingModeDropdown : FormDropdown<GlyphRenderingMode>
        {
            protected override LocalisableString GenerateItemText(GlyphRenderingMode item) => item switch
            {
                GlyphRenderingMode.Automatic => EzSettingsStrings.GLYPH_RENDERING_MODE_AUTOMATIC,
                GlyphRenderingMode.RGBAGlyph => EzSettingsStrings.GLYPH_RENDERING_MODE_RGBA,
                GlyphRenderingMode.R8Glyph => EzSettingsStrings.GLYPH_RENDERING_MODE_R8,
                _ => base.GenerateItemText(item),
            };
        }
    }
}