// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.IO;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Tests.Skins
{
    [TestFixture]
    public class ScriptedSkinConfigDropdownTest
    {
        private string tempRoot = null!;

        [SetUp]
        public void SetUp()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), nameof(ScriptedSkinConfigDropdownTest), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }

        [Test]
        public void TestMetadataResolvesDirectoryFileAndEnumDropdownOptions()
        {
            string scriptPath = Path.Combine(tempRoot, "IidxSkin.csx");
            File.WriteAllText(scriptPath, "// dummy");

            Directory.CreateDirectory(Path.Combine(tempRoot, "stages", "31 EPOLIS"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "stages", "27 HEROIC VERSE"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "customize", "turntable"));
            File.WriteAllText(Path.Combine(tempRoot, "customize", "turntable", "turn02.png"), "x");
            File.WriteAllText(Path.Combine(tempRoot, "customize", "turntable", "turn00.png"), "x");
            File.WriteAllText(Path.Combine(tempRoot, "customize", "turntable", "readme.txt"), "x");

            var script = new StubConfigSkin
            {
                Stage = "31 EPOLIS",
                Turntable = "turn02",
                NoteThickness = StubThickness.Long,
            };

            var stageProp = typeof(StubConfigSkin).GetProperty(nameof(StubConfigSkin.Stage))!;
            var stageMeta = ConfigMetadata.FromProperty(stageProp, (SkinConfigAttribute)Attribute.GetCustomAttribute(stageProp, typeof(SkinConfigAttribute))!, script, scriptPath);
            Assert.That(stageMeta.CurrentValue, Is.EqualTo("31 EPOLIS"));
            Assert.That(stageMeta.Options, Is.EqualTo(new[] { "27 HEROIC VERSE", "31 EPOLIS" }));

            var turnProp = typeof(StubConfigSkin).GetProperty(nameof(StubConfigSkin.Turntable))!;
            var turnMeta = ConfigMetadata.FromProperty(turnProp, (SkinConfigAttribute)Attribute.GetCustomAttribute(turnProp, typeof(SkinConfigAttribute))!, script, scriptPath);
            Assert.That(turnMeta.CurrentValue, Is.EqualTo("turn02"));
            Assert.That(turnMeta.Options, Is.EqualTo(new[] { "turn00", "turn02" }));

            var thickProp = typeof(StubConfigSkin).GetProperty(nameof(StubConfigSkin.NoteThickness))!;
            var thickMeta = ConfigMetadata.FromProperty(thickProp, (SkinConfigAttribute)Attribute.GetCustomAttribute(thickProp, typeof(SkinConfigAttribute))!, script, scriptPath);
            Assert.That(thickMeta.CurrentValue, Is.EqualTo(StubThickness.Long));
            Assert.That(thickMeta.Options, Is.EqualTo(new[] { "Normal", "Long", "Short" }));

            object? changedEnum = null;
            var control = (FillFlowContainer)ConfigControlFactory.CreateControl(thickMeta, v => changedEnum = v);
            var dropdown = control.Children.OfType<OsuDropdown<string>>().Single();
            Assert.That(dropdown.Current.Value, Is.EqualTo("Long"));

            dropdown.Current.Value = "Short";
            Assert.That(changedEnum, Is.EqualTo(StubThickness.Short));
        }

        [Test]
        public void TestDropdownPreservesCurrentValueWhenDirectoryEmpty()
        {
            string scriptPath = Path.Combine(tempRoot, "IidxSkin.csx");
            File.WriteAllText(scriptPath, "// dummy");

            var script = new StubConfigSkin { Stage = "CustomStage" };
            var stageProp = typeof(StubConfigSkin).GetProperty(nameof(StubConfigSkin.Stage))!;
            var stageMeta = ConfigMetadata.FromProperty(stageProp, (SkinConfigAttribute)Attribute.GetCustomAttribute(stageProp, typeof(SkinConfigAttribute))!, script, scriptPath);

            var control = (FillFlowContainer)ConfigControlFactory.CreateControl(stageMeta, _ => { });
            var dropdown = control.Children.OfType<OsuDropdown<string>>().Single();

            Assert.That(dropdown.Current.Value, Is.EqualTo("CustomStage"));
            Assert.That(dropdown.Items, Contains.Item("CustomStage"));

            var header = control.Children.OfType<Container>().First();
            var label = header.Children.OfType<SpriteTextWithTooltip>().Single();
            Assert.That(label.TooltipText.ToString(), Is.EqualTo("Switch stage theme"));
        }

        [Test]
        public void TestDescriptionUsesHoverTooltipAndEditorNotifiesConfigAware()
        {
            string scriptPath = Path.Combine(tempRoot, "IidxSkin.csx");
            File.WriteAllText(scriptPath, "// dummy");
            Directory.CreateDirectory(Path.Combine(tempRoot, "stages", "31 EPOLIS"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "stages", "27 HEROIC VERSE"));

            var script = new StubConfigSkin();
            var editor = new ScriptedSkinConfigEditor();
            editor.SetSkin(script, scriptPath);

            Assert.That(editor.Children.OfType<OsuScrollContainer>(), Is.Empty);

            var flow = editor.Children.OfType<FillFlowContainer>().Single();
            var firstItem = (FillFlowContainer)flow.Children[0];
            var header = firstItem.Children.OfType<Container>().First();
            var label = header.Children.OfType<SpriteTextWithTooltip>().Single();

            Assert.That(label.Text.ToString(), Is.EqualTo("Stage"));
            Assert.That(label.TooltipText.ToString(), Is.EqualTo("Switch stage theme"));

            var stageDropdown = firstItem.Children.OfType<OsuDropdown<string>>().Single();
            stageDropdown.Current.Value = "31 EPOLIS";

            Assert.That(script.Stage, Is.EqualTo("31 EPOLIS"));
            Assert.That(script.LastChangedProperty, Is.EqualTo(nameof(StubConfigSkin.Stage)));
        }

        [Test]
        public void TestOptionsDirectoryBlocksTraversalAndInvalidPattern()
        {
            string skinDir = Path.Combine(tempRoot, "skin");
            Directory.CreateDirectory(skinDir);
            Directory.CreateDirectory(Path.Combine(tempRoot, "outside"));
            string scriptPath = Path.Combine(skinDir, "IidxSkin.csx");
            File.WriteAllText(scriptPath, "// dummy");

            var prop = typeof(StubConfigSkin).GetProperty(nameof(StubConfigSkin.Stage))!;

            var traversalMeta = ConfigMetadata.FromProperty(prop, new SkinConfigAttribute("Escape") { OptionsDirectory = ".." }, scriptPath: scriptPath);
            Assert.That(traversalMeta.Options, Is.Empty);

            var rootedMeta = ConfigMetadata.FromProperty(prop, new SkinConfigAttribute("Rooted") { OptionsDirectory = tempRoot }, scriptPath: scriptPath);
            Assert.That(rootedMeta.Options, Is.Empty);

            var invalidPatternMeta = ConfigMetadata.FromProperty(prop, new SkinConfigAttribute("BadPattern") { OptionsDirectory = ".", OptionsPattern = "../../*.png" }, scriptPath: scriptPath);
            Assert.That(invalidPatternMeta.Options, Is.Empty);
        }

        [Test]
        public void TestColorPickerHonoursStringCurrentValue()
        {
            var metadata = new ConfigMetadata
            {
                PropertyName = "Accent",
                DisplayName = "Accent",
                PropertyType = typeof(Color4),
                DefaultValue = "#FFFFFFFF",
                CurrentValue = "#112233FF",
            };

            var control = (FillFlowContainer)ConfigControlFactory.CreateControl(metadata, _ => { });
            var picker = control.Children.OfType<Container>().Last();
            var hexText = picker.Children.OfType<OsuSpriteText>().Single();

            Assert.That(hexText.Text.ToString(), Is.EqualTo("#112233FF"));
        }

        public enum StubThickness
        {
            Normal,
            Long,
            Short,
        }

        private sealed class StubConfigSkin : IScriptedSkin, IScriptedSkinConfigAware
        {
            [SkinConfig("Stage", OptionsDirectory = "stages", Description = "Switch stage theme")]
            public string Stage { get; set; } = "27 HEROIC VERSE";

            [SkinConfig("Turntable", OptionsDirectory = "customize/turntable", OptionsPattern = "*.png")]
            public string Turntable { get; set; } = "turn00";

            [SkinConfig("Note Thickness")]
            public StubThickness NoteThickness { get; set; } = StubThickness.Normal;

            public string? LastChangedProperty { get; private set; }

            public string Name => "Stub IIDX";
            public string Author => "Test";
            public Version Version => new Version(1, 0, 0);

            public void Initialize(ISkinSource baseSkin, IStorageResourceProvider resources)
            {
            }

            public void OnConfigChanged(string propertyName, object? newValue) => LastChangedProperty = propertyName;

            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;

            public Texture? GetTexture(string componentName, WrapMode wrapModeS = default, WrapMode wrapModeT = default) => null;

            public ISample? GetSample(ISampleInfo sampleInfo) => null;

            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
                where TLookup : notnull
                where TValue : notnull => null;

            public void Dispose()
            {
            }
        }
    }
}
