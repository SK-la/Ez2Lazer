// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Replays;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.EzMania.Mods.LAsMods;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Scoring;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Mania.EzMania.ReplayJudge
{
    /// <summary>
    /// 无绘制 replay 判定 Session：replay 边沿 → ColumnSimulator → Strategy(Replica) → <see cref="ScoreProcessor.HitEvents"/>。
    /// </summary>
    public static class ManiaReplaySession
    {
        /// <summary>
        /// 一遍 Session 判定，经 <see cref="ScoreProcessor.PopulateScore"/> 写回 <paramref name="score"/> 并返回。
        /// </summary>
        public static Score Run(Score score, IBeatmap beatmap, IGameplayEnvironment environment, CancellationToken cancellationToken = default)
        {
            var (scoreProcessor, _) = run(score, beatmap, environment, recordTimeline: false, cancellationToken);

            // Transfer HitEvents from scoreProcessor to ScoreInfo.
            score.ScoreInfo.HitEvents = scoreProcessor.HitEvents.ToList();
            scoreProcessor.PopulateScore(score.ScoreInfo);

            return score;
        }

        /// <summary>
        /// 工具 API：返回 <see cref="Run"/> 产出的 HitEvents；当前生产路径不调用。
        /// </summary>
        public static IReadOnlyList<HitEvent> RunHitEvents(Score score, IBeatmap beatmap, IGameplayEnvironment environment, CancellationToken cancellationToken = default)
            => Run(score, beatmap, environment, cancellationToken).ScoreInfo.HitEvents;

        /// <summary>
        /// 一遍 Session 判定同时采集分数时间线（与 <see cref="Run"/> 同源 SP，不经 HitEvents 二次重放）。
        /// </summary>
        public static EzScoreTimeline RunTimeline(Score score, IBeatmap beatmap, IGameplayEnvironment environment, CancellationToken cancellationToken = default)
        {
            var (_, timeline) = run(score, beatmap, environment, recordTimeline: true, cancellationToken);
            return timeline ?? new EzScoreTimeline(Array.Empty<EzScoreTimelineSnapshot>());
        }

        /// <summary>
        /// 一遍 Session 判定：同时写回 <see cref="Score"/> 并返回 <see cref="EzScoreTimeline"/>（Service 层多出口）。
        /// </summary>
        public static (Score Score, EzScoreTimeline Timeline) RunWithTimeline(Score score,
                                                                              IBeatmap beatmap,
                                                                              IGameplayEnvironment environment,
                                                                              CancellationToken cancellationToken = default)
        {
            var (scoreProcessor, timeline) = run(score, beatmap, environment, recordTimeline: true, cancellationToken);

            score.ScoreInfo.HitEvents = scoreProcessor.HitEvents.ToList();
            scoreProcessor.PopulateScore(score.ScoreInfo);

            return (score, timeline ?? new EzScoreTimeline(Array.Empty<EzScoreTimelineSnapshot>()));
        }

        private static (ScoreProcessor scoreProcessor, EzScoreTimeline? timeline) run(
            Score score,
            IBeatmap beatmap,
            IGameplayEnvironment environment,
            bool recordTimeline,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(score);
            ArgumentNullException.ThrowIfNull(score.Replay);
            ArgumentNullException.ThrowIfNull(beatmap);

            var ruleset = score.ScoreInfo.Ruleset.CreateInstance();
            var scoreProcessor = ruleset.CreateScoreProcessor();
            // [Ez] Defence in depth: ScoreInfo.Mods already strips UnknownMod; keep Session free of unresolved mods.
            var resolvedMods = EzModCompatibility.StripUnknown(score.ScoreInfo.Mods);
            scoreProcessor.Mods.Value = resolvedMods;

            if (scoreProcessor is ManiaScoreProcessor maniaScoreProcessor)
                maniaScoreProcessor.JudgeModeOverride = environment.JudgeMode;

            var simulationEnvironment = createSimulationEnvironment(environment);

            // 副本由 ManiaReplaySessionService 经 ManiaSimulationBeatmapProvider 提供（每个 (谱面, mods, JudgeMode) 一份），
            // 静态入口直接调用时用调用方实例；这里只负责绑定，且必须早于 ApplyBeatmap，
            // 否则 MaximumBaseScore 会按官方尾 Perfect 虚高。
            ManiaBeatmapBinding.BindForSimulation(beatmap, simulationEnvironment.JudgeMode);

            scoreProcessor.ApplyBeatmap(beatmap);

            if (score.ScoreInfo.IsLegacyScore)
                scoreProcessor.IsLegacyScore = true;

            foreach (var mod in resolvedMods.OfType<IApplicableToScoreProcessor>())
                mod.ApplyToScoreProcessor(scoreProcessor);

            var recorder = recordTimeline ? new ManiaReplayTimelineRecorder() : null;

            double gameplayRate = ModUtils.CalculateRateWithMods(resolvedMods);
            recorder?.RecordInitial(scoreProcessor, gameplayRate);

            var targets = buildTargets(beatmap, simulationEnvironment.JudgeMode);

            var holdByHead = new Dictionary<HeadNote, HoldNote>();
            var headByTail = new Dictionary<TailNote, HeadNote>();

            foreach (var hitObject in beatmap.HitObjects)
            {
                if (hitObject is HoldNote hold)
                {
                    headByTail[hold.Tail] = hold.Head;
                    holdByHead[hold.Head] = hold;
                }
            }

            if (score.Replay.Frames.Count == 0)
            {
                // Zero frames: still need to generate all-miss HitEvents
                // so that extended statistics can display.
                applyForcedMisses(scoreProcessor, targets, holdByHead, headByTail, simulationEnvironment.JudgeMode, gameplayRate, CancellationToken.None, recorder);
                scoreProcessor.PopulateScore(score.ScoreInfo);

                return (scoreProcessor, recordTimeline ? new EzScoreTimeline(Array.Empty<EzScoreTimelineSnapshot>()) : null);
            }

            var noteStrategy = ManiaJudgementRegistry.GetNoteStrategy(simulationEnvironment);

            var holdStrategy = ManiaJudgementRegistry.GetHoldStrategy(simulationEnvironment);

            buildColumnMaps(targets, out var pressColumns, out var releaseColumns);

            var inputData = parseReplayFrames(score.Replay, environment);

            ManiaReplaySessionSimulator.Simulate(
                beatmap,
                simulationEnvironment,
                pressColumns,
                releaseColumns,
                holdByHead,
                headByTail,
                noteStrategy,
                holdStrategy,
                scoreProcessor,
                gameplayRate,
                inputData,
                recorder,
                cancellationToken);

            applyForcedMisses(scoreProcessor, targets, holdByHead, headByTail, simulationEnvironment.JudgeMode, gameplayRate, cancellationToken, recorder);

            return (scoreProcessor, recorder?.Build());
        }

        private static IGameplayEnvironment createSimulationEnvironment(IGameplayEnvironment environment)
        {
            if (!environment.ApplyInputOffsetViaReplayFrameShift || environment.OffsetPlusMania == 0)
                return environment;

            return new GameplayEnvironment
            {
                JudgeMode = environment.JudgeMode,
                HealthMode = environment.HealthMode,
                JudgePrecedence = environment.JudgePrecedence,
                OffsetPlusMania = 0,
                BmsPoorHitResultEnable = environment.BmsPoorHitResultEnable,
            };
        }

        /// <summary>
        /// ReplayFrame → 边沿（BatchAllEvents）。实现见 <see cref="ManiaReplayFrameEdgeParser"/>。
        /// </summary>
        private static ManiaReplayInputData parseReplayFrames(Replay replay, IGameplayEnvironment environment)
        {
            double frameTimeOffset = environment.ApplyInputOffsetViaReplayFrameShift ? environment.OffsetPlusMania : 0;
            return ManiaReplayFrameEdgeParser.ParseAll(replay, frameTimeOffset);
        }

        private static void applyForcedMisses(
            ScoreProcessor scoreProcessor,
            List<LaneTargetState> targets,
            Dictionary<HeadNote, HoldNote> holdByHead,
            Dictionary<TailNote, HeadNote> headByTail,
            EzEnumJudgeMode judgeMode,
            double gameplayRate,
            CancellationToken cancellationToken,
            ManiaReplayTimelineRecorder? recorder)
        {
            // 与局内被动 miss 一致：按各自的到期时刻依次落判，偏移即到期时的迟到量。
            var pending = targets.Where(state => !state.Judged)
                                 .Select(state => (State: state, Deadline: ManiaReplaySessionSimulator.GetSessionAutoMissDeadline(state.Target, judgeMode)))
                                 .OrderBy(entry => entry.Deadline);

            foreach (var (state, missEventTime) in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();

                state.Judged = true;

                HitResult forcedResult = ManiaReplaySessionSimulator.ResolveForcedMissResult(state.Target, judgeMode);
                state.Result = forcedResult;

                double storedOffset = ManiaReplaySessionSimulator.ComputeDrawableStoredTimeOffset(missEventTime, state.Target);
                ManiaReplaySessionSimulator.ApplyFinalResult(
                    scoreProcessor,
                    state.Target,
                    forcedResult,
                    storedOffset,
                    missEventTime,
                    gameplayRate,
                    judgeMode,
                    recorder);

                // For forced-missed tail notes, also apply HoldNote parent and Body
                // auxiliary results so statistics match live play.
                if (state.Target is TailNote tailNote && headByTail.TryGetValue(tailNote, out var linkedHead)
                                                      && holdByHead.TryGetValue(linkedHead, out var hold))
                {
                    // 断连时刻已产出 Body ComboBreak 的（BodyJudged），对齐局内不重复补判。
                    if (hold.Body != null && !state.BodyJudged)
                    {
                        state.BodyJudged = true;
                        ManiaReplaySessionSimulator.ApplyAuxiliaryResult(
                            scoreProcessor,
                            hold.Body,
                            HitResult.ComboBreak,
                            ManiaReplaySessionSimulator.ComputeDrawableStoredTimeOffset(missEventTime, hold.Body),
                            missEventTime,
                            gameplayRate,
                            recorder);
                    }

                    ManiaReplaySessionSimulator.ApplyAuxiliaryResult(scoreProcessor, hold, HitResult.IgnoreMiss, storedOffset, missEventTime, gameplayRate, recorder);
                }
            }
        }

        private static List<LaneTargetState> buildTargets(IBeatmap beatmap, EzEnumJudgeMode judgeMode)
        {
            var targets = new List<LaneTargetState>();

            foreach (var hitObject in beatmap.HitObjects)
            {
                if (hitObject is ManiaModBombDrop.BombNote bomb)
                    bomb.WasTriggered = false;

                collectJudgementTargets(hitObject, targets, judgeMode);
            }

            targets.Sort((a, b) =>
            {
                int timeComparison = a.Target.StartTime.CompareTo(b.Target.StartTime);
                if (timeComparison != 0)
                    return timeComparison;

                int colA = (a.Target as IHasColumn)?.Column ?? 0;
                int colB = (b.Target as IHasColumn)?.Column ?? 0;
                return colA.CompareTo(colB);
            });

            return targets;
        }

        private static void collectJudgementTargets(HitObject hitObject, List<LaneTargetState> targets, EzEnumJudgeMode judgeMode)
        {
            // [Ez] StableClassic 的 LN 头绑定 IgnoreJudgement（头本身不产生档位），但仍是判定目标：
            // 局内要按它记「最近按下」并落一枚 IgnoreHit/IgnoreMiss 收束结算门闩，Session 必须同样收它，
            // 否则 OnPressed 永不触发 → 尾判按「从未按下」求值（持过尾被判 Miss），且统计缺头这一档。
            bool stableClassicHead = hitObject is HeadNote && StableClassicJudgeModeJudgement.IsSelected(judgeMode);

            if (hitObject.HitWindows != null
                && !ReferenceEquals(hitObject.HitWindows, HitWindows.Empty)
                && (stableClassicHead || hitObject.Judgement.MaxResult != HitResult.IgnoreHit))
            {
                targets.Add(new LaneTargetState(hitObject));
            }

            foreach (var nested in hitObject.NestedHitObjects)
                collectJudgementTargets(nested, targets, judgeMode);
        }

        private static void buildColumnMaps(
            List<LaneTargetState> targets,
            out Dictionary<int, List<LaneTargetState>> pressColumns,
            out Dictionary<int, List<LaneTargetState>> releaseColumns)
        {
            pressColumns = new Dictionary<int, List<LaneTargetState>>();
            releaseColumns = new Dictionary<int, List<LaneTargetState>>();

            foreach (var state in targets)
            {
                if (state.Target is not IHasColumn hasColumn)
                    continue;

                var dict = state.IsTail ? releaseColumns : pressColumns;

                if (!dict.TryGetValue(hasColumn.Column, out var list))
                {
                    list = new List<LaneTargetState>();
                    dict[hasColumn.Column] = list;
                }

                list.Add(state);
            }

            foreach (var list in pressColumns.Values.Concat(releaseColumns.Values))
                list.Sort((a, b) => a.Target.StartTime.CompareTo(b.Target.StartTime));
        }
    }
}
