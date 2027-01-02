// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Effects;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public partial class ScriptedHudComponentHostTest : TestScene
    {
        private sealed class FakeScriptedHudProvider : IScriptedHudProvider
        {
            public readonly Dictionary<string, ScriptedHudComponentTransform> Applied = new Dictionary<string, ScriptedHudComponentTransform>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> ResetIds = new List<string>();
            public readonly Dictionary<string, IReadOnlyList<ScriptedHudPropertyDescriptor>> Properties = new Dictionary<string, IReadOnlyList<ScriptedHudPropertyDescriptor>>(StringComparer.OrdinalIgnoreCase);
            private readonly IReadOnlyList<ScriptedHudComponentDescriptor> descriptors;

            public FakeScriptedHudProvider(params ScriptedHudComponentDescriptor[] descriptors)
            {
                this.descriptors = descriptors;
            }

            public IReadOnlyList<ScriptedHudComponentDescriptor> GetEditableHudComponents() => descriptors;

            public void ApplyHudHostTransform(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source, ScriptedHudComponentTransform transform)
                => Applied[componentId] = transform;

            public void ResetHudHostTransform(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source)
                => ResetIds.Add(componentId);

            public IReadOnlyList<ScriptedHudPropertyDescriptor> GetHudComponentProperties(string componentId, GlobalSkinnableContainers target, string? rulesetShortName, string? layoutFile, ScriptedHudLayoutSource source)
                => Properties.TryGetValue(componentId, out var properties) ? properties : Array.Empty<ScriptedHudPropertyDescriptor>();
        }

        private readonly List<IDisposable> disposablesToCleanup = new List<IDisposable>();
        private readonly List<string> tempDirectoriesToCleanup = new List<string>();

        [TearDownSteps]
        public void TearDownSteps()
        {
            AddStep("cleanup test resources", () =>
            {
                Clear(disposeChildren: true);
                cleanupResources();
            });
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            cleanupResources();
        }

        private void cleanupResources()
        {
            foreach (var disposable in disposablesToCleanup)
            {
                try
                {
                    disposable.Dispose();
                }
                catch
                {
                }
            }

            disposablesToCleanup.Clear();

            foreach (string dir in tempDirectoriesToCleanup)
            {
                try
                {
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, true);
                }
                catch
                {
                }
            }

            tempDirectoriesToCleanup.Clear();
            ScriptedHudComponentRegistry.Clear();
        }

        [Test]
        public void TestScriptedHudComponentDiscoveryPlacementAndJsonRoundTrip()
        {
            var descriptor = new ScriptedHudComponentDescriptor(
                "mascot",
                "Mascot & QPro",
                new Vector2(0, 78),
                new Vector2(546, 869),
                GlobalSkinnableContainers.SongSelect);

            var providerA = new FakeScriptedHudProvider(descriptor);
            ScriptedHudComponentRegistry.Register(providerA);

            var discovered = ScriptedHudComponentRegistry.GetDescriptors(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect));
            Assert.That(discovered, Has.Count.EqualTo(1));
            Assert.That(discovered[0].Id, Is.EqualTo("mascot"));
            Assert.That(discovered[0].DisplayName, Is.EqualTo("Mascot & QPro"));

            // Place host proxy and edit position / scale / rotation / origin / alpha / visibility / custom props.
            var original = new ScriptedHudComponentHost(descriptor)
            {
                Position = new Vector2(120, 95),
                Scale = new Vector2(1.25f, 1.25f),
                Rotation = 12.5f,
                Origin = Anchor.BottomCentre,
            };
            original.HudAlpha.Value = 0.65f;
            original.HudVisible.Value = false;
            original.CustomPropsJson.Value = "{\"mascot\":\"miku\"}";

            Assert.That(original.CanBePlaced(new ISerialisableDrawable[] { new ScriptedHudComponentHost(descriptor) }), Is.False);
            Assert.That(original.CanBePlaced(new ISerialisableDrawable[] { new ScriptedHudComponentHost(descriptor with { Id = "radar" }) }), Is.True);

            // Serialise via the exact same SerialisedDrawableInfo pipeline as EzConfigLayoutStore.
            var info = original.CreateSerialisedInfo();
            string json = JsonConvert.SerializeObject(info, Formatting.Indented);
            Assert.That(json, Does.Contain(nameof(ScriptedHudComponentHost)));
            Assert.That(json, Does.Not.Contain("Submission#"));

            // Simulate full game restart: clear registry & register a brand-new provider instance.
            ScriptedHudComponentRegistry.Clear();
            var providerB = new FakeScriptedHudProvider(descriptor);
            ScriptedHudComponentRegistry.Register(providerB);

            var restoredInfo = JsonConvert.DeserializeObject<SerialisedDrawableInfo>(json)!;
            Assert.That(restoredInfo.Type, Is.EqualTo(typeof(ScriptedHudComponentHost)));

            var restored = (ScriptedHudComponentHost)restoredInfo.CreateInstance();
            Assert.That(restored.ComponentId.Value, Is.EqualTo("mascot"));
            Assert.That(restored.DisplayName.Value, Is.EqualTo("Mascot & QPro"));
            Assert.That(restored.Position, Is.EqualTo(new Vector2(120, 95)));
            Assert.That(restored.Scale, Is.EqualTo(new Vector2(1.25f, 1.25f)));
            Assert.That(restored.Rotation, Is.EqualTo(12.5f));
            Assert.That(restored.Origin, Is.EqualTo(Anchor.BottomCentre));
            Assert.That(restored.HudAlpha.Value, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(restored.HudVisible.Value, Is.False);
            Assert.That(restored.CustomPropsJson.Value, Is.EqualTo("{\"mascot\":\"miku\"}"));

            restored.ApplyToProvider(providerB);
            Assert.That(providerB.Applied.TryGetValue("mascot", out var applied), Is.True);
            Assert.That(applied.Position, Is.EqualTo(new Vector2(120, 95)));
            Assert.That(applied.Scale, Is.EqualTo(new Vector2(1.25f, 1.25f)));
            Assert.That(applied.Rotation, Is.EqualTo(12.5f));
            Assert.That(applied.Origin, Is.EqualTo(Anchor.BottomCentre));
            Assert.That(applied.Alpha, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(applied.Visible, Is.False);
            Assert.That(applied.CustomPropsJson, Is.EqualTo("{\"mascot\":\"miku\"}"));

            original.Dispose();
            restored.Dispose();
        }

        [Test]
        public void TestRuntimeSettingsExposeProviderPropertiesAndPersistToJson()
        {
            var descriptor = new ScriptedHudComponentDescriptor(
                "mascot",
                "Mascot & QPro",
                new Vector2(0, 78),
                new Vector2(546, 869),
                GlobalSkinnableContainers.SongSelect);

            var provider = new FakeScriptedHudProvider(descriptor);
            provider.Properties["mascot"] = new[]
            {
                new ScriptedHudPropertyDescriptor("character", "Character", "Choose a character", "01", new[] { "01", "02", "Off" }),
                new ScriptedHudPropertyDescriptor("enabled", "Enabled", "Toggle display", true),
                new ScriptedHudPropertyDescriptor("scale", "Scale", "Scale amount", 1.25f),
                new ScriptedHudPropertyDescriptor("tint", "Tint", "Color tint", Colour4.White),
            };
            ScriptedHudComponentRegistry.Register(provider);

            var host = new ScriptedHudComponentHost(descriptor);
            var settings = host.GetRuntimeSettings().ToArray();

            Assert.That(settings, Has.Length.EqualTo(4));
            Assert.That(settings[0].Label.ToString(), Is.EqualTo("Character"));
            Assert.That(settings[0].Options, Is.EqualTo(new[] { "01", "02", "Off" }));

            ((Bindable<string>)settings[0].Current).Value = "Off";
            ((Bindable<bool>)settings[1].Current).Value = false;
            ((BindableFloat)settings[2].Current).Value = 1.5f;
            ((BindableColour4)settings[3].Current).Value = Colour4.Red;

            Assert.That(host.CustomPropsJson.Value, Does.Contain("\"character\":\"Off\""));
            Assert.That(host.CustomPropsJson.Value, Does.Contain("\"enabled\":\"False\""));
            Assert.That(host.CustomPropsJson.Value, Does.Contain("\"scale\":\"1.5\""));
            Assert.That(host.CustomPropsJson.Value, Does.Contain($"\"tint\":\"{Colour4.Red.ToHex()}\""));
            Assert.That(provider.Applied.TryGetValue("mascot", out var applied), Is.True);
            Assert.That(applied.CustomPropsJson, Does.Contain("\"character\":\"Off\""));

            var controls = host.CreateSettingsControls().ToArray();
            Assert.That(controls[0], Is.TypeOf<SettingsSlider<float>>());
            Assert.That(controls[1], Is.TypeOf<SettingsCheckbox>());
            Assert.That(controls[2], Is.TypeOf<SettingsDropdown<string>>());
            Assert.That(controls[3], Is.TypeOf<SettingsCheckbox>());
            Assert.That(controls[4], Is.TypeOf<SettingsSlider<float>>());
            Assert.That(controls[5], Is.TypeOf<SettingsColour>());

            host.Dispose();
        }

        [Test]
        public void TestRuntimeSettingsFallBackToRawJsonWithoutProviderProperties()
        {
            var descriptor = new ScriptedHudComponentDescriptor(
                "custom",
                "Custom",
                Vector2.Zero,
                new Vector2(120, 48),
                GlobalSkinnableContainers.SongSelect);

            var host = new ScriptedHudComponentHost(descriptor);
            var settings = host.GetRuntimeSettings().ToArray();

            Assert.That(settings, Has.Length.EqualTo(1));
            Assert.That(settings[0].Current, Is.SameAs(host.CustomPropsJson));
            Assert.That(settings[0].Options, Is.Null);

            host.Dispose();
        }

        [Test]
        public void TestRegistrySeparatesTargetsRulesetsAndLayoutFiles()
        {
            var songSelect = new ScriptedHudComponentDescriptor(
                "shared",
                "Solo Select",
                Vector2.Zero,
                new Vector2(100, 40),
                GlobalSkinnableContainers.SongSelect);
            var customSelect = songSelect with { DisplayName = "Custom Select", LayoutFile = "SongSelect.Custom.json" };
            var maniaResults = new ScriptedHudComponentDescriptor(
                "shared",
                "Mania Results",
                Vector2.Zero,
                new Vector2(100, 40),
                GlobalSkinnableContainers.Results,
                "mania");

            var provider = new FakeScriptedHudProvider(songSelect, customSelect, maniaResults);
            ScriptedHudComponentRegistry.Register(provider);

            Assert.That(
                ScriptedHudComponentRegistry.GetDescriptors(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect)),
                Has.Count.EqualTo(1));
            Assert.That(
                ScriptedHudComponentRegistry.GetDescriptors(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect), EzLayoutFiles.SONG_SELECT),
                Has.Count.EqualTo(1));
            Assert.That(
                ScriptedHudComponentRegistry.GetDescriptors(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect), "SongSelect.Custom.json"),
                Has.Count.EqualTo(1));
            Assert.That(
                ScriptedHudComponentRegistry.GetDescriptors(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.Results, new RulesetInfo { ShortName = "mania" })),
                Has.Count.EqualTo(1));
            Assert.That(
                ScriptedHudComponentRegistry.GetDescriptors(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.Results, new RulesetInfo { ShortName = "osu" })),
                Is.Empty);
        }

        [Test]
        public void TestRegistrySeparatesEzAndSkinLayoutSources()
        {
            var ezDescriptor = new ScriptedHudComponentDescriptor(
                "shared",
                "Ez Layout",
                Vector2.Zero,
                new Vector2(100, 40),
                GlobalSkinnableContainers.SongSelect,
                Source: ScriptedHudLayoutSource.Ez);
            var skinDescriptor = ezDescriptor with { DisplayName = "Skin Layout", Source = ScriptedHudLayoutSource.Skin };
            ScriptedHudComponentRegistry.Register(new FakeScriptedHudProvider(ezDescriptor, skinDescriptor));

            var lookup = new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect);
            Assert.That(ScriptedHudComponentRegistry.GetDescriptors(lookup, source: ScriptedHudLayoutSource.Ez).Single().DisplayName, Is.EqualTo("Ez Layout"));
            Assert.That(ScriptedHudComponentRegistry.GetDescriptors(lookup, source: ScriptedHudLayoutSource.Skin).Single().DisplayName, Is.EqualTo("Skin Layout"));
        }

        [Test]
        public void TestHostPersistsNativeLayoutScope()
        {
            var descriptor = new ScriptedHudComponentDescriptor(
                "results",
                "Results",
                new Vector2(10, 20),
                new Vector2(300, 100),
                GlobalSkinnableContainers.Results,
                "mania",
                "Results.Custom.json");
            var host = new ScriptedHudComponentHost(descriptor);

            var restored = (ScriptedHudComponentHost)JsonConvert.DeserializeObject<SerialisedDrawableInfo>(
                JsonConvert.SerializeObject(host.CreateSerialisedInfo()))!.CreateInstance();

            Assert.That(restored.LayoutTarget, Is.EqualTo(GlobalSkinnableContainers.Results));
            Assert.That(restored.RulesetShortName.Value, Is.EqualTo("mania"));
            Assert.That(restored.LayoutFile.Value, Is.EqualTo("Results.Custom.json"));
            host.Dispose();
            restored.Dispose();
        }

        [Test]
        public void TestRegistrySupportsEveryNativeLayoutTarget()
        {
            var descriptors = Enum.GetValues<GlobalSkinnableContainers>()
                                  .Select(target => new ScriptedHudComponentDescriptor(
                                      target.ToString(),
                                      target.ToString(),
                                      Vector2.Zero,
                                      new Vector2(100, 40),
                                      target))
                                  .ToArray();
            ScriptedHudComponentRegistry.Register(new FakeScriptedHudProvider(descriptors));

            foreach (GlobalSkinnableContainers target in Enum.GetValues<GlobalSkinnableContainers>())
            {
                var found = ScriptedHudComponentRegistry.GetDescriptors(new GlobalSkinnableContainerLookup(target));
                Assert.That(found, Has.Count.EqualTo(1), target.ToString());
                Assert.That(found[0].Target, Is.EqualTo(target));
            }
        }

        [Test]
        public void TestAspectFitContainerLocks1920By1080AcrossAspectRatios()
        {
            var outer = new Container { Size = new Vector2(2880, 1800) };
            var fit = new ScriptedHudFitContainer(new Vector2(1920, 1080));
            var descriptor = new ScriptedHudComponentDescriptor("mascot", "Mascot", new Vector2(100, 200), new Vector2(400, 600));
            var host = new ScriptedHudComponentHost(descriptor);
            fit.Add(host);
            outer.Add(fit);

            AddStep("add aspect-fit container", () => Add(outer));
            AddWaitStep("wait layout update", 2);
            AddStep("verify 2880x1800 letterbox", () =>
            {
                Assert.That(fit.Scale.X, Is.EqualTo(1.5f).Within(0.001f));
                Assert.That(fit.Scale.Y, Is.EqualTo(1.5f).Within(0.001f));
                Assert.That(fit.DrawSize, Is.EqualTo(new Vector2(1920, 1080)));
                Assert.That(fit.ScreenSpaceDrawQuad.Height / outer.ScreenSpaceDrawQuad.Height, Is.EqualTo(1620f / 1800f).Within(0.002f));
                Assert.That(fit.ScreenSpaceDrawQuad.Width / outer.ScreenSpaceDrawQuad.Width, Is.EqualTo(1f).Within(0.002f));
                Assert.That(host.Position, Is.EqualTo(new Vector2(100, 200)));
                Assert.That(host.Size, Is.EqualTo(new Vector2(400, 600)));
            });
            AddStep("resize to 1920x800 pillarbox", () => outer.Size = new Vector2(1920, 800));
            AddWaitStep("wait layout update", 2);
            AddStep("verify 1920x800 pillarbox", () =>
            {
                float expectedScale = 800f / 1080f;
                Assert.That(fit.Scale.X, Is.EqualTo(expectedScale).Within(0.001f));
                Assert.That(fit.Scale.Y, Is.EqualTo(expectedScale).Within(0.001f));
                Assert.That(fit.ScreenSpaceDrawQuad.Height / outer.ScreenSpaceDrawQuad.Height, Is.EqualTo(1f).Within(0.002f));
                Assert.That(fit.ScreenSpaceDrawQuad.Width / outer.ScreenSpaceDrawQuad.Width, Is.EqualTo((1920f * expectedScale) / 1920f).Within(0.002f));
                Assert.That(host.Position, Is.EqualTo(new Vector2(100, 200)));
                Assert.That(host.Size, Is.EqualTo(new Vector2(400, 600)));
                Remove(outer, true);
            });
        }

        [Test]
        public void TestFlatDynamicPropertiesUndoSyncAndLegacyJsonCompatibility()
        {
            var descriptor = new ScriptedHudComponentDescriptor("mascot", "Mascot", Vector2.Zero, new Vector2(200, 200));
            var provider = new FakeScriptedHudProvider(descriptor);
            provider.Properties["mascot"] = new[]
            {
                new ScriptedHudPropertyDescriptor("character", "Character", "Choose", "01", new[] { "01", "02", "Off" }),
                new ScriptedHudPropertyDescriptor("enabled", "Enabled", "Toggle", true),
                new ScriptedHudPropertyDescriptor("scale", "Scale", "Scale", 1.0f),
            };
            ScriptedHudComponentRegistry.Register(provider);

            var host = new ScriptedHudComponentHost(descriptor);
            var settings = host.GetRuntimeSettings().ToArray();

            var characterBindable = (Bindable<string>)settings[0].Current;
            var enabledBindable = (Bindable<bool>)settings[1].Current;
            var scaleBindable = (BindableFloat)settings[2].Current;

            characterBindable.Value = "02";
            enabledBindable.Value = false;
            scaleBindable.Value = 1.75f;

            var snapshot = host.CreateSerialisedInfo();
            Assert.That(snapshot.Settings["prop_character"], Is.EqualTo("02"));
            Assert.That(snapshot.Settings["prop_enabled"], Is.EqualTo(false));
            Assert.That(snapshot.Settings["prop_scale"], Is.EqualTo(1.75f));

            // Edit again, then apply previous snapshot (Undo) and assert live bindables update bidirectionally.
            characterBindable.Value = "Off";
            enabledBindable.Value = true;
            scaleBindable.Value = 2.25f;

            var roundTripped = JsonConvert.DeserializeObject<SerialisedDrawableInfo>(JsonConvert.SerializeObject(snapshot))!;
            host.ApplySerialisedInfo(roundTripped);

            Assert.That(characterBindable.Value, Is.EqualTo("02"));
            Assert.That(enabledBindable.Value, Is.False);
            Assert.That(scaleBindable.Value, Is.EqualTo(1.75f).Within(0.001f));
            Assert.That(host.CustomPropsJson.Value, Does.Contain("\"character\":\"02\""));

            // Legacy custom_props_json without flat prop_* entries still loads into live bindables.
            var legacyHost = new ScriptedHudComponentHost(descriptor);
            legacyHost.CustomPropsJson.Value = "{\"character\":\"01\",\"enabled\":\"False\",\"scale\":\"1.25\"}";
            var legacySettings = legacyHost.GetRuntimeSettings().ToArray();
            Assert.That(((Bindable<string>)legacySettings[0].Current).Value, Is.EqualTo("01"));
            Assert.That(((Bindable<bool>)legacySettings[1].Current).Value, Is.False);
            Assert.That(((BindableFloat)legacySettings[2].Current).Value, Is.EqualTo(1.25f).Within(0.001f));

            host.Dispose();
            legacyHost.Dispose();
        }

        [Test]
        public void TestScopedSettingsHideMetadataWhileKeepingSerialisation()
        {
            var host = new ScriptedHudComponentHost(new ScriptedHudComponentDescriptor("radar", "Notes Radar", Vector2.Zero, new Vector2(100, 100)));
            var scoped = (IScopedSkinSettings)host;

            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.HudAlpha))!), Is.True);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.HudVisible))!), Is.True);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.ComponentId))!), Is.False);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.DisplayName))!), Is.False);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.Target))!), Is.False);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.RulesetShortName))!), Is.False);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.LayoutFile))!), Is.False);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.LayoutSource))!), Is.False);
            Assert.That(scoped.IsSettingActive(typeof(ScriptedHudComponentHost).GetProperty(nameof(ScriptedHudComponentHost.CustomPropsJson))!), Is.False);

            var info = host.CreateSerialisedInfo();
            Assert.That(info.Settings.ContainsKey("component_id"), Is.True);
            Assert.That(info.Settings.ContainsKey("display_name"), Is.True);
            Assert.That(info.Settings.ContainsKey("target"), Is.True);

            host.Dispose();
        }

        [Test]
        public void TestDisposeDoesNotResetProviderWhileExplicitRemovalDoes()
        {
            var descriptor = new ScriptedHudComponentDescriptor("footer", "Footer", Vector2.Zero, new Vector2(1920, 124));
            var provider = new FakeScriptedHudProvider(descriptor);
            ScriptedHudComponentRegistry.Register(provider);

            var host = new ScriptedHudComponentHost(descriptor);
            host.SyncToProvider();
            host.Dispose();
            Assert.That(provider.ResetIds, Is.Empty);

            var removedHost = new ScriptedHudComponentHost(descriptor);
            removedHost.SyncToProvider();
            removedHost.OnRemovedFromEditor();
            Assert.That(provider.ResetIds, Is.EqualTo(new[] { "footer" }));
            removedHost.Dispose();
        }

        [Test]
        public void TestEditorCapabilitiesAndBlankHostPlacementGuard()
        {
            var blank = new ScriptedHudComponentHost();
            Assert.That(blank.CanBePlaced(Array.Empty<ISerialisableDrawable>()), Is.False);
            blank.Dispose();

            var descriptor = new ScriptedHudComponentDescriptor("qpro", "QPro Avatar", Vector2.Zero, new Vector2(120, 160));
            var host = new ScriptedHudComponentHost(descriptor);
            Assert.That(((ISerialisableDrawable)host).EditorDisplayName, Is.EqualTo("QPro Avatar"));
            Assert.That(((ISerialisableDrawable)host).ShowBlueprintLabel, Is.False);
            host.Dispose();

            var provider = new FakeScriptedHudProvider(descriptor);
            Assert.That(((IHasSubRegionBlueprints)provider).SuppressSelfBlueprint, Is.True);

            var emptyProvider = new FakeScriptedHudProvider();
            Assert.That(((IHasSubRegionBlueprints)emptyProvider).SuppressSelfBlueprint, Is.False);
        }

        [Test]
        public void TestUpdateDrawableTargetFiltersDynamicTypesAndSavesAtomically()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"ez-scripted-hud-test-{Guid.NewGuid():N}");
            string scriptDir = Path.Combine(tempDir, "ScriptedSkin", "TestSkin");
            Directory.CreateDirectory(scriptDir);
            tempDirectoriesToCleanup.Add(tempDir);

            var skinInfo = new SkinInfo
            {
                ID = Guid.NewGuid(),
                Name = "[Script] TestSkin",
                Hash = "TestSkin",
                InstantiationInfo = typeof(ScriptedSkinWrapper).GetInvariantInstantiationInfo(),
            };
            var skin = new TestLayoutSkin(skinInfo);
            disposablesToCleanup.Add(skin);

            // Emit a real dynamic Submission# type implementing ISerialisableDrawable.
            var asmName = new AssemblyName("Submission#0");
            var asmBuilder = AssemblyBuilder.DefineDynamicAssembly(asmName, AssemblyBuilderAccess.Run);
            var modBuilder = asmBuilder.DefineDynamicModule("Main");
            var typeBuilder = modBuilder.DefineType("Submission#0+FakeScriptRoot", TypeAttributes.Public | TypeAttributes.Class, typeof(CompositeDrawable), new[] { typeof(ISerialisableDrawable) });
            var propBuilder = typeBuilder.DefineProperty("UsesFixedAnchor", PropertyAttributes.None, typeof(bool), null);
            var getter = typeBuilder.DefineMethod("get_UsesFixedAnchor", MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.SpecialName | MethodAttributes.HideBySig, typeof(bool), Type.EmptyTypes);
            var getterIl = getter.GetILGenerator();
            getterIl.Emit(OpCodes.Ldc_I4_1);
            getterIl.Emit(OpCodes.Ret);
            var setter = typeBuilder.DefineMethod("set_UsesFixedAnchor", MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.SpecialName | MethodAttributes.HideBySig, null, new[] { typeof(bool) });
            setter.GetILGenerator().Emit(OpCodes.Ret);
            propBuilder.SetGetMethod(getter);
            propBuilder.SetSetMethod(setter);
            var dynamicType = typeBuilder.CreateType();

            var container = new SkinnableContainer(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect));
            var dynamicDrawable = (ISerialisableDrawable)Activator.CreateInstance(dynamicType)!;
            var stableHost = new ScriptedHudComponentHost(new ScriptedHudComponentDescriptor("mascot", "Mascot", new Vector2(10, 20), new Vector2(300, 400)));
            var wrapper = new SkinSourceHost(skin, container);

            AddStep("mount skinnable container", () => Add(wrapper));
            AddUntilStep("wait wrapper loaded", () => container.IsLoaded);
            AddStep("reload mixed dynamic and stable children", () =>
            {
                container.Reload(new Container
                {
                    Children = new Drawable[] { (Drawable)dynamicDrawable, stableHost },
                });
            });
            AddUntilStep("wait container loaded", () => container.ComponentsLoaded);
            AddStep("update and save layout", () =>
            {
                skin.UpdateDrawableTarget(container);
                bool saved = ScriptedSkinSupport.SaveLayoutToScriptDirectory(skin, tempDir);
                Assert.That(saved, Is.True);

                string jsonPath = Path.Combine(scriptDir, "SongSelect.json");
                Assert.That(File.Exists(jsonPath), Is.True);
                Assert.That(File.Exists(jsonPath + ".tmp"), Is.False);

                string json = File.ReadAllText(jsonPath);
                Assert.That(json, Does.Contain(nameof(ScriptedHudComponentHost)));
                Assert.That(json, Does.Not.Contain("Submission#"));
                Assert.That(json, Does.Not.Contain("FakeScriptRoot"));
            });
        }

        [Test]
        public void TestScopeWatcherStopsFiringAfterSubscriptionDisposed()
        {
            var host = new ScriptedHudComponentHost(new ScriptedHudComponentDescriptor("mascot", "Mascot", Vector2.Zero, new Vector2(200, 200)));
            var provider = new FakeScriptedHudProvider(new ScriptedHudComponentDescriptor("mascot", "Mascot", Vector2.Zero, new Vector2(200, 200)));
            int hostNotifications = 0;
            IDisposable? hostSubscription = null;

            AddStep("mount host and subscribe", () =>
            {
                Add(host);
                hostSubscription = host.WatchSettingsScope(() => hostNotifications++);
            });
            AddStep("register provider", () => ScriptedHudComponentRegistry.Register(provider));
            AddUntilStep("initial scope notification fired", () => hostNotifications == 1);
            AddStep("dispose subscription and unregister provider", () =>
            {
                hostSubscription?.Dispose();
                ScriptedHudComponentRegistry.Unregister(provider);
            });
            AddWaitStep("wait for scheduled callbacks", 2);
            AddAssert("disposed host subscription receives no further callbacks", () => hostNotifications == 1);

            AddStep("verify builtin effect host subscription disposal", () =>
            {
                var effectHost = EzBuiltinEffectHost.ForTitle();
                int effectNotifications = 0;
                var effectSubscription = effectHost.WatchSettingsScope(() => effectNotifications++);

                effectHost.EffectType.Value = EzEffectType.Bounce;
                Assert.That(effectNotifications, Is.EqualTo(1));

                effectSubscription.Dispose();
                effectHost.EffectType.Value = EzEffectType.Scale;
                Assert.That(effectNotifications, Is.EqualTo(1));
            });
        }

        private partial class SkinSourceHost : Container, ISkinSource
        {
            private readonly ISkin skin;

            event Action? ISkinSource.SourceChanged
            {
                add { }
                remove { }
            }

            public SkinSourceHost(ISkin skin, Drawable child)
            {
                this.skin = skin;
                Child = child;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var deps = new DependencyContainer(base.CreateChildDependencies(parent));
                deps.CacheAs<ISkinSource>(this);
                return deps;
            }

            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => skin.GetDrawableComponent(lookup);

            public osu.Framework.Graphics.Textures.Texture? GetTexture(string componentName, osu.Framework.Graphics.Textures.WrapMode wrapModeS, osu.Framework.Graphics.Textures.WrapMode wrapModeT)
                => skin.GetTexture(componentName, wrapModeS, wrapModeT);

            public osu.Framework.Audio.Sample.ISample? GetSample(osu.Game.Audio.ISampleInfo sampleInfo) => skin.GetSample(sampleInfo);

            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup)
                where TLookup : notnull
                where TValue : notnull
                => skin.GetConfig<TLookup, TValue>(lookup);

            public ISkin? FindProvider(Func<ISkin, bool> lookupFunction) => lookupFunction(skin) ? skin : null;

            public IEnumerable<ISkin> AllSources => new[] { skin };
        }

        private sealed class TestLayoutSkin : Skin
        {
            public TestLayoutSkin(SkinInfo skin)
                : base(skin, null)
            {
            }

            public override osu.Framework.Audio.Sample.ISample? GetSample(osu.Game.Audio.ISampleInfo sampleInfo) => null;

            public override osu.Framework.Graphics.Textures.Texture? GetTexture(string componentName, osu.Framework.Graphics.Textures.WrapMode wrapModeS, osu.Framework.Graphics.Textures.WrapMode wrapModeT) => null;

            public override IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) => null;
        }
    }
}
