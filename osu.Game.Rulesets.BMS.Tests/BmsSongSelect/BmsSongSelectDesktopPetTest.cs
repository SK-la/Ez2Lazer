// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Reflection;
using NUnit.Framework;
using osu.Framework.Screens;
using osu.Game.EzOsuGame.Pets;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Screens.Select;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongSelectDesktopPetTest
    {
        [Test]
        public void TestDesktopPetTreatsDedicatedBmsSongSelectAsSongSelectScene()
        {
            var ruleset = new BMSRuleset();
            IScreen dedicated = ((IRulesetDedicatedSoloSongSelectFactory)ruleset).CreateDedicatedSoloSongSelect();
            IScreen solo = ruleset.CreateSoloSongSelect();

            Assert.That(dedicated, Is.InstanceOf<BmsDedicatedSongSelect>());
            Assert.That(solo, Is.InstanceOf<BmsSoloSongSelect>().And.InstanceOf<ISongSelect>());

            // The dedicated screen is not an ISongSelect; the pet must still recognise it through the generic custom song select HUD interface.
            Assert.That(dedicated, Is.Not.InstanceOf<ISongSelect>());

            MethodInfo classifier = typeof(EzDesktopPetLayer).GetMethod("isSongSelectScreen", BindingFlags.NonPublic | BindingFlags.Static)!;
            Assert.That(classifier, Is.Not.Null);

            Assert.That(classifier.Invoke(null, new object?[] { solo }), Is.True);
            Assert.That(classifier.Invoke(null, new object?[] { dedicated }), Is.True);
            Assert.That(classifier.Invoke(null, new object?[] { null }), Is.False);
        }
    }
}