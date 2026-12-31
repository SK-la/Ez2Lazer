// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.Catch;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Taiko;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsDedicatedSongSelectRulesetSwitchTest
    {
        [TestCase("osu")]
        [TestCase("taiko")]
        [TestCase("fruits")]
        [TestCase("mania")]
        public void TestSwitchingToAnotherRulesetWhileDedicatedScreenIsCurrentExitsIt(string shortName)
        {
            RulesetInfo ruleset = shortName switch
            {
                "taiko" => new TaikoRuleset().RulesetInfo,
                "fruits" => new CatchRuleset().RulesetInfo,
                "mania" => new ManiaRuleset().RulesetInfo,
                _ => new OsuRuleset().RulesetInfo,
            };

            Assert.That(BmsBmsSongSelect.ShouldExitOnRulesetChange(true, ruleset), Is.True);
        }

        [Test]
        public void TestStayingOnBmsKeepsDedicatedScreen()
        {
            Assert.That(BmsBmsSongSelect.ShouldExitOnRulesetChange(true, new BMSRuleset().RulesetInfo), Is.False);
            Assert.That(BmsBmsSongSelect.ShouldExitOnRulesetChange(true, new BMSNativeRuleset().RulesetInfo), Is.False);
        }

        [Test]
        public void TestRulesetChangeWhileSuspendedDoesNotExitDedicatedScreen()
        {
            // Gameplay and the loader can change the ruleset while the dedicated screen is suspended underneath them.
            Assert.That(BmsBmsSongSelect.ShouldExitOnRulesetChange(false, new ManiaRuleset().RulesetInfo), Is.False);
        }

        [Test]
        public void TestMissingRulesetDoesNotExitDedicatedScreen()
        {
            Assert.That(BmsBmsSongSelect.ShouldExitOnRulesetChange(true, null), Is.False);
        }
    }
}
