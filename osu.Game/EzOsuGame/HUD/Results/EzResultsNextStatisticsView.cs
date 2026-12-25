// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.EzOsuGame.HUD.Results
{
    public partial class EzResultsNextStatisticsView : Container, ISerialisableDrawable, IEzSceneHudComponent
    {
        public const float DEFAULT_HEIGHT = 640;

        private readonly MoreStatisticsView moreStatisticsView;

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        public EzResultsNextStatisticsView()
        {
            RelativeSizeAxes = Axes.X;
            Width = 1;
            Height = DEFAULT_HEIGHT;
            Child = moreStatisticsView = new MoreStatisticsView();
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            // 布局若把纵向原点放在中间或底部，先把原点换到顶边，并按此刻的高度换算 Position，保持当前画面位置不变。
            // 之后容器高度跟随内容，高度变化从顶边向下发生，与上游次页内容向下增减一致。
            pinVerticalOriginToTop();

            // 容器高度跟随内容高度，使容器边界包住内容；不再移动、加宽或纵向缩放内部视图。
            float targetHeight = Math.Max(DEFAULT_HEIGHT, moreStatisticsView.DrawHeight);

            if (!Precision.AlmostEquals(Height, targetHeight))
                Height = targetHeight;
        }

        /// <summary>
        /// 把纵向原点改到顶边。换算使用换算当时的高度：从布局载入时，这是布局文件里保存的高度，
        /// 因此正常显示全球统计面板时的摆放与保存时一致。
        /// 换算后的 Origin 与 Position 就是之后保存时写出的值；再次载入时原点已在顶边，不再换算，摆放不会偏移，顶边仍然固定。
        /// </summary>
        private void pinVerticalOriginToTop()
        {
            if (Origin == Anchor.Custom || Origin.HasFlag(Anchor.y0) || Parent == null)
                return;

            Anchor topOrigin = (Origin & (Anchor.x0 | Anchor.x1 | Anchor.x2)) | Anchor.y0;

            // 与皮肤编辑器更换原点的做法相同：按新旧原点在父空间中的差调整 Position，缩放、旋转和剪切都包含在内。
            Vector2 offset = ToParentSpace(topOrigin.PositionOnQuad(DrawRectangle)) - ToParentSpace(Origin.PositionOnQuad(DrawRectangle));

            if (RelativePositionAxes.HasFlag(Axes.X) && Parent.DrawWidth != 0)
                offset.X /= Parent.DrawWidth;

            if (RelativePositionAxes.HasFlag(Axes.Y) && Parent.DrawHeight != 0)
                offset.Y /= Parent.DrawHeight;

            Origin = topOrigin;
            Position += offset;
        }
    }
}
