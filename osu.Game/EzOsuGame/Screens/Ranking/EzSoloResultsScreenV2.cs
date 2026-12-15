// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Scoring;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.Screens.Ranking
{
    public partial class EzSoloResultsScreenV2 : SoloResultsScreenV2, IResultsScreenV2
    {
        [Cached(typeof(IBindable<int>))]
        private readonly Bindable<int> selectedEzPage = new Bindable<int>();

        [Cached(typeof(IBindable<bool>))]
        private readonly Bindable<bool> ezPagesVisible = new Bindable<bool>(true);

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        private readonly Bindable<ExtendedResultsView?> activeEzView = new Bindable<ExtendedResultsView?>();

        private EzHudSkinnableContainer? upstreamResultsContainer;
        private bool footerAdded;

        public Bindable<int> SelectedEzPage => selectedEzPage;
        public IBindable<bool> EzPagesVisible => ezPagesVisible;

        public bool IsLayoutEditorPreview
        {
            get => previewState.IsLayoutEditorPreview;
            set => previewState.IsLayoutEditorPreview = value;
        }

        public EzSoloResultsScreenV2(IScoreInfo score, bool isLayoutEditorPreview = false)
            : base(score)
        {
            IsLayoutEditorPreview = isLayoutEditorPreview;
        }

        IBindable<ExtendedResultsView?> IResultsScreenV2.ActiveExtendedView => activeEzView;

        void IResultsScreenV2.SetExtendedView(ExtendedResultsView? view)
        {
            activeEzView.Value = view;

            if (view is null or ExtendedResultsView.MoreStatistics)
            {
                ezPagesVisible.Value = true;

                if (ActiveExtendedView.Value != null)
                    base.SetExtendedView(null);

                selectedEzPage.Value = view == ExtendedResultsView.MoreStatistics ? 1 : 0;
                return;
            }

            ezPagesVisible.Value = false;
            base.SetExtendedView(view);
        }

        public override bool OnBackButton()
        {
            if (activeEzView.Value != null)
            {
                ((IResultsScreenV2)this).SetExtendedView(null);
                return true;
            }

            return base.OnBackButton();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            selectedEzPage.BindValueChanged(page =>
            {
                if (activeEzView.Value is not (ExtendedResultsView.Ranking or ExtendedResultsView.Catalogue))
                    activeEzView.Value = page.NewValue == 1 ? ExtendedResultsView.MoreStatistics : null;
            });

            upstreamResultsContainer = this.ChildrenOfType<EzHudSkinnableContainer>()
                                       .FirstOrDefault(container => container.Lookup.Lookup == GlobalSkinnableContainers.Results);

            if (upstreamResultsContainer != null)
            {
                upstreamResultsContainer.Alpha = 0;
                upstreamResultsContainer.OnComponentsLoaded += ensureFooter;

                if (upstreamResultsContainer.ComponentsLoaded)
                    ensureFooter(null);
            }
            else
                ensureFooter(null);
        }

        protected override void Update()
        {
            base.Update();

            if (upstreamResultsContainer != null)
                upstreamResultsContainer.Alpha = 0;
        }

        private void ensureFooter(Drawable? _)
        {
            if (upstreamResultsContainer != null)
            {
                upstreamResultsContainer.OnComponentsLoaded -= ensureFooter;

                foreach (var footer in upstreamResultsContainer.ChildrenOfType<ArgonResultsFooter>().ToArray())
                    upstreamResultsContainer.Remove(footer, true);
            }

            if (footerAdded)
                return;

            AddInternal(new ArgonResultsFooter());
            footerAdded = true;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing && upstreamResultsContainer != null)
                upstreamResultsContainer.OnComponentsLoaded -= ensureFooter;

            base.Dispose(isDisposing);
        }
    }
}
