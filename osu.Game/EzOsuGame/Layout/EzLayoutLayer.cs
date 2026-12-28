// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.HUD.MusicPlayer;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Screens.Ranking;
using osu.Game.EzOsuGame.Screens.Visualizer;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Select;
using osuTK;

namespace osu.Game.EzOsuGame.Layout
{
    /// <summary>
    /// Game-level host for Ez layout containers. Shown on song select and player; not mixed into skins.
    /// </summary>
    public partial class EzLayoutLayer : CompositeDrawable
    {
        [Resolved]
        private EzConfigLayoutStore layoutStore { get; set; } = null!;

        public EzConfigLayoutStore Store => layoutStore;

        public EzConfigLayoutStore ClientStore { get; private set; } = null!;

        public bool HasUnflushedLayoutChanges =>
            HasUnflushedThemeLayoutChanges || HasUnflushedClientLayoutChanges;

        public bool HasUnflushedThemeLayoutChanges => layoutStore.HasUnflushedChanges();

        public bool HasUnflushedClientLayoutChanges => IsLoaded && ClientStore.HasUnflushedChanges();

        public EzLayoutWriteKind FlushPendingLayouts()
        {
            var kind = EzLayoutWriteKind.None;

            if (layoutStore.FlushPending())
                kind |= EzLayoutWriteKind.Theme;

            if (IsLoaded && ClientStore.FlushPending())
                kind |= EzLayoutWriteKind.Client;

            return kind;
        }

        public void DiscardPendingLayouts()
        {
            layoutStore.DiscardPending();

            if (IsLoaded)
                ClientStore.DiscardPending();
        }

        public EzLayoutContainer? SongSelectContainer { get; private set; }

        public EzLayoutContainer? ResultsContainer { get; private set; }

        private EzResultsV2ScrollContainer? resultsScrollContainer;
        private EzSoloResultsScreenV2? resultsScreen;

        public EzResultsV2Page? ActiveResultsPage
        {
            get
            {
                if (ResultsContainer?.ResultsPageType != EzResultsPageType.EzV2)
                    return null;

                EzResultsV2Page[] pages = ResultsContainer.Components.OfType<EzResultsV2Page>().ToArray();
                int selectedPage = resultsScreen?.SelectedEzPage.Value ?? 0;
                return pages.ElementAtOrDefault(selectedPage);
            }
        }

        public EzLayoutContainer? MusicPlayerContainer { get; private set; }

        /// <summary>
        /// Fired after song-select / gameplay containers are shown, hidden, or recreated.
        /// </summary>
        public event Action? LayoutTargetsChanged;

        private EzLayoutContainer? gameplayContainer;
        private EzLayoutContainer? rulesetGameplayContainer;
        private EzLayoutContainer? rulesetPlayfieldContainer;
        private Player? pendingPlayer;
        private Drawable? pendingDonor;

        private bool onSongSelect;
        private bool onResults;
        private bool onMusicPlayer;
        private bool songSelectLayoutSuppressed;
        private bool editorHidden;

        /// <summary>
        /// When set, hides the song-select layout container even while song select is the current screen.
        /// Used while the beatmap preview overlay covers the screen in fullscreen focus.
        /// </summary>
        public bool SongSelectLayoutSuppressed
        {
            get => songSelectLayoutSuppressed;
            set
            {
                if (songSelectLayoutSuppressed == value)
                    return;

                songSelectLayoutSuppressed = value;
                updateSongSelectContainerVisibility();
            }
        }

        [Resolved]
        private OsuGame game { get; set; } = null!;

        /// <summary>
        /// When set, hides every layout container regardless of the current screen. Owned by the Ez
        /// skin editor's HUD layer toggle, which temporarily hides the whole HUD layer while editing.
        /// </summary>
        public bool EditorHidden
        {
            get => editorHidden;
            set
            {
                if (editorHidden == value)
                    return;

                editorHidden = value;
                updateSongSelectContainerVisibility();
                updateResultsContainerVisibility();
                updateMusicPlayerContainerVisibility();
                updateGameplayContainerVisibility();
            }
        }

        public EzLayoutLayer()
        {
            RelativeSizeAxes = Axes.Both;
            Depth = -0.5f;
        }

        [BackgroundDependencyLoader]
        private void load(Storage storage)
        {
            ClientStore = EzConfigLayoutStore.CreateClientRoot(storage);
            InternalChild = SongSelectContainer = new EzLayoutContainer(Store, EzLayoutFiles.SONG_SELECT, null);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            layoutStore.SetChanged += reloadThemeLayouts;
            game.ScreenStack.ScreenPushed += onScreenChanged;
            game.ScreenStack.ScreenExited += onScreenChanged;
            applyScreen(game.ScreenStack.CurrentScreen);
        }

        private void reloadThemeLayouts()
        {
            // 只换主题 Store 上的容器。客户端容器持有另一份 Store，换主题不能拆掉再用主题 Store 重建。
            if (SongSelectContainer?.Uses(layoutStore) == true)
            {
                RemoveInternal(SongSelectContainer, true);
                SongSelectContainer = new EzLayoutContainer(layoutStore, EzLayoutFiles.SONG_SELECT, null);
                AddInternal(SongSelectContainer);
                updateSongSelectContainerVisibility();
            }

            if (isEzResultsScreen(game.ScreenStack.CurrentScreen) && game.ScreenStack.CurrentScreen is CompositeDrawable results && results.IsLoaded)
                recreateResultsContainer(results);
            else
                expireResultsContainer();

            if (game.ScreenStack.CurrentScreen is Player player && canAttachGameplayLayout(player))
                recreateGameplayContainers(player);
            else if (gameplayContainer != null || rulesetGameplayContainer != null)
                expireGameplayContainers();

            notifyTargetsChanged();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            unbindPendingPlayer();

            // 订阅发生在 LoadComplete。
            if (!IsLoaded)
                return;

            layoutStore.SetChanged -= reloadThemeLayouts;
            game.ScreenStack.ScreenPushed -= onScreenChanged;
            game.ScreenStack.ScreenExited -= onScreenChanged;
        }

        public IEnumerable<EzLayoutContainer> LayoutContainers => this.ChildrenOfType<EzLayoutContainer>();

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) =>
            InternalChildren.Any(c => c.IsPresent && c.ReceivePositionalInputAt(screenSpacePos));

        private void onScreenChanged(IScreen last, IScreen next) => Schedule(() => applyScreen(next));

        private void applyScreen(IScreen? screen)
        {
            unbindPendingPlayer();

            onSongSelect = screen is SongSelect && IEzCustomSongSelectHudScreen.From(screen) == null;
            onResults = isEzResultsScreen(screen);
            onMusicPlayer = screen is EzVisualizerScreen;
            bool onPlayer = screen is Player;

            updateSongSelectContainerVisibility();
            attachOrExpireScene(onResults, screen as CompositeDrawable, recreateResultsContainer, expireResultsContainer);
            attachOrExpireScene(onMusicPlayer, screen as CompositeDrawable, recreateMusicPlayerContainer, expireMusicPlayerContainer);

            if (onPlayer && screen is Player player)
            {
                if (canAttachGameplayLayout(player))
                    recreateGameplayContainers(player);
                else if (!player.IsLoaded)
                {
                    pendingPlayer = player;
                    pendingPlayer.OnLoadComplete += onPendingPlayerLoaded;
                }
                else
                    expireGameplayContainers();

                notifyTargetsChanged();
            }
            else if (gameplayContainer != null || rulesetGameplayContainer != null)
            {
                expireGameplayContainers();
                notifyTargetsChanged();
            }
            else
            {
                notifyTargetsChanged();
            }
        }

        private void onPendingPlayerLoaded(Drawable loaded)
        {
            unbindPendingPlayer();

            Schedule(() =>
            {
                if (game.ScreenStack.CurrentScreen == loaded && loaded is Player player && canAttachGameplayLayout(player))
                    recreateGameplayContainers(player);
            });
        }

        private void unbindPendingPlayer()
        {
            if (pendingPlayer != null)
            {
                pendingPlayer.OnLoadComplete -= onPendingPlayerLoaded;
                pendingPlayer = null;
            }

            if (pendingDonor != null)
            {
                pendingDonor.OnLoadComplete -= onPendingDonorLoaded;
                pendingDonor = null;
            }
        }

        private void attachOrExpireScene(bool visible, CompositeDrawable? screen, Action<CompositeDrawable> recreate, Action expire)
        {
            if (!visible || screen == null)
            {
                expire();
                return;
            }

            if (screen.IsLoaded && screen.Dependencies != null)
                recreate(screen);
            else
            {
                pendingDonor = screen;
                pendingDonor.OnLoadComplete += onPendingDonorLoaded;
            }
        }

        private void onPendingDonorLoaded(Drawable loaded)
        {
            if (pendingDonor != null)
            {
                pendingDonor.OnLoadComplete -= onPendingDonorLoaded;
                pendingDonor = null;
            }

            Schedule(() =>
            {
                if (!ReferenceEquals(game.ScreenStack.CurrentScreen, loaded) || loaded is not CompositeDrawable screen)
                    return;

                if (onResults)
                    recreateResultsContainer(screen);
                else if (onMusicPlayer)
                    recreateMusicPlayerContainer(screen);

                notifyTargetsChanged();
            });
        }

        private void recreateResultsContainer(CompositeDrawable screen)
        {
            expireResultsContainer();
            ResultsContainer = new EzLayoutContainer(Store, EzLayoutFiles.RESULTS, null);
            ResultsContainer.SetDependencyDonor(screen);
            ResultsContainer.OnComponentsLoaded += onResultsComponentsLoaded;

            if (screen is EzSoloResultsScreenV2 ezResults && ResultsContainer.ResultsPageType == EzResultsPageType.EzV2)
            {
                resultsScreen = ezResults;
                resultsScreen.SelectedEzPage.BindValueChanged(onResultsPageChanged);
                resultsScrollContainer = new EzResultsV2ScrollContainer(ResultsContainer, ezResults.SelectedEzPage, ezResults.EzPagesVisible, ResultsContainer.ResultsPageDirection);
                AddInternal(resultsScrollContainer);

                // 上游结算自带的右侧滚动条会透过 EzV2 页面显示，但它滚动的是已隐藏的上游内容，不起作用，直接隐藏。
                foreach (var upstreamScroll in ezResults.ChildrenOfType<UserTrackingScrollContainer>())
                    upstreamScroll.ScrollbarVisible = false;
            }
            else
                AddInternal(ResultsContainer);

            updateResultsContainerVisibility();
        }

        private void recreateMusicPlayerContainer(CompositeDrawable screen)
        {
            expireMusicPlayerContainer();
            MusicPlayerContainer = new EzLayoutContainer(ClientStore, EzLayoutFiles.MUSIC_PLAYER, null);
            MusicPlayerContainer.SetDependencyDonor(screen);
            MusicPlayerContainer.OnComponentsLoaded += d =>
            {
                if (d is EzLayoutContainer loaded && loaded.IsLoaded)
                    EzMusicPlayerHudDefaults.ApplyIfEmpty(loaded);
            };
            AddInternal(MusicPlayerContainer);
            updateMusicPlayerContainerVisibility();
        }

        private void expireResultsContainer()
        {
            if (resultsScreen != null)
            {
                resultsScreen.SelectedEzPage.ValueChanged -= onResultsPageChanged;
                resultsScreen = null;
            }

            if (ResultsContainer != null)
                ResultsContainer.OnComponentsLoaded -= onResultsComponentsLoaded;

            if (resultsScrollContainer != null)
            {
                resultsScrollContainer.Expire();
                resultsScrollContainer = null;
            }
            else
                ResultsContainer?.Expire();

            ResultsContainer = null;
        }

        private void onResultsComponentsLoaded(Drawable _) => notifyTargetsChanged();

        private void onResultsPageChanged(ValueChangedEvent<int> _) => notifyTargetsChanged();

        private void expireMusicPlayerContainer()
        {
            MusicPlayerContainer?.Expire();
            MusicPlayerContainer = null;
        }

        private void recreateGameplayContainers(Player player)
        {
            expireGameplayContainers();

            gameplayContainer = addGameplayContainer(player, EzLayoutFiles.MAIN_HUD, null);

            var ruleset = player.Ruleset.Value;

            if (ruleset != null)
            {
                rulesetGameplayContainer = addGameplayContainer(player, EzLayoutFiles.MAIN_HUD, ruleset);
                rulesetPlayfieldContainer = addGameplayContainer(player, EzLayoutFiles.PLAYFIELD, ruleset);
            }

            updateGameplayContainerVisibility();
            notifyTargetsChanged();
        }

        private static bool canAttachGameplayLayout(Player player) =>
            player.IsLoaded && player.Dependencies != null;

        private EzLayoutContainer addGameplayContainer(Player player, string layoutFile, RulesetInfo? ruleset)
        {
            var container = new EzLayoutContainer(Store, layoutFile, ruleset);

            if (canAttachGameplayLayout(player))
            {
                var donor = player.Dependencies!.Get(typeof(HUDOverlay)) as CompositeDrawable ?? player;
                container.SetDependencyDonor(donor);
            }

            AddInternal(container);
            return container;
        }

        private void expireGameplayContainers()
        {
            gameplayContainer?.Expire();
            gameplayContainer = null;
            rulesetGameplayContainer?.Expire();
            rulesetGameplayContainer = null;
            rulesetPlayfieldContainer?.Expire();
            rulesetPlayfieldContainer = null;
        }

        private void updateSongSelectContainerVisibility()
        {
            SongSelectContainer?.Alpha = onSongSelect && !songSelectLayoutSuppressed && !editorHidden ? 1 : 0;
        }

        private void updateResultsContainerVisibility()
        {
            float alpha = onResults && !editorHidden ? 1 : 0;

            if (resultsScrollContainer != null)
                resultsScrollContainer.Alpha = alpha;
            else
                ResultsContainer?.Alpha = alpha;
        }

        private void updateMusicPlayerContainerVisibility()
        {
            MusicPlayerContainer?.Alpha = onMusicPlayer && !editorHidden ? 1 : 0;
        }

        private void updateGameplayContainerVisibility()
        {
            float alpha = editorHidden ? 0 : 1;

            gameplayContainer?.Alpha = alpha;
            rulesetGameplayContainer?.Alpha = alpha;
            rulesetPlayfieldContainer?.Alpha = alpha;
        }

        private void notifyTargetsChanged() => LayoutTargetsChanged?.Invoke();

        private static bool isEzResultsScreen(IScreen? screen) => screen is ResultsScreen or EzSoloResultsScreenV2;
    }
}
