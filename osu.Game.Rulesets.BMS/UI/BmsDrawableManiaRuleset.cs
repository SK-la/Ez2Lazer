// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Mania drawable used by the BMS ManiaCompatibility route, with BMS <c>#STOP</c> freezing applied.
    /// </summary>
    internal partial class BmsDrawableManiaRuleset : DrawableManiaRuleset
    {
        private readonly BmsJudgeRuleOverride? judgeRuleOverride;

        private IReadOnlyList<BmsStopEvent>? stopEvents => (Beatmap as BmsManiaBeatmap)?.StopEvents;

        public BmsDrawableManiaRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod>? mods = null, BmsJudgeRuleOverride? judgeRuleOverride = null)
            : base(ruleset, beatmap, mods)
        {
            this.judgeRuleOverride = judgeRuleOverride;
        }

        protected override GameplayEnvironment CreateGameplayEnvironment()
        {
            GameplayEnvironment environment = GameplayConfig.ResolveEnvironment(
                ReplayRunPurpose.ForLive,
                ReplayScore?.ScoreInfo,
                ignoreOffset: ReplayScore != null,
                ruleset: new BMSRuleset().RulesetInfo);

            EzEnumJudgeMode judgeMode = judgeRuleOverride?.Profile == BmsJudgeProfile.Iidx
                ? EzEnumJudgeMode.IIDX_HD
                : EzEnumJudgeMode.LR2_HD;

            return environment with { JudgeMode = judgeMode };
        }

        protected override Playfield CreatePlayfield() => new BmsLr2ManiaPlayfield(Beatmap.Stages);

        protected override void LoadComplete()
        {
            base.LoadComplete();
            restoreLr2TailJudgements(Beatmap.HitObjects);
            BmsStopScrollInstaller.Ensure(ScrollingInfo, ControlPoints, stopEvents);
        }

        /// <summary>
        /// Mania live binding replaces every tail judgement. EZ2AC and Malody use <see cref="MalodyTailJudgement"/>,
        /// which only accepts ignore results. LR2 long notes score on the tail with Perfect, Great, Good, Meh or Miss,
        /// so those tails must keep <see cref="ManiaJudgement"/>.
        /// </summary>
        private static void restoreLr2TailJudgements(IEnumerable<HitObject> hitObjects)
        {
            foreach (var hitObject in hitObjects)
            {
                if (hitObject is BmsManiaTailNote)
                    hitObject.SetJudgement(new ManiaJudgement());

                restoreLr2TailJudgements(hitObject.NestedHitObjects);
            }
        }

        protected override void Update()
        {
            base.Update();

            // A visualisation-method change rebuilds the framework algorithm; put the stop-aware one back.
            BmsStopScrollInstaller.Ensure(ScrollingInfo, ControlPoints, stopEvents);
        }
    }
}
