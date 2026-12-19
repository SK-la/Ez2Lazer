// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Drives <see cref="BmsKeysoundManager"/> background sound events from the gameplay clock.
    ///
    /// Used by the standard osu! play path (SongSelect → Player), which does not construct
    /// <see cref="BmsPlayer"/> and therefore would otherwise dispatch no BMS BGM at all. Hit object
    /// keysounds remain handled by the regular skin/sample pipeline (through
    /// <see cref="BMSExternalSampleSkin"/>); this driver only covers the non-note BGM stream.
    /// It stands down on the BMS song-select route, where <see cref="BmsPlayer"/> already drives BGM.
    /// </summary>
    internal partial class BmsBackgroundSoundDriver : Drawable
    {
        private const string bms_log_prefix = "[BMS]";

        private BmsKeysoundManager? keysoundManager;
        private IGameplayClock? gameplayClock;
        private Bindable<double>? keysoundVolume;
        private bool isDisposed;

        public BmsBackgroundSoundDriver()
        {
            AlwaysPresent = true;
        }

        [BackgroundDependencyLoader(true)]
        private void load(AudioManager audioManager, IGameplayClock? clock, IBindable<WorkingBeatmap>? workingBeatmap, IRulesetConfigCache? rulesetConfigCache)
        {
            // Make audio available to other non-Drawable BMS helpers (e.g. external sample skin).
            BmsRuntimeAudioContext.Register(audioManager);

            gameplayClock = clock;

            try
            {
                WorkingBeatmap? working = workingBeatmap?.Value;

                // BMSPlayerLoader routes hand the BMS wrapper directly to BmsPlayer, which already keeps
                // the manager registered and drives the timeline. Only the standard Player needs a driver.
                if (working == null || working is BMSWorkingBeatmap or ManiaConvertedWorkingBeatmap)
                    return;

                if (working.Beatmap is not BMSBeatmap bmsBeatmap || bmsBeatmap.BackgroundSoundEvents.Count == 0)
                    return;

                if (working.BeatmapInfo is not BeatmapInfo info
                    || !BmsBeatmapAudioResolver.TryResolveContentSource(info, out string folder, out IBmsChartResourceProvider? provider))
                    return;

                keysoundManager = new BmsKeysoundManager(audioManager, folder, provider);

                // Decode the BGM samples off-thread up front; Update() must not perform the first
                // (potentially expensive) decode on the gameplay thread.
                keysoundManager.Prepare(Array.Empty<HitObject>(), bmsBeatmap.BackgroundSoundEvents);
            }
            catch (Exception ex)
            {
                Logger.Log($"{bms_log_prefix} BGM driver failed to initialise: {ex.Message}", LoggingTarget.Runtime, LogLevel.Error);
                keysoundManager = null;
            }

            if (keysoundManager != null && rulesetConfigCache?.GetConfigFor(new BMSRuleset()) is BMSRulesetConfigManager config)
            {
                keysoundVolume = config.GetBindable<double>(BMSRulesetSetting.KeysoundVolume);
                keysoundVolume.BindValueChanged(onKeysoundVolumeChanged, true);
            }
        }

        private void onKeysoundVolumeChanged(ValueChangedEvent<double> volume)
        {
            if (isDisposed)
                return;

            keysoundManager?.SetVolume(volume.NewValue);
        }

        protected override void Update()
        {
            base.Update();

            var manager = keysoundManager;

            if (isDisposed || manager == null || manager.IsDisposed || gameplayClock == null)
                return;

            double currentTime = gameplayClock.CurrentTime;

            if (currentTime < 0)
                return;

            manager.Update(currentTime);
        }

        protected override void Dispose(bool isDisposing)
        {
            isDisposed = true;

            if (keysoundVolume != null)
                keysoundVolume.ValueChanged -= onKeysoundVolumeChanged;

            var manager = keysoundManager;
            keysoundManager = null;
            manager?.FadeOutBackgroundAndStop(5000, disposeWhenFinished: true);

            base.Dispose(isDisposing);
        }
    }
}
