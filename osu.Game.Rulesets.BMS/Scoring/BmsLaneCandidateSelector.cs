// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.BMS.Configuration;

namespace osu.Game.Rulesets.BMS.Scoring
{
    /// <summary>
    /// A same-lane unjudged candidate note evaluated on a key press.
    /// </summary>
    public readonly record struct BmsLaneCandidate(
        int Id,
        double NoteTime,
        bool IsLongNote,
        double GoodEarlyWindow,
        double GoodLateWindow,
        double BadEarlyWindow,
        double BadLateWindow);

    /// <summary>
    /// Same-lane candidate selection (reusing <see cref="EzEnumJudgePrecedence"/>) and
    /// lr2oraja <c>JudgeManager.MultiBadCollector</c> incidental BAD collection.
    /// </summary>
    public static class BmsLaneCandidateSelector
    {
        /// <summary>
        /// Resolves the effective candidate selection precedence for the active play mode.
        /// Fixed arcade timing always selects the nearest candidate by absolute timing offset.
        /// </summary>
        public static EzEnumJudgePrecedence ResolvePrecedence(BmsPlayMode playMode, EzEnumJudgePrecedence configuredPrecedence)
            => playMode == BmsPlayMode.IIDX ? EzEnumJudgePrecedence.Duration : configuredPrecedence;

        /// <summary>
        /// Selects the primary candidate from time-ordered same-lane unjudged candidates using
        /// <see cref="EzEnumJudgePrecedence"/> (matching lr2oraja Combo / Duration / Lowest).
        /// </summary>
        public static BmsLaneCandidate? SelectPrimary(
            IReadOnlyList<BmsLaneCandidate> candidates,
            double inputTime,
            EzEnumJudgePrecedence precedence)
        {
            if (candidates.Count == 0)
                return null;

            List<BmsLaneCandidate> ordered = candidates.OrderBy(c => c.NoteTime).ToList();
            BmsLaneCandidate selected = ordered[0];

            for (int i = 1; i < ordered.Count; i++)
            {
                BmsLaneCandidate next = ordered[i];

                if (shouldReplace(selected, next, inputTime, precedence))
                    selected = next;
            }

            return selected;
        }

        private static bool shouldReplace(
            BmsLaneCandidate current,
            BmsLaneCandidate next,
            double inputTime,
            EzEnumJudgePrecedence precedence)
        {
            double currentOffset = inputTime - current.NoteTime;
            double nextOffset = inputTime - next.NoteTime;

            switch (precedence)
            {
                case EzEnumJudgePrecedence.Earliest:
                    return false;

                case EzEnumJudgePrecedence.Duration:
                    return Math.Abs(nextOffset) < Math.Abs(currentOffset);

                case EzEnumJudgePrecedence.Combo:
                default:
                    // LR2 Combo algorithm: replace A with B when A is strictly past its GOOD late boundary
                    // and B has entered its GOOD early boundary.
                    return currentOffset > current.GoodLateWindow && nextOffset >= -next.GoodEarlyWindow;
            }
        }

        /// <summary>
        /// Collects incidental BAD candidates on the same key press, matching lr2oraja <c>JudgeManager.MultiBadCollector</c>:
        /// <list type="number">
        /// <item><description>Keep only candidates in the BAD zone (outside GOOD) and remove primary target <paramref name="primary"/>.</description></item>
        /// <item><description>Order ascending by note time.</description></item>
        /// <item><description>If <paramref name="primary"/> is not BAD or is a long note, keep only candidates strictly earlier than <paramref name="primary"/>.</description></item>
        /// <item><description>Strip any leading prefix of long-note candidates strictly earlier than <paramref name="primary"/>.</description></item>
        /// </list>
        /// </summary>
        public static IReadOnlyList<BmsLaneCandidate> CollectMultiBads(
            IReadOnlyList<BmsLaneCandidate> candidates,
            BmsLaneCandidate primary,
            double inputTime)
        {
            var result = new List<BmsLaneCandidate>();

            for (int i = 0; i < candidates.Count; i++)
            {
                BmsLaneCandidate c = candidates[i];
                if (c.Id == primary.Id)
                    continue;

                if (isInBadOnlyZone(c, inputTime))
                    result.Add(c);
            }

            if (result.Count == 0)
                return result;

            result.Sort((a, b) => a.NoteTime.CompareTo(b.NoteTime));

            bool primaryIsBad = isInBadOnlyZone(primary, inputTime);
            if (!primaryIsBad || primary.IsLongNote)
                result.RemoveAll(c => c.NoteTime >= primary.NoteTime);

            int stripCount = 0;
            while (stripCount < result.Count && result[stripCount].IsLongNote && result[stripCount].NoteTime < primary.NoteTime)
                stripCount++;

            if (stripCount > 0)
                result.RemoveRange(0, stripCount);

            return result;
        }

        private static bool isInBadOnlyZone(BmsLaneCandidate candidate, double inputTime)
        {
            double offset = inputTime - candidate.NoteTime;
            bool inBad = offset >= -candidate.BadEarlyWindow && offset <= candidate.BadLateWindow;
            if (!inBad)
                return false;

            bool inGood = offset >= -candidate.GoodEarlyWindow && offset <= candidate.GoodLateWindow;
            return !inGood;
        }
    }
}