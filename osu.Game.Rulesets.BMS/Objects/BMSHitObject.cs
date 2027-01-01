// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Objects
{
    /// <summary>
    /// Base class for all BMS hit objects.
    /// </summary>
    public abstract class BMSHitObject : HitObject, IHasColumn
    {
        private HitObjectProperty<int> column;

        public Bindable<int> ColumnBindable => column.Bindable;

        /// <summary>
        /// The column (lane) this hit object is in.
        /// </summary>
        public virtual int Column
        {
            get => column.Value;
            set => column.Value = value;
        }

        /// <summary>
        /// Whether this is a scratch lane note.
        /// </summary>
        public bool IsScratch { get; set; }

        /// <summary>
        /// Whether this hit object belongs to a double-play chart.
        /// </summary>
        public bool IsDoublePlay { get; set; }

        /// <summary>
        /// LR2-compatible judge percentage resolved from the chart's <c>#RANK</c> / <c>#DEFEXRANK</c> (EASY = 100).
        /// Copied from the source <see cref="Beatmaps.BMSBeatmap"/> by the converter, since the converted beatmap is not a BMSBeatmap.
        /// </summary>
        public int Lr2JudgePercent { get; set; } = Scoring.BmsJudgeRankProfile.Lr2Compatible.NormalPercent;

        /// <inheritdoc />
        /// <remarks>Borrows osu mania Ez hit-mode / window tables (<see cref="ManiaHitWindows"/>) via <c>ManiaWindowBaker</c> at binding time; no bespoke BMS skin timing. 转换期不读全局 JudgeMode（会被烘焙覆盖）。</remarks>
        protected override HitWindows CreateHitWindows() => new BmsHitWindows(Lr2JudgePercent, longNoteEnd: this is BMSHoldNoteTail, isScratch: IsScratch, isDoublePlay: IsDoublePlay);
    }
}
