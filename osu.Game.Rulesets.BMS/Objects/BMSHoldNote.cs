// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Objects
{
    /// <summary>
    /// A long note (hold note) in BMS.
    /// </summary>
    public class BMSHoldNote : BMSHitObject, IHasDuration
    {
        public double EndTime
        {
            get => StartTime + Duration;
            set => Duration = value - StartTime;
        }

        public double Duration { get; set; }

        /// <summary>
        /// Explicit chart long-note type (0 = unspecified / use player setting, 1 = LN, 2 = CN, 3 = HCN).
        /// </summary>
        public int ExplicitLnMode { get; set; }

        /// <summary>
        /// The head of the hold note.
        /// </summary>
        public BMSHoldNoteHead? Head { get; private set; }

        /// <summary>
        /// The tail of the hold note.
        /// </summary>
        public BMSHoldNoteTail? Tail { get; private set; }

        /// <summary>
        /// The body of the hold note.
        /// </summary>
        public BMSHoldNoteBody? Body { get; private set; }

        protected override void CreateNestedHitObjects(CancellationToken cancellationToken)
        {
            base.CreateNestedHitObjects(cancellationToken);

            AddNested(Head = new BMSHoldNoteHead
            {
                StartTime = StartTime,
                Column = Column,
                IsScratch = IsScratch,
                IsDoublePlay = IsDoublePlay,
                Samples = Samples,
                Lr2JudgePercent = Lr2JudgePercent,
            });

            AddNested(Body = new BMSHoldNoteBody
            {
                StartTime = StartTime,
                Column = Column,
                IsScratch = IsScratch,
                IsDoublePlay = IsDoublePlay,
                Duration = Duration,
            });

            AddNested(Tail = new BMSHoldNoteTail
            {
                StartTime = EndTime,
                Column = Column,
                IsScratch = IsScratch,
                IsDoublePlay = IsDoublePlay,
                Lr2JudgePercent = Lr2JudgePercent,
            });
        }

        public override Judgement CreateJudgement() => new IgnoreJudgement();

        protected override HitWindows CreateHitWindows() => HitWindows.Empty;
    }

    /// <summary>
    /// The head of a BMS hold note. Under LR2 LNTYPE_LONGNOTE semantics, the head captures the initial
    /// press timing without emitting a separate score judgement; the single judgement is emitted at the tail.
    /// </summary>
    public class BMSHoldNoteHead : BMSNote
    {
        public override Judgement CreateJudgement() => new IgnoreJudgement();
    }

    /// <summary>
    /// The body of a BMS hold note.
    /// </summary>
    public class BMSHoldNoteBody : BMSHitObject, IHasDuration
    {
        public double EndTime
        {
            get => StartTime + Duration;
            set => Duration = value - StartTime;
        }

        public double Duration { get; set; }

        /// <summary>
        /// Explicit chart long-note type (0 = unspecified / use player setting, 1 = LN, 2 = CN, 3 = HCN).
        /// </summary>
        public int ExplicitLnMode { get; set; }

        public override Judgement CreateJudgement() => new IgnoreJudgement();

        protected override HitWindows CreateHitWindows() => HitWindows.Empty;
    }

    /// <summary>
    /// The tail of a BMS hold note.
    /// </summary>
    public class BMSHoldNoteTail : BMSNote
    {
        public override Judgement CreateJudgement() => new Judgement();
    }
}

