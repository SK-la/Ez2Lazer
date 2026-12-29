// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.Edit.Settings.Sections
{
    public partial class EzSkinEditorScriptedSkinSettingsSection : FillFlowContainer
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        private readonly Bindable<Skin> currentSkin = new Bindable<Skin>();
        private ScriptedSkinWrapper? activeWrapper;

        public EzSkinEditorScriptedSkinSettingsSection()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Direction = FillDirection.Vertical;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            currentSkin.BindTo(skins.CurrentSkin);
            currentSkin.BindValueChanged(_ => refresh(), true);
        }

        private void refresh()
        {
            if (currentSkin.Value is not ScriptedSkinWrapper wrapper)
            {
                activeWrapper = null;
                Clear();
                Alpha = 0;
                return;
            }

            // 同一脚本皮肤实例触发刷新预览时不重建配置面板，避免交互中的下拉框/滑块被销毁。
            if (ReferenceEquals(activeWrapper, wrapper))
                return;

            activeWrapper = wrapper;
            Clear();
            Alpha = 1;

            var editor = new ScriptedSkinConfigEditor();
            Child = editor;
            editor.SetSkin(wrapper.GetScriptedSkin(), wrapper.ScriptPath, () => Schedule(() => skins.CurrentSkin.TriggerChange()));
        }
    }
}
