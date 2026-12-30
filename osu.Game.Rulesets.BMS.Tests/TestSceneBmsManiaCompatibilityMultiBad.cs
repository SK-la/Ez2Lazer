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
    /// Drives the default ManiaCompatibility route with replay input and checks that lr2oraja multi-BAD collection is
    /// applied by the live BMS column press path, not only by <c>BmsLaneCandidateSelector</c> in isolation.
    /// </summary>
    /// <remarks>
    /// Default LR2 windows: GOOD ends at 120 ms, BAD ends at 200 ms.
    /// </remarks>
    public partial class TestSceneBmsManiaCompatibilityMultiBad : RateAdjustedBeatmapTestScene
    {
        protected override Ruleset CreateRuleset() => new BMSRuleset();

        private readonly List<JudgementResult> judgementResults = new List<JudgementResult>();
        private ScoreAccessibleReplayPlayer currentPlayer = null!;

        /// <summary>
        /// Note A at 1000, note B at 1150, press at 1150. B is the primary PGREAT; A is 150 ms late, inside the BAD zone,
        /// so the same press judges A as BAD instead of letting it lapse into a missed POOR.
        /// </summary>
        [Test]
        public void TestPressJudgesEarlierBadZoneNoteAsBad()
        {
            performTest(
                new List<BMSHitObject>
                {
                    new BMSNote { StartTime = 1000, Column = 0 },
                    new BMSNote { StartTime = 1150, Column = 0 },
                },
                new List<ReplayFrame>
                {
                    new ManiaReplayFrame(1150, ManiaAction.Key1),
                    new ManiaReplayFrame(1250),
                });

            AddAssert("results", () => string.Join(" | ", resultsByTime().Select(r => r.Time + "=" + r.Result)), () => Is.EqualTo("1000=Meh | 1150=Perfect"));
        }

        /// <summary>
        /// Control: with no press, both notes lapse into missed POOR, so the BAD above comes from the press.
        /// </summary>
        [Test]
        public void TestNoPressLeavesBothNotesMissed()
        {
            performTest(
                new List<BMSHitObject>
                {
                    new BMSNote { StartTime = 1000, Column = 0 },
                    new BMSNote { StartTime = 1150, Column = 0 },
                },
                new List<ReplayFrame>
                {
                    new ManiaReplayFrame(0),
                });

            AddAssert("both notes missed", () => resultsByTime().Select(r => r.Result).ToArray(), () => Is.EqualTo(new[] { HitResult.Miss, HitResult.Miss }));
        }

        /// <summary>
        /// A classic LN at 1000 followed by a note at 1150 pressed at 1150. The LN head is 150 ms late (BAD zone) but is
        /// the leading long-note prefix before the primary, which lr2oraja strips, so the LN is not judged BAD.
        /// </summary>
        [Test]
        public void TestLeadingLongNotePrefixIsNotJudgedBad()
        {
            performTest(
                new List<BMSHitObject>
                {
                    new BMSHoldNote { StartTime = 1000, Duration = 1500, Column = 0 },
                    new BMSNote { StartTime = 1150, Column = 0 },
                },
                new List<ReplayFrame>
                {
                    new ManiaReplayFrame(1150, ManiaAction.Key1),
                    new ManiaReplayFrame(1250),
                }, EzEnumJudgePrecedence.Combo);

            AddAssert("long note not judged BAD", () => judgementResults.Where(j => j.HitObject is TailNote).Select(j => j.Type).ToArray(), () => Is.EqualTo(new[] { HitResult.Miss }));
            AddAssert("later note judged PGREAT", () => judgementResults.Where(j => j.HitObject is BmsManiaNote).Select(j => j.Type).ToArray(), () => Is.EqualTo(new[] { HitResult.Perfect }));
        }

        private (double Time, HitResult Result)[] resultsByTime()
            => judgementResults
               .Where(j => j.Type is not (HitResult.IgnoreHit or HitResult.IgnoreMiss or HitResult.ComboBreak))
               .Select(j => (j.HitObject.StartTime, j.Type))
               .OrderBy(j => j.StartTime)
               .ToArray();

        private void performTest(List<BMSHitObject> hitObjects, List<ReplayFrame> frames, EzEnumJudgePrecedence? precedence = null)
        {
            EzEnumJudgePrecedence previous = GlobalConfigStore.EzConfig.Get<EzEnumJudgePrecedence>(Ez2Setting.JudgePrecedence);
            AddStep("load replay player", () =>
            {
                if (precedence != null)
                    GlobalConfigStore.EzConfig.SetValue(Ez2Setting.JudgePrecedence, precedence.Value);
                var beatmap = new BMSBeatmap
                {
                    TotalColumns = 8,
                    BeatmapInfo =
                    {
                        Ruleset = new BMSRuleset().RulesetInfo,
                    },
                };

                beatmap.HitObjects.AddRange(hitObjects);

                Beatmap.Value = CreateWorkingBeatmap(beatmap);
                Ruleset.Value = new BMSRuleset().RulesetInfo;

                var player = new ScoreAccessibleReplayPlayer(new Score { Replay = new Replay { Frames = frames } });

                player.OnLoadComplete += _ =>
                {
                    player.ScoreProcessor.NewJudgement += result =>
                    {
                        if (currentPlayer == player)
                            judgementResults.Add(result);
                    };
                };

                judgementResults.Clear();
                LoadScreen(currentPlayer = player);
            });

            AddUntilStep("player loaded", () => currentPlayer.IsCurrentScreen());
            AddUntilStep("play completed", () => currentPlayer.ScoreProcessor.HasCompleted.Value);
            AddStep("restore precedence", () => GlobalConfigStore.EzConfig.SetValue(Ez2Setting.JudgePrecedence, previous));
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
