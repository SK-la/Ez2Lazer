// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;

namespace osu.Game.Rulesets.BMS.Scoring
{
    public enum BmsLongNoteType
    {
        LongNote,
        ChargeNote,
        HellChargeNote,
    }

    /// <summary>
    /// A combined LN result uses Head only. CN / HCN emit Head and Tail independently.
    /// None means no new result; KPoor does not consume a head or open a hold.
    /// </summary>
    public readonly record struct BmsHoldJudgement(BmsJudge Head, BmsJudge Tail, double Offset);

    /// <summary>
    /// Per-long-note rules shared by BMS JM callers. Returns results without dispatching them
    /// to drawables, scoring or health processors. Each head / tail can settle only once.
    /// </summary>
    public sealed class BmsHoldState
    {
        public BmsJudgeWindows Windows { get; }
        public BmsLongNoteType Type { get; }
        public double StartTime { get; }
        public double EndTime { get; }
        public bool HeadJudged { get; private set; }
        public bool TailJudged { get; private set; }
        public bool Holding { get; private set; }

        private BmsJudge headJudge;
        private double headOffset;
        private double? pendingRelease;
        private bool successfulTail;

        public BmsHoldState(BmsJudgeWindows windows, BmsLongNoteType type, double startTime, double endTime)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(endTime, startTime);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((int)type, (int)BmsLongNoteType.HellChargeNote);

            if (windows.Style == BmsJudgeStyle.Iidx && type == BmsLongNoteType.LongNote)
                throw new ArgumentException("IIDX uses charge notes, not combined LR2 long notes.", nameof(type));

            Windows = windows;
            Type = type;
            StartTime = startTime;
            EndTime = endTime;
        }

        public BmsHoldJudgement Press(double time)
        {
            if (HeadJudged)
            {
                // Cancellation is only possible before Advance commits a pending release.
                if (pendingRelease.HasValue && !TailJudged)
                {
                    pendingRelease = null;
                    Holding = true;
                }

                return default;
            }

            double offset = time - StartTime;
            BmsJudge judge = Windows.JudgePress(offset);

            if (judge is BmsJudge.None or BmsJudge.KPoor)
                return new BmsHoldJudgement(judge, BmsJudge.None, offset);

            if (Windows.Style == BmsJudgeStyle.Lr2 && !Windows.CanBeginHold(offset))
                return default;

            HeadJudged = true;
            headJudge = judge;
            headOffset = offset;
            Holding = Windows.CanBeginHold(offset);

            if (!Holding)
                TailJudged = true;

            return Type == BmsLongNoteType.LongNote ? default : new BmsHoldJudgement(judge, BmsJudge.None, offset);
        }

        public BmsHoldJudgement Release(double time)
        {
            if (!Holding || TailJudged)
                return default;

            Holding = false;
            BmsJudge judge = Windows.JudgeRelease(time - EndTime);

            if (Windows.Style == BmsJudgeStyle.Lr2 && judge is (BmsJudge.Bad or BmsJudge.Poor) && time < EndTime)
            {
                pendingRelease = time;
                return default;
            }

            return finish(judge, time - EndTime);
        }

        /// <summary>
        /// Flushes pending releases (default margin zero), automatic LN completion and misses.
        /// A press before this call can cancel an uncommitted release, never a settled result.
        /// Callers must process inputs in order and advance before accepting later inputs.
        /// </summary>
        public BmsHoldJudgement Advance(double time, double releaseMargin = 0)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(releaseMargin);

            if (!HeadJudged && Windows.IsPastMissWindow(time - StartTime))
            {
                HeadJudged = true;
                TailJudged = true;
                return new BmsHoldJudgement(BmsJudge.Poor,
                    Type != BmsLongNoteType.LongNote && Windows.Style == BmsJudgeStyle.Lr2 ? BmsJudge.Poor : BmsJudge.None,
                    time - StartTime);
            }

            if (!HeadJudged || TailJudged)
                return default;

            if (pendingRelease is { } release && time >= release + releaseMargin)
                return finish(Windows.JudgeRelease(release - EndTime), release - EndTime);

            if (Windows.Style == BmsJudgeStyle.Lr2 && Type == BmsLongNoteType.LongNote && Holding && time > EndTime)
                return finish(BmsJudge.Perfect, headOffset);

            if (Type != BmsLongNoteType.LongNote && Windows.IsPastMissWindow(time - EndTime))
                return finish(BmsJudge.Poor, time - EndTime);

            return default;
        }

        public bool IsHcnActive(double time)
            => Type == BmsLongNoteType.HellChargeNote && time >= StartTime && time < EndTime;

        /// <summary>
        /// A valid release recovers through the remaining body; after a bad release only a
        /// repress restores gauge recovery. Head and tail outcomes are never reopened.
        /// </summary>
        public bool IsHcnRecovering(double time, bool lanePressed)
            => IsHcnActive(time) && (successfulTail || lanePressed);

        private BmsHoldJudgement finish(BmsJudge tailJudge, double offset)
        {
            TailJudged = true;
            Holding = false;
            pendingRelease = null;
            successfulTail = tailJudge == BmsJudge.Perfect;

            if (Type != BmsLongNoteType.LongNote)
                return new BmsHoldJudgement(BmsJudge.None, tailJudge, offset);

            BmsJudge result = (BmsJudge)Math.Min(Math.Max((int)headJudge, (int)tailJudge), (int)BmsJudge.Bad);
            double combinedOffset = Math.Abs(headOffset) > Math.Abs(offset) ? headOffset : offset;
            return new BmsHoldJudgement(result, BmsJudge.None, combinedOffset);
        }
    }

    /// <summary>
    /// None is no tick. GaugeJudge specifies the gauge delta to use; CountKPoor requests one
    /// extra POOR statistic only. No tick adds a note, combo or EX score.
    /// </summary>
    public readonly record struct BmsHcnTick(BmsJudge GaugeJudge, double Multiplier, bool CountKPoor);

    /// <summary>
    /// HCN tick scheduling only. Call while the body is active and reset at its end. Call IIDX
    /// with the recovery state before this frame's repress transition, then update that state.
    /// </summary>
    public sealed class BmsHcnTickState
    {
        private double balance;
        private long lastFrame = -1;

        public void Reset()
        {
            balance = 0;
            lastFrame = -1;
        }

        public BmsHcnTick AdvanceLr2(double elapsed, bool recovering)
        {
            if (!double.IsFinite(elapsed))
                throw new ArgumentOutOfRangeException(nameof(elapsed));

            ArgumentOutOfRangeException.ThrowIfNegative(elapsed);
            balance += recovering ? elapsed : -elapsed;

            if (balance > 200)
            {
                balance -= 200;
                return new BmsHcnTick(BmsJudge.Great, 0.5, false);
            }

            if (balance < -200)
            {
                balance += 200;
                return new BmsHcnTick(BmsJudge.Bad, 0.5, false);
            }

            return default;
        }

        public BmsHcnTick AdvanceIidx(long globalFrame, bool recovering)
        {
            if (globalFrame < 0 || globalFrame == lastFrame)
                return default;

            lastFrame = globalFrame;

            if (globalFrame % 8 != 0)
                return default;

            return new BmsHcnTick(recovering ? BmsJudge.Perfect : BmsJudge.Bad, 1, !recovering);
        }
    }
}
