// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Objects;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Mania.Tests
{
    /// <summary>
    /// 「无注入」对照场景独立成类：framework 测试宿主在同一场景实例内共享依赖容器，
    /// 与「注入快照」场景分开放置，保证本场景不携带任何注入快照。
    /// </summary>
    public partial class TestSceneManiaJudgementRoundSnapshotFallback : OsuTestScene
    {
        protected override Ruleset CreateRuleset() => new ManiaRuleset();

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        private DrawableManiaRuleset drawableRuleset = null!;

        [Test]
        public void TestWithoutSnapshotFollowsGlobalConfig()
        {
            AddStep("set global judge mode", () => ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.O2Jam));

            createDrawable();

            AddAssert("judgement round follows global config",
                () => drawableRuleset.JudgementRound!.Environment.JudgeMode == EzEnumJudgeMode.O2Jam);
        }

        private void createDrawable()
        {
            AddStep("create drawable mania ruleset", () =>
            {
                Child = drawableRuleset = (DrawableManiaRuleset)Ruleset.Value.CreateInstance().CreateDrawableRulesetWith(createTestBeatmap());
            });
            AddUntilStep("drawable loaded", () => drawableRuleset.IsLoaded);
        }

        private ManiaBeatmap createTestBeatmap()
        {
            const double beat_length = 500;

            var beatmap = new ManiaBeatmap(new StageDefinition(1))
            {
                HitObjects =
                {
                    new Note { StartTime = 0 },
                    new Note { StartTime = beat_length / 4 },
                    new Note { StartTime = beat_length / 2 },
                    new Note { StartTime = beat_length }
                },
                ControlPointInfo = new ControlPointInfo(),
                BeatmapInfo = { Ruleset = Ruleset.Value },
            };

            foreach (var note in beatmap.HitObjects)
                note.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint
            {
                BeatLength = beat_length
            });

            return beatmap;
        }
    }
}
