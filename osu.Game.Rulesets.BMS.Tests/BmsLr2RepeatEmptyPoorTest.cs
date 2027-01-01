// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsLr2RepeatEmptyPoorTest
    {
        [TestCase(-1000, false)]
        [TestCase(-999.999, true)]
        [TestCase(-200, true)]
        [TestCase(0, true)]
        [TestCase(0.001, false)]
        public void TestRepeatedJudgedNoteEmptyPoorWindow(double timeOffset, bool expected)
        {
            Assert.That(BmsLr2JudgeWindowProvider.IsRepeatedNoteEmptyPoor(timeOffset, 1000), Is.EqualTo(expected));
        }
    }
}
