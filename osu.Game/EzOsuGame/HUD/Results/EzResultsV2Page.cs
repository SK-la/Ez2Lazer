// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics.Containers;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Top-level drawable representing one page in the Ez V2 results layout.
    /// </summary>
    public partial class EzResultsV2Page : Container, ISerialisableDrawable, ISerialisableDrawableContainer, IEzSceneHudComponent
    {
        private readonly BindableList<ISerialisableDrawable> components = new BindableList<ISerialisableDrawable>();

        public IBindableList<ISerialisableDrawable> Components => components;

        public bool UsesFixedAnchor { get; set; }

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        public EzResultsV2Page()
        {
            RelativeSizeAxes = Axes.X;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            foreach (var component in Children.OfType<ISerialisableDrawable>())
            {
                if (!components.Contains(component))
                    components.Add(component);
            }
        }

        public void Reload()
        {
            components.Clear();

            foreach (var component in Children.OfType<ISerialisableDrawable>())
                components.Add(component);
        }

        public void Add(ISerialisableDrawable component)
        {
            if (component is not Drawable drawable)
                throw new ArgumentException($"Provided component must be a {nameof(Drawable)}.", nameof(component));

            Add(drawable);
            components.Add(component);
        }

        public void Remove(ISerialisableDrawable component, bool disposeImmediately)
        {
            if (component is not Drawable drawable)
                throw new ArgumentException($"Provided component must be a {nameof(Drawable)}.", nameof(component));

            components.Remove(component);
            Remove(drawable, disposeImmediately);
        }
    }

    public sealed class EzResultsV2PreviewState
    {
        private bool isLayoutEditorPreview;

        public event Action? Changed;

        public bool IsLayoutEditorPreview
        {
            get => isLayoutEditorPreview;
            set
            {
                if (isLayoutEditorPreview == value)
                    return;

                isLayoutEditorPreview = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>
    /// Scroll host for the versioned Ez V2 results pages.
    /// </summary>
    public partial class EzResultsV2ScrollContainer : OsuScrollContainer
    {
        private readonly EzLayoutContainer layoutContainer;
        private readonly Bindable<int> selectedPage;
        private readonly IBindable<bool> pageVisible;
        private int? pendingPage;

        public EzResultsPageDirection PageDirection { get; }

        public EzResultsV2ScrollContainer(EzLayoutContainer layoutContainer, Bindable<int> selectedPage, IBindable<bool> pageVisible, EzResultsPageDirection pageDirection)
            : base(pageDirection == EzResultsPageDirection.Horizontal ? Direction.Horizontal : Direction.Vertical)
        {
            this.layoutContainer = layoutContainer;
            this.selectedPage = selectedPage;
            this.pageVisible = pageVisible;
            PageDirection = pageDirection;

            RelativeSizeAxes = Axes.Both;
            ScrollbarVisible = false;
            ScrollbarOverlapsContent = false;
            Child = layoutContainer;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            selectedPage.BindValueChanged(changePage, true);
            pageVisible.BindValueChanged(visible => Alpha = visible.NewValue ? 1 : 0, true);
        }

        public bool ScrollToPage(int pageIndex)
        {
            pendingPage = pageIndex;
            return tryScrollToPendingPage();
        }

        private void changePage(ValueChangedEvent<int> page) => ScrollToPage(page.NewValue);

        private bool tryScrollToPendingPage()
        {
            if (pendingPage is not int pageIndex)
                return false;

            var pages = layoutContainer.Components.OfType<EzResultsV2Page>().ToArray();

            if (pageIndex < 0 || pageIndex >= pages.Length)
                return false;

            if (pageSize <= 0 || (PageDirection == EzResultsPageDirection.Horizontal ? pages[pageIndex].DrawWidth : pages[pageIndex].DrawHeight) <= 0)
                return false;

            pendingPage = null;
            ScrollIntoView(pages[pageIndex]);
            return true;
        }

        protected override void Update()
        {
            base.Update();

            float pageHeight = DrawHeight;
            float pageWidth = DrawWidth;

            var pages = layoutContainer.Components.OfType<EzResultsV2Page>().ToArray();

            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];

                page.RelativeSizeAxes = PageDirection == EzResultsPageDirection.Horizontal ? Axes.None : Axes.X;

                if (page.Height != pageHeight)
                    page.Height = pageHeight;

                if (PageDirection == EzResultsPageDirection.Horizontal)
                {
                    if (page.Width != pageWidth)
                        page.Width = pageWidth;

                    float pageX = i * pageWidth;

                    if (page.X != pageX)
                        page.X = pageX;

                    if (page.Y != 0)
                        page.Y = 0;
                }
                else
                {
                    float pageY = i * pageHeight;

                    if (page.X != 0)
                        page.X = 0;

                    if (page.Y != pageY)
                        page.Y = pageY;
                }
            }

            if (pages.Length == 0)
            {
                pendingPage = null;

                if (selectedPage.Value != 0)
                    selectedPage.Value = 0;
            }
            else if (selectedPage.Value >= pages.Length)
                selectedPage.Value = pages.Length - 1;
            else if (selectedPage.Value < 0)
                selectedPage.Value = 0;

            tryScrollToPendingPage();

            if (pageSize > 0 && pendingPage == null && Precision.AlmostEquals(Current, Target))
            {
                int currentPage = (int)Math.Round(Current / pageSize);

                if (selectedPage.Value != currentPage)
                    selectedPage.Value = currentPage;
            }
        }

        private float pageSize => PageDirection == EzResultsPageDirection.Horizontal ? DrawWidth : DrawHeight;

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                selectedPage.ValueChanged -= changePage;
            }

            base.Dispose(isDisposing);
        }
    }
}
