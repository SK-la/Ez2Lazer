// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Audio;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.BMS.Scoring.Lamp;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// BMS gameplay with replay-driven input (Autoplay / Cinema). Keeps BMS keySound BGM updates from <see cref="BmsPlayer"/>.
    /// </summary>
    public partial class BmsReplayPlayer : ReplayPlayer
    {
        private const string bms_log_prefix = "[BMS]";

        private BmsKeySoundManager? keySoundManager;
        private bool disposeKeySoundManagerOnExit;
        private Bindable<double>? bmsKeySoundVolume;
        private bool isDisposed;

        [Resolved]
        private IRulesetConfigCache rulesetConfigCache { get; set; } = null!;

        [Resolved]
        private AudioManager audioManager { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private BmsLampStore? lampStore { get; set; }

        public BmsReplayPlayer(Func<IBeatmap, IReadOnlyList<Mod>, Score> createScore)
            : base(createScore, new PlayerConfiguration
            {
                AllowPause = false,
            })
        {
        }

        protected override bool PauseOnFocusLost => false;

        protected override bool CheckModsAllowFailure() => false;

        protected override Task PrepareScoreForResultsAsync(Score score)
        {
            score.ScoreInfo.Ruleset = new BMSRuleset().RulesetInfo;

            try
            {
                reportLampForScore(score);
            }
            catch (Exception ex)
            {
                Logger.Log($"{bms_log_prefix} Lamp report failed: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
            }

            return base.PrepareScoreForResultsAsync(score);
        }

        private void reportLampForScore(Score score)
        {
            if (lampStore == null)
                return;

            BeatmapInfo? beatmapInfo = score.ScoreInfo.BeatmapInfo;
            if (beatmapInfo == null)
                return;

            var stats = score.ScoreInfo.Statistics;

            int get(HitResult r) => stats.GetValueOrDefault(r, 0);

            int perfect = get(HitResult.Perfect);
            int great = get(HitResult.Great);
            int good = get(HitResult.Good) + get(HitResult.Ok);
            int bad = get(HitResult.Meh);
            int emptyPoor = get(HitResult.Poor);
            int miss = get(HitResult.Miss);
            int total = perfect + great + good + bad + miss;

            var bmsHealthProcessor = HealthProcessor as BMSNoFailHealthProcessor;
            BmsPlayMode playMode = DrawableBMSRuleset.ResolveStoredMode(score.ScoreInfo, bmsHealthProcessor?.BmsMode ?? BmsPlayMode.LR2);
            bool cleared = bmsHealthProcessor?.IsCleared == true;

            var context = new BmsLampContext(
                HasPlayed: true,
                Cleared: cleared,
                Gauge: bmsHealthProcessor?.GaugeType ?? BmsGaugeType.Normal,
                MissCount: miss,
                GreatCount: great,
                GoodCount: good,
                BadCount: bad,
                PerfectGreatCount: perfect,
                TotalNotes: total,
                UsedHighestJudgementWindow: false,
                EmptyPoorCount: emptyPoor);

            lampStore.ReportPlay(beatmapInfo, context, playMode);
        }

        [BackgroundDependencyLoader]
        private void loadBmsAudio()
        {
            switch (Beatmap.Value)
            {
                case ManiaConvertedWorkingBeatmap maniaConverted:
                    keySoundManager = maniaConverted.KeySoundManager;
                    break;

                case BMSWorkingBeatmap bmsWorkingBeatmap:
                    keySoundManager = bmsWorkingBeatmap.KeySoundManager;
                    break;

                default:
                    keySoundManager = BmsBeatmapAudioResolver.TryPrepare(Beatmap.Value, audioManager, resolveAutoPreloadKeySounds());
                    disposeKeySoundManagerOnExit = keySoundManager != null;
                    break;
            }

            if (keySoundManager != null)
                BmsRuntimeAudioContext.RegisterKeySoundManager(keySoundManager);

            if (rulesetConfigCache.GetConfigFor(new BMSRuleset()) is BMSRulesetConfigManager bmsConfig)
            {
                bmsKeySoundVolume = bmsConfig.GetBindable<double>(BMSRulesetSetting.KeySoundVolume);
                bmsKeySoundVolume.BindValueChanged(onKeySoundVolumeChanged, true);
            }
        }

        private void onKeySoundVolumeChanged(ValueChangedEvent<double> volume)
        {
            var manager = keySoundManager;
            if (isDisposed || manager == null || manager.IsDisposed)
                return;

            manager.SetVolume(volume.NewValue);
        }

        private bool resolveAutoPreloadKeySounds()
        {
            try
            {
                if (rulesetConfigCache.GetConfigFor(new BMSRuleset()) is BMSRulesetConfigManager bmsConfig)
                    return bmsConfig.Get<bool>(BMSRulesetSetting.AutoPreloadKeySounds);
            }
            catch (Exception ex)
            {
                Logger.Log($"{bms_log_prefix} Failed to read AutoPreloadKeySounds: {ex.Message}", LoggingTarget.Runtime, LogLevel.Important);
            }

            return true;
        }

        protected override void Update()
        {
            base.Update();

            var manager = keySoundManager;

            if (isDisposed || manager == null || manager.IsDisposed || !IsLoaded || GameplayClockContainer == null)
                return;

            double currentTime = GameplayClockContainer.CurrentTime;

            if (currentTime < 0)
                return;

            manager.Update(currentTime);
        }

        protected override void Dispose(bool isDisposing)
        {
            isDisposed = true;

            if (bmsKeySoundVolume != null)
                bmsKeySoundVolume.ValueChanged -= onKeySoundVolumeChanged;

            BmsRuntimeAudioContext.Clear();

            if (disposeKeySoundManagerOnExit)
                keySoundManager?.Dispose();

            keySoundManager = null;
            base.Dispose(isDisposing);
        }
    }
}
