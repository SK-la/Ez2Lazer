// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Screens.RankingV2.Extended;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.HUD.Results
{
    public partial class EzResultsV2MoreStatisticsView : Container, ISerialisableDrawable, IEzSceneHudComponent
    {
        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        public EzResultsV2MoreStatisticsView()
        {
            RelativeSizeAxes = Axes.X;
            Width = 1;
            Height = 640;
            Child = new MoreStatisticsView();
        }
    }
}
