// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Graphics.Carousel;
using osu.Game.Screens.Select;

namespace osu.Game.Rulesets.BMS.UI.CarouselSongSelect
{
    internal sealed partial class BmsNavigationCarousel : Carousel<BmsNavigationCarousel.Bar>
    {
        private readonly DrawablePool<NavigationPanel> pool = new DrawablePool<NavigationPanel>(8);

        public Action<Bar>? OpenBar { get; init; }

        public bool InputEnabled { get; set; } = true;

        public override bool PropagateNonPositionalInputSubTree => InputEnabled && base.PropagateNonPositionalInputSubTree;
        public override bool PropagatePositionalInputSubTree => InputEnabled && base.PropagatePositionalInputSubTree;

        [BackgroundDependencyLoader]
        private void load() => AddInternal(pool);

        public void Present(IEnumerable<Bar> bars, Bar? selected, Bar? expandedDirectory, Bar? expandedTable)
        {
            List<CarouselItem> items = new List<CarouselItem>();

            foreach (Bar bar in bars)
            {
                items.Add(new CarouselItem(bar)
                {
                    DrawHeight = PanelGroup.HEIGHT,
                    IsExpanded = ReferenceEquals(bar, expandedDirectory) || ReferenceEquals(bar, expandedTable),
                    NestedItemCount = bar.Count,
                });
            }

            PrepareManualFilter(clearExistingPanels: false);
            ApplyFilterResult(items);
            CurrentSelection = selected ?? items.FirstOrDefault()?.Model;
            ScrollToSelection();
        }

        protected override float GetSpacingBetweenPanels(CarouselItem top, CarouselItem bottom) => BeatmapCarousel.SPACING;

        protected override float GetPanelXOffset(Drawable panel) => base.GetPanelXOffset(panel) + (((NavigationPanel)panel).Item?.Model is Bar bar ? 18 * bar.Indent : 0);

        protected override Drawable GetDrawableForDisplay(CarouselItem item) => pool.Get(panel => panel.Click = Activate);

        protected override void HandleItemActivated(CarouselItem item)
        {
            var bar = (Bar)item.Model;
            CurrentSelection = bar;
            OpenBar?.Invoke(bar);
        }

        internal sealed record Bar(int Index, string Label, int Count = 0, int Indent = 0) : GroupDefinition(Index, Label);

        private sealed partial class NavigationPanel : PanelGroup
        {
            public Action<CarouselItem>? Click { get; set; }

            public override MenuItem[] ContextMenuItems => Array.Empty<MenuItem>();

            protected override bool OnClick(ClickEvent e)
            {
                if (Item != null)
                    Click?.Invoke(Item);

                return true;
            }
        }
    }
}
