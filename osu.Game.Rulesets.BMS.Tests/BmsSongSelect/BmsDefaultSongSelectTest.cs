// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI;
using osu.Game.Rulesets.BMS.UI.SongSelect;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsDefaultSongSelectTest
    {
        [Test]
        public void TestDefaultSongSelectConfigDefaultsToSoloAndPersistsModes()
        {
            var config = new BMSRulesetConfigManager(null, new BMSRuleset().RulesetInfo);

            Assert.That(config.Get<BmsDefaultSongSelect>(BMSRulesetSetting.DefaultSongSelect), Is.EqualTo(BmsDefaultSongSelect.Solo));

            config.SetValue(BMSRulesetSetting.DefaultSongSelect, BmsDefaultSongSelect.ScriptSkin);
            Assert.That(config.Get<BmsDefaultSongSelect>(BMSRulesetSetting.DefaultSongSelect), Is.EqualTo(BmsDefaultSongSelect.ScriptSkin));

            config.SetValue(BMSRulesetSetting.DefaultSongSelect, BmsDefaultSongSelect.Dedicated);
            Assert.That(config.Get<BmsDefaultSongSelect>(BMSRulesetSetting.DefaultSongSelect), Is.EqualTo(BmsDefaultSongSelect.Dedicated));
        }

        [Test]
        public void TestDefaultSongSelectDialogUpdatesTargetBindable()
        {
            var target = new Bindable<BmsDefaultSongSelect>(BmsDefaultSongSelect.Solo);
            var dialog = new BmsDefaultSongSelectDialog(target);
            var buttons = dialog.Buttons.ToArray();

            Assert.That(buttons.Length, Is.EqualTo(4));

            buttons[1].Action?.Invoke();
            Assert.That(target.Value, Is.EqualTo(BmsDefaultSongSelect.ScriptSkin));

            buttons[2].Action?.Invoke();
            Assert.That(target.Value, Is.EqualTo(BmsDefaultSongSelect.Dedicated));

            buttons[0].Action?.Invoke();
            Assert.That(target.Value, Is.EqualTo(BmsDefaultSongSelect.Solo));
        }

        [Test]
        public void TestRulesetFactoryCreatesRedirectCapableBmsSoloSongSelect()
        {
            var ruleset = new BMSRuleset();
            var screen = ruleset.CreateSoloSongSelect();

            Assert.That(screen, Is.InstanceOf<BmsSoloSongSelect>());
            Assert.That(((BmsSoloSongSelect)screen).AllowDefaultRedirect, Is.True);

            var explicitSolo = new BmsSoloSongSelect(allowDefaultRedirect: false);
            Assert.That(explicitSolo.AllowDefaultRedirect, Is.False);
        }
    }
}
