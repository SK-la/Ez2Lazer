// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.EzOsuGame.Localization
{
    public static class EzSkinStrings
    {
        public static readonly LocalisableString GLOBAL_TEXTURE_NAME = new EzLocalizationManager.EzLocalisableString(
            "[EzHUD] 全局纹理名称", "[EzHUD] Global Texture Name");

        public static readonly LocalisableString GLOBAL_TEXTURE_NAME_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "统一修改当前皮肤中所有Ez-HUD组件的纹理名称, 如score、combo、判定等纹理。"
            + "\n在本地 EzResources/GameTheme/ 中，支持自定义子文件夹增减修改，选项会在重扫时重新读取文件夹名称。",
            "Set a global texture name for all EZ-HUD components in the current skin. Such as: score, combo, judgement, etc."
            + "\nSupports adding or removing subfolders under local EzResources/GameTheme/. Use rescan to reload folder names.");

        public static readonly LocalisableString RESCAN_GAME_THEME_LIST = new EzLocalizationManager.EzLocalisableString(
            "重扫 GameTheme 列表", "Rescan GameTheme folders");

        public static readonly LocalisableString RESCAN_GAME_THEME_LIST_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "重新读取 EzResources/GameTheme/ 下的子文件夹名称，更新下拉与预览卡片；不会修改当前选中的主题名。",
            "Re-read subfolders under EzResources/GameTheme/ and refresh dropdowns and preview cards without changing the current selection.");

        public static readonly LocalisableString STAGE_SET = new EzLocalizationManager.EzLocalisableString(
            "[EzPro] Stage Set", "[EzPro] Stage Set");

        public static readonly LocalisableString STAGE_SET_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "修改EzPro皮肤中的整套前景面板, 如果有动效, 则关联实时BPM。"
            + "\n在本地EzResources/Stage/中，支持自定义子文件夹增减修改, 选项会在重载时重新读取文件夹名称。"
            + "\nStage/下的文件夹可以自己改名, 但子文件夹及文件的名称必须完全一致。",
            "Modify the entire foreground stage set in the EzPro skin; animated sets may be linked to real-time BPM."
            + "\nSupports adding or removing subfolders under local EzResources/Stage for customization. Options will be reloaded when the skin is reloaded."
            + "\nFolders under Stage/ can be renamed, but subfolder and file names must match exactly.");

        public static readonly LocalisableString NOTE_SET = new EzLocalizationManager.EzLocalisableString(
            "[EzPro] Note Set", "[EzPro] Note Set");

        public static readonly LocalisableString JUDGEMENT_LINE_NAME = new EzLocalizationManager.EzLocalisableString(
            "[EzPro] 判定线贴图", "[EzPro] Judgement Line");

        public static readonly LocalisableString JUDGEMENT_LINE_NAME_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "覆盖舞台判定线贴图，取自本地 EzResources/JudgementLine/，贴图底边对齐判定线。"
            + "\n留空时用各 stage layout 里定义的判定线；选择后覆盖 layout 指定的图。",
            "Overrides the stage judgement line image from local EzResources/JudgementLine/; the image's bottom edge aligns with the judgement line."
            + "\nLeave empty to use the line declared by each stage layout; a selection overrides the layout image.");

        public static readonly LocalisableString JUDGEMENT_LINE_NONE = new EzLocalizationManager.EzLocalisableString(
            "（不覆盖）", "(no override)");

        public static readonly LocalisableString COMPONENT_TYPE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "组件类型", "Component type");

        public static readonly LocalisableString COMPONENT_TYPE_NOTE = new EzLocalizationManager.EzLocalisableString(
            "Note", "Note");

        public static readonly LocalisableString COMPONENT_TYPE_STAGE = new EzLocalizationManager.EzLocalisableString(
            "Stage", "Stage");

        public static readonly LocalisableString COMPONENT_TYPE_PANEL = new EzLocalizationManager.EzLocalisableString(
            "Panel", "Panel");

        public static readonly LocalisableString COMPONENT_TYPE_EARLY_LATE = new EzLocalizationManager.EzLocalisableString(
            "Early/Late", "Early/Late");

        public static readonly LocalisableString COMPONENT_TYPE_JUDGEMENT = new EzLocalizationManager.EzLocalisableString(
            "Judgement", "Judgement");

        public static readonly LocalisableString COMPONENT_TYPE_COMBO = new EzLocalizationManager.EzLocalisableString(
            "Combo", "Combo");

        public static readonly LocalisableString COMPONENT_TYPE_JUDGEMENT_LINE = new EzLocalizationManager.EzLocalisableString(
            "JudgementLine", "JudgementLine");

        public static readonly LocalisableString COMPONENT_TYPE_COLUMN_LIGHT = new EzLocalizationManager.EzLocalisableString(
            "ColumnLight", "ColumnLight");

        public static readonly LocalisableString NOTE_SET_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "修改EzPro皮肤中的整套note, 含所有note和打击光效。"
            + "\n在本地EzResources/note中，支持自定义子文件夹增减修改, 选项会在重载时重新读取文件夹名称。"
            + "\n最低限度必须包含whitenote/000一张基础note，EzPro皮肤能够自动创建完整LN，并搭配着色系统使用。",
            "Set a note set for all notes and hit effects."
            + "\nSupport adding or removing subfolders in the local EzResources/note for customization. Options will be reloaded when the skin is reloaded."
            + "\nAt minimum, include a base note such as 'whitenote/000'. EzPro can auto-create LN and integrates with the colour system.");

        public static readonly LocalisableString COLUMN_WIDTH_STYLE = new EzLocalizationManager.EzLocalisableString(
            "列宽风格", "Column Width Style");

        public static readonly LocalisableString COLUMN_WIDTH_STYLE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "全局设置可以用在所有皮肤上。"
            + "\n全局总列宽=设置值×10, 每列宽度=key数/总列宽。"
            + "\n其他选项均为设置单列宽度。",
            "Global setting can be applied to all skins."
            + "\nGlobal total column width = configured value × 10."
            + "\nOther styles are literal (functionality may be imperfect).");

        public static readonly LocalisableString COLUMN_WIDTH = new EzLocalizationManager.EzLocalisableString(
            "单轨宽度", "Column Width");

        public static readonly LocalisableString COLUMN_WIDTH_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "设置每列轨道的宽度", "Set the width of each column");

        public static readonly LocalisableString SPECIAL_FACTOR = new EzLocalizationManager.EzLocalisableString(
            "特殊轨宽度倍率", "Special Column Width Factor");

        public static readonly LocalisableString SPECIAL_FACTOR_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "关联ColumnType设置, S列类型为特殊列, 以此实现两种宽度的区分。",
            "S column type denotes Special columns, allowing a distinction between two widths.");

        public static readonly LocalisableString GLOBAL_HIT_POSITION = new EzLocalizationManager.EzLocalisableString(
            "启用全局判定线", "Enable Global HitPosition");

        public static readonly LocalisableString GLOBAL_HIT_POSITION_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "开启后，所有皮肤应用下方判定线位置设置", "When enabled, applies the below hit position setting to all skins.");

        public static readonly LocalisableString HIT_POSITION = new EzLocalizationManager.EzLocalisableString(
            "判定线位置", "Hit Position");

        public static readonly LocalisableString HIT_POSITION_TOOLTIP = new EzLocalizationManager.EzLocalisableString("设置可视的判定线位置", "Set the visible hit position");

        public static readonly LocalisableString HIT_TARGET_ALPHA = new EzLocalizationManager.EzLocalisableString(
            "[Ez] 命中靶透明度", "[Ez] Hit-Target Alpha");

        public static readonly LocalisableString HIT_TARGET_ALPHA_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "设置 EzStylePro / Ez2Circle 命中靶透明度，使判定线上可见与 note 类似的判定板。",
            "Hit-target alpha for EzStylePro / Ez2Circle, so the plate on the hit position stays visible like a note.");

        public static readonly LocalisableString HIT_TARGET_FLOAT_FIXED = new EzLocalizationManager.EzLocalisableString(
            "[Ez] 命中靶浮动修正", "[Ez] Hit-Target Float Fixed");

        public static readonly LocalisableString HIT_TARGET_FLOAT_FIXED_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "设置 EzStylePro / Ez2Circle 命中靶浮动幅度（正弦运动范围）。",
            "Hit-target bob amplitude for EzStylePro / Ez2Circle (sine motion range).");

        public static readonly LocalisableString HIT_TARGET_COLOURING_ENABLED = new EzLocalizationManager.EzLocalisableString(
            "[Ez] 命中靶应用着色", "[Ez] Hit-Target Colouring");

        public static readonly LocalisableString HIT_TARGET_COLOURING_ENABLED_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "开启后 EzStylePro / Ez2Circle 命中靶套用所在列的列色。"
            + "\nEzStylePro 的靶固定使用 whitenote 贴图，因此不会因为音符集缺少 bluenote / greennote 而消失。",
            "Colours the EzStylePro / Ez2Circle hit target with its column colour."
            + "\nEzStylePro always uses the whitenote texture, so the target never disappears when the note set lacks bluenote / greennote.");

        public static readonly LocalisableString COLOURING_MODE = new EzLocalizationManager.EzLocalisableString(
            "着色算法", "Colouring Mode");

        public static readonly LocalisableString COLOURING_MODE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "皮肤全局着色算法，控制着色计算，不改贴图选择。"
            + "\n直接着色：列色直接乘到贴图上，暗部会更暗。"
            + "\nTint 着色：先按灰度目标混合再加权，颜色更淡。"
            + "\n真着色：按像素保留贴图明度，只换色相。",
            "Skin-wide colouring algorithm for every place that applies a column or beat-line colour; it only changes the colour maths, not texture selection."
            + "\nDirect: multiply the source colour onto the texture; dark areas get darker."
            + "\nTint: the source colour is blended onto a grey target first, giving a paler result."
            + "\nTrue: keep each pixel's luminance and replace only hue.");

        public static readonly LocalisableString COLOURING_RANGE = new EzLocalizationManager.EzLocalisableString(
            "着色范围", "Colouring Range");

        public static readonly LocalisableString COLOURING_RANGE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "哪些像素参与着色，与算法独立。"
            + "\n全体：每个像素都着色。"
            + "\n仅灰度：只给接近灰色的像素着色，彩色阴影/发光保持原样。"
            + "\n保白：接近白色的高光不着色。"
            + "\n仅白色：只染近白。力度 0 只换纯白；加大后把离 255 不超过该值的近白也染上，白端是目标色、向原色平滑过渡。",
            "Which pixels receive colouring; independent of the algorithm."
            + "\nAll: every pixel is recoloured."
            + "\nGray only: only near-grey pixels are recoloured; coloured shadows and glows stay as they are."
            + "\nKeep white: near-white highlights are left unchanged."
            + "\nWhite only: near-white pixels. Strength 0 is RGB(255,255,255) only; higher values also tint colours within that many 8-bit units of white, fading smoothly from the target colour back to the original.");

        public static readonly LocalisableString COLOURING_STRENGTH = new EzLocalizationManager.EzLocalisableString(
            "着色强度", "Colouring Strength");

        public static readonly LocalisableString COLOURING_STRENGTH_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "仅白色范围有效。0 只把纯白 RGB(255,255,255) 染成目标色。增大后，离纯白不超过该值的近白也按距离软衰减着色，白-红会平滑变成目标色-红。255 时按白量满范围混色。",
            "Used by White only. 0 dyes exact RGB(255,255,255). Higher values also tint pixels within that many 8-bit units of white, with a linear falloff so a white-to-red ramp stays smooth as tint-to-red. At 255 the mix uses the white amount over the full range.");

        public static readonly LocalisableString NOTE_HEIGHT_SCALE = new EzLocalizationManager.EzLocalisableString(
            "note 高度比例", "Note Height Scale");

        public static readonly LocalisableString NOTE_HEIGHT_SCALE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "统一修改note的高度的比例", "Scale factor to uniformly adjust note height.");

        public static readonly LocalisableString NOTE_CORNER_RADIUS = new EzLocalizationManager.EzLocalisableString(
            "[SBI] note圆角", "[SBI] Note Corner Radius");

        public static readonly LocalisableString NOTE_CORNER_RADIUS_TOOLTIP = new EzLocalizationManager.EzLocalisableString("目前只用于[SBI]皮肤", "Currently only used by SBI skins.");

        public static readonly LocalisableString LN_TAIL_ALPHA = new EzLocalizationManager.EzLocalisableString("LN面尾透明度", "LN Tail Alpha");

        public static readonly LocalisableString LN_TAIL_ALPHA_TOOLTIP = new EzLocalizationManager.EzLocalisableString("Mania LN-Tail 面尾的透明度，当前只用于EzPro、SBI皮肤",
            "Adjust the transparency of Mania LN tails; currently only used in EzPro and SBI skins.");

        public static readonly LocalisableString MANIA_LN_GRADIENT_ENABLE = new EzLocalizationManager.EzLocalisableString("LN 伪面尾开关", "LN Gradient Enable");

        public static readonly LocalisableString MANIA_LN_GRADIENT_ENABLE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "启用后，原Tail面尾隐藏，由Body面身的末端作为面尾。"
            + "\n此举不会修改判定线实际位置，需要重载皮肤生效。"
            + "\n必须开启此开关后才能使用下方真投皮面尾。",
            "When enabled, the original hold tail will be hidden, and the end of the hold body will serve as the tail. "
            + "This will not modify the actual position of the hit, and requires a skin reload to take effect. "
            + "You must enable this switch to use the true opportunistic tail below.");

        public static readonly LocalisableString LN_GRADIENT_TAIL_HEIGHT = new EzLocalizationManager.EzLocalisableString(
            "投皮距离档位", "LN Tail Mask Beats");

        public static readonly LocalisableString LN_GRADIENT_TAIL_HEIGHT_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "UI 0~8，x/32 × BPM。"
            + "\n0 为关闭投皮；进局时确认状态，局内不会动态变化。"
            + "\n需先开启伪面尾，body 再按此档位判定是否投皮。",
            "UI 0–8; (x ÷ 32) × BPM."
            + "\n0 disables tail‑mask projection; the state is confirmed when entering play and will not change during gameplay."
            + "\nPseudo‑tail must be enabled first; the body then judges based on this level whether to project the mask.");

        public static readonly LocalisableString LN_DYNAMIC_TAIL = new EzLocalizationManager.EzLocalisableString(
            "动态投皮", "Dynamic LN Tail Mask");

        public static readonly LocalisableString LN_DYNAMIC_TAIL_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "进局时确认，局内不跟随设置变更。关闭时整局用主 BPM 拍长；开启后按当前拍长动态调整投皮距离。",
            "Snapshotted when entering play; in-play setting changes are ignored. Off uses the main BPM beat length for the whole play; on follows the live beat length.");

        public static readonly LocalisableString NOTE_TRACK_LINE = new EzLocalizationManager.EzLocalisableString(
            "[EzPro] Note侧轨道线", "EzPro] Note Track Line");

        public static readonly LocalisableString NOTE_TRACK_LINE_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "EzPro皮肤中, note两侧辅助轨道线的高度",
            "Height of note-side auxiliary track lines in EzPro skins.");

        public static readonly LocalisableString OPEN_LEGACY_SKIN_FOLDER = new EzLocalizationManager.EzLocalisableString(
            "打开传统皮肤文件夹", "Open legacy skin folder");

        public static readonly LocalisableString RESCAN_LEGACY_SKINS = new EzLocalizationManager.EzLocalisableString(
            "重扫传统皮肤", "Rescan legacy skins");

        public static readonly LocalisableString RESCAN_LEGACY_SKINS_TOOLTIP = new EzLocalizationManager.EzLocalisableString(
            "重新读取 EzResources/LegacySkin/ 下的文件夹。不会删除已经放进去的皮肤。",
            "Re-read folders under EzResources/LegacySkin/ without removing skins already placed there.");

        public static readonly LocalisableString LEGACY_SKIN_FOLDER_NOTE = new EzLocalizationManager.EzLocalisableString(
            "把传统皮肤文件夹或导入的 .osk 放在 EzResources/LegacySkin/。每个子文件夹是一套皮肤。Classic 仍是内置皮肤；目录为空时不影响它。",
            "Place legacy skin folders, or imported .osk files, under EzResources/LegacySkin/. Each subfolder is one skin. Classic stays built in, including when this folder is empty.");

        public static readonly EzLocalizationManager.EzLocalisableString LEGACY_SKIN_INDEX_READ_FAILED = new EzLocalizationManager.EzLocalisableString(
            "无法读取传统皮肤目录索引：{0}", "Failed to read the legacy skin folder index: {0}");

        public static readonly EzLocalizationManager.EzLocalisableString LEGACY_SKIN_INDEX_WRITE_FAILED = new EzLocalizationManager.EzLocalisableString(
            "无法写入传统皮肤目录索引：{0}", "Failed to write the legacy skin folder index: {0}");

        public static readonly EzLocalizationManager.EzLocalisableString LEGACY_SKIN_INDEX_TEMPORARY_CLEANUP_FAILED = new EzLocalizationManager.EzLocalisableString(
            "无法清理传统皮肤目录索引临时文件：{0}", "Failed to clean up the temporary legacy skin folder index file: {0}");

        public static readonly EzLocalizationManager.EzLocalisableString LEGACY_SKIN_FOLDER_WATCH_INTERRUPTED = new EzLocalizationManager.EzLocalisableString(
            "传统皮肤目录监视中断，可以在设置里重扫。",
            "Legacy skin folder watching was interrupted. You can rescan it in Settings.");

        public static readonly LocalisableString LEGACY_SKIN_STORAGE_HEADER = new EzLocalizationManager.EzLocalisableString(
            "传统皮肤改为文件夹保存", "Legacy skins now live in a folder");

        public static readonly LocalisableString LEGACY_SKIN_MIGRATION_PROGRESS = new EzLocalizationManager.EzLocalisableString(
            "正在迁移传统皮肤", "Migrating legacy skins");

        public static readonly LocalisableString LEGACY_SKIN_MIGRATION_DONE = new EzLocalizationManager.EzLocalisableString(
            "传统皮肤已迁到 EzResources/LegacySkin。", "Legacy skins were moved to EzResources/LegacySkin.");

        public static readonly LocalisableString LEGACY_SKIN_MIGRATION_INCOMPLETE = new EzLocalizationManager.EzLocalisableString(
            "传统皮肤迁移没有全部完成，下次启动会重试失败的部分。", "Some legacy skins were not moved. The failed ones will be retried next launch.");

        public static readonly LocalisableString FIRST_USE_ACKNOWLEDGE = new EzLocalizationManager.EzLocalisableString(
            "知道了", "Got it");

        public static readonly EzLocalizationManager.EzLocalisableString NOTIFY_MUTABLE_SKIN_COPY_CREATED =
            new EzLocalizationManager.EzLocalisableString("已创建可编辑副本「{0}」，后续布局改动写入该副本", "Created editable copy \"{0}\"; layout changes will save to this copy.");
    }
}
