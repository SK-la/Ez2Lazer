// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Moq;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.EzOsuGame.Edit;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.IO;
using osu.Game.Rulesets;
using osu.Game.Skinning;

namespace osu.Game.Tests.Skins
{
    [TestFixture]
    public partial class ScriptedSongSelectSkinTest
    {
        [Test]
        public void TestScriptedSongSelectScreenUsesDedicatedHudLayoutFile()
        {
            var screen = new ScriptedSongSelectScreen();
            IEzCustomSongSelectHudScreen? customHud = IEzCustomSongSelectHudScreen.From(screen);

            Assert.That(customHud, Is.Not.Null);
            Assert.That(customHud!.SongSelectHudLayoutFile, Is.EqualTo(EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT));
            Assert.That(customHud.SongSelectHudLayoutFile, Is.Not.EqualTo(EzLayoutFiles.SONG_SELECT));
            Assert.That(EzSkinEditorSceneRegistry.ResolveCurrentScene(typeof(ScriptedSongSelectScreen)), Is.EqualTo(EzEditorSceneType.SongSelectHud));
        }

        [Test]
        public void TestScriptedSongSelectScreenRejectsSoloLayoutFileOverride()
        {
            var screen = new SoloCollidingScriptedSongSelectScreen();
            IEzCustomSongSelectHudScreen customHud = screen;

            Assert.That(customHud.SongSelectHudLayoutFile, Is.EqualTo(EzLayoutFiles.SCRIPT_SKIN_SONG_SELECT));
            Assert.That(customHud.SongSelectHudLayoutFile, Is.Not.EqualTo(EzLayoutFiles.SONG_SELECT));
        }

        [Test]
        public void TestTryCreateScreenFromWrapper()
        {
            var expectedScreen = new ScriptedSongSelectScreen();
            RulesetInfo? receivedRuleset = null;
            var scripted = new StubSongSelectScriptedSkin(r =>
            {
                receivedRuleset = r;
                return expectedScreen;
            });

            using var wrapper = createWrapper(scripted);
            var ruleset = new RulesetInfo { ShortName = "test-ruleset" };

            var created = IScriptedSongSelectSkin.TryCreateScreen(wrapper, ruleset);

            Assert.That(created, Is.SameAs(expectedScreen));
            Assert.That(wrapper.CreateSongSelectScreen(ruleset), Is.SameAs(expectedScreen));
            Assert.That(receivedRuleset, Is.SameAs(ruleset));
        }

        [Test]
        public void TestTryCreateScreenFromSkinAdapter()
        {
            var expectedScreen = new ScriptedSongSelectScreen();
            var skin = new StubSongSelectSkin(_ => expectedScreen);
            var adapter = new SkinScriptedSkinAdapter(skin);

            using var wrapper = createWrapper(adapter);
            var created = IScriptedSongSelectSkin.TryCreateScreen(wrapper, null);

            Assert.That(created, Is.SameAs(expectedScreen));
        }

        [Test]
        public void TestTryCreateScreenFallsBackToNullWhenUnsupportedOrThrowing()
        {
            using var nonProviderWrapper = createWrapper(new PlainScriptedSkin());
            Assert.That(IScriptedSongSelectSkin.FromSkin(nonProviderWrapper), Is.Null);
            Assert.That(IScriptedSongSelectSkin.TryCreateScreen(nonProviderWrapper, null), Is.Null);

            using var throwingWrapper = createWrapper(new StubSongSelectScriptedSkin(_ => throw new InvalidOperationException("boom")));
            Assert.That(IScriptedSongSelectSkin.TryCreateScreen(throwingWrapper, null), Is.Null);
        }

        [Test]
        public void TestScriptCompilationSupportsWholeScreenSongSelectInterface()
        {
            var script = ScriptedSkinCompilation.CreateScript("""
                                                              using osu.Game.Rulesets;

                                                              public partial class CustomScriptSongSelect : ScriptedSongSelectScreen
                                                              {
                                                              }

                                                              public class CustomSongSelectSkin : IScriptedSongSelectSkin
                                                              {
                                                                  public ScriptedSongSelectScreen? CreateSongSelectScreen(RulesetInfo? ruleset)
                                                                      => new CustomScriptSongSelect();
                                                              }
                                                              """);
            var errors = ScriptedSkinCompilation.ApplyCompilationDefaults(script.GetCompilation())
                                                .GetDiagnostics()
                                                .Where(d => d.Severity == DiagnosticSeverity.Error)
                                                .ToArray();

            Assert.That(errors, Is.Empty, () => string.Join(Environment.NewLine, errors.Select(e => e.GetMessage())));
        }

        private static ScriptedSkinWrapper createWrapper(IScriptedSkin scriptedSkin)
        {
            var skinSource = new Mock<ISkinSource>();
            var resources = new Mock<IStorageResourceProvider>();
            resources.Setup(r => r.Renderer).Returns(new DummyRenderer());

            return new ScriptedSkinWrapper(skinSource.Object, resources.Object, scriptedSkin);
        }

        private sealed partial class SoloCollidingScriptedSongSelectScreen : ScriptedSongSelectScreen
        {
            public override string SongSelectHudLayoutFile => EzLayoutFiles.SONG_SELECT;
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

        private sealed class StubSongSelectScriptedSkin : PlainScriptedSkin, IScriptedSongSelectSkin
        {
            private readonly Func<RulesetInfo?, ScriptedSongSelectScreen?> factory;

            public StubSongSelectScriptedSkin(Func<RulesetInfo?, ScriptedSongSelectScreen?> factory)
            {
                this.factory = factory;
            }

            public ScriptedSongSelectScreen? CreateSongSelectScreen(RulesetInfo? ruleset) => factory(ruleset);
        }

        private sealed class StubSongSelectSkin : Skin, IScriptedSongSelectSkin
        {
            private readonly Func<RulesetInfo?, ScriptedSongSelectScreen?> factory;

            public StubSongSelectSkin(Func<RulesetInfo?, ScriptedSongSelectScreen?> factory)
                : base(new SkinInfo { Name = "StubSkin", Creator = "Test" }, null)
            {
                this.factory = factory;
            }

            public ScriptedSongSelectScreen? CreateSongSelectScreen(RulesetInfo? ruleset) => factory(ruleset);

            public override Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => null;
            public override ISample? GetSample(ISampleInfo sampleInfo) => null;

            public override IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) => null;
        }
    }
}
