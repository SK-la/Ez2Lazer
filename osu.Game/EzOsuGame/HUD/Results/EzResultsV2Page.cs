// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Graphics.Containers;
using osu.Game.Skinning;
using osuTK;
using osuTK.Input;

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

        // 页的位置和尺寸由分页容器按当前结算区域决定，不属于布局数据，保存时不写出。
        public bool SerialisesPosition => false;

        public bool SerialisesSize => false;

        public bool CanBeMoved => false;

        public bool CanBeScaled(Axes axes) => false;

        public GlobalSkinnableContainers LayoutTarget => GlobalSkinnableContainers.Results;

        public EzResultsV2Page()
        {
            RelativeSizeAxes = Axes.X;
            Masking = true;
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

        // 首页与次页直接翻页：滚轮一次手势只翻一页，拖动在松手时按方向翻一页，内容不跟随手势停在两页之间。
        private const double wheel_gesture_gap = 200;
        private const double wheel_page_threshold = 0.2;
        private const float drag_page_threshold = 50;

        private double lastWheelTime = double.NegativeInfinity;
        private double wheelAccumulation;
        private bool wheelGestureHandled;
        private double dragDistance;
        private int dragStartPage;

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
            ScrollbarOverlapsContent = true;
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

        private int pageCount => layoutContainer.Components.OfType<EzResultsV2Page>().Count();

        private void turnPage(int fromPage, int step)
        {
            int count = pageCount;
            if (count == 0)
                return;

            int target = Math.Clamp(fromPage + step, 0, count - 1);

            if (selectedPage.Value != target)
                selectedPage.Value = target;
            else
                ScrollToPage(target);
        }

        protected override bool OnScroll(ScrollEvent e)
        {
            if (pageCount == 0)
                return false;

            float delta = e.ScrollDelta.Y;

            if (PageDirection == EzResultsPageDirection.Horizontal && e.ScrollDelta.X != 0)
                delta = e.ScrollDelta.X;

            // 同一次滚轮/触控板手势（事件间隔小于 wheel_gesture_gap）只翻一页。
            if (Time.Current - lastWheelTime > wheel_gesture_gap)
            {
                wheelAccumulation = 0;
                wheelGestureHandled = false;
            }

            lastWheelTime = Time.Current;

            if (!wheelGestureHandled)
            {
                wheelAccumulation -= delta;

                if (Math.Abs(wheelAccumulation) >= wheel_page_threshold)
                {
                    turnPage(selectedPage.Value, Math.Sign(wheelAccumulation));
                    wheelGestureHandled = true;
                }
            }

            return true;
        }

        protected override bool OnDragStart(DragStartEvent e)
        {
            if (!base.OnDragStart(e))
                return false;

            dragDistance = 0;
            dragStartPage = selectedPage.Value;
            return true;
        }

        protected override void OnDrag(DragEvent e)
        {
            // 不调用 base：拖动过程中页面保持不动，松手时再整页翻。
            Vector2 localDelta = ToLocalSpace(e.ScreenSpaceMousePosition) - ToLocalSpace(e.ScreenSpaceLastMousePosition);
            dragDistance -= localDelta[ScrollDim];
        }

        protected override void OnDragEnd(DragEndEvent e)
        {
            base.OnDragEnd(e);

            if (Math.Abs(dragDistance) >= drag_page_threshold)
                turnPage(dragStartPage, Math.Sign(dragDistance));
            else
                ScrollToPage(selectedPage.Value);

            dragDistance = 0;
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (!e.Repeat && pageCount > 0)
            {
                switch (e.Key)
                {
                    case Key.PageUp:
                        turnPage(selectedPage.Value, -1);
                        return true;

                    case Key.PageDown:
                        turnPage(selectedPage.Value, 1);
                        return true;
                }
            }

            return base.OnKeyDown(e);
        }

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
            float targetPosition = PageDirection == EzResultsPageDirection.Horizontal ? pages[pageIndex].X : pages[pageIndex].Y;
            ScrollTo(targetPosition);
            return true;
        }

        protected override void Update()
        {
            base.Update();

            float pageHeight = DrawHeight;
            float pageWidth = DrawWidth;

            var pages = layoutContainer.Components.OfType<EzResultsV2Page>().ToArray();
            float currentY = 0;

            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];

                page.RelativeSizeAxes = PageDirection == EzResultsPageDirection.Horizontal ? Axes.None : Axes.X;

                if (PageDirection == EzResultsPageDirection.Horizontal)
                {
                    if (!Precision.AlmostEquals(page.Height, pageHeight))
                        page.Height = pageHeight;

                    if (!Precision.AlmostEquals(page.Width, pageWidth))
                        page.Width = pageWidth;

                    float pageX = i * pageWidth;

                    if (!Precision.AlmostEquals(page.X, pageX))
                        page.X = pageX;

                    if (page.Y != 0)
                        page.Y = 0;
                }
                else
                {
                    // 竖向分页每页固定为一屏高：页底与 footer 顶齐平，底部锚点偏移 0 的组件才不会落到 footer 下面。
                    // 次页内容超高时由内容自身缩放适配，而不是把页拉长再滚动。
                    if (!Precision.AlmostEquals(page.Height, pageHeight))
                        page.Height = pageHeight;

                    if (page.X != 0)
                        page.X = 0;

                    if (!Precision.AlmostEquals(page.Y, currentY))
                        page.Y = currentY;

                    currentY += pageHeight;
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

            if (pageSize > 0 && pendingPage == null && Precision.AlmostEquals(Current, Target) && pages.Length > 0)
            {
                double probe = Current + pageSize * 0.5;
                int currentPage = 0;

                for (int i = 0; i < pages.Length; i++)
                {
                    float start = PageDirection == EzResultsPageDirection.Horizontal ? pages[i].X : pages[i].Y;
                    if (probe >= start)
                        currentPage = i;
                }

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
