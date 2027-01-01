// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Graphics;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsRankHudTest
    {
        [Test]
        public void TestOrbitGeometryIsCompressedEllipse()
        {
            Assert.That(EzResultsRankHud.ORBIT_SPECS, Has.Length.EqualTo(EzResultsRankHud.ORBIT_COUNT));
            Assert.That(EzResultsRankHud.ORBIT_COUNT, Is.EqualTo(6));
            Assert.That(EzResultsRankHud.CANVAS_SIZE, Is.EqualTo(780f));

            for (int i = 0; i < EzResultsRankHud.ORBIT_SPECS.Length; i++)
            {
                var spec = EzResultsRankHud.ORBIT_SPECS[i];
                Assert.That(spec.RadiusY, Is.LessThan(spec.RadiusX));
                Assert.That(spec.RotationDegrees, Is.Not.EqualTo(0));
                Assert.That(MathF.Min(spec.RadiusX, spec.RadiusY), Is.GreaterThan(EzResultsRankHud.SUN_CLIP_RADIUS + 16.5f));

                if (i > 0)
                    Assert.That(spec.RadiusX, Is.GreaterThan(EzResultsRankHud.ORBIT_SPECS[i - 1].RadiusX));

                for (int sample = 0; sample < 16; sample++)
                {
                    float theta = sample / 16f * MathF.PI * 2f;
                    var point = EzResultsRankHud.PointOnOrbit(spec, theta);
                    Assert.That(EzResultsRankHud.EllipseResidual(spec, point), Is.LessThan(0.05f));
                    Assert.That(MathF.Abs(EzResultsRankHud.OrbitSignedDistance(spec, point)), Is.LessThan(0.05f));
                    Assert.That(Vector2.Distance(point, new Vector2(EzResultsRankHud.CANVAS_SIZE / 2f)), Is.GreaterThanOrEqualTo(EzResultsRankHud.SUN_CLIP_RADIUS - 0.01f));
                }
            }

            Assert.That(EzResultsRankHud.ORBIT_SPECS[^1].RadiusX, Is.LessThanOrEqualTo(280f));
            Assert.That(EzResultsRankHud.ORBIT_TEXTURE_SIZE, Is.EqualTo(1560));
        }

        [Test]
        public void TestSilverAndGoldRankSetsAreMutuallyExclusive()
        {
            var gold = createScore(ScoreRank.S);
            var hidden = createScore(ScoreRank.S, new OsuModHidden());
            var flashlight = createScore(ScoreRank.A, new OsuModFlashlight());
            var silverRank = createScore(ScoreRank.XH);

            Assert.That(EzResultsRankHud.UsesSilverRanks(gold), Is.False);
            Assert.That(EzResultsRankHud.UsesSilverRanks(hidden), Is.True);
            Assert.That(EzResultsRankHud.UsesSilverRanks(flashlight), Is.True);
            Assert.That(EzResultsRankHud.UsesSilverRanks(silverRank), Is.True);

            Assert.That(EzResultsRankHud.ActiveRanks(false), Does.Contain(ScoreRank.S).And.Contain(ScoreRank.X));
            Assert.That(EzResultsRankHud.ActiveRanks(false), Does.Not.Contain(ScoreRank.SH).And.Not.Contain(ScoreRank.XH));
            Assert.That(EzResultsRankHud.ActiveRanks(true), Does.Contain(ScoreRank.SH).And.Contain(ScoreRank.XH));
            Assert.That(EzResultsRankHud.ActiveRanks(true), Does.Not.Contain(ScoreRank.S).And.Not.Contain(ScoreRank.X));
            Assert.That(EzResultsRankHud.GOLD_RANKS, Has.Length.EqualTo(7));
            Assert.That(EzResultsRankHud.SILVER_RANKS, Has.Length.EqualTo(7));
            Assert.That(EzResultsRankHud.NormaliseRank(ScoreRank.S, silver: true), Is.EqualTo(ScoreRank.SH));
            Assert.That(EzResultsRankHud.NormaliseRank(ScoreRank.XH, silver: false), Is.EqualTo(ScoreRank.X));
        }

        [Test]
        public void TestRankLetterColoursFollowOsuRankPalette()
        {
            foreach (var rank in EzResultsRankHud.ALL_PLANET_RANKS)
            {
                var letter = EzResultsRankHud.RankLetterColour(rank);

                if (rank == ScoreRank.F)
                {
                    Assert.That(letter.R, Is.GreaterThan(OsuColour.ForRank(rank).R));
                    continue;
                }

                Assert.That(letter, Is.EqualTo(OsuColour.ForRank(rank)));
            }

            Assert.That(EzResultsRankHud.RankLetterColour(ScoreRank.S), Is.EqualTo(EzResultsRankHud.RankLetterColour(ScoreRank.SH)));
            Assert.That(EzResultsRankHud.RankLetterColour(ScoreRank.X), Is.EqualTo(EzResultsRankHud.RankLetterColour(ScoreRank.XH)));
        }

        private static ScoreInfo createScore(ScoreRank rank, params Game.Rulesets.Mods.Mod[] mods) => new ScoreInfo
        {
            Ruleset = new OsuRuleset().RulesetInfo,
            Rank = rank,
            Mods = mods,
        };
    }
}
