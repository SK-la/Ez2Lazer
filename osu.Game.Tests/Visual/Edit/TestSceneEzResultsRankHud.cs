// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Graphics;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;
using osuTK.Graphics;

namespace osu.Game.Tests.Visual.Edit
{
    public partial class TestSceneEzResultsRankHud : OsuTestScene
    {
        [Cached(typeof(IBindable<IScoreInfo>))]
        private readonly Bindable<IScoreInfo> score = new Bindable<IScoreInfo>();

        private EzResultsRankHud hud = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("set rank S", () => setScore(ScoreRank.S));
            AddStep("create hud", () => Child = new Container
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Child = hud = new EzResultsRankHud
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
            AddAssert("hud is square", () => Precision.AlmostEquals(hud.Width, hud.Height) && Precision.AlmostEquals(hud.Width, EzResultsRankHud.CANVAS_SIZE));
            AddAssert("dark core only", () => sameColour(hud.SunBodyColour, Color4Extensions.FromHex("11141B")));
            AddAssert("six orbits after dropping silver pair", () => EzResultsRankHud.ORBIT_SPECS.Length == EzResultsRankHud.ORBIT_COUNT && EzResultsRankHud.ORBIT_COUNT == 6);
            AddAssert("orbits use antialiased textures", () => hud.UsesAntialiasedOrbitTextures && !hud.ChildrenOfType<SmoothPath>().Any() && !hud.ChildrenOfType<Path>().Any());
            AddAssert("front orbits stay outside sun", () => hud.FrontOrbitsClearSun());
            AddAssert("planets stay outside sun", () => hud.PlanetsClearSun());
            AddAssert("planets stay on 2.5D orbits", () => hud.VisiblePlanetsOnOrbits());
            AddAssert("outermost orbit is tightened", () => EzResultsRankHud.ORBIT_SPECS[^1].RadiusX <= 280f);
            AddAssert("orbit radii increase outward", orbitRadiiIncrease);
            AddStep("scale hud down", () => hud.Scale = new osuTK.Vector2(0.72f));
            AddAssert("scaled orbits stay textured", () => hud.UsesAntialiasedOrbitTextures && hud.FrontOrbitsClearSun() && hud.VisiblePlanetsOnOrbits());
            AddStep("restore hud scale", () => hud.Scale = osuTK.Vector2.One);
            AddAssert("gold ranks exclude silver", goldRanksVisible);
            AddAssert("rank letters use osu colours", rankLettersUseOsuColours);

            foreach (var rank in EzResultsRankHud.GOLD_RANKS)
            {
                AddStep($"rank {rank}", () => setScore(rank));
                AddUntilStep($"sun shows {rank}", () => hud.DisplayedRank == rank && sunLetter() == DrawableRank.GetRankLetter(rank));
                AddUntilStep("orbit reassignment settled", () => hud.PlanetOrbitIndices.Count == EzResultsRankHud.ORBIT_COUNT && hud.VisiblePlanetsOnOrbits());
                AddAssert($"six planets exclude {rank}", () => hud.PlanetOrbitIndices.Count == 6 && !hud.PlanetOrbitIndices.ContainsKey(rank));
                AddAssert($"orbit distance follows {rank}", () => orbitsFollowRankDistance(rank, silver: false));
                AddAssert("orbits use antialiased textures", () => hud.UsesAntialiasedOrbitTextures && !hud.ChildrenOfType<SmoothPath>().Any());
                AddAssert("front orbits stay outside sun", () => hud.FrontOrbitsClearSun());
                AddAssert("planets stay outside sun", () => hud.PlanetsClearSun());
                AddAssert("planets stay on 2.5D orbits", () => hud.VisiblePlanetsOnOrbits());
                AddAssert("rank letters use osu colours", rankLettersUseOsuColours);
            }
        }

        [Test]
        public void TestSilverModsSwitchRankSet()
        {
            AddAssert("gold set hides silver ranks", goldRanksVisible);

            AddStep("enable hidden", () => setScore(ScoreRank.S, new OsuModHidden()));
            AddUntilStep("silver set shown", () => hud.DisplayedSilver && hud.DisplayedRank == ScoreRank.SH && hud.VisiblePlanetsOnOrbits());
            AddAssert("silver ranks replace gold", silverRanksVisible);
            AddAssert("orbit count stays six", () => hud.PlanetOrbitIndices.Count == 6);
            AddAssert("planets stay on 2.5D orbits", () => hud.VisiblePlanetsOnOrbits());
            AddAssert("rank letters use osu colours", rankLettersUseOsuColours);

            AddStep("flashlight silver SS", () => setScore(ScoreRank.XH, new OsuModFlashlight()));
            AddUntilStep("sun shows silver SS", () => hud.DisplayedRank == ScoreRank.XH && sunLetter() == "SS" && hud.VisiblePlanetsOnOrbits());
            AddAssert("silver ranks replace gold", silverRanksVisible);
            AddAssert("orbit distance follows XH", () => orbitsFollowRankDistance(ScoreRank.XH, silver: true));

            AddStep("clear mods restore gold", () => setScore(ScoreRank.S));
            AddUntilStep("gold set restored", () => !hud.DisplayedSilver && hud.DisplayedRank == ScoreRank.S && hud.VisiblePlanetsOnOrbits());
            AddAssert("gold ranks exclude silver", goldRanksVisible);
            AddAssert("orbit count stays six", () => hud.PlanetOrbitIndices.Count == 6);
        }

        [Test]
        public void TestPlanetsRemainOnOrbitAcrossPhases()
        {
            AddWaitStep("advance orbit phase", 8);
            AddAssert("planets stay on 2.5D orbits", () => hud.VisiblePlanetsOnOrbits());
            AddAssert("planets stay outside sun", () => hud.PlanetsClearSun());

            var before = new Vector2Snapshot();
            AddStep("capture planet positions", () => before.Capture(hud));
            AddWaitStep("advance further", 8);
            AddAssert("planets moved along orbit", () => before.AnyMoved(hud));
            AddAssert("planets stay on 2.5D orbits", () => hud.VisiblePlanetsOnOrbits());
        }

        private void setScore(ScoreRank rank, params Mod[] mods)
        {
            score.Value = new ScoreInfo
            {
                BeatmapInfo = CreateBeatmap(new OsuRuleset().RulesetInfo).BeatmapInfo,
                Ruleset = new OsuRuleset().RulesetInfo,
                Rank = rank,
                Accuracy = 0.95,
                Mods = mods,
            };
        }

        private string sunLetter()
            => hud.ChildrenOfType<SpriteText>().First(text => text.Font.Size >= 100).Text.ToString();

        private bool goldRanksVisible()
            => !hud.DisplayedSilver
               && hud.PlanetOrbitIndices.Keys.All(rank => rank is not ScoreRank.SH and not ScoreRank.XH)
               && (hud.DisplayedRank == ScoreRank.S || hud.PlanetOrbitIndices.ContainsKey(ScoreRank.S))
               && (hud.DisplayedRank == ScoreRank.X || hud.PlanetOrbitIndices.ContainsKey(ScoreRank.X));

        private bool silverRanksVisible()
            => hud.DisplayedSilver
               && hud.PlanetOrbitIndices.Keys.All(rank => rank is not ScoreRank.S and not ScoreRank.X)
               && (hud.DisplayedRank == ScoreRank.SH || hud.PlanetOrbitIndices.ContainsKey(ScoreRank.SH))
               && (hud.DisplayedRank == ScoreRank.XH || hud.PlanetOrbitIndices.ContainsKey(ScoreRank.XH));

        private bool rankLettersUseOsuColours()
        {
            if (!sameColour(hud.SunLetterColour, EzResultsRankHud.RankLetterColour(hud.DisplayedRank)))
                return false;

            foreach (var rank in hud.PlanetOrbitIndices.Keys)
            {
                if (!sameColour(hud.PlanetLetterColour(rank), EzResultsRankHud.RankLetterColour(rank)))
                    return false;

                if (rank != ScoreRank.F && !sameColour(hud.PlanetLetterColour(rank), OsuColour.ForRank(rank)))
                    return false;
            }

            return hud.DisplayedRank == ScoreRank.F
                   || sameColour(hud.SunLetterColour, OsuColour.ForRank(hud.DisplayedRank));
        }

        private static bool sameColour(Color4 left, Color4 right)
            => Precision.AlmostEquals(left.R, right.R)
               && Precision.AlmostEquals(left.G, right.G)
               && Precision.AlmostEquals(left.B, right.B);

        private static bool orbitRadiiIncrease()
        {
            for (int i = 1; i < EzResultsRankHud.ORBIT_SPECS.Length; i++)
            {
                if (EzResultsRankHud.ORBIT_SPECS[i].RadiusX <= EzResultsRankHud.ORBIT_SPECS[i - 1].RadiusX)
                    return false;
            }

            return true;
        }

        private bool orbitsFollowRankDistance(ScoreRank current, bool silver)
        {
            var mapping = hud.PlanetOrbitIndices;

            if (mapping.Count != 6 || mapping.ContainsKey(current))
                return false;

            foreach (var pair in mapping)
            {
                int expected = mapping.Count(other =>
                {
                    int distance = EzResultsRankHud.RankDistance(other.Key, current, silver);
                    int currentDistance = EzResultsRankHud.RankDistance(pair.Key, current, silver);
                    return distance < currentDistance
                           || (distance == currentDistance && EzResultsRankHud.RankIndex(other.Key, silver) < EzResultsRankHud.RankIndex(pair.Key, silver));
                });

                if (pair.Value != expected)
                    return false;
            }

            int nearestDistance = mapping.Min(pair => EzResultsRankHud.RankDistance(pair.Key, current, silver));
            int farthestDistance = mapping.Max(pair => EzResultsRankHud.RankDistance(pair.Key, current, silver));

            return mapping.Where(pair => EzResultsRankHud.RankDistance(pair.Key, current, silver) == nearestDistance).Min(pair => pair.Value) == 0
                   && mapping.Where(pair => EzResultsRankHud.RankDistance(pair.Key, current, silver) == farthestDistance).Max(pair => pair.Value) == 5
                   && mapping.Values.Min() == 0
                   && mapping.Values.Max() == 5;
        }

        private sealed class Vector2Snapshot
        {
            private readonly Dictionary<ScoreRank, osuTK.Vector2> positions = [];

            public void Capture(EzResultsRankHud hud)
            {
                positions.Clear();

                foreach (var rank in hud.PlanetOrbitIndices.Keys)
                    positions[rank] = hud.PlanetPosition(rank);
            }

            public bool AnyMoved(EzResultsRankHud hud)
            {
                foreach (var pair in positions)
                {
                    if (osuTK.Vector2.Distance(pair.Value, hud.PlanetPosition(pair.Key)) > 0.4f)
                        return true;
                }

                return false;
            }
        }
    }
}
