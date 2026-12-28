// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BMS.Scoring
{
    public readonly record struct BmsJudgeCandidate(double StartTime, bool Judged = false, bool IsLongNote = false);

    /// <summary>
    /// Side-effect-free lane selection for chart-specific BMS rules. Candidates must be ordered
    /// by start time and contain only ordinary notes / long-note heads from one lane.
    /// </summary>
    public static class BmsJudgeSelector
    {
        public static int SelectPress(IReadOnlyList<BmsJudgeCandidate> candidates, double time, BmsJudgeWindows windows,
                                      EzEnumJudgePrecedence precedence = EzEnumJudgePrecedence.Combo)
        {
            if (windows.Style == BmsJudgeStyle.Iidx)
                return selectIidxCandidate(candidates, time, windows);

            int selected = -1;

            for (int i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                double offset = time - candidate.StartTime;

                if (!windows.IsWithinSearchWindow(offset))
                    continue;

                if (candidate.Judged && windows.JudgeRepeat(offset) == BmsJudge.None)
                    continue;

                // LR2 long-note heads do not accept late BAD. They remain available for timeout.
                if (!candidate.Judged && candidate.IsLongNote && windows.Style == BmsJudgeStyle.Lr2
                    && offset > windows.WindowFor(HitResult.Good, false))
                    continue;

                if (selected < 0)
                {
                    selected = i;
                    continue;
                }

                var previous = candidates[selected];
                double previousOffset = time - previous.StartTime;

                if (candidate.Judged)
                    continue;

                bool replace = previous.Judged || (precedence switch
                {
                    EzEnumJudgePrecedence.Combo => previousOffset > windows.Good && offset >= -windows.Good,
                    EzEnumJudgePrecedence.Duration => Math.Abs(offset) < Math.Abs(previousOffset),
                    _ => false,
                });

                if (replace)
                    selected = i;
            }

            return selected;
        }

        private static int selectIidxCandidate(IReadOnlyList<BmsJudgeCandidate> candidates, double time, BmsJudgeWindows windows)
        {
            int closestUnjudged = -1;
            double closestUnjudgedDistance = double.PositiveInfinity;

            for (int i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                double offset = time - candidate.StartTime;

                if (candidate.Judged || !windows.IsWithinSearchWindow(offset))
                    continue;

                double distance = Math.Abs(offset);

                if (distance < closestUnjudgedDistance)
                {
                    closestUnjudged = i;
                    closestUnjudgedDistance = distance;
                }
            }

            if (closestUnjudged >= 0)
                return closestUnjudged;

            int closestConsumed = -1;
            double closestConsumedDistance = double.PositiveInfinity;

            for (int i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                double offset = time - candidate.StartTime;

                if (!candidate.Judged || windows.JudgeRepeat(offset) == BmsJudge.None)
                    continue;

                double distance = Math.Abs(offset);

                if (distance < closestConsumedDistance)
                {
                    closestConsumed = i;
                    closestConsumedDistance = distance;
                }
            }

            return closestConsumed;
        }

        /// <summary>
        /// Writes LR2's additional BAD targets in chronological order. Does not mutate notes
        /// or keep a cross-input penalty flag. The main target must be selected first.
        /// </summary>
        public static void CollectAdditionalBad(IReadOnlyList<BmsJudgeCandidate> candidates, int selected, double time,
                                                BmsJudgeWindows windows, List<int> destination)
        {
            destination.Clear();

            if (windows.Style != BmsJudgeStyle.Lr2 || selected < 0 || selected >= candidates.Count)
                return;

            var target = candidates[selected];
            BmsJudge mainJudge = target.Judged ? windows.JudgeRepeat(time - target.StartTime) : windows.JudgePress(time - target.StartTime);

            if (mainJudge == BmsJudge.None)
                return;

            bool onlyEarlier = mainJudge != BmsJudge.Bad || target.IsLongNote;
            bool skipLeadingHolds = true;

            for (int i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];

                if (i == selected || candidate.Judged || windows.JudgePress(time - candidate.StartTime) != BmsJudge.Bad)
                    continue;

                bool earlier = candidate.StartTime < target.StartTime;

                if (onlyEarlier && !earlier)
                    continue;

                if (skipLeadingHolds && earlier && candidate.IsLongNote)
                    continue;

                skipLeadingHolds = false;
                destination.Add(i);
            }
        }
    }
}
