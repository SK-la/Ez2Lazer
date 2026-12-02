// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Overlays;

namespace osu.Game.EzOsuGame.Startup
{
    /// <summary>
    /// Prepares the settings overlay during startup.
    /// Dependencies are injected via <see cref="Configure"/> to avoid fragile DI ordering during startup.
    /// Scheduling is driven by <see cref="EzStartupWorkCoordinator"/>.
    /// </summary>
    public partial class EzStartupContentPreloader : CompositeDrawable, IEzStartupContentPreloader
    {
        private SettingsOverlay? settings;

        private bool settingsPreloadRequested;
        private bool settingsPreloadStarted;
        private int settingsPreloadPauseCount;

        public EzStartupContentPreloader()
        {
            RelativeSizeAxes = Axes.Both;
        }

        public void Configure(SettingsOverlay settings)
        {
            this.settings = settings;
        }

        public void ScheduleSettingsPreload()
        {
            if (settingsPreloadRequested)
                return;

            settingsPreloadRequested = true;
            EzStartupTrace.Log("Settings.preload requested");

            if (EzStartupTuning.SkipSettingsPreload)
            {
                EzStartupTrace.Log("Settings.preload skipped (SkipSettingsPreload)");
                return;
            }

            tryScheduleSettingsPreload();
        }

        public void PauseSettingsPreload()
        {
            if (settingsPreloadPauseCount++ > 0)
                return;

            SettingsPreloadPausedForTest = true;
            settings?.PauseHiddenPreload();
            EzStartupTrace.Log("Settings.preload paused for Song Select");
        }

        public void ResumeSettingsPreload()
        {
            if (settingsPreloadPauseCount == 0 || --settingsPreloadPauseCount > 0)
                return;

            SettingsPreloadPausedForTest = false;
            EzStartupTrace.Log("Settings.preload resumed after Song Select");

            if (settingsPreloadStarted)
                settings?.ResumeHiddenPreload();
            else if (settingsPreloadRequested && !EzStartupTuning.SkipSettingsPreload)
                tryScheduleSettingsPreload();
        }

        private void tryScheduleSettingsPreload()
        {
            if (SettingsPreloadPausedForTest)
                return;

            if (settings == null || !settings.IsLoaded)
            {
                Scheduler.Add(tryScheduleSettingsPreload);
                return;
            }

            settingsPreloadStarted = true;
            EzStartupTrace.Log("Settings.preload scheduled");
            settings.BeginLoadingSections();
        }

        public void LogStatus(string context)
        {
            settings?.LogPreloadStatus(context);
        }

        public bool AreSettingsLoaded => settings?.AreSectionsLoaded ?? false;

        public bool AreSettingsReadyForDisplay => settings?.AreSectionsReadyForDisplay ?? false;

        internal bool SettingsPreloadPausedForTest { get; private set; }
    }
}
