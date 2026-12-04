// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Screens;
using osu.Game.EzOsuGame.Startup;
using osu.Game.Screens.Menu;

namespace osu.Game.Screens.Select
{
    public abstract partial class SongSelect
    {
        private bool ezDeferInitialCarouselFilter;

        protected virtual bool LoadModSelectOverlayAsync => false;

        internal double? EzInitialCarouselFilterDelayAppliedMs { get; private set; }
        internal int? EzInitialCarouselFilterDebounceDelayAppliedMs { get; private set; }

        partial void onEzSongSelectEntering(ScreenTransitionEvent e)
        {
            if (e.Last is MainMenu)
            {
                ezDeferInitialCarouselFilter = filterDebounce == null && CarouselForTest.FilterCount == 0;
                EzSongSelectEnterTrace.RecordSongSelectEntering();

                if (EzStartupTuning.DeferSongSelectFooterInitialisation)
                {
                    Scheduler.AddDelayed(() =>
                    {
                        if (!IsDisposed && this.IsCurrentScreen())
                            createFooterButtons(loadAsynchronously: true);
                    }, 100);
                }
            }
            else
                createFooterButtons();
        }

        private partial double? onEzGetFilterScheduleDelay(bool isFirstFilter)
        {
            if (ezDeferInitialCarouselFilter && isFirstFilter)
            {
                ezDeferInitialCarouselFilter = false;
                EzInitialCarouselFilterDelayAppliedMs = EzStartupTuning.SongSelectEnterFilterDelayMs;
                EzInitialCarouselFilterDebounceDelayAppliedMs = EzStartupTuning.SongSelectEnterFilterDebounceDelayMs;
                CarouselForTest.InitialFilterDebounceDelayOverride = EzInitialCarouselFilterDebounceDelayAppliedMs;
                return EzInitialCarouselFilterDelayAppliedMs;
            }

            return null;
        }

        partial void onEzCarouselItemsPresented() => EzSongSelectEnterTrace.RecordCarouselReady();

        partial void onEzGameplayStart() => EzSongSelectEnterTrace.RecordGameplayStart();
    }
}
