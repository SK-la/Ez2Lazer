// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Threading;
using osu.Game.EzOsuGame.Startup;
using osu.Game.Screens.Select;

namespace osu.Game.Screens.Menu
{
    public partial class MainMenu : IEzStartupSongSelectPreloadHost
    {
        private SoloSongSelect? preloadedSongSelect;
        internal bool SongSelectPreloadScheduled { get; private set; }
        private bool songSelectConsumed = true;
        private bool settingsPreloadPauseHeldForSongSelect;
        private double? mainMenuEnteredAt;
        private ScheduledDelegate? songSelectUiSettleDelegate;

        [Resolved(CanBeNull = true)]
        private ISongSelectScreenFactory? songSelectScreenFactory { get; set; }

        internal SoloSongSelect? ReadyPreloadedSongSelect
            => preloadedSongSelect != null && !songSelectConsumed && isSongSelectPreloadReady(preloadedSongSelect)
                ? preloadedSongSelect
                : null;

        public void ScheduleSongSelectPreload()
        {
            if (SongSelectPreloadScheduled || songSelectScreenFactory == null)
                return;

            songSelectUiSettleDelegate?.Cancel();
            songSelectUiSettleDelegate = null;

            SongSelectPreloadScheduled = true;
            songSelectConsumed = false;

            preloadedSongSelect?.Expire();
            preloadedSongSelect = null;

            pauseSettingsPreloadForSongSelect();

            var screen = songSelectScreenFactory.Create();
            if (EzStartupTuning.DeferSongSelectCarouselInitialisation)
                screen.RequestCarouselInitialisationDeferral();

            EzStartupTrace.Log("SongSelect.preload begin");
            LoadComponentAsync(screen, loaded => loaded.PreloadDeferredCarousel(Scheduler, successfullyLoaded =>
            {
                SongSelectPreloadScheduled = false;

                if (!successfullyLoaded || IsDisposed)
                {
                    resumeSettingsPreloadForSongSelect();
                    loaded.Expire();
                    return;
                }

                preloadedSongSelect = loaded;
                EzStartupTrace.Log("SongSelect.preload ready");
            }));
        }

        private void pauseSettingsPreloadForSongSelect()
        {
            if (!EzStartupTuning.PauseSettingsPreloadDuringSongSelectWork
                || settingsPreloadPauseHeldForSongSelect
                || startupContentPreloader == null)
                return;

            startupContentPreloader.PauseSettingsPreload();
            settingsPreloadPauseHeldForSongSelect = true;
        }

        private void resumeSettingsPreloadForSongSelect()
        {
            if (!settingsPreloadPauseHeldForSongSelect)
                return;

            settingsPreloadPauseHeldForSongSelect = false;
            startupContentPreloader?.ResumeSettingsPreload();
        }

        public void ScheduleSongSelectPreloadAfterUiSettle()
        {
            if (SongSelectPreloadScheduled || songSelectScreenFactory == null)
                return;

            songSelectUiSettleDelegate?.Cancel();

            if (!mainMenuEnteredAt.HasValue)
            {
                ScheduleSongSelectPreload();
                return;
            }

            double elapsed = Clock.CurrentTime - mainMenuEnteredAt.Value;
            double delay = Math.Max(0, EzStartupTuning.MainMenuUiSettleBeforeHeavyWorkMs - elapsed);

            if (delay <= 0)
            {
                ScheduleSongSelectPreload();
                return;
            }

            songSelectUiSettleDelegate = Scheduler.AddDelayed(ScheduleSongSelectPreload, delay);
        }

        internal void NotifyMainMenuEnteredForStartup()
        {
            mainMenuEnteredAt = Clock.CurrentTime;
        }

        public bool TryConsumePreloadedSongSelect(out SoloSongSelect? screen)
        {
            if (preloadedSongSelect != null && !songSelectConsumed && isSongSelectPreloadReady(preloadedSongSelect))
            {
                screen = preloadedSongSelect;
                songSelectConsumed = true;
                preloadedSongSelect = null;
                return true;
            }

            screen = null;
            return false;
        }

        public void LogSongSelectPreloadStatus(string context)
        {
        }

        private static bool isSongSelectPreloadReady(SoloSongSelect screen)
            => screen.LoadState >= LoadState.Ready;
    }
}
