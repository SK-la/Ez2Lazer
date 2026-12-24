// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Replays;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Replays;
using osu.Game.Rulesets.Mania.Tests.EzMania.ReplayJudge;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Mania.Tests
{
    /// <summary>
    /// 被动 miss 迟于后续音符落判：局内记录的血量曲线须按判定发生的时刻前进，miss 的偏移即落判时的迟到量。
    /// </summary>
    public partial class TestScenePassiveMissJudgementTime : RateAdjustedBeatmapTestScene
    {
        private const double missed_note_time = 2000;
        private const double later_hit_time = 2100;

        protected override Ruleset CreateRuleset() => new ManiaRuleset();

        private ScoreAccessibleReplayPlayer currentPlayer = null!;
        private GameplayEnvironment environment = null!;

        [TearDown]
        public void TearDown() => ReplayJudgeTestConfig.ResetGlobalConfig();

        [TestCase(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer)]
        [TestCase(EzEnumJudgeMode.Malody_E, EzEnumHealthMode.Lazer)]
        [TestCase(EzEnumJudgeMode.IIDX_HD, EzEnumHealthMode.IIDX_HD)]
        public void TestMissInColumnWithoutPress(EzEnumJudgeMode judgeMode, EzEnumHealthMode healthMode)
        {
            environment = ReplayJudgeTestConfig.Create(judgeMode, healthMode);

            play(
                new List<ManiaHitObject>
                {
                    new Note { StartTime = missed_note_time, Column = 1 },
                    new Note { StartTime = later_hit_time, Column = 0 },
                    new Note { StartTime = 2200, Column = 0 },
                    new Note { StartTime = 3000, Column = 0 },
                },
                new List<ReplayFrame>
                {
                    new ManiaReplayFrame(later_hit_time, ManiaAction.Key1),
                    new ManiaReplayFrame(2110),
                    new ManiaReplayFrame(2200, ManiaAction.Key1),
                    new ManiaReplayFrame(2210),
                    new ManiaReplayFrame(3000, ManiaAction.Key1),
                    new ManiaReplayFrame(3010),
                });

            assertMissOffsetIsLateness();
            assertHealthGraphFollowsJudgementTime();
        }

        [Test]
        public void TestMissInColumnWithEarlierPress()
        {
            environment = ReplayJudgeTestConfig.Create(EzEnumJudgeMode.Lazer, EzEnumHealthMode.Lazer);

            const double earlier_press_time = 1500;

            play(
                new List<ManiaHitObject>
                {
                    new Note { StartTime = earlier_press_time, Column = 1 },
                    new Note { StartTime = missed_note_time, Column = 1 },
                    new Note { StartTime = later_hit_time, Column = 0 },
                    new Note { StartTime = 2200, Column = 0 },
                    new Note { StartTime = 3000, Column = 0 },
                },
                new List<ReplayFrame>
                {
                    new ManiaReplayFrame(earlier_press_time, ManiaAction.Key2),
                    new ManiaReplayFrame(1510),
                    new ManiaReplayFrame(later_hit_time, ManiaAction.Key1),
                    new ManiaReplayFrame(2110),
                    new ManiaReplayFrame(2200, ManiaAction.Key1),
                    new ManiaReplayFrame(2210),
                    new ManiaReplayFrame(3000, ManiaAction.Key1),
                    new ManiaReplayFrame(3010),
                });

            assertMissOffsetIsLateness();
            assertHealthGraphFollowsJudgementTime();
        }

        private void assertMissOffsetIsLateness()
        {
            AddAssert("miss offset is its lateness", () =>
            {
                var hitEvents = currentPlayer.ScoreProcessor.HitEvents;
                var graph = currentPlayer.Score.ScoreInfo.HealthGraph;

                int missIndex = hitEvents.ToList().FindIndex(isMissedNote);
                var miss = hitEvents[missIndex];

                // 每个判定各追加一个血量点，二者按同一顺序一一对应。
                if (miss.Result == HitResult.Miss
                    && miss.TimeOffset > 0
                    && hitEvents.Count == graph.Count
                    && Math.Abs(missed_note_time + miss.TimeOffset - graph[missIndex].Time) < 0.01)
                {
                    return true;
                }

                throw new AssertionException($"miss result={miss.Result} offset={miss.TimeOffset} health graph=[{describe(graph)}]");
            });
        }

        private void assertHealthGraphFollowsJudgementTime()
        {
            AddAssert("health graph time never goes backwards", () =>
            {
                var graph = currentPlayer.Score.ScoreInfo.HealthGraph;

                for (int i = 1; i < graph.Count; i++)
                {
                    if (graph[i].Time < graph[i - 1].Time)
                        throw new AssertionException($"health graph goes backwards: [{describe(graph)}]");
                }

                return graph.Count > 0;
            });

            AddAssert("miss health point is after the earlier judged hit", () =>
            {
                var hitEvents = currentPlayer.ScoreProcessor.HitEvents;
                var graph = currentPlayer.Score.ScoreInfo.HealthGraph;

                int missIndex = hitEvents.ToList().FindIndex(isMissedNote);

                if (missIndex > 0 && graph[missIndex].Time > later_hit_time)
                    return true;

                throw new AssertionException($"miss index={missIndex} health graph=[{describe(graph)}]");
            });
        }

        private static bool isMissedNote(HitEvent hitEvent)
            => hitEvent.HitObject.StartTime == missed_note_time && (hitEvent.HitObject as IHasColumn)?.Column == 1;

        private static string describe(IEnumerable<HealthValue> graph)
            => string.Join(", ", graph.Select(v => FormattableString.Invariant($"({v.Time:F1}, {v.Health:F4})")));

        private void play(List<ManiaHitObject> hitObjects, List<ReplayFrame> frames)
        {
            AddStep("configure environment", () => ReplayJudgeTestConfig.ApplyToGlobalConfig(environment));

            AddStep("load player", () =>
            {
                var beatmap = new ManiaBeatmap(new StageDefinition(4))
                {
                    HitObjects = hitObjects,
                    BeatmapInfo =
                    {
                        Ruleset = new ManiaRuleset().RulesetInfo,
                    },
                };

                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
                beatmap.ControlPointInfo.Add(0, new EffectControlPoint { ScrollSpeed = 0.1f });

                Beatmap.Value = CreateWorkingBeatmap(beatmap);

                var score = new Score { Replay = new Replay { Frames = frames } };
                ReplayJudgeTestConfig.ApplyEmbeddedModes(score, environment);
                LoadScreen(currentPlayer = new ScoreAccessibleReplayPlayer(score));
            });

            AddUntilStep("wait for player", () => currentPlayer is { IsLoaded: true, LoadedBeatmapSuccessfully: true });
            AddUntilStep("wait for completion", () => currentPlayer.ScoreProcessor.HasCompleted.Value);
        }

        private partial class ScoreAccessibleReplayPlayer : ReplayPlayer
        {
            public new ScoreProcessor ScoreProcessor => base.ScoreProcessor;

            protected override bool PauseOnFocusLost => false;

            public ScoreAccessibleReplayPlayer(Score score)
                : base(score, new PlayerConfiguration
                {
                    AllowPause = false,
                    ShowResults = false,
                })
            {
            }
        }
    }
}
