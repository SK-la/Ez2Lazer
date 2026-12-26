// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class ScoreRankSchemeTest
    {
        [Test]
        public void TestBmsGradesMatchExScoreDivisions()
        {
            var ruleset = new BMSRuleset();
            var scheme = ruleset.CreateScoreRankScheme(0);

            Assert.That(scheme.Grades.Select(grade => grade.Key), Is.EqualTo(new[] { "AAA", "AA", "A", "B", "C", "D", "E", "F" }));
            Assert.That(scheme.Grades.Select(grade => grade.MinimumAccuracy), Is.EqualTo(new[] { 24d / 27, 21d / 27, 18d / 27, 15d / 27, 12d / 27, 9d / 27, 6d / 27, 0d }));
        }

        [Test]
        public void TestGradeBoundaries()
        {
            var scheme = new BMSRuleset().CreateScoreRankScheme(0);

            Assert.That(scheme.Grades[scheme.IndexForAccuracy(24d / 27)].Key, Is.EqualTo("AAA"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(Math.BitDecrement(24d / 27))].Key, Is.EqualTo("AA"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(21d / 27)].Key, Is.EqualTo("AA"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(Math.BitDecrement(21d / 27))].Key, Is.EqualTo("A"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(18d / 27)].Key, Is.EqualTo("A"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(Math.BitDecrement(18d / 27))].Key, Is.EqualTo("B"));
        }
    }
}
