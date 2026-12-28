// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>Judge profile supplied by a caller to override the default chart-driven LR2 rules.</summary>
    public enum BmsJudgeProfile
    {
        Lr2,
        Iidx,
    }

    /// <summary>Long-note family selected by a caller. The default BMS route uses classic LN.</summary>
    public enum BmsLongNoteProfile
    {
        LongNote = 1,
        ChargeNote = 2,
        HellChargeNote = 3,
    }

    /// <summary>
    /// Optional caller-selected judge profile. The default gameplay path does not create one:
    /// it uses LR2 and the chart's <c>#RANK</c> / <c>#DEFEXRANK</c>. A future caller can apply a profile
    /// to a converted Mania beatmap before judgement; this API has no UI or config source.
    /// </summary>
    public sealed class BmsJudgeRuleOverride
    {
        public BmsJudgeProfile Profile { get; }

        /// <summary>Optional fixed LR2 percentage; null preserves each object's chart-derived percentage.</summary>
        public int? Lr2JudgePercent { get; }

        public IidxInputType IidxInputType { get; }
        public BmsLongNoteProfile? LongNoteProfile { get; }

        public BmsJudgeRuleOverride(BmsJudgeProfile profile, int? lr2JudgePercent = null, IidxInputType iidxInputType = IidxInputType.Key, BmsLongNoteProfile? longNoteProfile = null)
        {
            if (!Enum.IsDefined(profile))
                throw new ArgumentOutOfRangeException(nameof(profile));

            if (lr2JudgePercent.HasValue)
                ArgumentOutOfRangeException.ThrowIfNegative(lr2JudgePercent.Value);

            if (!Enum.IsDefined(iidxInputType))
                throw new ArgumentOutOfRangeException(nameof(iidxInputType));

            if (longNoteProfile.HasValue && !Enum.IsDefined(longNoteProfile.Value))
                throw new ArgumentOutOfRangeException(nameof(longNoteProfile));

            Profile = profile;
            Lr2JudgePercent = lr2JudgePercent;
            IidxInputType = iidxInputType;
            LongNoteProfile = longNoteProfile;
        }

        /// <summary>
        /// Applies this caller-selected profile to every BMS hit window in a chart before judgement begins.
        /// No application path calls this today; a future caller may pass its own selection here.
        /// <para>LongNoteProfile is reserved for future CN/HCN routing; the default remains classic LN.</para>
        /// </summary>
        public void ApplyTo(ManiaBeatmap beatmap)
        {
            ArgumentNullException.ThrowIfNull(beatmap);

            foreach (var hitObject in beatmap.HitObjects)
                applyRecursive(hitObject);
        }

        private void applyRecursive(HitObject hitObject)
        {
            if (hitObject.HitWindows is BmsLr2HitWindows windows)
                windows.SetJudgeRuleOverride(this);

            foreach (var nested in hitObject.NestedHitObjects)
                applyRecursive(nested);
        }
    }
}
