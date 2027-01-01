// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Runtime.CompilerServices;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Input.Handlers;
using osu.Game.Replays;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Scoring;
using osu.Game.Rulesets.BMS.Objects.Drawables;
using osu.Game.Rulesets.BMS.Replays;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Configuration;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Utils;

namespace osu.Game.Rulesets.BMS.UI
{
    [Cached]
    public partial class DrawableBMSRuleset : DrawableScrollingRuleset<BMSHitObject>, IManiaGameplayModeSnapshot
    {
        private const double default_time_range = 1500;

        private BMSStageLayout? layoutCache;

        /// <summary>
        /// Stage layout for this beatmap (mods applied). Safe from <see cref="CreateInputManager"/> onward once <see cref="Beatmap"/> is set.
        /// </summary>
        private BMSStageLayout layout => layoutCache ??= BMSStageLayout.FromBeatmap(Beatmap);

        private readonly BindableDouble maniaScrollSpeed = new BindableDouble();
        private readonly BindableDouble maniaBaseSpeed = new BindableDouble();
        private readonly BindableDouble maniaTimePerSpeed = new BindableDouble();
        private readonly Bindable<ManiaScrollingDirection> maniaDirection = new Bindable<ManiaScrollingDirection>();
        private readonly ConditionalWeakTable<DrawableBMSNote, BmsJudgeModeJudgement.BmsRouteState> bmsRouteStates = new ConditionalWeakTable<DrawableBMSNote, BmsJudgeModeJudgement.BmsRouteState>();
        private readonly HashSet<BMSHitObject> judgedChartNotes = new HashSet<BMSHitObject>();
        private GameplayEnvironment gameplayEnvironment = null!;

        [Resolved(canBeNull: true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private HealthProcessor? healthProcessor { get; set; }

        internal ManiaJudgementRound JudgementRound { get; private set; } = null!;

        internal BmsPlayMode ActiveBmsMode { get; private set; } = BmsPlayMode.LR2;

        int IManiaGameplayModeSnapshot.JudgeMode => StoredModeValue(ActiveBmsMode);

        int IManiaGameplayModeSnapshot.HealthMode => StoredModeValue(ActiveBmsMode);

        internal static BmsPlayMode ResolveBmsMode(ScoreInfo? replayScore)
        {
            // Playback follows the current BMS mode, including results reruns that change it.
            // The mode used for a finished play is stored on the score for display.
            _ = replayScore;
            var configured = BmsPlayModeState.Current;
            return Enum.IsDefined(configured) ? configured : BmsPlayMode.LR2;
        }

        internal static EzEnumJudgeMode JudgeModeFor(BmsPlayMode mode)
            => mode == BmsPlayMode.IIDX ? EzEnumJudgeMode.IIDX_HD : EzEnumJudgeMode.LR2_HD;

        /// <summary>
        /// Scores store the matching mania-family judge code so an unset score (0) is not mistaken for LR2.
        /// </summary>
        internal static int StoredModeValue(BmsPlayMode mode)
            => (int)JudgeModeFor(mode);

        internal static bool TryReadStoredMode(int stored, out BmsPlayMode mode)
        {
            if (stored == (int)EzEnumJudgeMode.IIDX_HD)
            {
                mode = BmsPlayMode.IIDX;
                return true;
            }

            if (stored == (int)EzEnumJudgeMode.LR2_HD)
            {
                mode = BmsPlayMode.LR2;
                return true;
            }

            mode = BmsPlayMode.LR2;
            return false;
        }

        internal static BmsPlayMode ResolveStoredMode(ScoreInfo score, BmsPlayMode fallback = BmsPlayMode.LR2)
        {
            if (TryReadStoredMode(score.JudgeMode, out BmsPlayMode mode)
                || TryReadStoredMode(score.HealthMode, out mode))
                return mode;

            return fallback;
        }

        internal bool EmptyPoorEnabled => JudgementRound.EmptyPoorEnabled;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        protected override bool RelativeScaleBeatLengths => true;

        public int TotalColumns => layout.TotalColumns;

        public DrawableBMSRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
            : base(ruleset, beatmap, mods)
        {
            Direction.Value = ScrollingDirection.Down;
            TimeRange.Value = default_time_range;
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
            dependencies.CacheAs(layout);
            return dependencies;
        }

        [BackgroundDependencyLoader]
        private void load(IRulesetConfigCache rulesetConfigCache)
        {
            gameplayEnvironment = ezConfig.ResolveEnvironment(ReplayRunPurpose.ForLive, ReplayScore?.ScoreInfo, ignoreOffset: ReplayScore != null, ruleset: new ManiaRuleset().RulesetInfo);

            // One BMS mode selects both judgement routing and the gauge. It does not follow mania judge or health mode.
            ActiveBmsMode = ResolveBmsMode(ReplayScore?.ScoreInfo);
            gameplayEnvironment = gameplayEnvironment with
            {
                JudgeMode = JudgeModeFor(ActiveBmsMode),
                JudgePrecedence = BmsLaneCandidateSelector.ResolvePrecedence(ActiveBmsMode, EzEnumJudgePrecedence.Combo),
            };
            JudgementRound = ManiaJudgementRound.Create(gameplayEnvironment, Beatmap);
            if (healthProcessor is BMSNoFailHealthProcessor bmsHealth)
                bmsHealth.ApplyBmsMode(ActiveBmsMode);
            ManiaWindowBaker.AlignForLive(Beatmap, gameplayEnvironment);

            var maniaConfig = rulesetConfigCache.GetConfigFor(new ManiaRuleset()) as ManiaRulesetConfigManager;

            if (maniaConfig == null)
                return;

            maniaConfig.BindWith(ManiaRulesetSetting.ScrollDirection, maniaDirection);
            maniaDirection.BindValueChanged(direction => Direction.Value = (ScrollingDirection)direction.NewValue, true);

            maniaConfig.BindWith(ManiaRulesetSetting.ScrollBaseSpeed, maniaBaseSpeed);
            maniaConfig.BindWith(ManiaRulesetSetting.ScrollTimePerSpeed, maniaTimePerSpeed);
            maniaConfig.BindWith(ManiaRulesetSetting.ScrollSpeed, maniaScrollSpeed);

            maniaScrollSpeed.BindValueChanged(speed =>
            {
                if (!AllowScrollSpeedAdjustment)
                    return;

                TimeRange.Value = DrawableManiaRuleset.ComputeScrollTime(speed.NewValue, maniaBaseSpeed.Value, maniaTimePerSpeed.Value);
            });

            TimeRange.Value = DrawableManiaRuleset.ComputeScrollTime(maniaScrollSpeed.Value, maniaBaseSpeed.Value, maniaTimePerSpeed.Value);
        }

        internal ManiaJudgementResolution EvaluateNote(DrawableBMSNote drawable, double timeOffset, bool userTriggered)
        {
            var state = bmsRouteStates.GetValue(drawable, _ => new BmsJudgeModeJudgement.BmsRouteState());

            if (userTriggered && JudgementRound.IsO2Jam)
                JudgementRound.NotifyO2InputAt(drawable.Time.Current);

            return ManiaJudgementFacade.EvaluateNote(JudgementRound, new ManiaJudgementNoteRequest
            {
                HitWindows = drawable.HitObject.HitWindows!,
                TimeOffset = timeOffset,
                UserTriggered = userTriggered,
                IsLnHead = drawable.HitObject is BMSHoldNoteHead,
                EventTime = drawable.Time.Current,
                FrameStableId = (long)(drawable.Time.Current * 1000),
                PressBpm = JudgementRound.IsO2Jam ? JudgementRound.O2PressBpm : null,
                BmsState = state,
                CheckBmsCanRouteOnPress = userTriggered,
            });
        }

        internal ManiaJudgementResolution EvaluateHoldTail(
            DrawableBMSNote drawable,
            double timeOffset,
            bool userTriggered,
            bool headHit,
            bool wasHolding,
            bool holdBroken)
        {
            var state = bmsRouteStates.GetValue(drawable, _ => new BmsJudgeModeJudgement.BmsRouteState());

            if (userTriggered && JudgementRound.IsO2Jam)
                JudgementRound.NotifyO2InputAt(drawable.Time.Current);

            return ManiaJudgementFacade.EvaluateHoldTail(JudgementRound, new ManiaJudgementTailRequest
            {
                HitWindows = drawable.HitObject.HitWindows!,
                TimeOffset = timeOffset,
                RawOffset = timeOffset,
                UserTriggered = userTriggered,
                HeadHit = headHit,
                HoldBroken = holdBroken,
                WasHolding = wasHolding,
                HasHoldBreak = holdBroken,
                EventTime = drawable.Time.Current,
                FrameStableId = (long)(drawable.Time.Current * 1000),
                PressBpm = JudgementRound.IsO2Jam ? JudgementRound.O2PressBpm : null,
                BmsState = state,
            });
        }

        internal bool TryRouteRepeatedNoteKPoor(IReadOnlyList<DrawableBMSNote> laneTargets, double inputTime)
        {
            if (!JudgementRound.PoorEnabled)
                return false;

            return routeRepeatedNoteKPoor(laneTargets, inputTime);
        }

        /// <summary>
        /// Routes repeated-note empty POOR using the active BMS judgement windows.
        /// </summary>
        private bool routeRepeatedNoteKPoor(IReadOnlyList<DrawableBMSNote> laneTargets, double inputTime)
        {
            bool isLr2 = ActiveBmsMode == BmsPlayMode.LR2;
            DrawableBMSNote? repeatedNoteCandidate = null;
            double repeatedNoteDistance = double.PositiveInfinity;

            foreach (var note in laneTargets)
            {
                if (!note.Judged || !isWithinRepeatedNoteWindow(note, inputTime, isLr2))
                    continue;

                if (!isLr2 && (!bmsRouteStates.TryGetValue(note, out var routeState) || !routeState.CanRouteToKPoor))
                    continue;

                double distance = distanceToNonBadWindow(note, inputTime);
                int distanceComparison = distance.CompareTo(repeatedNoteDistance);

                if (repeatedNoteCandidate != null && distanceComparison >= 0 && (distanceComparison != 0 || note.HitObject.StartTime >= repeatedNoteCandidate.HitObject.StartTime))
                    continue;

                repeatedNoteCandidate = note;
                repeatedNoteDistance = distance;
            }

            if (repeatedNoteCandidate == null)
                return false;

            double unjudgedDistance = double.PositiveInfinity;

            foreach (var note in laneTargets)
            {
                if (!note.Judged)
                    unjudgedDistance = Math.Min(unjudgedDistance, distanceToNonBadWindow(note, inputTime));
            }

            if (repeatedNoteDistance > unjudgedDistance)
                return false;

            if (!isLr2)
            {
                if (!bmsRouteStates.TryGetValue(repeatedNoteCandidate, out var route) || route.HasLateKPoor)
                    return false;

                route.HasLateKPoor = true;
                route.CanRouteToKPoor = false;
            }

            double offset = inputTime - repeatedNoteCandidate.HitObject.StartTime + gameplayEnvironment.OffsetPlusMania;
            ApplyPoorHitResult(inputTime, offset);
            return true;
        }

        private static bool isWithinRepeatedNoteWindow(DrawableBMSNote note, double inputTime, bool isLr2)
        {
            if (note.HitObject.HitWindows is not BmsHitWindows windows)
                return false;

            if (!isLr2)
                return isWithinMissWindow(note, inputTime);

            double timeOffset = inputTime - note.HitObject.StartTime;
            return BmsLr2JudgeWindowProvider.IsRepeatedNoteEmptyPoor(timeOffset, windows.WindowFor(HitResult.Poor, true));
        }

        private static bool isWithinMissWindow(DrawableBMSNote note, double inputTime)
        {
            if (note.HitObject.HitWindows is not BmsHitWindows windows)
                return false;

            double offset = inputTime - note.HitObject.StartTime;
            return BmsArcadeJudgeWindowProvider.IsInLaneCandidateWindow(windows.LaneKind, offset, windows.TotalMultiplier);
        }

        private static double distanceToNonBadWindow(DrawableBMSNote note, double inputTime)
        {
            if (note.HitObject.HitWindows is not BmsHitWindows windows)
                return double.PositiveInfinity;

            double early = windows.WindowFor(HitResult.Good, true);
            double late = windows.WindowFor(HitResult.Good, false);
            double start = note.HitObject.StartTime - early;
            double end = note.HitObject.StartTime + late;

            if (inputTime < start)
                return start - inputTime;

            if (inputTime > end)
                return inputTime - end;

            return 0;
        }

        internal bool TryApplyEmptyPoor(double time, int column)
        {
            if (ActiveBmsMode == BmsPlayMode.IIDX)
            {
                bool hasEarlyCandidate = EmptyPoorEnabled && hasUnjudgedNoteInEarlyEmptyPoorWindow(time, column);

                if (!BmsArcadeJudgeWindowProvider.CanEmitEmptyPoor(EmptyPoorEnabled, hasEarlyCandidate))
                    return false;

                ApplyPoorHitResult(time, 0);
                return true;
            }

            bool hasRankModeEarlyCandidate = EmptyPoorEnabled && hasUnjudgedNoteInEarlyEmptyPoorWindow(time, column);

            if (!BmsJudgeModeJudgement.CanEmitEmptyPoorFallback(JudgeModeFor(ActiveBmsMode), EmptyPoorEnabled, hasRankModeEarlyCandidate))
                return false;

            ApplyPoorHitResult(time, 0);
            return true;
        }

        private bool hasUnjudgedNoteInEarlyEmptyPoorWindow(double inputTime, int column)
        {
            foreach (var hitObject in Beatmap.HitObjects.OfType<BMSHitObject>())
            {
                if (hitObject.Column != column || hitObject is not (BMSNote or BMSHoldNote))
                    continue;

                if (isChartNoteJudged(hitObject))
                    continue;

                var windows = new BmsHitWindows(hitObject.Lr2JudgePercent, longNoteEnd: false, isScratch: hitObject.IsScratch, isDoublePlay: hitObject.IsDoublePlay);
                windows.SetJudgeMode(JudgeModeFor(ActiveBmsMode));
                double offset = inputTime - hitObject.StartTime;

                if (ActiveBmsMode == BmsPlayMode.IIDX)
                {
                    if (BmsArcadeJudgeWindowProvider.IsEarlyEmptyPoor(windows.LaneKind, offset, windows.TotalMultiplier))
                        return true;
                }
                else if (BmsJudgeModeJudgement.IsEarlyEmptyPoorCandidate(windows, offset))
                {
                    return true;
                }
            }

            return false;
        }

        internal void MarkChartNoteJudged(BMSHitObject hitObject) => judgedChartNotes.Add(hitObject);

        private bool isChartNoteJudged(BMSHitObject hitObject)
        {
            if (judgedChartNotes.Contains(hitObject))
                return true;

            if (Playfield is not BMSPlayfield playfield || hitObject.Column < 0 || hitObject.Column >= playfield.Columns.Count)
                return false;

            foreach (DrawableBMSHoldNote hold in playfield.Columns[hitObject.Column].HitObjectContainer.AliveObjects.OfType<DrawableBMSHoldNote>())
            {
                if (ReferenceEquals(hold.HitObject, hitObject))
                    return hold.IsChartNoteJudged;
            }

            foreach (DrawableBMSNote note in playfield.Columns[hitObject.Column].HitObjectContainer.AliveObjects.OfType<DrawableBMSNote>())
            {
                if (ReferenceEquals(note.HitObject, hitObject))
                    return note.Judged;
            }

            return false;
        }

        internal void ApplyPoorHitResult(double time, double timeOffset)
        {
            if (!JudgementRound.EmptyPoorEnabled)
                return;

            BmsEmptyPoorResult.Apply(scoreProcessor, healthProcessor, time, timeOffset, ModUtils.CalculateRateWithMods(Mods));
        }

        private IReadOnlyList<BmsStopEvent>? stopEvents => (Beatmap as BmsNativeBeatmap)?.StopEvents;

        protected override void LoadComplete()
        {
            base.LoadComplete();
            BmsStopScrollInstaller.Ensure(ScrollingInfo, ControlPoints, stopEvents);
        }

        protected override void Update()
        {
            base.Update();
            BmsStopScrollInstaller.Ensure(ScrollingInfo, ControlPoints, stopEvents);
        }

        protected override Playfield CreatePlayfield() => new BMSPlayfield(layout);

        protected override ReplayInputHandler CreateReplayInputHandler(Replay replay) => new BMSFramedReplayInputHandler(replay);

        public override DrawableHitObject<BMSHitObject>? CreateDrawableRepresentation(BMSHitObject hitObject)
        {
            switch (hitObject)
            {
                case BMSHoldNote holdNote:
                    return new DrawableBMSHoldNote(holdNote);

                case BMSHoldNoteHead holdHead:
                    return new DrawableBMSHoldNoteHead(holdHead);

                case BMSHoldNoteTail holdTail:
                    return new DrawableBMSHoldNoteTail(holdTail);

                case BMSHoldNoteBody holdBody:
                    return new DrawableBMSHoldNoteBody(holdBody);

                case BMSNote note:
                    return new DrawableBMSNote(note);
            }

            return null;
        }

        protected override PassThroughInputManager CreateInputManager() => new BMSInputManager(Ruleset.RulesetInfo, layout.TotalColumns, SimultaneousBindingMode.Unique);

        protected override void AdjustScrollSpeed(int amount) => maniaScrollSpeed.Value += amount;
    }
}
