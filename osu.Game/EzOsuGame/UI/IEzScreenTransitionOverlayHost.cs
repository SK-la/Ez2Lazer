// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.UI
{
    /// <summary>
    /// 全局顶层切屏转场幕布宿主接口，用于在屏幕切换与异步加载期间遮挡底层画面与工具栏。
    /// </summary>
    [Cached]
    public interface IEzScreenTransitionOverlayHost
    {
        /// <summary>
        /// 当前是否存在活跃的转场幕布。
        /// </summary>
        bool HasActiveOverlay { get; }

        /// <summary>
        /// 当前活跃的转场幕布是否已处于完全合拢遮挡状态。
        /// </summary>
        bool IsOverlayClosed { get; }

        /// <summary>
        /// 当前活跃转场幕布的业务标识。
        /// </summary>
        string? ActiveOverlayTag { get; }

        /// <summary>
        /// 同步挂载新的转场幕布并替换旧幕布，确保首帧立即生效。
        /// </summary>
        /// <param name="tag">转场幕布的业务标识。</param>
        /// <param name="overlay">要挂载到顶层容器的幕布绘制对象。</param>
        /// <param name="isClosedProbe">用于探测幕布是否已完全合拢的回调。</param>
        /// <param name="requestOpenCallback">请求幕布执行打开收起动画的回调。</param>
        void ShowOverlay(string tag, Drawable overlay, Func<bool> isClosedProbe, Action requestOpenCallback);

        /// <summary>
        /// 若当前活跃幕布标识匹配，则触发其打开收起回调。
        /// </summary>
        /// <param name="tag">目标转场幕布的业务标识。</param>
        /// <returns>是否成功命中并触发打开回调。</returns>
        bool RequestOpenOverlay(string tag);

        /// <summary>
        /// 仅在指定对象仍为当前活跃幕布时将其移除并销毁，避免旧幕布误清后续幕布。
        /// </summary>
        /// <param name="overlay">请求释放的幕布绘制对象。</param>
        void ReleaseOverlay(Drawable overlay);

        /// <summary>
        /// 立即清空当前幕布引用并销毁所有子元素。
        /// </summary>
        void ClearOverlay();
    }

    /// <summary>
    /// 挂载于全局顶层覆盖层容器中的转场幕布宿主实现。
    /// </summary>
    public partial class EzScreenTransitionOverlayContainer : Container, IEzScreenTransitionOverlayHost
    {
        [Resolved(CanBeNull = true)]
        private SkinManager? skinManager { get; set; }

        private IBindable<Skin>? currentSkin;
        private Drawable? activeOverlay;
        private string? activeTag;
        private Func<bool>? closedProbe;
        private Action? openCallback;

        /// <summary>
        /// 构造全屏转场幕布宿主容器。
        /// </summary>
        public EzScreenTransitionOverlayContainer()
        {
            RelativeSizeAxes = Axes.Both;
        }

        public bool HasActiveOverlay => activeOverlay != null;

        public bool IsOverlayClosed => activeOverlay != null && (closedProbe?.Invoke() ?? false);

        public string? ActiveOverlayTag => activeTag;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (skinManager != null)
            {
                currentSkin = skinManager.CurrentSkin.GetBoundCopy();
                // 仅在真正切换皮肤时自动清幕，避免换肤流程因旧幕布未释放而卡死。
                currentSkin.BindValueChanged(_ => Schedule(ClearOverlay), runOnceImmediately: false);
            }
        }

        public void ShowOverlay(string tag, Drawable overlay, Func<bool> isClosedProbe, Action requestOpenCallback)
        {
            ClearOverlay();

            activeTag = tag;
            activeOverlay = overlay;
            closedProbe = isClosedProbe;
            openCallback = requestOpenCallback;

            Add(overlay);
        }

        public bool RequestOpenOverlay(string tag)
        {
            if (activeOverlay == null || !string.Equals(activeTag, tag, StringComparison.Ordinal))
                return false;

            openCallback?.Invoke();
            return true;
        }

        public void ReleaseOverlay(Drawable overlay)
        {
            if (!ReferenceEquals(activeOverlay, overlay))
                return;

            ClearOverlay();
        }

        public void ClearOverlay()
        {
            activeOverlay = null;
            activeTag = null;
            closedProbe = null;
            openCallback = null;

            Clear(disposeChildren: true);
        }

        protected override void Dispose(bool isDisposing)
        {
            currentSkin?.UnbindAll();
            base.Dispose(isDisposing);
        }
    }
}
