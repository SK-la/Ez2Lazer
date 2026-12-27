// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Runtime.CompilerServices;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Input.Handlers;
using osu.Game.Replays;
using osu.Game.Rulesets.BMS.Objects;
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
    public partial class DrawableBMSRuleset : DrawableScrollingRuleset<BMSHitObject>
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
        private GameplayEnvironment gameplayEnvironment = null!;

        [Resolved(canBeNull: true)]
        private ScoreProcessor? scoreProcessor { get; set; }

        [Resolved(canBeNull: true)]
        private HealthProcessor? healthProcessor { get; set; }

        internal ManiaJudgementRound JudgementRound { get; private set; } = null!;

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

            // BMS plays with LR2-compatible judgement (#421): use the BMS judgement routing of the LR2 judge mode
            // regardless of the mania judge mode setting. Hit windows themselves come from BmsLr2HitWindows.
            gameplayEnvironment = gameplayEnvironment with { JudgeMode = EzEnumJudgeMode.LR2_HD };
            JudgementRound = ManiaJudgementRound.Create(gameplayEnvironment, Beatmap);
            healthProcessor?.ApplyHealthMode(gameplayEnvironment.HealthMode);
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

        internal bool TryRoutePostBadKPoor(IReadOnlyList<DrawableBMSNote> laneTargets, double inputTime)
        {
            var targets = laneTargets.Select(note => new ManiaJudgementLaneTarget(
                note.HitObject,
                note.Judged,
                bmsRouteStates.GetValue(note, _ => new BmsJudgeModeJudgement.BmsRouteState()))).ToArray();

            return ManiaJudgementFacade.TryRoutePostBadKPoor(
                JudgementRound,
                targets,
                inputTime,
                Beatmap.Difficulty.OverallDifficulty,
                Beatmap.BeatmapInfo.BPM,
                (_, timeOffset) => ApplyPoorHitResult(inputTime, timeOffset));
        }

        internal void ApplyEmptyPoor(double time)
            => ApplyPoorHitResult(time, 0);

        internal void ApplyPoorHitResult(double time, double timeOffset)
        {
            if (!JudgementRound.EmptyPoorEnabled)
                return;

            BmsEmptyPoorResult.Apply(scoreProcessor, healthProcessor, time, timeOffset, ModUtils.CalculateRateWithMods(Mods));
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
