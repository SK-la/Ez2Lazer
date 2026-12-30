// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Screens;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Replays;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Objects;
using osu.Game.Rulesets.BMS.UI;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Replays;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BMS.Tests
{
    /// <summary>
    /// Drives the default ManiaCompatibility route with replay input and checks that a BMS long note is judged
    /// through the mania column key path with LR2 LNTYPE_LONGNOTE rules (#421 section 3, commit e69a42eb67).
    /// </summary>
    /// <remarks>
    /// The mania baseline for the same input is <c>TestSceneHoldNoteInput</c>: mania judges head and tail separately,
    /// and a release after the tail misses the tail. LR2 scores the long note once, on the tail, and does not
    /// penalise holding past the end.
    /// </remarks>
    public partial class TestSceneBmsManiaCompatibilityLongNoteInput : RateAdjustedBeatmapTestScene
    {
        protected override Ruleset CreateRuleset() => new BMSRuleset();

        private const double time_head = 1500;
        private const double time_tail = 4000;
        private const double time_after_tail = 5250;

        private readonly List<JudgementResult> judgementResults = new List<JudgementResult>();
        private readonly List<(JudgementResult Result, double Time)> timedJudgements = new List<(JudgementResult, double)>();
        private ScoreAccessibleReplayPlayer currentPlayer = null!;

        [Test]
        public void TestCompatibilityRouteUsesLr2ManiaPlayfield()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(time_head, ManiaAction.Key1),
                new ManiaReplayFrame(time_tail),
            });

            AddAssert("playfield is the LR2 BMS playfield", () => currentPlayer.DrawableRuleset.Playfield is BmsLr2ManiaPlayfield);
            AddAssert("long note objects are BMS mania hold objects", () => judgementResults.Any(j => j.HitObject is BmsManiaHoldNote) && judgementResults.Any(j => j.HitObject is BmsManiaTailNote));
        }

        /// <summary>
        /// Press at the head, release at the tail. The head only records the press; the tail carries the one judgement.
        /// </summary>
        [Test]
        public void TestPressAndReleaseAtTailScoresOnce()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(time_head, ManiaAction.Key1),
                new ManiaReplayFrame(time_tail),
            });

            assertHead(HitResult.IgnoreHit);
            assertTail(HitResult.Perfect);
            assertJudgedNotes(HitResult.Perfect);
        }

        /// <summary>
        /// Holding past the tail keeps the head judgement in LR2. Mania would miss the tail here.
        /// </summary>
        [Test]
        public void TestHoldingPastTailKeepsHeadJudgement()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(time_head, ManiaAction.Key1),
                new ManiaReplayFrame(time_after_tail),
            });

            assertHead(HitResult.IgnoreHit);
            assertTail(HitResult.Perfect);
            assertJudgedNotes(HitResult.Perfect);
        }

        /// <summary>
        /// Releasing well before the tail settles as BAD.
        /// </summary>
        [Test]
        public void TestEarlyReleaseSettlesAsBad()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(time_head, ManiaAction.Key1),
                new ManiaReplayFrame(time_head + 800),
            });

            assertHead(HitResult.IgnoreHit);
            assertTail(HitResult.Meh);
            assertJudgedNotes(HitResult.Meh);
        }

        [Test]
        public void TestNoInputMissesOnce()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(0),
                new ManiaReplayFrame(time_after_tail),
            });

            assertTail(HitResult.Miss);
            assertJudgedNotes(HitResult.Miss);
            AddAssert("missed hold settles after head BAD window and before tail", () =>
            {
                var tailMiss = timedJudgements.Single(j => j.Result.HitObject is TailNote);
                return tailMiss.Time >= time_head + 200 && tailMiss.Time < time_tail;
            });
        }

        /// <summary>
        /// A late BAD press (+150 ms, past the 100 ms GOOD window) does not start the hold, so the note is missed.
        /// </summary>
        [Test]
        public void TestLateBadPressDoesNotStartHold()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(time_head + 150, ManiaAction.Key1),
                new ManiaReplayFrame(time_after_tail),
            });

            assertTail(HitResult.Miss);
            assertJudgedNotes(HitResult.Miss);
        }

        /// <summary>
        /// EZ2AC and Malody bind mania tails to an ignore-only judgement. LR2 still scores the long note on the tail,
        /// so a held release must apply Good/Perfect instead of throwing an invalid hit result.
        /// </summary>
        [Test]
        public void TestEz2AcJudgeModeStillScoresLr2Tail()
        {
            var previous = GlobalConfigStore.EzConfig.Get<EzEnumJudgeMode>(Ez2Setting.ManiaJudgeMode);
            AddStep("use EZ2AC mania judge mode", () => GlobalConfigStore.EzConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.EZ2AC));

            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(time_head, ManiaAction.Key1),
                new ManiaReplayFrame(time_tail),
            });

            assertHead(HitResult.IgnoreHit);
            assertTail(HitResult.Perfect);
            assertJudgedNotes(HitResult.Perfect);
            AddStep("restore mania judge mode", () => GlobalConfigStore.EzConfig.SetValue(Ez2Setting.ManiaJudgeMode, previous));
        }

        /// <summary>
        /// IX-06 / LR2 CN: Head GOOD + valid tail release produces two independent judgements (GOOD + Perfect).
        /// </summary>
        [Test]
        public void TestChargeNoteScoresHeadAndTailIndependently()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(time_head + 80, ManiaAction.Key1),
                new ManiaReplayFrame(time_tail),
            }, explicitLnMode: 2);

            assertHead(HitResult.Good);
            assertTail(HitResult.Perfect);
            assertJudgedNotes(HitResult.Good, HitResult.Perfect);
        }

        /// <summary>
        /// LR-10: Missing a CN head in LR2 emits head Miss and tail Miss once without duplicating at tail.
        /// </summary>
        [Test]
        public void TestChargeNoteMissedHeadEmitsHeadAndTailMissOnce()
        {
            performTest(new List<ReplayFrame>
            {
                new ManiaReplayFrame(0),
                new ManiaReplayFrame(time_after_tail),
            }, explicitLnMode: 2);

            assertHead(HitResult.Miss);
            assertTail(HitResult.Miss);
            assertJudgedNotes(HitResult.Miss, HitResult.Miss);
        }

        private void assertHead(HitResult result)
            => AddAssert($"head judged as {result}", () => judgementResults.Where(j => j.HitObject is HeadNote).Select(j => j.Type).ToArray(), () => Is.EqualTo(new[] { result }));

        private void assertTail(HitResult result)
            => AddAssert($"tail judged as {result}", () => judgementResults.Where(j => j.HitObject is TailNote).Select(j => j.Type).ToArray(), () => Is.EqualTo(new[] { result }));

        /// <summary>
        /// Results that count as judged chart notes in the BMS metrics: everything except the ignore results and the
        /// mania hold-body <see cref="HitResult.ComboBreak"/>, which <see cref="osu.Game.Rulesets.BMS.Scoring.BmsScoreMetrics"/> does not count.
        /// </summary>
        private void assertJudgedNotes(params HitResult[] expected)
            => AddAssert($"judged notes are {string.Join(", ", expected)}",
                () => judgementResults.Select(j => j.Type).Where(t => t is not (HitResult.IgnoreHit or HitResult.IgnoreMiss or HitResult.ComboBreak)).ToArray(),
                () => Is.EqualTo(expected));

        private void performTest(List<ReplayFrame> frames, int explicitLnMode = 0)
        {
            AddStep("load replay player", () =>
            {
                var beatmap = new BMSBeatmap
                {
                    TotalColumns = 8,
                    HitObjects =
                    {
                        new BMSHoldNote
                        {
                            StartTime = time_head,
                            Duration = time_tail - time_head,
                            Column = 0,
                            ExplicitLnMode = explicitLnMode,
                        },
                    },
                    BeatmapInfo =
                    {
                        Ruleset = new BMSRuleset().RulesetInfo,
                    },
                };

                Beatmap.Value = CreateWorkingBeatmap(beatmap);
                Ruleset.Value = new BMSRuleset().RulesetInfo;

                var player = new ScoreAccessibleReplayPlayer(new Score { Replay = new Replay { Frames = frames } });

                player.OnLoadComplete += _ =>
                {
                    player.ScoreProcessor.NewJudgement += result =>
                    {
                        if (currentPlayer == player)
                        {
                            judgementResults.Add(result);
                            timedJudgements.Add((result, player.DrawableRuleset.Playfield.Time.Current));
                        }
                    };
                };

                judgementResults.Clear();
                timedJudgements.Clear();
                LoadScreen(currentPlayer = player);
            });

            AddUntilStep("player loaded", () => currentPlayer.IsCurrentScreen());
            AddUntilStep("play completed", () => currentPlayer.ScoreProcessor.HasCompleted.Value);
        }

        private partial class ScoreAccessibleReplayPlayer : ReplayPlayer
        {
            public new ScoreProcessor ScoreProcessor => base.ScoreProcessor;

            public new DrawableRuleset DrawableRuleset => base.DrawableRuleset;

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
