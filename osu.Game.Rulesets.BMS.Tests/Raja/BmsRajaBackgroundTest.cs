// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Screens.Backgrounds;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;

namespace osu.Game.Rulesets.BMS.Tests.Raja
{
    [TestFixture]
    public class BmsRajaBackgroundTest
    {
        [Test]
        public void RajaUsesDefaultMenuBackgroundUntilChartArtworkIsAvailable()
        {
            Assert.That(BmsBmsSongSelect.CreateDefaultBackgroundForTesting(), Is.TypeOf<BackgroundScreenBeatmap>());
        }
    }
}
