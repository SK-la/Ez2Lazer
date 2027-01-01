// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.UI.Scrolling;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Renders BMS mine notes inside a single gameplay column using the active scrolling algorithm.
    /// Mines are visual hazards only and are kept out of <see cref="osu.Game.Rulesets.UI.HitObjectContainer"/>
    /// so they never affect chart note counts or accuracy.
    /// </summary>
    internal partial class BmsMineLaneOverlay : CompositeDrawable
    {
        private const float mine_height = 14f;

        private readonly IReadOnlyList<BmsMineNote> mines;
        private readonly List<Drawable> pool = new List<Drawable>();

        [Resolved]
        private IScrollingInfo scrollingInfo { get; set; } = null!;

        public int MineCount => mines.Count;

        public int VisibleMineCount { get; private set; }

        public BmsMineLaneOverlay(IReadOnlyList<BmsMineNote> mines)
        {
            this.mines = mines.OrderBy(m => m.Time).ToArray();
            RelativeSizeAxes = Axes.Both;
        }

        protected override void Update()
        {
            base.Update();

            if (mines.Count == 0 || DrawHeight <= 0)
            {
                hideUnused(0);
                VisibleMineCount = 0;
                return;
            }

            double currentTime = Time.Current;
            double timeRange = scrollingInfo.TimeRange.Value;
            bool scrollDown = scrollingInfo.Direction.Value == ScrollingDirection.Down;
            var algorithm = scrollingInfo.Algorithm.Value;

            int used = 0;

            for (int i = 0; i < mines.Count; i++)
            {
                double mineTime = mines[i].Time;

                if (mineTime < currentTime)
                    continue;

                float scrollPos = algorithm.PositionAt(mineTime, currentTime, timeRange, DrawHeight);

                if (scrollPos < -mine_height || scrollPos > DrawHeight + mine_height)
                    continue;

                Drawable visual = getOrCreateVisual(used++);
                visual.Alpha = 1;
                visual.Origin = scrollDown ? Anchor.BottomCentre : Anchor.TopCentre;
                visual.Y = scrollDown ? DrawHeight - scrollPos : scrollPos;
            }

            hideUnused(used);
            VisibleMineCount = used;
        }

        private Drawable getOrCreateVisual(int index)
        {
            if (index < pool.Count)
                return pool[index];

            var visual = new Container
            {
                RelativeSizeAxes = Axes.X,
                Width = 0.88f,
                Height = mine_height,
                Anchor = Anchor.TopCentre,
                Origin = Anchor.BottomCentre,
                Masking = true,
                CornerRadius = 3f,
                BorderThickness = 2f,
                BorderColour = new Color4(255, 80, 60, 255),
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = new Color4(120, 16, 16, 235),
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 4f,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Colour = new Color4(255, 190, 60, 220),
                    },
                },
            };

            pool.Add(visual);
            AddInternal(visual);
            return visual;
        }

        private void hideUnused(int startIndex)
        {
            for (int i = startIndex; i < pool.Count; i++)
                pool[i].Alpha = 0;
        }
    }
}