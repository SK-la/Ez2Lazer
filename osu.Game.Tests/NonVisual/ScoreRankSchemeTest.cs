// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class ScoreRankSchemeTest
    {
        [Test]
        public void TestRankThresholdsAreInclusive()
        {
            var scheme = new ScoreRankScheme(new[]
            {
                new ScoreRankGrade("AAA", 0.9),
                new ScoreRankGrade("AA", 0.8),
                new ScoreRankGrade("A", 0),
            });

            Assert.That(scheme.Grades[scheme.IndexForAccuracy(0.9)].Key, Is.EqualTo("AAA"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(0.89999)].Key, Is.EqualTo("AA"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(0.8)].Key, Is.EqualTo("AA"));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(0.79999)].Key, Is.EqualTo("A"));
        }

        [Test]
        public void TestRankThresholdsMustBeStrictlyDescendingAndKeysUnique()
        {
            Assert.Throws<System.ArgumentException>(() =>
            {
                _ = new ScoreRankScheme(new[]
                {
                    new ScoreRankGrade("S", 0.8),
                    new ScoreRankGrade("A", 0.8),
                });
            });

            Assert.Throws<System.ArgumentException>(() =>
            {
                _ = new ScoreRankScheme(new[]
                {
                    new ScoreRankGrade("A", 0.8),
                    new ScoreRankGrade("a", 0.5),
                });
            });
        }

        [Test]
        public void TestNullGradesThrowForGradesParameter()
        {
            var exception = Assert.Throws<System.ArgumentNullException>(() =>
            {
                _ = new ScoreRankScheme(null!);
            });

            Assert.That(exception!.ParamName, Is.EqualTo("grades"));
        }

        [Test]
        public void TestSchemeSupportsMoreGradesThanTheSettlementOrbitCount()
        {
            var grades = new List<ScoreRankGrade>();

            for (int i = 0; i < 32; i++)
                grades.Add(new ScoreRankGrade($"G{i}", 1 - i / 32d));

            var scheme = new ScoreRankScheme(grades);

            Assert.That(scheme.Grades, Has.Count.EqualTo(32));
            Assert.That(scheme.Grades[scheme.IndexForAccuracy(0.90625)].Key, Is.EqualTo("G3"));
        }

        [Test]
        public void TestJudgeModeResourcePathUsesFolderNames()
        {
            Assert.That(ScoreRankSchemeResolver.ResourceDirectory((int)EzEnumJudgeMode.EZ2AC, "AAA"), Is.EqualTo("Modify/ranking/EZ2AC/AAA"));
        }

        [Test]
        public void TestDefaultRankResourcePathUsesStandardFolder()
        {
            Assert.That(ScoreRankSchemeResolver.DefaultResourceDirectory("S"), Is.EqualTo("Modify/ranking/Default/S"));
        }

        [Test]
        public void TestCustomGradeVisualRanksKeepFailAndPerfectDistinct()
        {
            Assert.That(ScoreRankSchemeResolver.GetDisplayRank(0, 8), Is.EqualTo(ScoreRank.S));
            Assert.That(ScoreRankSchemeResolver.GetDisplayRank(6, 8), Is.EqualTo(ScoreRank.D));
            Assert.That(ScoreRankSchemeResolver.GetDisplayRank(7, 8), Is.EqualTo(ScoreRank.F));
            Assert.That(ScoreRankSchemeResolver.GetDisplayRank(0, 8, perfect: true), Is.EqualTo(ScoreRank.X));
        }

        [Test]
        public void TestCustomGradeTicksUseReachedSchemeThresholds()
        {
            var scheme = new ScoreRankScheme(new[]
            {
                new ScoreRankGrade("AAA", 24d / 27),
                new ScoreRankGrade("AA", 21d / 27),
                new ScoreRankGrade("A", 18d / 27),
                new ScoreRankGrade("B", 15d / 27),
                new ScoreRankGrade("C", 12d / 27),
                new ScoreRankGrade("D", 9d / 27),
                new ScoreRankGrade("E", 6d / 27),
                new ScoreRankGrade("F", 0),
            });

            Assert.That(ScoreRankSchemeResolver.GetReachedGradeIndices(scheme, 23d / 27), Is.EqualTo(new[] { 6, 5, 4, 3, 2, 1 }));
        }

        [Test]
        public void TestRankFrameOrderingOnlyUsesTrailingNumber()
        {
            string[] frames = EzResourceStore.OrderRankFrameKeys(new[]
            {
                "Modify/ranking/Ez2Ac/A/another-name-002.png",
                "Modify/ranking/Ez2Ac/A/frame001.png",
                "Modify/ranking/Ez2Ac/A/x3.png",
            });

            Assert.That(frames, Is.EqualTo(new[]
            {
                "Modify/ranking/Ez2Ac/A/frame001.png",
                "Modify/ranking/Ez2Ac/A/another-name-002.png",
                "Modify/ranking/Ez2Ac/A/x3.png",
            }));
            Assert.That(EzResourceStore.GetLastRankFrameKey(new[]
            {
                "Modify/ranking/Ez2Ac/A/another-name-002.png",
                "Modify/ranking/Ez2Ac/A/frame001.png",
                "Modify/ranking/Ez2Ac/A/x3.png",
            }), Is.EqualTo("Modify/ranking/Ez2Ac/A/x3.png"));
        }

        [Test]
        public void TestRankFrameOrderingFallsBackToSingleImage()
        {
            string[] frames = EzResourceStore.OrderRankFrameKeys(new[]
            {
                "Modify/ranking/Ez2Ac/AAA/z-image.png",
                "Modify/ranking/Ez2Ac/AAA/a-image.png",
            });

            Assert.That(frames, Is.EqualTo(new[] { "Modify/ranking/Ez2Ac/AAA/a-image.png" }));
        }
    }
}
