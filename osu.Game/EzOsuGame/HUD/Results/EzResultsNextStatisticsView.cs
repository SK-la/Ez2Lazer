// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Skinning;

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

        protected override void Update()
        {
            base.Update();

            // 容器高度跟随内容高度，使容器边界包住内容；不再移动、加宽或纵向缩放内部视图。
            float targetHeight = Math.Max(DEFAULT_HEIGHT, moreStatisticsView.DrawHeight);

            if (!Precision.AlmostEquals(Height, targetHeight))
                Height = targetHeight;
        }
    }
}
