// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using Moq;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Configuration;
using osu.Game.Rulesets.BMS.UI;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public partial class BmsDefaultSongSelectTest
    {
        [Test]
        public void TestDefaultSongSelectConfigDefaultsToSoloAndRoundTrips()
        {
            var rulesetInfo = new BMSRuleset().RulesetInfo;
            using var config = new BMSRulesetConfigManager(null, rulesetInfo);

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
            Assert.That(BmsDefaultSongSelectDialog.GetDisplayName(BmsDefaultSongSelect.ScriptSkin), Is.EqualTo("脚本皮肤选歌"));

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

        [Test]
        public void TestDefaultRedirectRespectsAllowDefaultRedirectFlag()
        {
            var rulesetInfo = new BMSRuleset().RulesetInfo;
            using var providerSkin = createWrapper(new StubScriptedSongSelectSkin(_ => new ScriptedSongSelectScreen()));

            Assert.That(BmsSoloSongSelect.TryResolveDefaultRedirectScreen(false, BmsDefaultSongSelect.Solo, providerSkin, rulesetInfo), Is.Null);
            Assert.That(BmsSoloSongSelect.TryResolveDefaultRedirectScreen(false, BmsDefaultSongSelect.ScriptSkin, providerSkin, rulesetInfo), Is.Null);
            Assert.That(BmsSoloSongSelect.TryResolveDefaultRedirectScreen(false, BmsDefaultSongSelect.Dedicated, providerSkin, rulesetInfo), Is.Null);
        }

        [Test]
        public void TestDefaultRedirectResolvesThreeScreensWithDistinctHudLayoutFiles()
        {
            var rulesetInfo = new BMSRuleset().RulesetInfo;
            var expectedScriptScreen = new ScriptedSongSelectScreen();
            RulesetInfo? capturedRuleset = null;

            using var providerSkin = createWrapper(new StubScriptedSongSelectSkin(r =>
            {
                capturedRuleset = r;
                return expectedScriptScreen;
            }));

            // Solo stays on BmsSoloSongSelect (no redirect).
            Assert.That(BmsSoloSongSelect.TryResolveDefaultRedirectScreen(true, BmsDefaultSongSelect.Solo, providerSkin, rulesetInfo), Is.Null);

            // ScriptSkin redirects to the scripted skin's whole-screen song select with its own HUD layout file.
            var scriptScreen = BmsSoloSongSelect.TryResolveDefaultRedirectScreen(true, BmsDefaultSongSelect.ScriptSkin, providerSkin, rulesetInfo);
            Assert.That(scriptScreen, Is.SameAs(expectedScriptScreen));
            Assert.That(capturedRuleset, Is.SameAs(rulesetInfo));

            // Dedicated redirects to BmsDedicatedSongSelect with its own HUD layout file.
            var dedicatedScreen = BmsSoloSongSelect.TryResolveDefaultRedirectScreen(true, BmsDefaultSongSelect.Dedicated, providerSkin, rulesetInfo);
            Assert.That(dedicatedScreen, Is.InstanceOf<BmsDedicatedSongSelect>());

            string soloLayout = EzLayoutFiles.SONG_SELECT;
            string scriptLayout = IEzCustomSongSelectHudScreen.From(scriptScreen)!.SongSelectHudLayoutFile;
            string dedicatedLayout = IEzCustomSongSelectHudScreen.From(dedicatedScreen)!.SongSelectHudLayoutFile;

            Assert.That(scriptLayout, Is.EqualTo(EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT));
            Assert.That(dedicatedLayout, Is.EqualTo(BmsBmsSongSelect.HUD_LAYOUT_FILE));
            Assert.That(new[] { soloLayout, scriptLayout, dedicatedLayout }.Distinct().Count(), Is.EqualTo(3));
        }

        [Test]
        public void TestScriptSkinDefaultFallsBackToSoloWhenSkinProvidesNoScreen()
        {
            var rulesetInfo = new BMSRuleset().RulesetInfo;

            Assert.That(BmsSoloSongSelect.TryResolveDefaultRedirectScreen(true, BmsDefaultSongSelect.ScriptSkin, null, rulesetInfo), Is.Null);

            using var plainSkin = createWrapper(new PlainScriptedSkin());
            Assert.That(BmsSoloSongSelect.TryResolveDefaultRedirectScreen(true, BmsDefaultSongSelect.ScriptSkin, plainSkin, rulesetInfo), Is.Null);

            using var nullReturningSkin = createWrapper(new StubScriptedSongSelectSkin(_ => null));
            Assert.That(BmsSoloSongSelect.TryResolveDefaultRedirectScreen(true, BmsDefaultSongSelect.ScriptSkin, nullReturningSkin, rulesetInfo), Is.Null);
        }

        private static ScriptedSkinWrapper createWrapper(IScriptedSkin scriptedSkin)
        {
            var skinSource = new Mock<ISkinSource>();
            var resources = new Mock<IStorageResourceProvider>();
            resources.Setup(r => r.Renderer).Returns(new DummyRenderer());

            return new ScriptedSkinWrapper(skinSource.Object, resources.Object, scriptedSkin);
        }

        private class PlainScriptedSkin : IScriptedSkin
        {
            public void Initialize(ISkinSource baseSkin, IStorageResourceProvider resources)
            {
            }

            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;
            public Texture? GetTexture(string componentName, WrapMode wrapModeS = default, WrapMode wrapModeT = default) => null;
            public ISample? GetSample(ISampleInfo sampleInfo) => null;

            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
                where TLookup : notnull
                where TValue : notnull => null;

            public string Name => "Plain";
            public string Author => "Test";
            public Version Version => new Version(1, 0, 0);

            public void Dispose()
            {
            }
        }

        private sealed class StubScriptedSongSelectSkin : PlainScriptedSkin, IScriptedSongSelectSkin
        {
            private readonly Func<RulesetInfo?, ScriptedSongSelectScreen?> factory;

            public StubScriptedSongSelectSkin(Func<RulesetInfo?, ScriptedSongSelectScreen?> factory)
            {
                this.factory = factory;
            }

            public ScriptedSongSelectScreen? CreateSongSelectScreen(RulesetInfo? ruleset) => factory(ruleset);
        }
    }
}
