// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Input.Events;

namespace osu.Game.Screens.Menu
{
    public interface IMainMenuThemeDrawable
    {
    }

    public interface IMainMenuThemeHost
    {
        bool IsThemeMenuActive { get; }

        /// <summary>
        /// 最近一次从 <see cref="Select.SongSelect"/> 返回主菜单并激活主题时为 <see langword="true"/>；首次进入或从其他屏幕返回为 <see langword="false"/>。
        /// </summary>
        bool LastThemeActivationFromSongSelect { get; }

        /// <summary>
        /// 最近一次从 <see cref="Select.SongSelect"/> 返回主菜单并激活主题时，选歌侧是否已完成前半段关闭遮幕演出（主菜单应从闭合态接棒揭幕）。
        /// </summary>
        bool LastThemeActivationDlbgClosedByCaller { get; }

        /// <summary>
        /// 后台预加载的选歌屏幕是否已就绪可供主题立即推入。
        /// </summary>
        bool IsSongSelectPreloadedForTheme { get; }

        event Action<bool> ThemeMenuVisibilityChanged;

        void OpenSettingsFromTheme();

        void OpenSoloFromTheme();

        /// <summary>
        /// 从主题打开单人选歌屏幕，并标记调用方是否已完成前半段关闭遮幕演出。
        /// </summary>
        void OpenSoloFromTheme(bool dlbgClosedByCaller);

        /// <summary>
        /// 立即触发单人选歌屏幕的后台异步预加载（供转场动画期间预热）。
        /// </summary>
        void PreloadSongSelectFromTheme();

        void OpenMultiFromTheme();

        void OpenPlaylistsFromTheme();

        /// <summary>
        /// 从主题打开 Course 选择屏幕。
        /// </summary>
        void OpenCourseFromTheme() { }

        void OpenBeatmapEditorFromTheme();

        void OpenSkinEditorFromTheme();

        void ExitFromTheme();

        void ExitFromTheme(UIEvent e);

        void ReturnToLogoFromTheme();
    }
}
