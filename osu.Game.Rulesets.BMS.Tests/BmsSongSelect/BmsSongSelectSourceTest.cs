// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.SongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongSelectSourceTest
    {
        [Test]
        public void TestBmsProvidesGenericAndDedicatedScreensWithSeparateHudLayouts()
        {
            var ruleset = new BMSRuleset();
            var generic = ruleset.CreateSoloSongSelect();
            var dedicated = ((IRulesetDedicatedSoloSongSelectFactory)ruleset).CreateDedicatedSoloSongSelect();

            Assert.That(generic, Is.InstanceOf<BmsSoloSongSelect>());
            Assert.That(dedicated, Is.InstanceOf<BmsDedicatedSongSelect>());

            string genericLayout = EzLayoutFiles.SONG_SELECT;
            string dedicatedLayout = IEzCustomSongSelectHudScreen.From(dedicated)!.SongSelectHudLayoutFile;

            Assert.That(dedicatedLayout, Is.EqualTo(BmsBmsSongSelect.HUD_LAYOUT_FILE));
            Assert.That(new[] { genericLayout, EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT, dedicatedLayout }.Distinct().Count(), Is.EqualTo(3));
        }
    }
}
