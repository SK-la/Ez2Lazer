// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Startup
{
    /// <summary>
    /// Developer knobs for startup pipeline A/B testing. Not persisted to config.
    /// </summary>
    public static class EzStartupTuning
    {
        /// <summary>
        /// Song-select preload scheduling strategy. Default: <see cref="EzStartupPreloadTiming.PipelineDefault"/>.
        /// </summary>
        public static EzStartupPreloadTiming PreloadTiming { get; set; } = EzStartupPreloadTiming.PipelineDefault;

        /// <summary>
        /// BDSP <c>StartupBackfillDelay</c> in seconds. Default 0 — run Realm backfill during intro so carousel Replace storms finish before song select.
        /// Increase for A/B testing (e.g. 2 vs 5) if bulk backfill should defer past early main menu.
        /// </summary>
        public static int BdspStartupBackfillDelaySeconds { get; set; } = 0;

        /// <summary>
        /// If BDSP startup processing has not finished by this many ms after main menu entry, song select preload starts anyway.
        /// </summary>
        public static double SongSelectPreloadFallbackDelayMs { get; set; } = 30_000;

        /// <summary>
        /// After MainMenu becomes visible, defer resuming song-select preload until UI settle (logo/button fade) completes.
        /// </summary>
        public static double MainMenuUiSettleBeforeHeavyWorkMs { get; set; } = 600;

        /// <summary>
        /// Delay before the first carousel filter after entering song select. Default 0 starts it immediately.
        /// </summary>
        public static double SongSelectEnterFilterDelayMs { get; set; } = 0;

        /// <summary>
        /// Debounce for the first carousel filter after entering song select from main menu. Regular filters keep their usual debounce.
        /// </summary>
        public static int SongSelectEnterFilterDebounceDelayMs { get; set; } = 0;

        /// <summary>
        /// Defer the Song Select mod overlay's local mod-state construction until the overlay is first shown.
        /// </summary>
        public static bool DeferSongSelectModOverlayInitialisation { get; set; } = true;

        /// <summary>
        /// Defer Song Select footer button creation until shortly after entering from the Main Menu.
        /// </summary>
        public static bool DeferSongSelectFooterInitialisation { get; set; } = true;

        /// <summary>
        /// Defer creation of the Song Select details content until after the first screen update.
        /// </summary>
        public static bool DeferSongSelectDetailsInitialisation { get; set; } = true;

        /// <summary>
        /// Defer loading the Song Select details header until after the initial interaction window.
        /// </summary>
        public static bool DeferSongSelectDetailsAreaInitialisation { get; set; } = true;

        /// <summary>
        /// Defer non-search filter setup until after the Song Select screen's first update.
        /// </summary>
        public static bool DeferSongSelectSecondaryFilterInitialisation { get; set; } = true;

        /// <summary>
        /// Defer loading the Song Select carousel subtree briefly so the search control can become interactive first.
        /// </summary>
        public static bool DeferSongSelectCarouselInitialisation { get; set; } = true;

        /// <summary>
        /// Delay before the deferred Song Select carousel subtree is made present.
        /// </summary>
        public static double SongSelectCarouselInitialisationDelayMs { get; set; } = 100;

        /// <summary>
        /// Number of Song Select panels to materialise per update during the initial filter.
        /// </summary>
        public static int SongSelectInitialPanelCreationBudgetPerUpdate { get; set; } = 2;

        /// <summary>
        /// Pre-warmed standalone beatmap panels per carousel when sets are not grouped.
        /// Covers roughly one viewport plus off-screen preload distance; the pool expands on demand.
        /// </summary>
        public static int SongSelectStandalonePanelPoolInitialSize { get; set; } = 40;

        /// <summary>
        /// Pre-warmed per-difficulty panels when beatmap sets are grouped.
        /// </summary>
        public static int SongSelectBeatmapPanelPoolInitialSize { get; set; } = 32;

        /// <summary>
        /// Pre-warmed beatmap-set row panels.
        /// </summary>
        public static int SongSelectBeatmapSetPanelPoolInitialSize { get; set; } = 32;

        /// <summary>
        /// Pre-warmed group header panels.
        /// </summary>
        public static int SongSelectGroupPanelPoolInitialSize { get; set; } = 24;

        /// <summary>
        /// Delay before the deferred Song Select details area is made present.
        /// </summary>
        public static double SongSelectDetailsAreaInitialisationDelayMs { get; set; } = 100;

        /// <summary>
        /// Master switch for the high-level <see cref="EzStartupTrace.Log"/> milestones in a release build.
        /// Default off; enable to trace startup on a shipped build. Fine-grained investigation lines use
        /// <see cref="EzStartupTrace.LogDiagnostic"/> and are debug-build only regardless of this flag.
        /// </summary>
        public static bool EnableStartupTrace { get; set; }

        /// <summary>
        /// Post–main-menu frame/GC window for startup investigation. Default off; also enabled when
        /// <c>EZ2LAZER_STARTUP_TRACE=1</c>. Emits one summary line after the window, not per-second spam.
        /// </summary>
        public static bool EnableStartupFrameSampling { get; set; }

        /// <summary>
        /// Trace settings section subtree update duration while collecting cold-open performance samples.
        /// </summary>
        public static bool EnableSettingsSectionUpdateTrace { get; set; }

        /// <summary>
        /// Skip preparing settings during the menu intro. When false, the settings tree is prepared invisibly after MainMenu finishes loading offscreen.
        /// Keep true only for cold-open A/B measurements.
        /// </summary>
        public static bool SkipSettingsPreload { get; set; }
    }
}
