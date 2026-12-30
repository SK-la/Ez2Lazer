// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.EzCurrentHitObject;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using static osu.Game.Rulesets.Mania.EzMania.ReplayJudge.ManiaColumnSimulator;

namespace osu.Game.Rulesets.Mania.EzMania.ReplayJudge
{
    internal static class ManiaReplaySessionSimulator
    {
        /// <summary>被动结算表项类型：区分常规被动 Miss 与 classic 长条到点判尾。</summary>
        private enum AutoMissKind
        {
            Default = 0,

            /// <summary>classic 长条到点判尾——已松手档（仅在未按住时生效）。</summary>
            ClassicTailReleased = 1,

            /// <summary>classic 长条到点判尾——仍按住档（兜住已松手档被跳过的情况）。</summary>
            ClassicTailHeld = 2,

            /// <summary>classic 长条断连档：过 <c>StartTime + HitWindow50</c> 仍从未按下时补一次 Body 断连。</summary>
            ClassicHoldBreak = 3,
        }

        /// <summary>
        /// classic 长条到点判尾所需策略与状态；非 classic 模式为 <c>null</c>，此时走常规被动 Miss。
        /// </summary>
        private sealed class ClassicTailSettleContext
        {
            public IManiaHoldJudgementStrategy HoldStrategy { get; init; } = null!;

            public Dictionary<HoldNote, StableClassicHoldState> HoldStates { get; init; } = null!;

            public Dictionary<HeadNote, bool> HeadWasHit { get; init; } = null!;

            public Dictionary<HeadNote, HoldNote> HoldByHead { get; init; } = null!;

            public Dictionary<TailNote, HeadNote> HeadByTail { get; init; } = null!;
        }

        // TODO(Ez live stable 影子)：把 Simulate 改成可推进的 Session 引擎。
        //
        // 动机：Simulate 是整段批处理——autoMissQueue 从完整 inputData.SortedFrameTimes 一次建表，
        // autoMissCursor 单调推进，无法中途停。HUD 想在非 stable 档用「同一份实现」实时算 stable，
        // 只能让它可推进；否则会出现第三份「这次按键命中哪个物件」的逻辑
        // （live 用 ManiaLaneController.SelectPressEntry，Session 用自己的游标）。
        //
        // 改造面：主循环体（含 processInputEvent 局部函数）抽成方法、局部游标提成字段。至少涉及
        // headWasHit、keyHeldByColumn、activeHoldByColumn、ez2AcHoldStates、judgedTicks、autoMissQueue、
        // autoMissCursor 与 O2 BPM 缓存（O2JudgeModeExtension 的调用点）。
        //
        // 对外形态：AdvanceTo(double time) / ApplyInput(...) / ApplyFinalResult()，外加 rewind 用的
        // ResetTo(double time) 或快照机制（现在是整盘重跑，live 后退必须能回退）。
        //
        // 最大障碍是 autoMissQueue：批处理从完整帧钟一次建表，增量要么按 deadline 入堆，要么允许「已建部分 + 追加」。
        //
        // 安全护栏：保留 Simulate 作为薄包装（循环调用上述方法），让现有全部审计 / parity 测试
        // 直接成为重构的回归证据，而不是靠承诺。
        //
        // 接线点：改造完成后 ManiaScoreProcessor 把 IStableScoreSource 的转发目标换成引擎输出，
        // StableAvailable 恒为 true；HUD 无需改动。
        //
        // 验收：曲终时引擎结果与整段 Simulate 逐字段相等；单事件摊还 O(1)；一次游玩内不重复构造谱面副本。
        internal static void Simulate(
            IBeatmap beatmap,
            IGameplayEnvironment environment,
            Dictionary<int, List<LaneTargetState>> pressColumns,
            Dictionary<int, List<LaneTargetState>> releaseColumns,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<TailNote, HeadNote> headByTail,
            IManiaNoteJudgementStrategy noteStrategy,
            IManiaHoldJudgementStrategy holdStrategy,
            ScoreProcessor scoreProcessor,
            double gameplayRate,
            ManiaReplayInputData inputData,
            ManiaReplayTimelineRecorder? timelineRecorder,
            CancellationToken cancellationToken)
        {
            bool pillModeEnabled = environment.HealthMode.ToString().Contains("O2Jam");
            var bms = noteStrategy as BmsJudgeModeJudgement;
            var judgementRound = createJudgementRound(environment, beatmap);
            bool poorEnabled = judgementRound.PoorEnabled;

            var hitWindowHelper = new JudgeModeHelper(environment.JudgeMode)
            {
                OverallDifficulty = beatmap.Difficulty.OverallDifficulty,
                BPM = resolveSimulationBpm(beatmap, 0, environment.JudgeMode),
            };

            var headWasHit = new Dictionary<HeadNote, bool>();
            var keyHeldByColumn = new Dictionary<int, bool>();
            var activeHoldByColumn = new Dictionary<int, HeadNote>();
            var ez2AcHoldStates = new Dictionary<HoldNote, Ez2AcHoldState>();
            var classicHoldStates = new Dictionary<HoldNote, StableClassicHoldState>();
            var judgedTicks = new HashSet<HoldNoteTick>();

            // stable 原生 classic：LN 头不出判定，尾判要用「最近按下 / 首次有效松开」而不是触发本次判定的那次边沿。
            bool stableClassic = StableClassicJudgeModeJudgement.IsSelected(environment.JudgeMode);

            // 对齐局内 Column.ProcessAutoMiss：越过 late miss 边界立刻被动 Miss，
            // 否则未命中会拖到 end-sweep，中段 combo 不断 → MaxCombo 虚高。
            var autoMissQueue = buildAutoMissQueue(pressColumns, releaseColumns, environment.JudgeMode, inputData.SortedFrameTimes, headByTail);
            int autoMissCursor = 0;

            // classic 持有期连击增量：stable 的 Holding 挂在帧循环上，逐帧消费 replay 帧钟。
            int classicComboFrameCursor = 0;

            var classicTailSettle = stableClassic
                ? new ClassicTailSettleContext
                {
                    HoldStrategy = holdStrategy,
                    HoldStates = classicHoldStates,
                    HeadWasHit = headWasHit,
                    HoldByHead = holdByHead,
                    HeadByTail = headByTail,
                }
                : null;

            // 持有期连击增量只改连击计数，需要 mania 计分器承载（Lazer 计分器无此语义）。
            ManiaScoreProcessor? classicComboProcessor = stableClassic ? scoreProcessor as ManiaScoreProcessor : null;

            foreach (var input in inputData.SortedEvents)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // 帧钟推进必须先于同刻的被动结算：结算会摘掉「仍在按住」的持有态，
                // 而 stable 的 Holding 只看 LN 自身状态与该列按键，帧钟一旦被结算抢跑，整段长按会丢格。
                if (stableClassic)
                {
                    applyClassicHoldComboTicksUpTo(
                        input.Time,
                        inputData.SortedFrameTimes,
                        ref classicComboFrameCursor,
                        keyHeldByColumn,
                        activeHoldByColumn,
                        holdByHead,
                        classicHoldStates,
                        classicComboProcessor,
                        gameplayRate,
                        timelineRecorder,
                        endExclusive: true);
                }

                // 间隙内到期的被动 Miss 必须先于本次按键生效（否则 MaxCombo 会跨过空窗继续涨）。
                // 与局内同帧「先输入、后 UpdateAfterChildren.ProcessAutoMiss」对齐：本帧 =t 的到期留到输入之后。
                applyAutoMissesUpTo(
                    input.Time,
                    autoMissQueue,
                    ref autoMissCursor,
                    holdByHead,
                    headByTail,
                    activeHoldByColumn,
                    scoreProcessor,
                    gameplayRate,
                    environment.JudgeMode,
                    timelineRecorder,
                    classicTailSettle,
                    endExclusive: true);

                bool wasHoldingBeforeEvent = keyHeldByColumn.TryGetValue(input.Column, out bool held) && held;

                // 任意 continue 都不得跳过「输入后 auto-miss」，否则同帧到期尾/头会拖到下一事件，配对漂移。
                try
                {
                    processInputEvent();
                }
                finally
                {
                    // 同帧顺序：输入 → 帧钟 → 结算。
                    if (stableClassic)
                    {
                        applyClassicHoldComboTicksUpTo(
                            input.Time,
                            inputData.SortedFrameTimes,
                            ref classicComboFrameCursor,
                            keyHeldByColumn,
                            activeHoldByColumn,
                            holdByHead,
                            classicHoldStates,
                            classicComboProcessor,
                            gameplayRate,
                            timelineRecorder);
                    }

                    applyAutoMissesUpTo(
                        input.Time,
                        autoMissQueue,
                        ref autoMissCursor,
                        holdByHead,
                        headByTail,
                        activeHoldByColumn,
                        scoreProcessor,
                        gameplayRate,
                        environment.JudgeMode,
                        timelineRecorder,
                        classicTailSettle,
                        endExclusive: false);
                }

                void processInputEvent()
                {
                    // 局内：Column 路由 apply 失败时 columnRoutedPressTarget 仍为 null，Hold.OnPressed 可重臂。
                    // Session 在「选中候选但未 Apply」的 return 路径上必须同样重臂，不能只在 candidates 空时做。
                    bool pressRouteApplied = false;

                    try
                    {
                        processInputEventCore(ref pressRouteApplied);
                    }
                    finally
                    {
                        if (input.IsPress
                            && !pressRouteApplied
                            && !activeHoldByColumn.ContainsKey(input.Column)
                            && pressColumns.TryGetValue(input.Column, out var rearmLaneStates))
                        {
                            tryRearmActiveHold(
                                input.Column,
                                input.Time,
                                rearmLaneStates,
                                releaseColumns,
                                holdByHead,
                                holdStrategy,
                                activeHoldByColumn,
                                stableClassic ? classicHoldStates : null);
                        }
                    }
                }

                void processInputEventCore(ref bool pressRouteApplied)
                {
                    // Drawable：同帧先 Update tick 再（或交错）处理按键。
                    // 松手：先结算 <t 的持有 tick，再松，再结算 =t 为 Miss。
                    // 重按：先结算 <=t（仍为 Broken）为 Miss，再 Recover，避免 =t 被算进涨 combo。
                    applyEz2AcTicksUpTo(
                        input.Time,
                        environment,
                        holdByHead,
                        headWasHit,
                        keyHeldByColumn,
                        ez2AcHoldStates,
                        judgedTicks,
                        scoreProcessor,
                        gameplayRate,
                        timelineRecorder,
                        endExclusive: true);

                    if (!input.IsPress)
                    {
                        keyHeldByColumn[input.Column] = false;

                        // stable classic：有效松开时间只在「不早于 EndTime - HitWindow50」的松手时写入；
                        // 更早的松手只标断连（尾档按断连标志封顶），不更新有效松开时间。
                        if (stableClassic && activeHoldByColumn.TryGetValue(input.Column, out var classicReleasingHead)
                                          && holdByHead.TryGetValue(classicReleasingHead, out var classicReleasingHold))
                        {
                            double releaseWindow = classicReleasingHold.Tail.HitWindows?.WindowFor(HitResult.Meh) ?? 0;
                            getStableClassicHoldState(classicHoldStates, classicReleasingHold).OnReleased(input.Time, releaseWindow);
                        }

                        tryApplyEz2AcHoldRelease(input.Column, holdByHead, headWasHit, headByTail, releaseColumns, ez2AcHoldStates, environment);

                        applyEz2AcTicksUpTo(
                            input.Time,
                            environment,
                            holdByHead,
                            headWasHit,
                            keyHeldByColumn,
                            ez2AcHoldStates,
                            judgedTicks,
                            scoreProcessor,
                            gameplayRate,
                            timelineRecorder,
                            endExclusive: false);
                    }
                    else
                    {
                        applyEz2AcTicksUpTo(
                            input.Time,
                            environment,
                            holdByHead,
                            headWasHit,
                            keyHeldByColumn,
                            ez2AcHoldStates,
                            judgedTicks,
                            scoreProcessor,
                            gameplayRate,
                            timelineRecorder,
                            endExclusive: false);

                        keyHeldByColumn[input.Column] = true;
                        tryApplyEz2AcHoldRepress(input.Column, holdByHead, headWasHit, headByTail, releaseColumns, ez2AcHoldStates, environment);
                    }

                    var perColumnDict = input.IsPress ? pressColumns : releaseColumns;

                    if (!perColumnDict.TryGetValue(input.Column, out var laneStates))
                    {
                        if (input.IsPress && canEmitEmptyPoorFallback(judgementRound, null, input.Time))
                            applyBmsEmptyPoor(scoreProcessor, input.Time, gameplayRate, timelineRecorder);

                        return;
                    }

                    // 局内只在按下时刷新 press-time BPM（Column.OnPressed）；松手沿用按下那一刻的值，
                    // 尾判取的是同一份 BPM。
                    if (judgementRound.IsO2Jam && input.IsPress)
                        judgementRound.NotifyO2InputAt(input.Time);

                    hitWindowHelper.BPM = resolveSimulationBpm(beatmap, input.Time, environment.JudgeMode);

                    var candidates = collectCandidatesForInput(laneStates, beatmap, input.Time, hitWindowHelper, environment.JudgeMode).ToList();

                    bool routedPostBadPoor = false;

                    if (input.IsPress && bms != null && poorEnabled)
                    {
                        routedPostBadPoor = bms.TryRoutePostBadKPoor(
                            laneStates,
                            candidates,
                            input.Time,
                            environment.OffsetPlusMania,
                            hitWindowHelper,
                            (target, result, timeOffset) =>
                            {
                                if (judgementRound.IsBmsBeatmap && result == HitResult.Poor)
                                    applyBmsEmptyPoor(scoreProcessor, input.Time, timeOffset, gameplayRate, timelineRecorder);
                                else
                                    ApplyTransientResult(scoreProcessor, target, result, timeOffset, input.Time, gameplayRate, timelineRecorder);
                            });
                    }

                    if (routedPostBadPoor)
                        return;

                    LaneTargetState? activeTail = null;
                    HeadNote? releasingHoldHead = null;

                    if (!input.IsPress)
                    {
                        // 局内松手只作用于「此刻正按住的那条 LN」（Column.OnReleased → LaneController.ActiveHold），
                        // 且 TryColumnHoldTailRelease 不再做优先级/note-lock 判定，故此处直接以该尾为目标：
                        // 不能再走 selectCandidate 的 Earliest 阻挡检查，否则更晚的尾已开始（StartTime <= 松手时刻）
                        // 会把本次松手否决，导致这条尾留到后续按键被 ForceMissEarlier 补成 Miss。
                        if (wasHoldingBeforeEvent && activeHoldByColumn.TryGetValue(input.Column, out var heldHead))
                            releasingHoldHead = heldHead;

                        activeTail = resolveActiveHoldTail(input.Column, activeHoldByColumn, holdByHead, wasHoldingBeforeEvent, candidates);

                        activeHoldByColumn.Remove(input.Column);

                        if (activeTail == null)
                        {
                            tryApplyEz2AcHoldRelease(input.Column, holdByHead, headWasHit, headByTail, releaseColumns, ez2AcHoldStates, environment);
                            tryApplyEarlyHoldBreakBody(releasingHoldHead, input.Time, environment, holdStrategy, holdByHead, releaseColumns, scoreProcessor, gameplayRate, timelineRecorder);
                            return;
                        }
                    }

                    if (candidates.Count == 0 && activeTail == null)
                    {
                        // 按下重臂改由 processInputEvent.finally 统一处理。
                        // [parity] 松手落在候选窗口外也可能断连（局内断连不受窗口限制）。
                        if (!input.IsPress)
                            tryApplyEarlyHoldBreakBody(releasingHoldHead, input.Time, environment, holdStrategy, holdByHead, releaseColumns, scoreProcessor, gameplayRate, timelineRecorder);
                        else if (!routedPostBadPoor && canEmitEmptyPoorFallback(judgementRound, laneStates, input.Time))
                            applyBmsEmptyPoor(scoreProcessor, input.Time, gameplayRate, timelineRecorder);

                        return;
                    }

                    var selected = activeTail ?? selectCandidate(
                        candidates, laneStates, input.Time, environment);

                    if (selected == null || selected.Judged)
                    {
                        if (!input.IsPress)
                        {
                            tryApplyEz2AcHoldRelease(input.Column, holdByHead, headWasHit, headByTail, releaseColumns, ez2AcHoldStates, environment);
                            tryApplyEarlyHoldBreakBody(releasingHoldHead, input.Time, environment, holdStrategy, holdByHead, releaseColumns, scoreProcessor, gameplayRate, timelineRecorder);
                        }
                        else
                        {
                            tryApplyEz2AcHoldRepress(input.Column, holdByHead, headWasHit, headByTail, releaseColumns, ez2AcHoldStates, environment);
                            if (!routedPostBadPoor && canEmitEmptyPoorFallback(judgementRound, laneStates, input.Time))
                                applyBmsEmptyPoor(scoreProcessor, input.Time, gameplayRate, timelineRecorder);
                        }

                        return;
                    }

                    var target = selected.Target;
                    bool isTail = selected.IsTail;
                    bool useTailReleaseLenience = isTail && usesTailReleaseLenience(environment.JudgeMode);
                    double lenienceFactor = useTailReleaseLenience ? TailNote.RELEASE_WINDOW_LENIENCE : 1;

                    double rawOffset = input.Time - target.StartTime + environment.OffsetPlusMania;
                    bool holdBreak = isTail && holdStrategy.IsHoldBreak(rawOffset, target.HitWindows!);
                    double timeOffsetForJudgement = useTailReleaseLenience ? rawOffset / TailNote.RELEASE_WINDOW_LENIENCE : rawOffset;

                    bool headHit = target is TailNote tailNote && headByTail.TryGetValue(tailNote, out var linkedHead)
                                                               && headWasHit.TryGetValue(linkedHead, out bool wasHit) && wasHit;

                    // stable classic 长条尾判需要本段起止与「最近按下 / 首次有效松开」时刻。
                    StableClassicHoldState? classicState = null;
                    if (stableClassic && target is TailNote stableTail && headByTail.TryGetValue(stableTail, out var stableHead)
                        && holdByHead.TryGetValue(stableHead, out var stableHold))
                        classicState = getStableClassicHoldState(classicHoldStates, stableHold);

                    // 局内 OnReleased 先判尾、后写 Body，因此这一投看到的 Body 断连必然仍是 false：
                    // 由「提前松手」反推 HoldBroken 会把合法的提前松手压成 Meh（Common，Lazer/Classic）或直接否决（O2）。
                    // 仅 BMS 尾语义按自身规则消费 HoldBroken。
                    if (JudgeModeHelper.IsBMSJudgeMode(environment.JudgeMode) && !input.IsPress && isTail && headHit && wasHoldingBeforeEvent && rawOffset < 0)
                        selected.HoldBroken = true;

                    if (input.IsPress && target is HeadNote headNote && holdByHead.TryGetValue(headNote, out var hold))
                    {
                        if (!holdStrategy.CanBeginHoldAt(input.Time, hold.Tail))
                            return;
                    }

                    double pressBpm = judgementRound.IsO2Jam ? judgementRound.O2PressBpm : hitWindowHelper.BPM;

                    HitResult result;

                    if (isTail)
                    {
                        if (judgementRound.IsEzJudgeMode)
                        {
                            var tailEval = ManiaJudgementKernel.EvaluateHoldTail(new ManiaJudgementKernel.HoldTailEvaluationRequest
                            {
                                Round = judgementRound,
                                TimeOffset = timeOffsetForJudgement,
                                RawOffset = rawOffset,
                                HitWindows = target.HitWindows!,
                                UserTriggered = true,
                                HeadHit = headHit,
                                HoldBroken = selected.HoldBroken,
                                WasHolding = wasHoldingBeforeEvent,
                                HasHoldBreak = holdBreak,
                                EventTime = input.Time,
                                PressBpm = pressBpm,
                                FrameStableId = (long)(input.Time * 1000),
                                BmsState = bms != null ? selected.BmsRoute : null,
                            });

                            if (!tryMapTailEvaluation(tailEval, out result))
                            {
                                // [parity] 本次松手未判定尾键 → 检查是否构成断连（Body ComboBreak）。
                                if (!input.IsPress)
                                {
                                    tryApplyEz2AcHoldRelease(input.Column, holdByHead, headWasHit, headByTail, releaseColumns, ez2AcHoldStates, environment);
                                    tryApplyEarlyHoldBreakBody(releasingHoldHead, input.Time, environment, holdStrategy, holdByHead, releaseColumns, scoreProcessor, gameplayRate, timelineRecorder);
                                }

                                return;
                            }
                        }
                        else
                        {
                            result = holdStrategy.EvaluateTail(new HoldTailEvaluationContext
                            {
                                RawOffset = rawOffset,
                                TimeOffsetForJudgement = timeOffsetForJudgement,
                                HitWindows = target.HitWindows!,
                                HeadHit = headHit,
                                HoldBreak = holdBreak,
                                HoldBroken = selected.HoldBroken || (classicState?.HasHoldBreak ?? false),
                                WasHoldingBeforeRelease = wasHoldingBeforeEvent,
                                State = judgementRound.MutableState,
                                EventTime = input.Time,
                                Bpm = hitWindowHelper.BPM,
                                PillModeEnabled = pillModeEnabled,
                                StableClassicState = classicState,
                            });

                            // Lazer / Classic：窗外 None → 不判尾（断连 / 重臂 / auto-miss）；
                            // Miss 窗内 ResultFor=Miss 须落判（对齐 DrawableHoldNoteTail），不得吞成 None。
                            if (!judgementRound.IsEzJudgeMode && result == HitResult.None)
                            {
                                // [parity] 本次松手未判定尾键 → 检查是否构成断连（Body ComboBreak）。
                                if (!input.IsPress)
                                    tryApplyEarlyHoldBreakBody(releasingHoldHead, input.Time, environment, holdStrategy, holdByHead, releaseColumns, scoreProcessor, gameplayRate, timelineRecorder);
                                return;
                            }
                        }
                    }
                    else if (target is ManiaModBombDrop.BombNote bomb)
                    {
                        bomb.WasTriggered = true;
                        result = bomb.ShouldMissOnPress ? HitResult.Miss : HitResult.Poor;
                    }
                    else if (bms != null && target.HitWindows is ManiaHitWindows bmsWindows)
                    {
                        var sessionOutcome = bms.EvaluateSessionPress(bmsWindows, timeOffsetForJudgement, selected.BmsRoute, poorEnabled);

                        if (sessionOutcome.Kind == BmsJudgeModeJudgement.SessionPressKind.None)
                        {
                            if (input.IsPress && canEmitEmptyPoorFallback(judgementRound, laneStates, input.Time))
                                applyBmsEmptyPoor(scoreProcessor, input.Time, gameplayRate, timelineRecorder);

                            return;
                        }

                        if (sessionOutcome.Kind == BmsJudgeModeJudgement.SessionPressKind.DispatchExtra)
                        {
                            HitResult extraResult = BmsJudgeModeJudgement.MapTo(sessionOutcome.Judge);

                            if (judgementRound.IsBmsBeatmap && extraResult == HitResult.Poor)
                                applyBmsEmptyPoor(scoreProcessor, input.Time, ComputeStoredTimeOffset(input.Time, target), gameplayRate, timelineRecorder);
                            else
                            {
                                ApplyTransientResult(
                                    scoreProcessor,
                                    target,
                                    extraResult,
                                    ComputeStoredTimeOffset(input.Time, target),
                                    input.Time,
                                    gameplayRate,
                                    timelineRecorder);
                            }

                            return;
                        }

                        result = BmsJudgeModeJudgement.MapTo(sessionOutcome.Judge);
                        selected.BmsRoute.CanRouteToKPoor = sessionOutcome.EnableCanRouteToKPoor;
                    }
                    else if (judgementRound.IsEzJudgeMode)
                    {
                        var noteEval = ManiaJudgementKernel.EvaluateNote(new ManiaJudgementKernel.NoteEvaluationRequest
                        {
                            Round = judgementRound,
                            TimeOffset = timeOffsetForJudgement,
                            HitWindows = target.HitWindows!,
                            UserTriggered = true,
                            IsLnHead = target is HeadNote,
                            EventTime = input.Time,
                            PressBpm = pressBpm,
                            FrameStableId = (long)(input.Time * 1000),
                            BmsState = bms != null ? selected.BmsRoute : null,
                        });

                        if (!tryMapNoteEvaluation(noteEval, out result))
                            return;
                    }
                    else
                    {
                        var outcome = noteStrategy.EvaluatePress(timeOffsetForJudgement, target.HitWindows!);

                        if (outcome.Kind != ManiaNoteJudgementOutcomeKind.Apply)
                            return;

                        result = outcome.Result;
                    }

                    // stable classic：LN 头不产生独立判定，
                    // 因此落到 IgnoreHit：不计分、不计 combo、不进 acc；只保留「头有没有被按到」给尾判。
                    bool rawIsHit = result.IsHit();

                    if (stableClassic && target is HeadNote)
                        result = HitResult.IgnoreHit;

                    selected.Judged = true;
                    selected.Result = result;

                    ApplyFinalResult(
                        scoreProcessor,
                        target,
                        result,
                        ComputeStoredTimeOffset(input.Time, target),
                        input.Time,
                        gameplayRate,
                        environment.JudgeMode,
                        timelineRecorder);

                    // 按下已落到 Note/Head（含 Miss）：等价局内 columnRoutedPressTarget != null，finally 不再重臂。
                    if (input.IsPress && !isTail)
                        pressRouteApplied = true;

                    // 局内 Column.OnNewResult：仅 IsHit 时 handleHit → CollectForceMissBefore；
                    // 仍 CanBeHit 的更早物件 continue 跳过（不 abort 本次已落判定）。
                    // 旧 Session 在 Apply 前 ForceMiss 且用 return，会把本次命中整段吞掉。
                    //
                    // 局内 TryCreateEntry 拒绝 Head/Tail，ForceMiss 只钉 HoldNote（按头）与 Note；
                    // Session 的 releaseColumns 是 Tail，绝不能 ForceMiss 尾——否则松手命中后一条
                    // 会把更早、尚未 auto-miss 的尾提前钉成 Miss（CanBeHit 还不带 release lenience）。
                    if (result.IsHit())
                    {
                        foreach (var forced in ForceMissEarlier(laneStates, target.StartTime))
                        {
                            if (forced.Target is TailNote)
                                continue;

                            if (isStillUserTriggerJudgeable(forced.Target, input.Time, headWasHit, holdByHead))
                                continue;

                            forced.Judged = true;
                            HitResult forcedResult = ResolveForcedMissResult(forced.Target, environment.JudgeMode);
                            forced.Result = forcedResult;
                            double forcedOffset = ComputeStoredTimeOffset(input.Time, forced.Target);
                            ApplyFinalResult(
                                scoreProcessor,
                                forced.Target,
                                forcedResult,
                                forcedOffset,
                                input.Time,
                                gameplayRate,
                                environment.JudgeMode,
                                timelineRecorder);
                        }
                    }

                    // After tail judgement, also apply HoldNote parent and Body auxiliary results
                    // to match live play behaviour (DrawableHoldNote.CheckForResult + DrawableHoldNoteBody.TriggerResult).
                    // These produce IgnoreHit / ComboBreak / IgnoreMiss entries in ScoreResultCounts
                    // that affect displayed statistics but not score, accuracy, or combo.
                    if (target is TailNote judgedTail
                        && headByTail.TryGetValue(judgedTail, out var tailLinkedHead)
                        && holdByHead.TryGetValue(tailLinkedHead, out var tailHold))
                    {
                        // HoldNoteBody: IgnoreHit on hit, ComboBreak on miss
                        // (matches DrawableHoldNoteBody.TriggerResult → ApplyMaxResult/ApplyMinResult)
                        // 断连时刻已产出 Body ComboBreak 的（BodyJudged），对齐局内不重复补判。
                        // Body 用 Drawable 同款 offset（Empty HitWindows → MaximumJudgementOffset=0 上截断），
                        // 勿复用 Tail 的 ResolveMissStoredOffset（会落到 head-press 哨兵如 -1000）。
                        double tailStoredOffset = ComputeStoredTimeOffset(input.Time, judgedTail);

                        if (tailHold.Body != null && !selected.BodyJudged)
                        {
                            selected.BodyJudged = true;
                            HitResult bodyResult = result.IsHit() ? HitResult.IgnoreHit : HitResult.ComboBreak;
                            ApplyAuxiliaryResult(
                                scoreProcessor,
                                tailHold.Body,
                                bodyResult,
                                ComputeDrawableStoredTimeOffset(input.Time, tailHold.Body),
                                input.Time,
                                gameplayRate,
                                timelineRecorder);
                        }

                        // HoldNote parent: IgnoreHit on hit, IgnoreMiss on miss
                        // (matches DrawableHoldNote.CheckForResult → ApplyMaxResult/MissForcefully)
                        HitResult holdAuxResult = result.IsHit() ? HitResult.IgnoreHit : HitResult.IgnoreMiss;
                        ApplyAuxiliaryResult(scoreProcessor, tailHold, holdAuxResult, tailStoredOffset, input.Time, gameplayRate, timelineRecorder);
                    }

                    if (target is HeadNote head)
                    {
                        headWasHit[head] = rawIsHit;

                        // stable classic：喂按下边沿（刷新尾判的按下基准）。
                        if (stableClassic && holdByHead.TryGetValue(head, out var classicPressedHold))
                            getStableClassicHoldState(classicHoldStates, classicPressedHold).OnPressed(input.Time);

                        // 局内 DrawableHoldNote.beginHoldAndJudgeHead 先 beginHoldAt（ReportHoldState(true)）再判头，
                        // 因此头即使判 Miss，只要按下落在头 miss 窗内就进入持有；「松手判尾」只要求 IsHolding。
                        // 头 miss 时尾仍会被尾判封顶（!Head.IsHit），故此处不按头结果过滤。
                        if (holdByHead.ContainsKey(head) && isWithinHeadBeginHoldWindow(head, input.Time))
                            activeHoldByColumn[head.Column] = head;

                        if (environment.JudgeMode == EzEnumJudgeMode.EZ2AC
                            && holdByHead.TryGetValue(head, out var judgedHold))
                        {
                            var state = getEz2AcState(ez2AcHoldStates, judgedHold);
                            state.OnHeadJudged(Ez2AcJudgeModeJudgement.FromHitResult(result), preHeld: wasHoldingBeforeEvent);
                        }
                    }
                } // processInputEventCore
            }

            // 收尾：剩余 tick + EZ2AC 未判尾（持满不松）
            double endTime = inputData.SortedEvents.Count > 0
                ? inputData.SortedEvents[^1].Time + 1
                : beatmap.HitObjects.LastOrDefault()?.GetEndTime() ?? 0;

            if (stableClassic)
            {
                applyClassicHoldComboTicksUpTo(
                    endTime + 10_000,
                    inputData.SortedFrameTimes,
                    ref classicComboFrameCursor,
                    keyHeldByColumn,
                    activeHoldByColumn,
                    holdByHead,
                    classicHoldStates,
                    classicComboProcessor,
                    gameplayRate,
                    timelineRecorder);
            }

            applyAutoMissesUpTo(
                endTime + 10_000,
                autoMissQueue,
                ref autoMissCursor,
                holdByHead,
                headByTail,
                activeHoldByColumn,
                scoreProcessor,
                gameplayRate,
                environment.JudgeMode,
                timelineRecorder,
                classicTailSettle,
                endExclusive: false);

            applyEz2AcTicksUpTo(
                endTime + 10_000,
                environment,
                holdByHead,
                headWasHit,
                keyHeldByColumn,
                ez2AcHoldStates,
                judgedTicks,
                scoreProcessor,
                gameplayRate,
                timelineRecorder);

            finalizeEz2AcOpenTails(
                environment,
                holdByHead,
                headByTail,
                releaseColumns,
                headWasHit,
                keyHeldByColumn,
                scoreProcessor,
                gameplayRate,
                timelineRecorder,
                endTime + 10_000);
        }

        private static Ez2AcHoldState getEz2AcState(Dictionary<HoldNote, Ez2AcHoldState> map, HoldNote hold)
        {
            if (!map.TryGetValue(hold, out var state))
                map[hold] = state = new Ez2AcHoldState();

            return state;
        }

        private static StableClassicHoldState getStableClassicHoldState(Dictionary<HoldNote, StableClassicHoldState> map, HoldNote hold)
        {
            if (!map.TryGetValue(hold, out var state))
                map[hold] = state = new StableClassicHoldState(hold.Head.StartTime, hold.Tail.StartTime);

            return state;
        }

        private static List<(double Deadline, LaneTargetState State, AutoMissKind Kind)> buildAutoMissQueue(
            Dictionary<int, List<LaneTargetState>> pressColumns,
            Dictionary<int, List<LaneTargetState>> releaseColumns,
            EzEnumJudgeMode judgeMode,
            IReadOnlyList<double> frameTimes,
            Dictionary<TailNote, HeadNote> headByTail)
        {
            var queue = new List<(double Deadline, LaneTargetState State, AutoMissKind Kind)>();

            bool stableClassic = StableClassicJudgeModeJudgement.IsSelected(judgeMode);

            foreach (var list in pressColumns.Values.Concat(releaseColumns.Values))
            {
                foreach (var state in list)
                {
                    if (stableClassic && tryAddClassicTailSettleEntries(queue, state, frameTimes, headByTail))
                        continue;

                    queue.Add((GetSessionAutoMissDeadline(state.Target, judgeMode), state, AutoMissKind.Default));
                }
            }

            queue.Sort((a, b) => a.Deadline.CompareTo(b.Deadline));
            return queue;
        }

        /// <summary>
        /// classic 长条：尾判挂在帧循环上、到点触发，整条只出一个档位，不是被动 Miss。
        /// 已松手档取 <c>EndTime + HitWindow100</c>；仍按住档在 <c>EndTime + HitWindow50</c> 之前不落判，
        /// 被推迟到该时刻才结算。两档各排一条同源表项，按各自时刻的按住状态二选一。
        /// 额外排一条断连档：过 <c>StartTime + HitWindow50</c> 仍从未按下即立即断连，不等尾结算。
        /// </summary>
        private static bool tryAddClassicTailSettleEntries(
            List<(double Deadline, LaneTargetState State, AutoMissKind Kind)> queue,
            LaneTargetState state,
            IReadOnlyList<double> frameTimes,
            Dictionary<TailNote, HeadNote> headByTail)
        {
            if (state.Target is not TailNote tail || tail.HitWindows is not ManiaHitWindows windows)
                return false;

            double endTime = tail.GetEndTime();

            if (headByTail.TryGetValue(tail, out var head))
            {
                queue.Add((
                    resolveFrameClock(frameTimes, head.StartTime + (int)windows.WindowFor(HitResult.Meh)),
                    state,
                    AutoMissKind.ClassicHoldBreak));
            }

            queue.Add((
                resolveFrameClock(frameTimes, endTime + (int)windows.WindowFor(HitResult.Ok)),
                state,
                AutoMissKind.ClassicTailReleased));
            queue.Add((
                resolveFrameClock(frameTimes, endTime + (int)windows.WindowFor(HitResult.Meh)),
                state,
                AutoMissKind.ClassicTailHeld));

            return true;
        }

        /// <summary>
        /// 到点判定比较的是播放帧钟，故取首个不早于阈值的 replay 帧；
        /// 超出帧序列（如帧钟没覆盖到）时退回阈值本身，由收尾扫描按 raw 阈值落判。
        /// </summary>
        private static double resolveFrameClock(IReadOnlyList<double> frameTimes, double threshold)
        {
            int lo = 0, hi = frameTimes.Count;

            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;

                if (frameTimes[mid] < threshold)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo < frameTimes.Count ? frameTimes[lo] : threshold;
        }

        /// <summary>
        /// 对齐局内 <see cref="ManiaLaneController.GetAutoMissEvaluationTime"/> + Tail 松手宽限下
        /// <c>CanBeHit(offset / RELEASE_WINDOW_LENIENCE)</c> 首次失败的时刻。
        /// </summary>
        internal static double GetSessionAutoMissDeadline(HitObject target, EzEnumJudgeMode judgeMode)
        {
            if (target.HitWindows == null || ReferenceEquals(target.HitWindows, HitWindows.Empty))
                return target.GetEndTime();

            // stable classic 的单键在 End + HitWindow100 就到点自动落 Miss，不等 Miss 窗。
            if (target is Note and not HeadNote and not TailNote && StableClassicJudgeModeJudgement.IsSelected(judgeMode))
                return target.GetEndTime() + target.HitWindows.WindowFor(HitResult.Ok);

            // Note/Head：与 GetAutoMissEvaluationTime 一致（晚侧 Miss 窗起开始被动 Miss）。
            // Tail：局内从 MissLate 起轮询，真正 Apply 在 !CanBeHit(offset/lenience) 时
            // （LowestSuccessful=Meh），即 End + MehWindow * RELEASE_WINDOW_LENIENCE。
            double missLate = target.HitWindows is ManiaHitWindows maniaWindows
                ? maniaWindows.MissLateWindow
                : target.HitWindows.WindowFor(HitResult.Miss);

            double deadline = target.GetEndTime() + missLate;

            if (target is TailNote && usesTailReleaseLenience(judgeMode))
            {
                // CanBeHit 用 LowestSuccessful（Mania=Meh）；Tail 先 / lenience 再判断。
                double canBeHitWindow = target.HitWindows.WindowFor(HitResult.Meh) * TailNote.RELEASE_WINDOW_LENIENCE;
                deadline = Math.Max(deadline, target.GetEndTime() + canBeHitWindow);
            }

            return deadline;
        }

        private static void applyAutoMissesUpTo(
            double time,
            List<(double Deadline, LaneTargetState State, AutoMissKind Kind)> autoMissQueue,
            ref int autoMissCursor,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<TailNote, HeadNote> headByTail,
            Dictionary<int, HeadNote> activeHoldByColumn,
            ScoreProcessor scoreProcessor,
            double gameplayRate,
            EzEnumJudgeMode judgeMode,
            ManiaReplayTimelineRecorder? timelineRecorder,
            ClassicTailSettleContext? classicTailSettle,
            bool endExclusive = false)
        {
            while (autoMissCursor < autoMissQueue.Count
                   && (endExclusive
                       ? autoMissQueue[autoMissCursor].Deadline < time
                       : autoMissQueue[autoMissCursor].Deadline <= time))
            {
                var (deadline, state, kind) = autoMissQueue[autoMissCursor];
                autoMissCursor++;

                if (state.Judged)
                    continue;

                // classic 长条「已松手」档只在未按住时生效；仍按住时由「仍按住」档在 EndTime + HitWindow50 落判。
                if (kind == AutoMissKind.ClassicTailReleased
                    && classicTailSettle != null
                    && isClassicHoldStillPressed(classicTailSettle, state, holdByHead, headByTail))
                {
                    continue;
                }

                // classic 长条断连档只补 Body 断连，尾判仍由后面两条表项负责，故不能标 Judged。
                if (kind == AutoMissKind.ClassicHoldBreak)
                {
                    if (classicTailSettle != null)
                        tryApplyClassicHoldBreak(classicTailSettle, state, deadline, scoreProcessor, gameplayRate, timelineRecorder);

                    continue;
                }

                if (kind != AutoMissKind.Default
                    && classicTailSettle != null
                    && trySettleClassicTailPassively(classicTailSettle, state, deadline, holdByHead, headByTail, scoreProcessor, gameplayRate, judgeMode, timelineRecorder))
                {
                    clearActiveHoldAfterPassiveMiss(state.Target, headByTail, activeHoldByColumn);
                    continue;
                }

                state.Judged = true;

                HitResult missResult = ResolveForcedMissResult(state.Target, judgeMode);
                state.Result = missResult;

                double missEventTime = deadline;
                double storedOffset = ComputeDrawableStoredTimeOffset(missEventTime, state.Target);

                ApplyFinalResult(
                    scoreProcessor,
                    state.Target,
                    missResult,
                    storedOffset,
                    missEventTime,
                    gameplayRate,
                    judgeMode,
                    timelineRecorder);

                clearActiveHoldAfterPassiveMiss(state.Target, headByTail, activeHoldByColumn);

                if (state.Target is TailNote tailNote
                    && headByTail.TryGetValue(tailNote, out var linkedHead)
                    && holdByHead.TryGetValue(linkedHead, out var hold))
                {
                    if (hold.Body != null && !state.BodyJudged)
                    {
                        state.BodyJudged = true;
                        ApplyAuxiliaryResult(
                            scoreProcessor,
                            hold.Body,
                            HitResult.ComboBreak,
                            ComputeDrawableStoredTimeOffset(missEventTime, hold.Body),
                            missEventTime,
                            gameplayRate,
                            timelineRecorder);
                    }

                    ApplyAuxiliaryResult(scoreProcessor, hold, HitResult.IgnoreMiss, storedOffset, missEventTime, gameplayRate, timelineRecorder);
                }
            }
        }

        /// <summary>
        /// classic 长条断连：过 <c>StartTime + HitWindow50</c> 仍从未按下时立即断连并置断连标志，
        /// 不等尾结算。
        /// </summary>
        /// <remarks>
        /// 只落 Body 的 ComboBreak，不改尾判定态：LN 仍可重抓，尾档由断连标志封到 200。
        /// 已按下过（含已提前松手断连）时由松手路径负责，这里不重复补判。
        /// </remarks>
        private static void tryApplyClassicHoldBreak(
            ClassicTailSettleContext context,
            LaneTargetState state,
            double deadline,
            ScoreProcessor scoreProcessor,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder)
        {
            if (state.Target is not TailNote tail
                || state.BodyJudged
                || !context.HeadByTail.TryGetValue(tail, out var head)
                || !context.HoldByHead.TryGetValue(head, out var hold)
                || hold.Body == null)
            {
                return;
            }

            var classicState = getStableClassicHoldState(context.HoldStates, hold);

            if (classicState.TimePress != null || classicState.Pressed || classicState.HasHoldBreak)
                return;

            classicState.MarkHoldBreak();
            state.HoldBroken = true;
            state.BodyJudged = true;

            ApplyAuxiliaryResult(
                scoreProcessor,
                hold.Body,
                HitResult.ComboBreak,
                ComputeDrawableStoredTimeOffset(deadline, hold.Body),
                deadline,
                gameplayRate,
                timelineRecorder);
        }

        private static bool isClassicHoldStillPressed(
            ClassicTailSettleContext context,
            LaneTargetState state,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<TailNote, HeadNote> headByTail)
        {
            return state.Target is TailNote tail
                   && headByTail.TryGetValue(tail, out var head)
                   && holdByHead.TryGetValue(head, out var hold)
                   && context.HoldStates.TryGetValue(hold, out var classicState)
                   && classicState.Pressed;
        }

        /// <summary>
        /// classic 长条到点判尾：按 <see cref="StableClassicHoldState"/> 的最近按下 / 首次有效松开与按住标志取档，
        /// 整条只出一个判定。从未按下或从未有效松开（含提前松手断连）时松开基准早于
        /// <c>EndTime - HitWindow50</c>，落 Miss。
        /// </summary>
        private static bool trySettleClassicTailPassively(
            ClassicTailSettleContext context,
            LaneTargetState state,
            double deadline,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<TailNote, HeadNote> headByTail,
            ScoreProcessor scoreProcessor,
            double gameplayRate,
            EzEnumJudgeMode judgeMode,
            ManiaReplayTimelineRecorder? timelineRecorder)
        {
            if (state.Target is not TailNote tail
                || tail.HitWindows == null
                || !headByTail.TryGetValue(tail, out var head)
                || !holdByHead.TryGetValue(head, out var hold))
            {
                return false;
            }

            var classicState = getStableClassicHoldState(context.HoldStates, hold);
            bool headHit = context.HeadWasHit.TryGetValue(head, out bool hit) && hit;

            HitResult result = classicState.Pressed || classicState.TimeRelease != null
                ? context.HoldStrategy.EvaluateTail(new HoldTailEvaluationContext
                {
                    HitWindows = tail.HitWindows,
                    HeadHit = headHit,
                    HoldBroken = classicState.HasHoldBreak,
                    WasHoldingBeforeRelease = classicState.Pressed,
                    EventTime = deadline,
                    StableClassicState = classicState,
                })
                : HitResult.Miss;

            if (result == HitResult.None)
                result = HitResult.Miss;

            state.Judged = true;
            state.Result = result;

            double storedOffset = ComputeStoredTimeOffset(deadline, tail);

            ApplyFinalResult(scoreProcessor, tail, result, storedOffset, deadline, gameplayRate, judgeMode, timelineRecorder);

            if (hold.Body != null && !state.BodyJudged)
            {
                state.BodyJudged = true;
                ApplyAuxiliaryResult(
                    scoreProcessor,
                    hold.Body,
                    result.IsHit() ? HitResult.IgnoreHit : HitResult.ComboBreak,
                    ComputeDrawableStoredTimeOffset(deadline, hold.Body),
                    deadline,
                    gameplayRate,
                    timelineRecorder);
            }

            ApplyAuxiliaryResult(scoreProcessor, hold, result.IsHit() ? HitResult.IgnoreHit : HitResult.IgnoreMiss, storedOffset, deadline, gameplayRate, timelineRecorder);

            return true;
        }

        private static void clearActiveHoldAfterPassiveMiss(
            HitObject target,
            Dictionary<TailNote, HeadNote> headByTail,
            Dictionary<int, HeadNote> activeHoldByColumn)
        {
            HeadNote? head = target switch
            {
                HeadNote h => h,
                TailNote t when headByTail.TryGetValue(t, out var linked) => linked,
                _ => null,
            };

            if (head == null)
                return;

            if (activeHoldByColumn.TryGetValue(head.Column, out var active) && ReferenceEquals(active, head))
                activeHoldByColumn.Remove(head.Column);
        }

        private static void tryApplyEz2AcHoldRelease(
            int column,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<HeadNote, bool> headWasHit,
            Dictionary<TailNote, HeadNote> headByTail,
            Dictionary<int, List<LaneTargetState>> releaseColumns,
            Dictionary<HoldNote, Ez2AcHoldState> ez2AcHoldStates,
            IGameplayEnvironment environment)
        {
            if (environment.JudgeMode != EzEnumJudgeMode.EZ2AC)
                return;

            foreach (var (head, hold) in holdByHead)
            {
                if (hold.Column != column)
                    continue;

                if (!headWasHit.TryGetValue(head, out bool hit) || !hit)
                    continue;

                getEz2AcState(ez2AcHoldStates, hold).OnRelease();
                return;
            }
        }

        private static void tryApplyEz2AcHoldRepress(
            int column,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<HeadNote, bool> headWasHit,
            Dictionary<TailNote, HeadNote> headByTail,
            Dictionary<int, List<LaneTargetState>> releaseColumns,
            Dictionary<HoldNote, Ez2AcHoldState> ez2AcHoldStates,
            IGameplayEnvironment environment)
        {
            if (environment.JudgeMode != EzEnumJudgeMode.EZ2AC)
                return;

            foreach (var (head, hold) in holdByHead)
            {
                if (hold.Column != column)
                    continue;

                if (!headWasHit.TryGetValue(head, out bool hit) || !hit)
                    continue;

                getEz2AcState(ez2AcHoldStates, hold).OnRepress();
                return;
            }
        }

        private static void applyEz2AcTicksUpTo(
            double time,
            IGameplayEnvironment environment,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<HeadNote, bool> headWasHit,
            Dictionary<int, bool> keyHeldByColumn,
            Dictionary<HoldNote, Ez2AcHoldState> ez2AcHoldStates,
            HashSet<HoldNoteTick> judgedTicks,
            ScoreProcessor scoreProcessor,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder,
            bool endExclusive = false)
        {
            if (environment.JudgeMode != EzEnumJudgeMode.EZ2AC)
                return;

            double cutoff = time + environment.OffsetPlusMania;

            foreach (var hold in holdByHead.Values)
            {
                if (hold.Ticks == null)
                    continue;

                bool holding = keyHeldByColumn.TryGetValue(hold.Column, out bool held) && held;
                var state = getEz2AcState(ez2AcHoldStates, hold);

                foreach (var tick in hold.Ticks)
                {
                    if (judgedTicks.Contains(tick))
                        continue;

                    if (endExclusive ? tick.StartTime >= cutoff : tick.StartTime > cutoff)
                        continue;

                    // 涨 combo 由态机（是否已接上/未断开）+ 按住决定；不另查 head 档位。
                    var result = Ez2AcJudgeModeJudgement.Instance.EvaluateTick(state, holding);
                    judgedTicks.Add(tick);
                    // 与 Drawable 到点结算对齐：事件时间取 tick.StartTime，TimeOffset≈0。
                    ApplyAuxiliaryResult(
                        scoreProcessor,
                        tick,
                        result,
                        ComputeStoredTimeOffset(tick.StartTime, tick),
                        tick.StartTime,
                        gameplayRate,
                        timelineRecorder);
                }
            }
        }

        /// <summary>
        /// stable classic 长条持有期的连击增量：按 replay 帧钟逐帧推进（stable <c>Holding</c> 每
        /// <see cref="StableClassicHoldState.HOLD_COMBO_INTERVAL"/> 产出一枚）。
        /// </summary>
        /// <remarks>
        /// 与 <see cref="applyEz2AcTicksUpTo"/> 的锚点不同：这里锚在帧上（不是判定物件的到点时刻），
        /// 每次调用只消费尚未走过的帧，故 <paramref name="frameCursor"/> 必须跨调用单调前进。
        /// 门禁用 <see cref="StableClassicHoldState.TryAdvanceHoldComboTick"/> 与列按住态：两者同源，不需要额外重按信号。
        /// 调用方必须先推进帧钟、再做同刻的被动结算——结算会摘掉持有态，抢跑会整段吞掉长按的格数。
        /// </remarks>
        private static void applyClassicHoldComboTicksUpTo(
            double time,
            IReadOnlyList<double> frameTimes,
            ref int frameCursor,
            Dictionary<int, bool> keyHeldByColumn,
            Dictionary<int, HeadNote> activeHoldByColumn,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<HoldNote, StableClassicHoldState> classicHoldStates,
            ManiaScoreProcessor? scoreProcessor,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder,
            bool endExclusive = false)
        {
            if (scoreProcessor == null)
                return;

            while (frameCursor < frameTimes.Count)
            {
                double frameTime = frameTimes[frameCursor];

                if (endExclusive ? frameTime >= time : frameTime > time)
                    break;

                frameCursor++;

                foreach (var (column, head) in activeHoldByColumn)
                {
                    if (!keyHeldByColumn.TryGetValue(column, out bool held) || !held)
                        continue;

                    if (!holdByHead.TryGetValue(head, out var hold))
                        continue;

                    if (!getStableClassicHoldState(classicHoldStates, hold).TryAdvanceHoldComboTick(frameTime))
                        continue;

                    scoreProcessor.ApplyClassicHoldCombo();
                    timelineRecorder?.Record(scoreProcessor, frameTime, gameplayRate);
                }
            }
        }

        private static void finalizeEz2AcOpenTails(
            IGameplayEnvironment environment,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<TailNote, HeadNote> headByTail,
            Dictionary<int, List<LaneTargetState>> releaseColumns,
            Dictionary<HeadNote, bool> headWasHit,
            Dictionary<int, bool> keyHeldByColumn,
            ScoreProcessor scoreProcessor,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder,
            double eventTime)
        {
            if (environment.JudgeMode != EzEnumJudgeMode.EZ2AC)
                return;

            // Tail 绑 IgnoreHit 后不进 releaseColumns，直接扫 HoldNote。
            foreach (var (head, hold) in holdByHead)
            {
                if (hold.Tail == null)
                    continue;

                // 已在常规路径判过尾则跳过（少见：尾若被重新纳入 targets）。
                bool headHit = headWasHit.TryGetValue(head, out bool hit) && hit;

                ApplyFinalResult(
                    scoreProcessor,
                    hold.Tail,
                    HitResult.IgnoreHit,
                    ComputeStoredTimeOffset(eventTime, hold.Tail),
                    eventTime,
                    gameplayRate,
                    environment.JudgeMode,
                    timelineRecorder);

                if (hold.Body != null)
                {
                    ApplyAuxiliaryResult(scoreProcessor, hold.Body, HitResult.IgnoreHit,
                        ComputeStoredTimeOffset(eventTime, hold.Body), eventTime, gameplayRate, timelineRecorder);
                }

                ApplyAuxiliaryResult(
                    scoreProcessor,
                    hold,
                    headHit ? HitResult.IgnoreHit : HitResult.IgnoreMiss,
                    ComputeStoredTimeOffset(eventTime, hold),
                    eventTime,
                    gameplayRate,
                    timelineRecorder);
            }
        }

        private static ManiaJudgementRound createJudgementRound(IGameplayEnvironment environment, IBeatmap beatmap)
        {
            GameplayEnvironment gameplay = environment as GameplayEnvironment ?? new GameplayEnvironment
            {
                JudgeMode = environment.JudgeMode,
                HealthMode = environment.HealthMode,
                JudgePrecedence = environment.JudgePrecedence,
                OffsetPlusMania = environment.OffsetPlusMania,
                BmsPoorHitResultEnable = environment.BmsPoorHitResultEnable,
            };

            return ManiaJudgementRound.Create(gameplay, beatmap);
        }

        private static bool tryMapNoteEvaluation(ManiaJudgementKernel.NoteEvaluationResult evaluation, out HitResult result)
        {
            result = default;

            switch (evaluation.Kind)
            {
                case ManiaJudgementKernel.NoteEvaluationKind.ApplyNoteOutcome:
                    if (evaluation.NoteOutcome.Kind != ManiaNoteJudgementOutcomeKind.Apply)
                        return false;

                    result = evaluation.NoteOutcome.Result;
                    return true;

                case ManiaJudgementKernel.NoteEvaluationKind.ApplyBmsAction:
                    if (!evaluation.BmsAction.Handled || !evaluation.BmsAction.ApplyFinal)
                        return false;

                    result = BmsJudgeModeJudgement.MapTo(evaluation.BmsAction.Judge);
                    return result != HitResult.None;

                default:
                    return false;
            }
        }

        private static bool canEmitEmptyPoorFallback(ManiaJudgementRound round, IReadOnlyList<LaneTargetState>? laneStates, double inputTime)
        {
            if (!round.EmptyPoorEnabled)
                return false;

            EzEnumJudgeMode judgeMode = round.Environment.JudgeMode;
            bool hasEarlyCandidate = false;

            if (judgeMode != EzEnumJudgeMode.LR2_HD || laneStates == null)
                return BmsJudgeModeJudgement.CanEmitEmptyPoorFallback(judgeMode, emptyPoorEnabled: true, hasEarlyCandidate: false);

            for (int i = 0; i < laneStates.Count; i++)
            {
                var state = laneStates[i];

                if (state.IsTail || state.Judged || state.Target.HitWindows is not ManiaHitWindows windows)
                    continue;

                if (!BmsJudgeModeJudgement.IsEarlyEmptyPoorCandidate(windows, inputTime - state.Target.StartTime))
                    continue;

                hasEarlyCandidate = true;
                break;
            }

            return BmsJudgeModeJudgement.CanEmitEmptyPoorFallback(judgeMode, emptyPoorEnabled: true, hasEarlyCandidate: hasEarlyCandidate);
        }

        private static bool tryMapTailEvaluation(ManiaJudgementKernel.HoldTailEvaluationResult evaluation, out HitResult result)
        {
            result = default;

            if (!evaluation.Handled)
                return false;

            if (evaluation.ApplyMinResult)
            {
                result = HitResult.Miss;
                return true;
            }

            if (evaluation.FinalResult != null)
            {
                result = evaluation.FinalResult.Value;
                return result != HitResult.None;
            }

            if (evaluation.BmsAction.Handled && evaluation.BmsAction.ApplyFinal)
            {
                result = BmsJudgeModeJudgement.MapTo(evaluation.BmsAction.Judge);
                return result != HitResult.None;
            }

            return false;
        }

        private static LaneTargetState? selectCandidate(
            List<LaneTargetState> candidates,
            IReadOnlyList<LaneTargetState> laneStates,
            double inputTime,
            IGameplayEnvironment environment)
            => selectCandidateByPrecedence(candidates, laneStates, inputTime, environment);

        /// <summary>
        /// Earliest note-lock：与 <see cref="ManiaLaneController.SelectPressEntry"/> 一致，仅检查游标可打性，不在此预判 EvaluatePress。
        /// </summary>
        private static LaneTargetState? selectCandidateByPrecedence(
            List<LaneTargetState> candidates,
            IReadOnlyList<LaneTargetState> laneStates,
            double inputTime,
            IGameplayEnvironment environment)
        {
            if (candidates.Count == 0)
                return null;

            return ManiaLanePressSelector.SelectSessionTarget(
                candidates,
                laneStates,
                inputTime,
                environment.JudgePrecedence,
                JudgeModeHelper.IsBMSJudgeMode(environment.JudgeMode));
        }

        /// <summary>
        /// 定位「此刻正按住的那条 LN」的尾候选，等价于局内 <c>Column.OnReleased</c> 读到的 <c>LaneController.ActiveHold</c>。
        /// </summary>
        /// <remarks>
        /// 仅当该尾落在本次候选窗口内（即局内 <c>Tail.UpdateResult()</c> 会产生判定）时才返回；
        /// 窗口外局内不判定尾、只由 Body 断连收束，故返回 null 让调用方走断连分支并保持尾未判（留给 auto-miss）。
        /// 返回 null 表示本次松手不判任何尾（局内该分支不会去够同列相邻 LN）。
        /// </remarks>
        private static LaneTargetState? resolveActiveHoldTail(
            int column,
            Dictionary<int, HeadNote> activeHoldByColumn,
            Dictionary<HeadNote, HoldNote> holdByHead,
            bool wasHolding,
            IReadOnlyList<LaneTargetState> candidates)
        {
            // 局内要求 activeHold.IsHolding：未持有（松手时 reading 为 false）时 OnReleased 不判尾。
            if (!wasHolding || !activeHoldByColumn.TryGetValue(column, out var activeHead))
                return null;

            if (!holdByHead.TryGetValue(activeHead, out var activeHold))
                return null;

            foreach (var state in candidates)
            {
                if (ReferenceEquals(state.Target, activeHold.Tail))
                    return state;
            }

            return null;
        }

        /// <summary>
        /// 局内重臂：仅当列路由未选中目标时，<c>DrawableHoldNote.OnPressed</c> 仍会
        /// <c>TryBeginHoldPress → beginHoldAt</c>（头已判定、尾未收束 → 重新 holding）。
        /// 列已路由到其它物件时 <c>ShouldSkipColumnRoutedPress</c> 为真，不会重臂。
        /// </summary>
        /// <remarks>
        /// 重臂也是 stable classic 的「按下边沿」判定点：LN 直到被判定为止都是该列最早的未判物件，
        /// 断连后的重按会刷新按下基准（尾判取档用）。不在此喂给会让持有态停在松手那一刻，
        /// 尾判被拖到之后某次松手、按镜像规则落成 Miss。
        /// </remarks>
        private static void tryRearmActiveHold(
            int column,
            double time,
            IReadOnlyList<LaneTargetState> pressLaneStates,
            IReadOnlyDictionary<int, List<LaneTargetState>> releaseColumns,
            Dictionary<HeadNote, HoldNote> holdByHead,
            IManiaHoldJudgementStrategy holdStrategy,
            Dictionary<int, HeadNote> activeHoldByColumn,
            Dictionary<HoldNote, StableClassicHoldState>? classicHoldStates)
        {
            if (!releaseColumns.TryGetValue(column, out var releaseStates))
                return;

            HeadNote? rearmed = null;
            double rearmedHeadStart = double.PositiveInfinity;

            foreach (var state in pressLaneStates)
            {
                // 仅头已判定的 LN 需要重臂；头未判定者由常规候选路径处理。
                if (state.Target is not HeadNote head || !state.Judged)
                    continue;

                if (!holdByHead.TryGetValue(head, out var hold))
                    continue;

                if (!holdStrategy.CanBeginHoldAt(time, hold.Tail))
                    continue;

                if (!isWithinHeadBeginHoldWindow(head, time))
                    continue;

                bool tailJudged = false;

                foreach (var releaseState in releaseStates)
                {
                    if (ReferenceEquals(releaseState.Target, hold.Tail))
                    {
                        tailJudged = releaseState.Judged;
                        break;
                    }
                }

                // 尾已判定 → 局内父物件已收束，不再重臂。
                if (tailJudged)
                    continue;

                if (head.StartTime < rearmedHeadStart)
                {
                    rearmed = head;
                    rearmedHeadStart = head.StartTime;
                }
            }

            if (rearmed != null)
            {
                activeHoldByColumn[column] = rearmed;

                if (classicHoldStates != null && holdByHead.TryGetValue(rearmed, out var rearmedHold))
                    getStableClassicHoldState(classicHoldStates, rearmedHold).OnPressed(time);
            }
        }

        /// <summary>
        /// 对齐 <c>DrawableHoldNote.beginHoldAt</c> 的守卫：按下早于头 Miss 窗左界时不进入持有。
        /// </summary>
        private static bool isWithinHeadBeginHoldWindow(HeadNote head, double time)
        {
            double missWindow = head.HitWindows?.WindowFor(HitResult.Miss) ?? 0;
            return time - head.StartTime >= -missWindow;
        }

        /// <summary>
        /// Session 版 <see cref="OrderedHitPolicyHelper.IsUserTriggerJudgeableNow"/>：
        /// 仍落在 LowestSuccessful（Mania=Meh）窗内则不可被 ForceMiss 提前钉死。
        /// </summary>
        private static bool isStillUserTriggerJudgeable(
            HitObject target,
            double time,
            IReadOnlyDictionary<HeadNote, bool> headWasHit,
            IReadOnlyDictionary<HeadNote, HoldNote> holdByHead)
        {
            if (target.HitWindows == null || ReferenceEquals(target.HitWindows, HitWindows.Empty))
                return false;

            if (target is HeadNote head && holdByHead.TryGetValue(head, out var hold))
            {
                if (!head.HitWindows.CanBeHit(time - head.StartTime))
                    return false;

                if (time > hold.Tail.StartTime)
                {
                    bool headHit = headWasHit.TryGetValue(head, out bool hit) && hit;

                    if (!headHit
                        && hold.Tail.HitWindows != null
                        && !ReferenceEquals(hold.Tail.HitWindows, HitWindows.Empty)
                        && !hold.Tail.HitWindows.CanBeHit(time - hold.Tail.StartTime))
                    {
                        return false;
                    }
                }

                return true;
            }

            return target.HitWindows.CanBeHit(time - target.StartTime);
        }

        private static IEnumerable<LaneTargetState> collectCandidatesForInput(
            List<LaneTargetState> laneStates,
            IBeatmap beatmap,
            double eventTime,
            JudgeModeHelper hitWindowHelper,
            EzEnumJudgeMode judgeMode)
        {
            if (laneStates.Count == 0)
                yield break;

            // 使用基准判定（非 tail lenience）计算时间窗口边界。
            // 对于 tail release，实际窗口更大，但二分查找只用于快速定位起始位置，
            // 后续线性扫描会逐条检查实际窗口（含 lenience）。
            hitWindowHelper.BPM = resolveSimulationBpm(beatmap, eventTime, judgeMode);

            double baseEarlyWindow = hitWindowHelper.WindowFor(HitResult.Miss, true);
            double baseLateWindow = hitWindowHelper.WindowFor(HitResult.Miss, false);

            if (JudgeModeHelper.IsBMSJudgeMode(judgeMode))
            {
                double lenienceForBms = 1;
                BmsJudgeModeJudgement.ExpandMissCollectionWindows(hitWindowHelper, lenienceForBms, ref baseEarlyWindow, ref baseLateWindow);
            }

            // 二分查找定位第一个 StartTime >= eventTime - missLateWindow 的位置。
            // 对于 tail release，使用放大后的窗口确保不遗漏。
            double maxTailLenience = usesTailReleaseLenience(judgeMode) ? TailNote.RELEASE_WINDOW_LENIENCE : 1;
            double searchLowerBound = eventTime - baseLateWindow * maxTailLenience;

            int lo = 0, hi = laneStates.Count;

            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (laneStates[mid].Target.StartTime < searchLowerBound)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            double searchUpperBound = eventTime + baseEarlyWindow * maxTailLenience;

            for (int i = lo; i < laneStates.Count; i++)
            {
                var state = laneStates[i];

                // 已超出时间窗口，提前终止。
                if (state.Target.StartTime > searchUpperBound)
                    break;

                if (state.Judged)
                    continue;

                if (state.Target.HitWindows == null || ReferenceEquals(state.Target.HitWindows, HitWindows.Empty))
                    continue;

                bool useTailReleaseLenience = state.IsTail && usesTailReleaseLenience(judgeMode);
                double lenienceFactor = useTailReleaseLenience ? TailNote.RELEASE_WINDOW_LENIENCE : 1;

                double missEarlyWindow = hitWindowHelper.WindowFor(HitResult.Miss, true) * lenienceFactor;
                double missLateWindow = hitWindowHelper.WindowFor(HitResult.Miss, false) * lenienceFactor;

                if (JudgeModeHelper.IsBMSJudgeMode(judgeMode))
                    BmsJudgeModeJudgement.ExpandMissCollectionWindows(hitWindowHelper, lenienceFactor, ref missEarlyWindow, ref missLateWindow);

                double minTime = state.Target.StartTime - missEarlyWindow;
                double maxTime = state.Target.StartTime + missLateWindow;

                if (eventTime >= minTime && eventTime <= maxTime)
                    yield return state;
            }
        }

        private static bool usesTailReleaseLenience(EzEnumJudgeMode judgeMode)
            => judgeMode is EzEnumJudgeMode.Lazer or EzEnumJudgeMode.StableClassic;

        private static double resolveSimulationBpm(IBeatmap beatmap, double time, EzEnumJudgeMode judgeMode)
        {
            if (judgeMode == EzEnumJudgeMode.O2Jam)
                return O2JudgeModeExtension.GetBPMAtTime(time);

            return getBpmAtTime(beatmap, time);
        }

        private static double getBpmAtTime(IBeatmap beatmap, double time)
        {
            double bpm = beatmap.ControlPointInfo.TimingPointAt(time).BPM;

            if (bpm <= 0)
                bpm = beatmap.BeatmapInfo.BPM;

            if (bpm <= 0)
                bpm = 120;

            return bpm;
        }

        internal static void ApplyFinalResult(
            ScoreProcessor scoreProcessor,
            HitObject target,
            HitResult result,
            double timeOffset,
            double eventTime,
            double gameplayRate,
            EzEnumJudgeMode judgeMode,
            ManiaReplayTimelineRecorder? timelineRecorder = null)
        {
            var judgementResult = new JudgementResult(target, target.Judgement)
            {
                Type = result,
            };

            JudgementResultTimingHelper.ApplyTiming(judgementResult, timeOffset, gameplayRate);

            if (result == HitResult.Miss
                || (result == HitResult.Meh && JudgeModeHelper.MehBreaksCombo(judgeMode)))
            {
                judgementResult.IsComboHit = false;
            }

            scoreProcessor.ApplyResult(judgementResult);
            timelineRecorder?.Record(scoreProcessor, eventTime, gameplayRate);
        }

        internal static void ApplyTransientResult(
            ScoreProcessor scoreProcessor,
            HitObject target,
            HitResult result,
            double timeOffset,
            double eventTime,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder = null)
        {
            var judgementResult = new JudgementResult(target, target.Judgement)
            {
                Type = result,
                IsFinal = false,
            };

            JudgementResultTimingHelper.ApplyTiming(judgementResult, timeOffset, gameplayRate);

            scoreProcessor.ApplyResult(judgementResult);
            timelineRecorder?.Record(scoreProcessor, eventTime, gameplayRate);
        }

        private static void applyBmsEmptyPoor(
            ScoreProcessor scoreProcessor,
            double eventTime,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder)
            => applyBmsEmptyPoor(scoreProcessor, eventTime, 0, gameplayRate, timelineRecorder);

        private static void applyBmsEmptyPoor(
            ScoreProcessor scoreProcessor,
            double eventTime,
            double timeOffset,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder)
        {
            BmsEmptyPoorResult.Apply(scoreProcessor, null, eventTime, timeOffset, gameplayRate);
            timelineRecorder?.Record(scoreProcessor, eventTime, gameplayRate);
        }

        /// <summary>
        /// Applies an auxiliary (non-gameplay-affecting) judgement result for HoldNote parent or HoldNoteBody,
        /// matching live play behaviour where these produce IgnoreHit/ComboBreak/IgnoreMiss entries
        /// in ScoreResultCounts despite having no effect on score, accuracy, or combo.
        /// </summary>
        /// <summary>
        /// [parity] 持有中提早松手且本次松手未判定尾键 → 断连时刻立即产出 Body ComboBreak，
        /// 对齐局内 <c>DrawableHoldNote.EzTriggerBodyAfterTailRelease</c>（isEarlyHoldRelease → <c>Body.TriggerResult(false)</c>）。
        /// 仅作用于松手前的 <paramref name="activeHead"/>（局内 ActiveHold），不得扫同列未来 LN。
        /// 头 Miss 仍可能持有（<c>beginHoldAt</c>），故不要求 headHit。
        /// 一条 LN 多次断连：首次落 final ComboBreak；后续仅在
        /// <see cref="IManiaHoldJudgementStrategy.AllowsRepeatedHoldBreak"/> 为真时补发瞬态 ComboBreak（不改判定态）。
        /// Malody 例外：局内走 <c>TryMalodyHoldOnReleased</c>（Body 记 IgnoreHit），不在此处理。
        /// </summary>
        private static void tryApplyEarlyHoldBreakBody(
            HeadNote? activeHead,
            double eventTime,
            IGameplayEnvironment environment,
            IManiaHoldJudgementStrategy holdStrategy,
            Dictionary<HeadNote, HoldNote> holdByHead,
            IReadOnlyDictionary<int, List<LaneTargetState>> releaseColumns,
            ScoreProcessor scoreProcessor,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder)
        {
            if (activeHead == null)
                return;

            if (MalodyJudgeModeJudgement.IsMalodyMode(environment.JudgeMode)
                || environment.JudgeMode == EzEnumJudgeMode.EZ2AC)
                return;

            if (!holdByHead.TryGetValue(activeHead, out var hold) || hold.Body == null)
                return;

            // 局内 isEarlyHoldRelease：Time < Tail.StartTime。
            if (eventTime - hold.Tail.StartTime + environment.OffsetPlusMania >= 0)
                return;

            if (!releaseColumns.TryGetValue(activeHead.Column, out var releaseStates))
                return;

            LaneTargetState? state = null;

            foreach (var candidate in releaseStates)
            {
                if (ReferenceEquals(candidate.Target, hold.Tail))
                {
                    state = candidate;
                    break;
                }
            }

            if (state == null || state.Judged)
                return;

            // 首次断连已落 Body 判定（final）；后续松手只在允许多次断连的 JudgeMode 下补发瞬态 ComboBreak。
            if (state.BodyJudged)
            {
                if (!holdStrategy.AllowsRepeatedHoldBreak)
                    return;

                ApplyTransientResult(scoreProcessor, hold.Body, HitResult.ComboBreak,
                    ComputeDrawableStoredTimeOffset(eventTime, hold.Body), eventTime, gameplayRate, timelineRecorder);
                return;
            }

            // 断连标志是每条 LN 的单调状态，只在首次断连置位。
            state.HoldBroken = true;
            state.BodyJudged = true;
            ApplyAuxiliaryResult(scoreProcessor, hold.Body, HitResult.ComboBreak,
                ComputeDrawableStoredTimeOffset(eventTime, hold.Body), eventTime, gameplayRate, timelineRecorder);
        }

        /// <summary>
        /// 对齐局内 <see cref="JudgementResult.TimeOffset"/>：
        /// <c>min(eventTime - EndTime, MaximumJudgementOffset)</c>（Body Empty 窗上截断为 ≤0）。
        /// </summary>
        internal static double ComputeDrawableStoredTimeOffset(double eventTime, HitObject target)
            => Math.Min(eventTime - target.GetEndTime(), target.MaximumJudgementOffset);

        internal static void ApplyAuxiliaryResult(
            ScoreProcessor scoreProcessor,
            HitObject target,
            HitResult result,
            double storedTimeOffset,
            double eventTime,
            double gameplayRate,
            ManiaReplayTimelineRecorder? timelineRecorder)
        {
            var judgementResult = new JudgementResult(target, target.Judgement)
            {
                Type = result,
            };
            JudgementResultTimingHelper.ApplyTiming(judgementResult, storedTimeOffset, gameplayRate);
            scoreProcessor.ApplyResult(judgementResult);
            timelineRecorder?.Record(scoreProcessor, eventTime, gameplayRate);
        }

        internal static double ComputeStoredTimeOffset(double eventTime, HitObject target)
            => eventTime - target.GetEndTime();

        /// <summary>
        /// 被动 / 强制落判时使用的结果。炸弹用中性的 Poor 收束判定，不把未触发炸弹计为 Miss。
        /// StableClassic 的 LN 头绑定 <c>IgnoreJudgement</c>，只能落 Ignore 档位。
        /// </summary>
        internal static HitResult ResolveForcedMissResult(HitObject target, EzEnumJudgeMode judgeMode)
            => target switch
            {
                ManiaModBombDrop.BombNote => HitResult.Poor,
                HeadNote when StableClassicJudgeModeJudgement.IsSelected(judgeMode) => HitResult.IgnoreMiss,
                _ => HitResult.Miss
            };

        private static int indexOf(IReadOnlyList<LaneTargetState> laneStates, LaneTargetState candidate)
        {
            for (int i = 0; i < laneStates.Count; i++)
            {
                if (ReferenceEquals(laneStates[i], candidate))
                    return i;
            }

            return -1;
        }
    }
}
