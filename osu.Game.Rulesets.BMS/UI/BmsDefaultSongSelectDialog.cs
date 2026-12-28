// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Game.Overlays.Dialog;
using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Popup dialog for selecting the default BMS song-select screen entered from Solo play.
    /// </summary>
    public partial class BmsDefaultSongSelectDialog : PopupDialog
    {
        public BmsDefaultSongSelectDialog(Bindable<BmsDefaultSongSelect> target)
        {
            HeaderText = "选择 BMS 默认选歌界面";
            BodyText = "决定从顶部切到 BMS 模式并进入单人游玩时的默认选歌界面。Solo、脚本皮肤与 BMS 专用选歌各自持有独立的选歌 HUD 图层；若当前皮肤未提供脚本选歌界面，选择脚本皮肤选歌时将回退到标准 Solo 选歌。";
            Icon = FontAwesome.Solid.SlidersH;

            Buttons = new PopupDialogButton[]
            {
                new PopupDialogOkButton
                {
                    Text = FormatOptionLabel(BmsDefaultSongSelect.Solo, target.Value == BmsDefaultSongSelect.Solo),
                    Action = () => target.Value = BmsDefaultSongSelect.Solo,
                },
                new PopupDialogOkButton
                {
                    Text = FormatOptionLabel(BmsDefaultSongSelect.ScriptSkin, target.Value == BmsDefaultSongSelect.ScriptSkin),
                    Action = () => target.Value = BmsDefaultSongSelect.ScriptSkin,
                },
                new PopupDialogOkButton
                {
                    Text = FormatOptionLabel(BmsDefaultSongSelect.Dedicated, target.Value == BmsDefaultSongSelect.Dedicated),
                    Action = () => target.Value = BmsDefaultSongSelect.Dedicated,
                },
                new PopupDialogCancelButton
                {
                    Text = "取消",
                },
            };
        }

        public static string GetDisplayName(BmsDefaultSongSelect mode) => mode switch
        {
            BmsDefaultSongSelect.ScriptSkin => "脚本皮肤选歌",
            BmsDefaultSongSelect.Dedicated => "BMS 专用选歌",
            _ => "Solo 选歌（标准）",
        };

        public static string FormatOptionLabel(BmsDefaultSongSelect mode, bool current)
            => current ? $"{GetDisplayName(mode)}（当前）" : GetDisplayName(mode);
    }
}
