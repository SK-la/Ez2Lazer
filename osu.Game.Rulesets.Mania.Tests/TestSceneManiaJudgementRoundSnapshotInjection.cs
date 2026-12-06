// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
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
    /// 注入快照的场景独立成类：framework 测试宿主在同一场景实例内共享依赖容器，
    /// 与「无注入」场景分开放置，避免注入缓存跨用例存活。
    /// </summary>
    public partial class TestSceneManiaJudgementRoundSnapshotInjection : OsuTestScene
    {
        protected override Ruleset CreateRuleset() => new ManiaRuleset();

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        private DrawableManiaRuleset drawableRuleset = null!;

        [Test]
        public void TestInjectedSnapshotPinsJudgementRound()
        {
            // 全局配置故意与快照不同：注入快照（Player 在创建 Drawable 前缓存）必须优先于全局解析。
            AddStep("set provoking global judge mode", () => ezConfig.SetValue(Ez2Setting.ManiaJudgeMode, EzEnumJudgeMode.O2Jam));

            AddStep("inject environment snapshot", () =>
                Dependencies.Cache(new GameplayEnvironment
                {
                    JudgeMode = EzEnumJudgeMode.StableClassic,
                    HealthMode = EzEnumHealthMode.IIDX_HD,
                    JudgePrecedence = EzEnumJudgePrecedence.Earliest,
                }));

            createDrawable();

            AddAssert("judgement round pinned to snapshot judge mode",
                () => drawableRuleset.JudgementRound!.Environment.JudgeMode == EzEnumJudgeMode.StableClassic);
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
