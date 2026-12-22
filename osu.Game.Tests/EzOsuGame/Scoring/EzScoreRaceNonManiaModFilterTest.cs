// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;

namespace osu.Game.Tests.EzOsuGame.Scoring
{
    [TestFixture]
    public class EzScoreRaceNonManiaModFilterTest
    {
        [Test]
        public void SelectGhostCandidatesApplyHighAndLowDifferenceForOsu()
        {
            var ruleset = new OsuRuleset();
            var hr = ruleset.CreateMod<OsuModHardRock>()!;
            var nm = new ScoreInfo { TotalScore = 1_000_000, Mods = Array.Empty<Mod>() };
            var hrScore = new ScoreInfo { TotalScore = 900_000, Mods = new Mod[] { hr } };

            var highDifference = EzLocalScoreQueries.SelectGhostCandidates(
                new[] { nm, hrScore },
                Array.Empty<Mod>(),
                EzScoreModFilter.Any,
                maxEntries: 10);

            Assert.That(highDifference.Count, Is.EqualTo(2));

            var lowDifference = EzLocalScoreQueries.SelectGhostCandidates(
                new[] { nm, hrScore },
                Array.Empty<Mod>(),
                EzScoreModFilter.SameAsCurrent,
                maxEntries: 10);

            Assert.That(lowDifference.Count, Is.EqualTo(1));
            Assert.That(lowDifference.Single().TotalScore, Is.EqualTo(1_000_000));
        }

        [Test]
        public void LowDifferenceRequiresMatchingModSettings()
        {
            var selectedDoubleTime = new OsuModDoubleTime
            {
                SpeedChange = { Value = 1.5 },
            };
            var scoreWithDifferentRate = new ScoreInfo
            {
                TotalScore = 1_000_000,
                Mods = new Mod[]
                {
                    new OsuModDoubleTime
                    {
                        SpeedChange = { Value = 1.75 },
                    },
                },
            };

            Assert.That(EzLocalScoreQueries.SelectGhostCandidates(
                new[] { scoreWithDifferentRate },
                new Mod[] { selectedDoubleTime },
                EzScoreModFilter.SameAsCurrent,
                maxEntries: 10), Is.Empty);
            Assert.That(EzLocalScoreQueries.SelectGhostCandidates(
                new[] { scoreWithDifferentRate },
                new Mod[] { selectedDoubleTime },
                EzScoreModFilter.Any,
                maxEntries: 10), Has.Count.EqualTo(1));

            Assert.That(EzLocalScoreQueries.GetModFilterCacheFingerprint(
                EzScoreModFilter.SameAsCurrent,
                new Mod[] { selectedDoubleTime }), Is.Not.EqualTo(EzLocalScoreQueries.GetModFilterCacheFingerprint(
                EzScoreModFilter.SameAsCurrent,
                scoreWithDifferentRate.Mods)));
        }

        [TestCase(EzScoreModFilter.SameAsCurrent, "低差异")]
        [TestCase(EzScoreModFilter.Any, "任意 Mod")]
        public void ModDifferenceDescriptionsAreLocalised(EzScoreModFilter filter, string expected)
        {
            CultureInfo previousCulture = CultureInfo.CurrentUICulture;

            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
                Assert.That(filter.GetLocalisableDescription().ToString(), Is.EqualTo(expected));
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousCulture;
            }
        }
    }
}
