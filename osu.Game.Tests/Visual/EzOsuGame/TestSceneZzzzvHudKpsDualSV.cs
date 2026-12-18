// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.EzOsuGame.Beatmaps;
using osu.Game.EzOsuGame.HUD;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using osuTK;

namespace osu.Game.Tests.Visual.EzOsuGame
{
    public partial class TestSceneZzzzvHudKpsDualSV : OsuTestScene
    {
        private ZzzzvHudKpsDualSV chart = null!;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Child = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Black,
                    },
                    chart = new ZzzzvHudKpsDualSV
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Position = Vector2.Zero,
                    }
                }
            };
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("reset chart", () =>
            {
                chart.Clear();
                Ruleset.Value = new ManiaRuleset().RulesetInfo;
                Beatmap.Value = new TestWorkingBeatmap(createBeatmap(), audioManager: Audio);
            });

            AddUntilStep("timing settled", () => chart.HasScrollVelocityData);
        }

        [Test]
        public void TestSkinnableHudDefaults()
        {
            AddAssert("is skinnable HUD", () => typeof(ISerialisableDrawable).IsAssignableFrom(typeof(ZzzzvHudKpsDualSV)));
            AddAssert("has default size", () => chart.Size.X > 0 && chart.Size.Y > 0);
        }

        [Test]
        public void TestManualData()
        {
            AddStep("feed sample data", () =>
            {
                chart.SetKps(
                    new double[] { 1, 4, 2, 0, 3, 5, 1 },
                    new double[] { 0, 2, 1, 0, 1, 3, 0 },
                    6000d / 7,
                    6000,
                    6000);
                chart.SetScrollVelocity(new[]
                {
                    new EzScrollVelocitySegment(0, 2000, 1),
                    new EzScrollVelocitySegment(2000, 4000, 2),
                    new EzScrollVelocitySegment(4000, 6000, 0.5),
                }, 6000);
            });

            AddWaitStep("wait for redraw", 5);
            AddAssert("chart has both series", () => chart.HasKpsData && chart.HasScrollVelocityData);
        }

        [Test]
        public void TestScrollVelocityFollowsBeatmap()
        {
            AddStep("clear chart", () => chart.Clear());
            AddStep("select beatmap with BPM and SV changes", () => Beatmap.Value = new TestWorkingBeatmap(createBeatmap(), audioManager: Audio));
            AddUntilStep("scroll velocity loaded", () => chart.HasScrollVelocityData);
            AddAssert("kps axis covers release tail", () => chart.KpsCoverageLengthMs == 6000);
            AddAssert("kps bucket width uses normalized bpm", () => chart.KpsBucketWidthMs == 2000);
            AddAssert("release series has data", () => chart.HasReleaseKpsData);
        }

        private static Beatmap createBeatmap()
        {
            var beatmap = new Beatmap { ControlPointInfo = new LegacyControlPointInfo() };
            beatmap.BeatmapInfo.Ruleset = new ManiaRuleset().RulesetInfo;
            beatmap.BeatmapInfo.BPM = 120;

            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.ControlPointInfo.Add(1000, new TimingControlPoint { BeatLength = 250 });
            beatmap.ControlPointInfo.Add(1500, new DifficultyControlPoint { SliderVelocity = 2 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 500, Duration = 1500, Column = 0 });
            beatmap.HitObjects.Add(new HoldNote { StartTime = 4000, Duration = 2000, Column = 1 });

            return beatmap;
        }
    }
}
