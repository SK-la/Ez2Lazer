// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Objects;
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
        public BmsDrawableManiaRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
            : base(ruleset, beatmap, mods)
        {
        }

        private IReadOnlyList<BmsStopEvent>? stopEvents => (Beatmap as BmsManiaBeatmap)?.StopEvents;

        protected override Playfield CreatePlayfield() => new BmsLr2ManiaPlayfield(Beatmap.Stages, (Beatmap as BmsManiaBeatmap)?.MineNotes);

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
                if (hitObject is BmsManiaTailNote || hitObject is BmsManiaHeadNote { LongNoteMode: not BmsLongNoteMode.LongNote })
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
