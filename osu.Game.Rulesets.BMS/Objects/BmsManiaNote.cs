// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Audio;
using osu.Game.Rulesets.BMS.Scoring;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Objects
{
    /// <summary>
    /// Mania note with BMS keySound samples and LR2 judgement windows attached.
    /// </summary>
    public class BmsManiaNote : Note, IBmsKeySoundProvider
    {
        public bool IsScratch { get; init; }

        public bool IsDoublePlay { get; init; }

        /// <summary>
        /// LR2-compatible judge percentage resolved from the chart's <c>#RANK</c> / <c>#DEFEXRANK</c> (EASY = 100).
        /// </summary>
        public int Lr2JudgePercent { get; set; } = BmsJudgeRankProfile.Lr2Compatible.NormalPercent;

        // 私有字段 + init 属性：对外仍是初始化后不可替换，但 Clone() 能给副本换上自己的列表。
        private List<HitSampleInfo> keySoundSamples = new List<HitSampleInfo>();

        public List<HitSampleInfo> KeySoundSamples
        {
            get => keySoundSamples;
            init => keySoundSamples = value;
        }

        IReadOnlyList<HitSampleInfo> IBmsKeySoundProvider.KeySoundSamples => KeySoundSamples;

        public override IList<HitSampleInfo> AuxiliarySamples => KeySoundSamples;

        protected override HitWindows CreateHitWindows() => new BmsHitWindows(Lr2JudgePercent, longNoteEnd: false, isScratch: IsScratch, isDoublePlay: IsDoublePlay);

        public override BmsManiaNote Clone()
        {
            var clone = (BmsManiaNote)base.Clone();

            // 元素是不可变的 HitSampleInfo，共享元素即可，但不能共享列表本身。
            clone.keySoundSamples = new List<HitSampleInfo>(keySoundSamples);

            return clone;
        }
    }
}
