// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.UI
{
    /// <summary>
    /// Mania note drawable for BMS notes on the ManiaCompatibility route. Behaves like <see cref="DrawableNote"/>,
    /// and lets the column apply an incidental lr2oraja multi-BAD judgement.
    /// </summary>
    internal partial class BmsLr2DrawableManiaNote : DrawableNote
    {
        public BmsLr2DrawableManiaNote()
        {
        }

        public BmsLr2DrawableManiaNote(Note hitObject)
            : base(hitObject)
        {
        }

        /// <summary>
        /// Judges this note as BAD because another note on the same lane was the primary target of the press.
        /// </summary>
        internal void ApplyIncidentalBad()
        {
            if (!Judged)
                ApplyResult(BmsLr2LongNoteRules.ApplyJudgementResult, HitResult.Meh);
        }
    }
}