// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.Graphics.Carousel;
using osu.Game.Overlays;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.Screens.Select
{
    public abstract partial class SongSelect : ISongSelectThemeHost
    {
        private readonly EzSongSelectLocalScoreCache localScoreCache = new EzSongSelectLocalScoreCache();
        private int themeTakeoverCount;
        private bool hasSavedFooterContent;
        private ScreenFooterContent savedFooterContent = ScreenFooterContent.None;
        private Func<BeatmapInfo, ISongSelectPlayerLoaderTransition?>? playerLoaderTransitionProvider;
        private bool isThemeScreenActive;
        private BackgroundScreen? themeSuppressedBackground;
        private float savedThemeBackgroundAlpha = 1f;

        public override float BackgroundParallaxAmount => IsThemeTakeoverActive ? 0f : base.BackgroundParallaxAmount;

        public bool IsThemeTakeoverActive => themeTakeoverCount > 0;

        public bool IsScreenActive => isThemeScreenActive;

        public event Action<bool>? ScreenActiveChanged;

        public event Action? ItemsChanged;

        public event Action? LocalScoresInvalidated;

        private void setThemeScreenActive(bool active)
        {
            if (isThemeScreenActive == active)
                return;

            isThemeScreenActive = active;
            syncThemeBackgroundSuppression();
            ScreenActiveChanged?.Invoke(active);
        }

        private void invalidateThemeScores()
        {
            localScoreCache.Invalidate();
            LocalScoresInvalidated?.Invoke();
        }

        private void notifyThemeItemsChanged() => ItemsChanged?.Invoke();

        public IDisposable BeginThemeTakeover()
        {
            themeTakeoverCount++;
            applyThemeTakeoverState();
            return new ThemeTakeoverLease(this);
        }

        private void releaseThemeTakeover()
        {
            if (themeTakeoverCount <= 0)
                return;

            themeTakeoverCount--;
            applyThemeTakeoverState();
        }

        private void applyThemeTakeoverState()
        {
            bool active = IsThemeTakeoverActive;

            if (mainContent != null)
            {
                mainContent.ThemeTakeoverActive = active;
                mainContent.AlwaysPresent = active;
                mainContent.Alpha = active ? 0f : 1f;
            }

            if (wedgesContainer != null)
                wedgesContainer.Alpha = active ? 0f : 1f;

            if (ezDanBackgroundOverlay != null)
                ezDanBackgroundOverlay.Alpha = active ? 0f : 1f;

            FilterControl?.SetThemeTakeoverVisualHidden(active);

            if (carousel != null)
                carousel.SuppressPanelMaterialisation = active;

            syncThemeBackgroundSuppression();

            if (active)
            {
                if (!hasSavedFooterContent)
                {
                    savedFooterContent = FooterContent.Value;
                    hasSavedFooterContent = true;
                }

                if (!FooterContent.Disabled)
                    FooterContent.Value = ScreenFooterContent.None;

                if (ShowOsuLogo)
                    logo?.FadeTo(0f, 120, Easing.OutQuint);
            }
            else
            {
                restoreFooterContentIfSaved();

                if (ShowOsuLogo && this.IsCurrentScreen() && modSelectOverlay?.State.Value != Visibility.Visible)
                    logo?.FadeIn(200, Easing.OutQuint);

                if (isThemeScreenActive && this.IsCurrentScreen())
                    updateBackgroundDim();
            }

            updateThemeLayoutSuppression();
        }

        private void syncThemeBackgroundSuppression()
        {
            bool shouldSuppress = IsThemeTakeoverActive
                                  && isThemeScreenActive
                                  && !EzSkinEditorActiveState.Active
                                  && CurrentBackgroundScreen != null;

            if (!shouldSuppress)
            {
                restoreThemeSuppressedBackground();
                return;
            }

            var background = CurrentBackgroundScreen!;
            if (ReferenceEquals(themeSuppressedBackground, background))
                return;

            restoreThemeSuppressedBackground();
            themeSuppressedBackground = background;
            savedThemeBackgroundAlpha = background.Alpha;
            background.Alpha = 0f;
        }

        private void restoreThemeSuppressedBackground()
        {
            if (themeSuppressedBackground == null)
                return;

            if (!EzSkinEditorActiveState.Active)
                themeSuppressedBackground.Alpha = savedThemeBackgroundAlpha;

            themeSuppressedBackground = null;
        }

        private void restoreFooterContentIfSaved()
        {
            if (!hasSavedFooterContent)
                return;

            hasSavedFooterContent = false;
            if (!FooterContent.Disabled)
                FooterContent.Value = savedFooterContent;
        }

        private void updateThemeLayoutSuppression()
        {
            if (ezLayoutLayer != null)
                ezLayoutLayer.SongSelectLayoutSuppressed = IsThemeTakeoverActive || (ezBeatmapPreviewOverlay?.FullMapFocusState.Value ?? false);
        }

        public IReadOnlyList<CarouselItem> GetCarouselItems() =>
            carousel?.GetCarouselItems() as IReadOnlyList<CarouselItem>
            ?? carousel?.GetCarouselItems()?.ToArray()
            ?? Array.Empty<CarouselItem>();

        public int MatchedBeatmapsCount => carousel?.MatchedBeatmapsCount ?? 0;

        public GroupedBeatmap? CurrentGroupedBeatmap => carousel?.CurrentGroupedBeatmap;

        public FilterCriteria? CurrentCriteria => carousel?.Criteria;

        public void SelectBeatmap(GroupedBeatmap groupedBeatmap) => queueBeatmapSelection(groupedBeatmap);

        public void SelectBeatmapInfo(BeatmapInfo beatmap, GroupDefinition? group = null) =>
            queueBeatmapSelection(new GroupedBeatmap(group ?? carousel?.CurrentGroupedBeatmap?.Group, beatmap));

        public void ActivateItem(CarouselItem item)
        {
            if (carousel == null)
                return;

            carousel.Activate(item);
            notifyThemeItemsChanged();
        }

        public void StartBeatmap(BeatmapInfo beatmap) => SelectAndRun(beatmap, OnStart);

        public bool NextRandom()
        {
            bool selected = carousel?.NextRandom() ?? false;
            if (selected)
                notifyThemeItemsChanged();

            return selected;
        }

        public bool PreviousRandom()
        {
            bool selected = carousel?.PreviousRandom() ?? false;
            if (selected)
                notifyThemeItemsChanged();

            return selected;
        }

        public string SearchText
        {
            get => FilterControl?.CurrentSearchText ?? string.Empty;
            set => FilterControl?.Search(value ?? string.Empty);
        }

        public SortMode SortMode
        {
            get => FilterControl?.CurrentSortMode ?? SortMode.Title;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentSortMode = value;
            }
        }

        public SortDirection SortDirection
        {
            get => FilterControl?.CurrentSortDirection ?? SortDirection.Ascending;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentSortDirection = value;
            }
        }

        public GroupMode GroupMode
        {
            get => FilterControl?.CurrentGroupMode ?? GroupMode.None;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentGroupMode = value;
            }
        }

        public string CollectionFilter
        {
            get => FilterControl?.CurrentCollectionFilter ?? string.Empty;
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentCollectionFilter = value ?? string.Empty;
            }
        }

        public IReadOnlyList<int> KeyModeFilter
        {
            get => FilterControl?.CurrentKeyModeFilter ?? Array.Empty<int>();
            set
            {
                if (FilterControl != null)
                    FilterControl.CurrentKeyModeFilter = value ?? Array.Empty<int>();
            }
        }

        public IReadOnlyList<string> GetCollectionNames() =>
            FilterControl?.GetCollectionNames() ?? Array.Empty<string>();

        public void OpenModSelect() => modSelectOverlay?.Show();

        public void OpenManageCollections() => ManageCollections();

        public void ToggleBeatmapPreview()
        {
            ezBeatmapPreviewOverlay?.Toggle();
            updateBeatmapPreviewSelection();
        }

        public void EditBeatmap(BeatmapInfo beatmap)
        {
            if (this is SoloSongSelect solo)
                solo.Edit(beatmap);
        }

        public void DeleteBeatmapSet(BeatmapSetInfo beatmapSet) => Delete(beatmapSet);

        public void PresentScore(ScoreInfo score, ScorePresentType presentType = ScorePresentType.Results) =>
            ((ISongSelect)this).PresentScore(score, presentType);

        public void ExitScreen()
        {
            if (this.IsCurrentScreen())
                this.Exit();
        }

        public EzSongSelectLocalScoreSummary? GetLocalBestScore(Guid beatmapId) =>
            localScoreCache.GetBestScore(realm, Ruleset.Value.ShortName, api.LocalUser.Value.Id, beatmapId);

        public EzSongSelectPlayerSummary GetPlayerSummary() =>
            localScoreCache.GetPlayerSummary(realm, Ruleset.Value.ShortName, api.LocalUser.Value.Id);

        public void InvalidateLocalScoreCache() => invalidateThemeScores();

        public void SetPlayerLoaderTransitionProvider(Func<BeatmapInfo, ISongSelectPlayerLoaderTransition?>? provider) =>
            playerLoaderTransitionProvider = provider;

        protected ISongSelectPlayerLoaderTransition? CreatePlayerLoaderTransition(BeatmapInfo beatmap)
        {
            if (!IsThemeTakeoverActive || playerLoaderTransitionProvider == null)
                return null;

            try
            {
                return playerLoaderTransitionProvider(beatmap);
            }
            catch (Exception ex)
            {
                Logger.Log($"[SongSelect] Failed to create player loader transition overlay: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
                return null;
            }
        }

        private void disposeThemeHost()
        {
            setThemeScreenActive(false);
            restoreThemeSuppressedBackground();
            restoreFooterContentIfSaved();
            playerLoaderTransitionProvider = null;
            themeTakeoverCount = 0;
            updateThemeLayoutSuppression();
        }

        private sealed class ThemeTakeoverLease : IDisposable
        {
            private SongSelect? host;

            public ThemeTakeoverLease(SongSelect host) => this.host = host;

            public void Dispose() => Interlocked.Exchange(ref host, null)?.releaseThemeTakeover();
        }

        private sealed partial class ThemeTakeoverAwareContainer : Container
        {
            private bool themeTakeoverActive;

            public bool ThemeTakeoverActive
            {
                get => themeTakeoverActive;
                set
                {
                    if (themeTakeoverActive == value)
                        return;

                    themeTakeoverActive = value;
                    Invalidate(Invalidation.DrawNode);
                }
            }

            public override bool PropagatePositionalInputSubTree => !themeTakeoverActive && base.PropagatePositionalInputSubTree;

            public override bool PropagateNonPositionalInputSubTree => !themeTakeoverActive && base.PropagateNonPositionalInputSubTree;

            public override bool ReceivePositionalInputAt(osuTK.Vector2 screenSpacePos) =>
                !themeTakeoverActive && base.ReceivePositionalInputAt(screenSpacePos);

            protected override DrawNode CreateDrawNode() => new ThemeTakeoverAwareDrawNode(this);

            private sealed class ThemeTakeoverAwareDrawNode : CompositeDrawableDrawNode
            {
                private new ThemeTakeoverAwareContainer Source => (ThemeTakeoverAwareContainer)base.Source;
                private bool themeTakeoverActive;

                public ThemeTakeoverAwareDrawNode(ThemeTakeoverAwareContainer source)
                    : base(source)
                {
                }

                public override bool AddChildDrawNodes => !themeTakeoverActive;

                public override void ApplyState()
                {
                    base.ApplyState();
                    themeTakeoverActive = Source.themeTakeoverActive;

                    if (themeTakeoverActive)
                        Children?.Clear();
                }

                protected override void Draw(IRenderer renderer)
                {
                    if (themeTakeoverActive)
                        return;

                    base.Draw(renderer);
                }
            }
        }
    }
}
