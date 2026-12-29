// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Skinning;

namespace osu.Game.EzOsuGame.ScriptedSkin
{
    /// <summary>
    /// Audio handling modes supported by the scripted skin gameplay fail protocol.
    /// </summary>
    public enum EzScriptedFailAudioMode
    {
        /// <summary>
        /// Keep native fail audio slowdown, filters, and fail sample.
        /// </summary>
        Default,

        /// <summary>
        /// Stop and silence the beatmap track immediately without slowdown or filters.
        /// </summary>
        Stop,

        /// <summary>
        /// Fade out the beatmap track quickly without slowdown or filters.
        /// </summary>
        Fade,
    }

    /// <summary>
    /// Frozen per-session gameplay timing and fail-animation policy declared by a <see cref="ScriptedSkinWrapper"/>
    /// via primitive string keys on <see cref="IScriptedSkin.GetConfig{TLookup, TValue}"/>.
    /// </summary>
    public readonly struct EzScriptedSkinGameplayPolicy
    {
        public const string KEY_INTRO_LEAD_IN_MS = @"ez/gameplay/intro_lead_in_ms";
        public const string KEY_OUTRO_DELAY_MS = @"ez/gameplay/outro_delay_ms";
        public const string KEY_OUTRO_FC_DELAY_MS = @"ez/gameplay/outro_fc_delay_ms";
        public const string KEY_DISABLE_FAIL_ANIMATION = @"ez/gameplay/disable_fail_animation";
        public const string KEY_FAIL_DURATION_MS = @"ez/gameplay/fail_duration_ms";
        public const string KEY_FAIL_AUDIO_MODE = @"ez/gameplay/fail_audio_mode";
        public const string KEY_INTRO_HOLD_ON_ADJUST = @"ez/gameplay/intro_hold_on_adjust";
        public const string KEY_INTRO_HOLD_READY_MS = @"ez/gameplay/intro_hold_ready_ms";
        public const string KEY_INTRO_HOLD_RELEASE_GRACE_MS = @"ez/gameplay/intro_hold_release_grace_ms";
        public const string KEY_INTRO_HOLD_MAX_MS = @"ez/gameplay/intro_hold_max_ms";
        public const string KEY_INTRO_ADJUST_ACTIVE = @"ez/gameplay/intro_adjust_active";
        public const string KEY_INTRO_ADJUST_PULSE = @"ez/gameplay/intro_adjust_pulse";

        public const double DEFAULT_INTRO_LEAD_IN_MS = 0;
        public const double MAX_INTRO_LEAD_IN_MS = 15000;

        public const double DEFAULT_OUTRO_DELAY_MS = Player.RESULTS_DISPLAY_DELAY;
        public const double MIN_OUTRO_DELAY_MS = Player.RESULTS_DISPLAY_DELAY;
        public const double MAX_OUTRO_DELAY_MS = 30000;

        public const double DEFAULT_FAIL_DURATION_MS = 2500;
        public const double MAX_FAIL_DURATION_MS = 15000;

        public const double DEFAULT_INTRO_HOLD_READY_MS = 1500;
        public const double MAX_INTRO_HOLD_READY_MS = 5000;

        public const double DEFAULT_INTRO_HOLD_RELEASE_GRACE_MS = 1000;
        public const double MAX_INTRO_HOLD_RELEASE_GRACE_MS = 3000;

        public const double DEFAULT_INTRO_HOLD_MAX_MS = 20000;
        public const double MAX_INTRO_HOLD_MAX_MS = 30000;

        /// <summary>
        /// Default upstream-equivalent policy used for non-scripted skins or unspecified keys.
        /// </summary>
        public static EzScriptedSkinGameplayPolicy Default { get; } = new EzScriptedSkinGameplayPolicy(
            DEFAULT_INTRO_LEAD_IN_MS,
            DEFAULT_OUTRO_DELAY_MS,
            DEFAULT_OUTRO_DELAY_MS,
            false,
            DEFAULT_FAIL_DURATION_MS,
            EzScriptedFailAudioMode.Default,
            false,
            DEFAULT_INTRO_HOLD_READY_MS,
            DEFAULT_INTRO_HOLD_RELEASE_GRACE_MS,
            DEFAULT_INTRO_HOLD_MAX_MS);

        /// <summary>
        /// Minimum real-time intro lead-in duration before the first hit object (ms, clamped to 0..15000).
        /// </summary>
        public double IntroLeadInMs { get; }

        /// <summary>
        /// Minimum real-time outro pause before results on a normal pass (ms, clamped to 1000..30000).
        /// </summary>
        public double OutroDelayMs { get; }

        /// <summary>
        /// Minimum real-time outro pause before results on a Full Combo (ms, clamped to 1000..30000; defaults to <see cref="OutroDelayMs"/>).
        /// </summary>
        public double OutroFcDelayMs { get; }

        /// <summary>
        /// Whether native fail visual distortions, masking, red flash, background dim, and hitobject scatter should be suppressed.
        /// </summary>
        public bool DisableFailAnimation { get; }

        /// <summary>
        /// Fail presentation duration before <see cref="FailOverlay"/> is shown (ms, clamped to 0..15000).
        /// </summary>
        public double FailDurationMs { get; }

        /// <summary>
        /// Track audio behaviour during the fail presentation.
        /// </summary>
        public EzScriptedFailAudioMode FailAudioMode { get; }

        /// <summary>
        /// Whether negative-time intro playback should freeze in place before t=0 while the player adjusts lane cover or scroll speed.
        /// </summary>
        public bool IntroHoldOnAdjust { get; }

        /// <summary>
        /// Real-time ready buffer reserved before the first hit object after intro adjustment hold releases (ms, clamped to 0..5000).
        /// </summary>
        public double IntroHoldReadyMs { get; }

        /// <summary>
        /// Real-time grace period after the last intro adjustment before resuming playback (ms, clamped to 0..3000).
        /// </summary>
        public double IntroHoldReleaseGraceMs { get; }

        /// <summary>
        /// Maximum real-time duration the intro clock may remain frozen for adjustments (ms, clamped to 0..30000).
        /// </summary>
        public double IntroHoldMaxMs { get; }

        /// <summary>
        /// Whether either pass or Full Combo outro delay extends beyond <see cref="Player.RESULTS_DISPLAY_DELAY"/>.
        /// </summary>
        public bool HasCustomOutroDelay => OutroDelayMs > DEFAULT_OUTRO_DELAY_MS || OutroFcDelayMs > DEFAULT_OUTRO_DELAY_MS;

        public EzScriptedSkinGameplayPolicy(
            double introLeadInMs,
            double outroDelayMs,
            double outroFcDelayMs,
            bool disableFailAnimation,
            double failDurationMs,
            EzScriptedFailAudioMode failAudioMode)
            : this(
                introLeadInMs,
                outroDelayMs,
                outroFcDelayMs,
                disableFailAnimation,
                failDurationMs,
                failAudioMode,
                false,
                DEFAULT_INTRO_HOLD_READY_MS,
                DEFAULT_INTRO_HOLD_RELEASE_GRACE_MS,
                DEFAULT_INTRO_HOLD_MAX_MS)
        {
        }

        public EzScriptedSkinGameplayPolicy(
            double introLeadInMs,
            double outroDelayMs,
            double outroFcDelayMs,
            bool disableFailAnimation,
            double failDurationMs,
            EzScriptedFailAudioMode failAudioMode,
            bool introHoldOnAdjust,
            double introHoldReadyMs,
            double introHoldReleaseGraceMs,
            double introHoldMaxMs)
        {
            IntroLeadInMs = clampFinite(introLeadInMs, DEFAULT_INTRO_LEAD_IN_MS, 0, MAX_INTRO_LEAD_IN_MS);
            OutroDelayMs = clampFinite(outroDelayMs, DEFAULT_OUTRO_DELAY_MS, MIN_OUTRO_DELAY_MS, MAX_OUTRO_DELAY_MS);
            OutroFcDelayMs = clampFinite(outroFcDelayMs, OutroDelayMs, MIN_OUTRO_DELAY_MS, MAX_OUTRO_DELAY_MS);
            DisableFailAnimation = disableFailAnimation;
            FailDurationMs = clampFinite(failDurationMs, DEFAULT_FAIL_DURATION_MS, 0, MAX_FAIL_DURATION_MS);
            FailAudioMode = failAudioMode;
            IntroHoldOnAdjust = introHoldOnAdjust;
            IntroHoldReadyMs = clampFinite(introHoldReadyMs, DEFAULT_INTRO_HOLD_READY_MS, 0, MAX_INTRO_HOLD_READY_MS);
            IntroHoldReleaseGraceMs = clampFinite(introHoldReleaseGraceMs, DEFAULT_INTRO_HOLD_RELEASE_GRACE_MS, 0, MAX_INTRO_HOLD_RELEASE_GRACE_MS);
            IntroHoldMaxMs = clampFinite(introHoldMaxMs, DEFAULT_INTRO_HOLD_MAX_MS, 0, MAX_INTRO_HOLD_MAX_MS);
        }

        /// <summary>
        /// Reads and freezes the gameplay policy from <paramref name="skin"/>.
        /// Non-scripted skins always return <see cref="Default"/> without calling <see cref="Skin.GetConfig{TLookup, TValue}"/>.
        /// </summary>
        public static EzScriptedSkinGameplayPolicy Read(Skin? skin)
        {
            if (skin is not ScriptedSkinWrapper wrapper)
                return Default;

            double introLeadInMs = readClampedDouble(wrapper, KEY_INTRO_LEAD_IN_MS, DEFAULT_INTRO_LEAD_IN_MS, 0, MAX_INTRO_LEAD_IN_MS);
            double outroDelayMs = readClampedDouble(wrapper, KEY_OUTRO_DELAY_MS, DEFAULT_OUTRO_DELAY_MS, MIN_OUTRO_DELAY_MS, MAX_OUTRO_DELAY_MS);
            double outroFcDelayMs = readClampedDouble(wrapper, KEY_OUTRO_FC_DELAY_MS, outroDelayMs, MIN_OUTRO_DELAY_MS, MAX_OUTRO_DELAY_MS);
            bool disableFailAnimation = wrapper.GetConfig<string, bool>(KEY_DISABLE_FAIL_ANIMATION)?.Value ?? false;
            double failDurationMs = readClampedDouble(wrapper, KEY_FAIL_DURATION_MS, DEFAULT_FAIL_DURATION_MS, 0, MAX_FAIL_DURATION_MS);
            EzScriptedFailAudioMode failAudioMode = ParseFailAudioMode(wrapper.GetConfig<string, string>(KEY_FAIL_AUDIO_MODE)?.Value);
            bool introHoldOnAdjust = wrapper.GetConfig<string, bool>(KEY_INTRO_HOLD_ON_ADJUST)?.Value ?? false;
            double introHoldReadyMs = readClampedDouble(wrapper, KEY_INTRO_HOLD_READY_MS, DEFAULT_INTRO_HOLD_READY_MS, 0, MAX_INTRO_HOLD_READY_MS);
            double introHoldReleaseGraceMs = readClampedDouble(wrapper, KEY_INTRO_HOLD_RELEASE_GRACE_MS, DEFAULT_INTRO_HOLD_RELEASE_GRACE_MS, 0, MAX_INTRO_HOLD_RELEASE_GRACE_MS);
            double introHoldMaxMs = readClampedDouble(wrapper, KEY_INTRO_HOLD_MAX_MS, DEFAULT_INTRO_HOLD_MAX_MS, 0, MAX_INTRO_HOLD_MAX_MS);

            return new EzScriptedSkinGameplayPolicy(
                introLeadInMs,
                outroDelayMs,
                outroFcDelayMs,
                disableFailAnimation,
                failDurationMs,
                failAudioMode,
                introHoldOnAdjust,
                introHoldReadyMs,
                introHoldReleaseGraceMs,
                introHoldMaxMs);
        }

        /// <summary>
        /// Resolves the minimum outro pause duration for the current pass outcome.
        /// </summary>
        public double GetOutroDelayMs(bool isFullCombo) => isFullCombo ? OutroFcDelayMs : OutroDelayMs;

        /// <summary>
        /// Parses the string value of <see cref="KEY_FAIL_AUDIO_MODE"/> into a host-side enum.
        /// </summary>
        public static EzScriptedFailAudioMode ParseFailAudioMode(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return EzScriptedFailAudioMode.Default;

            switch (value.Trim().ToLowerInvariant())
            {
                case @"stop":
                    return EzScriptedFailAudioMode.Stop;

                case @"fade":
                    return EzScriptedFailAudioMode.Fade;

                default:
                    return EzScriptedFailAudioMode.Default;
            }
        }

        /// <summary>
        /// Returns whether <paramref name="result"/> breaks combo under <see cref="ScoreProcessor"/> semantics,
        /// including ruleset-specific overrides where <see cref="JudgementResult.IsComboHit"/> is explicitly <see langword="false"/>.
        /// </summary>
        public static bool IsComboBreakingResult(JudgementResult result)
        {
            if (!result.Type.AffectsCombo())
                return false;

            bool isComboHit = result.IsComboHit ?? result.Type.IsHit();
            return !isComboHit || result.Type.BreaksCombo();
        }

        /// <summary>
        /// Counts combo-breaking results present in <paramref name="statistics"/>.
        /// </summary>
        public static int CountComboBreaksFromStatistics(IReadOnlyDictionary<HitResult, int> statistics)
        {
            int breaks = 0;

            foreach (var (hitResult, count) in statistics)
            {
                if (count > 0 && hitResult.BreaksCombo())
                    breaks += count;
            }

            return breaks;
        }

        /// <summary>
        /// Evaluates Full Combo compatibility across all rulesets and judge modes, including Mania StableClassic
        /// where hold combo ticks increase <see cref="ScoreProcessor.Combo"/> beyond <see cref="ScoreProcessor.MaximumCombo"/>.
        /// </summary>
        public static bool IsFullCombo(ScoreProcessor? scoreProcessor, int recordedComboBreaks = 0)
        {
            if (scoreProcessor == null)
                return false;

            if (recordedComboBreaks > 0)
                return false;

            if (scoreProcessor.Combo.Value <= 0)
                return false;

            if (scoreProcessor.Combo.Value < scoreProcessor.HighestCombo.Value)
                return false;

            foreach (var (hitResult, count) in scoreProcessor.Statistics)
            {
                if (count > 0 && hitResult.BreaksCombo())
                    return false;
            }

            return true;
        }

        private static double readClampedDouble(ScriptedSkinWrapper wrapper, string key, double fallback, double min, double max)
        {
            var config = wrapper.GetConfig<string, double>(key);
            return config == null ? fallback : clampFinite(config.Value, fallback, min, max);
        }

        private static double clampFinite(double value, double fallback, double min, double max)
        {
            if (!double.IsFinite(value))
                return fallback;

            return Math.Clamp(value, min, max);
        }
    }
}
