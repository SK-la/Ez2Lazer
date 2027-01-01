// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.Color4Extensions;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.UI
{
    /// <summary>
    /// Acrylic glass (N) appearance constants only — tune for hot reload.
    /// Classic chrome (M) is never half-alpha; use <see cref="EzMaterialOverlayAlpha.BindExclusive"/>.
    /// </summary>
    public static class EzUIStyleV1
    {
        /// <summary>Cool dark veil over blurred backdrop (wedges / preview).</summary>
        public static readonly Color4 Veil = new Color4(8 / 255f, 10 / 255f, 14 / 255f, 0.20f);

        /// <summary>Full-page mod / sheared overlay veil.</summary>
        public static readonly Color4 ModPageVeil = new Color4(6 / 255f, 8 / 255f, 12 / 255f, 0.28f);

        /// <summary>
        /// Carousel panel veil. Kept light: the veil sits under the material, and a heavy veil
        /// flattens whatever the edge refraction pulls in, leaving only a glowing rim.
        /// </summary>
        public static readonly Color4 PanelVeil = new Color4(5 / 255f, 7 / 255f, 11 / 255f, 0.28f);

        /// <summary>Footer glass veil — cool dark so blur stays readable (not the same hue as solid Background5).</summary>
        public static readonly Color4 FooterVeil = new Color4(8 / 255f, 10 / 255f, 14 / 255f, 0.24f);

        /// <summary>
        /// Light scheme wash on the frosted footer TintBox. Kept low so blur is not masked
        /// into looking like solid Background5.
        /// </summary>
        public const float FooterSchemeTintAlpha = 0.22f;

        /// <summary>Downscale panel acrylic blur to limit cost with many visible cards.</summary>
        public static readonly Vector2 PanelFrameBufferScale = new Vector2(0.5f);

        /// <summary>
        /// Main-menu button glass tint strength. The hue is the button accent; kept low so the blur stays visible.
        /// </summary>
        public const float MENU_BUTTON_TINT_ALPHA = 0.35f;

        /// <summary>Tier A: 大表面（卡片 / Wedge / 顶栏）。</summary>
        public const float CORNER_RADIUS_WEDGE = 10f;

        /// <summary>Tier B: Sheared 工具条（按钮 / 下拉 / 搜索框 / Mod 面板）。</summary>
        public const float CORNER_RADIUS_SHEARED = 7f;

        /// <summary>Tier C: 信息密度 chip（Spread / 小统计 / Tag / 图柱）。</summary>
        public const float CORNER_RADIUS_CHIP = 4f;

        /// <summary>Tier C micro: 近方形微型条。</summary>
        public const float CORNER_RADIUS_MICRO = 1.5f;

        /// <summary>Tier D: Footer 按钮。</summary>
        public const float CORNER_RADIUS_FOOTER = 2f;

        /// <summary>
        /// Footer height in pixels. This is the height of the footer bar at the bottom of the screen.
        /// </summary>
        public const int FOOTER_HEIGHT = 50;

        /// <summary>Editor scene bar fixed height (skin / Ez skin editors).</summary>
        public const float SCENE_BAR_HEIGHT = 43f;

        /// <summary>No vertical gap between scene-bar chrome and controls.</summary>
        public const float SCENE_BAR_GAP_NONE = 0f;

        /// <summary>Default vertical gap on each side inside the scene bar (only non-zero option besides <see cref="SCENE_BAR_GAP_NONE"/>).</summary>
        public const float SCENE_BAR_GAP = 1.5f;

        /// <summary>Horizontal micro-spacing between scene-bar buttons (same value as <see cref="SCENE_BAR_GAP"/>).</summary>
        public const float SCENE_BAR_BUTTON_SPACING = SCENE_BAR_GAP;

        /// <summary>Control height for a scene-bar vertical gap (applied top and bottom).</summary>
        public static float SceneBarControlHeight(float gap = SCENE_BAR_GAP) => SCENE_BAR_HEIGHT - gap * 2;

        public static readonly Color4 BACKGROUND1 = Color4Extensions.FromHex("303d47");

        public static readonly Color4 FORE = Color4.LightSteelBlue;

        /// <summary>Cool grey-blue used by flat dropdown fills and secondary chrome.</summary>
        public static readonly Color4 COMPONENT_LIGHT = Color4Extensions.FromHex("B8D3E0");

        /// <summary>Theme accent used by expanded dropdowns and default toggle-on fills.</summary>
        public static readonly Color4 COMPONENT_ACCENT = Color4Extensions.FromHex("66CCFF");

        /// <summary>Light accent used by hover borders, checkmarks, and toggle top rails.</summary>
        public static readonly Color4 COMPONENT_ACCENT_LIGHT = Color4Extensions.FromHex("99DDFF");

        /// <summary>Muted border for idle dropdowns and closed toggles.</summary>
        public static readonly Color4 COMPONENT_BORDER = Color4Extensions.FromHex("8F9CA3");

        /// <summary>Disabled border for dropdowns and toggles.</summary>
        public static readonly Color4 COMPONENT_DISABLED_BORDER = Color4Extensions.FromHex("5C6970");

        /// <summary>Secondary text on flat component fills.</summary>
        public static readonly Color4 COMPONENT_TEXT = Color4Extensions.FromHex("DBE9F0");

        /// <summary>Pale yellow accent for attention / lock toggle-on fills.</summary>
        public static readonly Color4 COMPONENT_ATTENTION = Color4Extensions.FromHex("F5E6A3");

        /// <summary>Light pale yellow used by attention toggle top rails.</summary>
        public static readonly Color4 COMPONENT_ATTENTION_LIGHT = Color4Extensions.FromHex("FFF3BF");
    }
}
