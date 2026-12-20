// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzResultsV2RankHud : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        private EzResultsV2RankHud hud = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set rank S", () => setRank(ScoreRank.S));
            AddStep("create hud", () => Child = new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = hud = new EzResultsV2RankHud
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                },
            });
            AddUntilStep("hud loaded", () => hud.IsLoaded && hud.DisplayedRank == ScoreRank.S);
        }

        [Test]
        public void TestRankSwitchingAndOrbitDistance()
        {
            AddAssert("hud is square", () => Precision.AlmostEquals(hud.Width, hud.Height) && Precision.AlmostEquals(hud.Width, EzResultsV2RankHud.CANVAS_SIZE));
            AddAssert("front orbits stay outside sun", () => hud.FrontOrbitsClearSun());
            AddAssert("planets stay outside sun", () => hud.PlanetsClearSun());
            AddAssert("outermost orbit is tightened", () => EzResultsV2RankHud.ORBIT_SPECS[^1].RadiusX <= 280f);
            AddAssert("orbit radii increase outward", orbitRadiiIncrease);

            foreach (var rank in Enum.GetValues<ScoreRank>())
            {
                AddStep($"rank {rank}", () => setRank(rank));
                AddUntilStep($"sun shows {rank}", () => hud.DisplayedRank == rank && sunLetter() == DrawableRank.GetRankLetter(rank));
                AddAssert($"eight planets exclude {rank}", () => hud.PlanetOrbitIndices.Count == 8 && !hud.PlanetOrbitIndices.ContainsKey(rank));
                AddAssert($"orbit distance follows {rank}", () => orbitsFollowRankDistance(rank));
                AddAssert("front orbits stay outside sun", () => hud.FrontOrbitsClearSun());
                AddAssert("planets stay outside sun", () => hud.PlanetsClearSun());
            }
        }

        private void setRank(ScoreRank rank)
        {
            score.Value = new ScoreInfo
            {
                BeatmapInfo = CreateBeatmap(new OsuRuleset().RulesetInfo).BeatmapInfo,
                Ruleset = new OsuRuleset().RulesetInfo,
                Rank = rank,
                Accuracy = 0.95,
            };
        }

        private string sunLetter()
            => hud.ChildrenOfType<SpriteText>().First(text => text.Font.Size >= 100).Text.ToString();

        private static bool orbitRadiiIncrease()
        {
            for (int i = 1; i < EzResultsV2RankHud.ORBIT_SPECS.Length; i++)
            {
                if (EzResultsV2RankHud.ORBIT_SPECS[i].RadiusX <= EzResultsV2RankHud.ORBIT_SPECS[i - 1].RadiusX)
                    return false;
            }

            return true;
        }

        private bool orbitsFollowRankDistance(ScoreRank current)
        {
            var mapping = hud.PlanetOrbitIndices;

            if (mapping.Count != 8 || mapping.ContainsKey(current))
                return false;

            foreach (var pair in mapping)
            {
                int expected = mapping.Count(other =>
                {
                    int distance = EzResultsV2RankHud.RankDistance(other.Key, current);
                    int currentDistance = EzResultsV2RankHud.RankDistance(pair.Key, current);
                    return distance < currentDistance
                           || (distance == currentDistance && EzResultsV2RankHud.RankIndex(other.Key) < EzResultsV2RankHud.RankIndex(pair.Key));
                });

                if (pair.Value != expected)
                    return false;
            }

            int nearestDistance = mapping.Min(pair => EzResultsV2RankHud.RankDistance(pair.Key, current));
            int farthestDistance = mapping.Max(pair => EzResultsV2RankHud.RankDistance(pair.Key, current));

            return mapping.Where(pair => EzResultsV2RankHud.RankDistance(pair.Key, current) == nearestDistance).Min(pair => pair.Value) == 0
                   && mapping.Where(pair => EzResultsV2RankHud.RankDistance(pair.Key, current) == farthestDistance).Max(pair => pair.Value) == 7
                   && mapping.Values.Min() == 0
                   && mapping.Values.Max() == 7;
        }
    }
}
