// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.Beatmaps;
using osu.Game.Rulesets.BMS.Scoring;

namespace osu.Game.Rulesets.BMS.Tests
{
    [TestFixture]
    public class BmsLongNoteProfileTest
    {
        [Test]
        public void TestMissingLnModeDefaultsToClassicLongNote()
        {
            var beatmap = new BmsManiaBeatmap(new osu.Game.Rulesets.Mania.Beatmaps.StageDefinition(8), 100, 0, false, 2, BmsMode.SP);

            Assert.That(beatmap.DefaultLongNoteMode, Is.EqualTo((int)BmsLongNoteProfile.LongNote));
        }

        [TestCase(1, BmsLongNoteProfile.LongNote)]
        [TestCase(2, BmsLongNoteProfile.ChargeNote)]
        [TestCase(3, BmsLongNoteProfile.HellChargeNote)]
        public void TestLnModePreservesFutureProfileSelection(int lnMode, BmsLongNoteProfile expected)
        {
            var beatmap = new BmsManiaBeatmap(new osu.Game.Rulesets.Mania.Beatmaps.StageDefinition(8), 100, 0, false, 2, BmsMode.SP, lnMode);

            Assert.That(beatmap.DefaultLongNoteMode, Is.EqualTo((int)expected));
        }
    }
}
