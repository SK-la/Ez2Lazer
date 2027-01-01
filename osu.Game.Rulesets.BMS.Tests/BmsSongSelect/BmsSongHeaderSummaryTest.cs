// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongHeaderSummaryTest
    {
        [TestCase(BmsSortMode.Title, "TITLE")]
        [TestCase(BmsSortMode.Level, "DIFFICULTY")]
        [TestCase(BmsSortMode.Artist, "ARTIST")]
        [TestCase(BmsSortMode.Folder, "FOLDER")]
        public void TestNotesRadarShowsCurrentSort(BmsSortMode sort, string expected)
        {
            Assert.That(BmsSongHeaderSummary.SortLabel(sort), Is.EqualTo(expected));
        }

        [Test]
        public void TestMissingValuesShowDash()
        {
            var empty = BmsSongHeaderSummary.Empty(BmsSortMode.Title);

            Assert.That(empty.NotesRadar, Is.EqualTo("TITLE"));
            Assert.That(empty.Version, Is.EqualTo(BmsSongHeaderSummary.DASH));
            Assert.That(empty.Level, Is.EqualTo(BmsSongHeaderSummary.DASH));
            Assert.That(empty.SongTitle, Is.EqualTo(BmsSongHeaderSummary.DASH));
            Assert.That(BmsSongHeaderSummary.TextOrDash("   "), Is.EqualTo(BmsSongHeaderSummary.DASH));
            Assert.That(BmsSongHeaderSummary.TextOrDash(null), Is.EqualTo(BmsSongHeaderSummary.DASH));
            Assert.That(BmsSongHeaderSummary.TextOrDash(" [ANOTHER] "), Is.EqualTo("[ANOTHER]"));
        }

        [Test]
        public void TestLevelUsesPlayLevelOrDash()
        {
            Assert.That(BmsSongHeaderSummary.LevelText(12), Is.EqualTo("12"));
            Assert.That(BmsSongHeaderSummary.LevelText(0), Is.EqualTo(BmsSongHeaderSummary.DASH));
            Assert.That(BmsSongHeaderSummary.TableLevelText("sl4"), Is.EqualTo("sl4"));
            Assert.That(BmsSongHeaderSummary.TableLevelText(""), Is.EqualTo(BmsSongHeaderSummary.DASH));
        }
    }
}
