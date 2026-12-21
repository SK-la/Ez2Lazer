// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.EzOsuGame.Screens.Rotation;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.Screens.Ranking
{
    public partial class EzSoloResultsScreenV2 : SoloResultsScreenV2, IResultsScreenV2
    {
        public const float BACKGROUND_DIM_ALPHA = 0.5f;

        [Cached(typeof(IBindable<int>))]
        private readonly Bindable<int> selectedEzPage = new Bindable<int>();

        [Cached(typeof(IBindable<bool>))]
        private readonly Bindable<bool> ezPagesVisible = new Bindable<bool>(true);

        [Cached]
        private readonly EzResultsV2PreviewState previewState = new EzResultsV2PreviewState();

        [Cached]
        private readonly EzResultsEnvironmentAnalysis environmentAnalysis = new EzResultsEnvironmentAnalysis();

        private readonly Bindable<ExtendedResultsView?> activeEzView = new Bindable<ExtendedResultsView?>();
        private readonly IScoreInfo scoreInfo;

        private EzHudSkinnableContainer? upstreamResultsContainer;
        private ResultsEnvironmentControls? environmentControls;
        private Box backgroundDim = null!;

        [Resolved]
        private Player? player { get; set; }

        [Resolved(canBeNull: true)]
        private EzLayoutLayer? layoutLayer { get; set; }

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
            scoreInfo = score;
            IsLayoutEditorPreview = isLayoutEditorPreview;
        }

        public override int SkinEditorPageCount
        {
            get
            {
                int layoutPages = layoutLayer?.ResultsContainer?.Components.OfType<EzResultsV2Page>().Count() ?? 0;

                if (layoutPages > 0)
                    return layoutPages;

                return this.ChildrenOfType<EzResultsV2Page>().Count();
            }
        }

        public override IBindable<int> SkinEditorCurrentPage => selectedEzPage;

        public override void GoToSkinEditorPage(int page)
        {
            int pageCount = SkinEditorPageCount;

            if (pageCount <= 0)
                return;

            int clamped = Math.Clamp(page, 0, pageCount - 1);

            // Ranking and catalogue hide the Ez pages; paging must restore them even when there are more than two pages.
            ezPagesVisible.Value = true;

            if (ActiveExtendedView.Value != null)
                base.SetExtendedView(null);

            selectedEzPage.Value = clamped;
            activeEzView.Value = clamped == 1 ? ExtendedResultsView.MoreStatistics : null;
        }

        [BackgroundDependencyLoader]
        private void load(Ez2ConfigManager ezConfig, BeatmapManager beatmapManager, ScoreManager? scoreManager, IEzReplaySession? replaySession)
        {
            environmentControls = new ResultsEnvironmentControls(ezConfig, (scoreInfo as ScoreInfo)?.Ruleset ?? scoreInfo.Ruleset as RulesetInfo);
            environmentAnalysis.Attach(ezConfig, beatmapManager, scoreManager, replaySession, Scheduler);

            if (scoreInfo is ScoreInfo score)
                environmentAnalysis.SetScore(score);

            environmentAnalysis.ObserveBackfill(ScoreDataCache.BackfillVersion);

            AddInternal(backgroundDim = new Box
            {
                Name = "EzResultsV2BackgroundDim",
                Colour = Color4.Black,
                Alpha = BACKGROUND_DIM_ALPHA,
                Depth = float.MaxValue,
            });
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

        public override ScreenFooterContent CreateFooterContent()
            => ScreenFooterContent.Argon(leftButtons: createFooterButtons);

        public override bool OnBackButton()
        {
            if (activeEzView.Value != null)
            {
                ((IResultsScreenV2)this).SetExtendedView(null);
                return true;
            }

            return base.OnBackButton();
        }

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);
            dimBackground();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);
            dimBackground();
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
            }

            ensureFooter(null);
        }

        protected override void Update()
        {
            base.Update();

            if (upstreamResultsContainer != null)
                upstreamResultsContainer.Alpha = 0;

            backgroundDim.Width = DrawWidth;
            backgroundDim.Height = DrawHeight + footerCoverHeight();
        }

        private float footerCoverHeight()
        {
            float screenSpaceHeight = ScreenSpaceDrawQuad.Height;

            if (screenSpaceHeight <= 0 || DrawHeight <= 0)
                return ScreenFooter.HEIGHT;

            // Footer sits outside the scaled screen stack, so convert its window height into local units.
            return ScreenFooter.HEIGHT * DrawHeight / screenSpaceHeight;
        }

        private void dimBackground()
        {
            ApplyToBackground(b =>
            {
                b.BlurAmount.Value = 10;
                b.FadeColour(Colour4.White.Opacity(1f - BACKGROUND_DIM_ALPHA), 250);
            });
        }

        private IEnumerable<ScreenFooterButton> createFooterButtons()
        {
            var buttons = new List<ScreenFooterButton>();
            var score = scoreInfo as ScoreInfo;

            if (AllowWatchingReplay && score != null)
            {
                buttons.Add(new ReplayDownloadButton(score)
                {
                    Score = { Value = score },
                });
            }

            if (player != null && CanRetry)
                buttons.Add(new RetryButton());

            EzQuickRotationResults.TryAddContinueButton(buttons, this);

            if (score?.BeatmapInfo != null)
                buttons.Add(new CollectionButton(score.BeatmapInfo));

            if (score?.BeatmapInfo != null)
                buttons.Add(new ExportButton(score.BeatmapInfo, score.Mods, score));

            if (score?.BeatmapInfo?.BeatmapSet != null && score.BeatmapInfo.BeatmapSet.OnlineID > 0)
                buttons.Add(new FavouriteButton(score.BeatmapInfo.BeatmapSet));

            if (environmentControls != null)
                buttons.AddRange(environmentControls.CreateFooterButtons());

            return buttons;
        }

        private void ensureFooter(Drawable? _)
        {
            if (upstreamResultsContainer != null)
            {
                foreach (var footer in upstreamResultsContainer.ChildrenOfType<ArgonResultsFooter>().ToArray())
                    upstreamResultsContainer.Remove(footer, true);
            }

            if (this.ChildrenOfType<ArgonResultsFooter>().Any(footer => footer.Parent == this))
                return;

            AddInternal(new ArgonResultsFooter());
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                if (upstreamResultsContainer != null)
                    upstreamResultsContainer.OnComponentsLoaded -= ensureFooter;

                environmentAnalysis.Dispose();
            }

            base.Dispose(isDisposing);
        }
    }
}
