// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Audio;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.Judgements;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Objects
{
    /// <summary>
    /// Mania hold note with BMS keySound samples and LR2 judgement windows attached.
    /// </summary>
    public class BmsManiaHoldNote : HoldNote, IBmsKeySoundProvider
    {
        public bool IsScratch { get; init; }

        public bool IsDoublePlay { get; init; }

        /// <summary>
        /// LR2-compatible judge percentage resolved from the chart's <c>#RANK</c> / <c>#DEFEXRANK</c> (EASY = 100).
        /// </summary>
        public int Lr2JudgePercent { get; set; } = BmsJudgeRankProfile.Lr2Compatible.NormalPercent;

        public BmsLongNoteMode LongNoteMode { get; set; } = BmsLongNoteMode.LongNote;

        // 私有字段 + init 属性：对外仍是初始化后不可替换，但 Clone() 能给副本换上自己的列表。
        private List<HitSampleInfo> keySoundSamples = new List<HitSampleInfo>();

        public List<HitSampleInfo> KeySoundSamples
        {
            get => keySoundSamples;
            init => keySoundSamples = value;
        }

        IReadOnlyList<HitSampleInfo> IBmsKeySoundProvider.KeySoundSamples => KeySoundSamples;

        public override IList<HitSampleInfo> AuxiliarySamples => KeySoundSamples;

        /// <summary>
        /// LR2 long notes are judged once, on the tail. EZ2AC tick generation would add judgements that the
        /// BMS hold drawable never applies, so the score processor would never see the play as complete.
        /// </summary>
        public override void EnsureEz2AcTicks(CancellationToken cancellationToken = default)
        {
        }

        protected override void CreateNestedHitObjects(CancellationToken cancellationToken)
        {
            NodeSamples ??= CreateDefaultNodeSamples(this);

            AddNested(Head = new BmsManiaHeadNote
            {
                StartTime = StartTime,
                Column = Column,
                IsScratch = IsScratch,
                IsDoublePlay = IsDoublePlay,
                Samples = GetNodeSamples(0),
                Lr2JudgePercent = Lr2JudgePercent,
                LongNoteMode = LongNoteMode,
            });

            AddNested(Tail = new BmsManiaTailNote
            {
                StartTime = EndTime,
                Column = Column,
                IsScratch = IsScratch,
                IsDoublePlay = IsDoublePlay,
                Samples = GetNodeSamples(NodeSamples.Count - 1),
                Lr2JudgePercent = Lr2JudgePercent,
                LongNoteMode = LongNoteMode,
            });

            AddNested(Body = new HoldNoteBody
            {
                StartTime = StartTime,
                Column = Column,
                Duration = Duration,
            });
        }

        public override BmsManiaHoldNote Clone()
        {
            var clone = (BmsManiaHoldNote)base.Clone();

            // 元素是不可变的 HitSampleInfo，共享元素即可，但不能共享列表本身。
            clone.keySoundSamples = new List<HitSampleInfo>(keySoundSamples);

            return clone;
        }
    }

    public class BmsManiaHeadNote : HeadNote
    {
        public bool IsScratch { get; init; }

        public bool IsDoublePlay { get; init; }

        public int Lr2JudgePercent { get; set; } = BmsJudgeRankProfile.Lr2Compatible.NormalPercent;

        public BmsLongNoteMode LongNoteMode { get; set; } = BmsLongNoteMode.LongNote;

        // Classic long note scores once at the end; the head only records the press.
        public override Judgement CreateJudgement() => LongNoteMode == BmsLongNoteMode.LongNote ? new IgnoreJudgement() : new ManiaJudgement();

        protected override HitWindows CreateHitWindows() => new BmsHitWindows(Lr2JudgePercent, longNoteEnd: false, isScratch: IsScratch, isDoublePlay: IsDoublePlay);
    }

    public class BmsManiaTailNote : TailNote
    {
        public bool IsScratch { get; init; }

        public bool IsDoublePlay { get; init; }

        public int Lr2JudgePercent { get; set; } = BmsJudgeRankProfile.Lr2Compatible.NormalPercent;

        public BmsLongNoteMode LongNoteMode { get; set; } = BmsLongNoteMode.LongNote;

        protected override HitWindows CreateHitWindows() => new BmsHitWindows(Lr2JudgePercent, longNoteEnd: true, isScratch: IsScratch, isDoublePlay: IsDoublePlay);

        public override double MaximumJudgementOffset => HitWindows.WindowFor(HitResult.Miss);
    }
}
