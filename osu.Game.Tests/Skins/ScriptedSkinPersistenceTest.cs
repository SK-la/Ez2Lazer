// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.EzOsuGame;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.Skinning;

namespace osu.Game.Tests.Skins
{
    [TestFixture]
    public class ScriptedSkinPersistenceTest : ImportTest
    {
        private const string scripted_skin_name = "PersistSkin";

        [Test]
        public void TestSelectedScriptedSkinRestoresFromConfiguration()
        {
            runWithScriptedSkin((_, skinManager, _) =>
            {
                Live<SkinInfo> scripted = selectScriptedSkin(skinManager);
                Guid scriptedId = scripted.ID;

                skinManager.SetSkinFromConfiguration(SkinInfo.ARGON_SKIN.ToString());
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(SkinInfo.ARGON_SKIN));

                skinManager.SetSkinFromConfiguration(scriptedId.ToString());

                Assert.That(skinManager.Query(s => s.ID == scriptedId), Is.Not.Null);
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(scriptedId));
                waitUntil(() => skinManager.IsCurrentSkinReady && skinManager.CurrentSkin.Value is ScriptedSkinWrapper);
                Assert.That(skinManager.CurrentSkin.Value.SkinInfo.Value.ID, Is.EqualTo(scriptedId));
            });
        }

        [Test]
        public void TestMissingScriptedSkinFallsBackSafely()
        {
            runWithScriptedSkin((_, skinManager, storage) =>
            {
                Live<SkinInfo> scripted = selectScriptedSkin(skinManager);
                Guid scriptedId = scripted.ID;

                string scriptDirectory = storage.GetFullPath(Path.Combine(EzModifyPath.RESOURCES_PATH, "ScriptedSkin", scripted_skin_name));
                Directory.Delete(scriptDirectory, true);
                skinManager.BeginScriptedSkinCatalogRefresh();

                waitUntil(() => skinManager.CurrentSkinInfo.Value.ID != scriptedId);
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(SkinInfo.TRIANGLES_SKIN));

                skinManager.SetSkinFromConfiguration(scriptedId.ToString());
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(SkinInfo.TRIANGLES_SKIN));
                Assert.That(skinManager.CurrentSkin.Value, Is.Not.Null);
            });
        }

        [Test]
        public void TestCorruptScriptedSkinFallsBackSafely()
        {
            runWithScriptedSkin((_, skinManager, storage) =>
            {
                skinManager.BeginScriptedSkinCatalogRefresh();

                Live<SkinInfo>? scripted = skinManager.GetAllUsableSkins().FirstOrDefault(s => s.PerformRead(ScriptedSkinSupport.IsScriptedSkin));
                Assert.That(scripted, Is.Not.Null);
                Guid scriptedId = scripted!.ID;

                string scriptPath = storage.GetFullPath(Path.Combine(EzModifyPath.RESOURCES_PATH, "ScriptedSkin", scripted_skin_name, $"{scripted_skin_name}Skin.csx"));
                File.WriteAllText(scriptPath, "this is not valid csharp {{{");

                skinManager.SetSkinFromConfiguration(scriptedId.ToString());

                waitUntil(() => skinManager.CurrentSkinInfo.Value.ID != scriptedId);
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(SkinInfo.TRIANGLES_SKIN));
                Assert.That(skinManager.CurrentSkin.Value, Is.Not.Null);
            });
        }

        [Test]
        public void TestSwitchingBetweenBuiltInAndScriptedSkinsPersists()
        {
            runWithScriptedSkin((_, skinManager, _) =>
            {
                Live<SkinInfo> scripted = selectScriptedSkin(skinManager);
                Guid scriptedId = scripted.ID;

                skinManager.SetSkinFromConfiguration(SkinInfo.ARGON_SKIN.ToString());
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(SkinInfo.ARGON_SKIN));
                Assert.That(skinManager.IsCurrentSkinReady, Is.True);

                skinManager.SetSkinFromConfiguration(SkinInfo.TRIANGLES_SKIN.ToString());
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(SkinInfo.TRIANGLES_SKIN));
                Assert.That(skinManager.IsCurrentSkinReady, Is.True);

                skinManager.SetSkinFromConfiguration(scriptedId.ToString());
                waitUntil(() => skinManager.IsCurrentSkinReady && skinManager.CurrentSkin.Value is ScriptedSkinWrapper);
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(scriptedId));

                skinManager.SetSkinFromConfiguration(SkinInfo.CLASSIC_SKIN.ToString());
                Assert.That(skinManager.CurrentSkinInfo.Value.ID, Is.EqualTo(SkinInfo.CLASSIC_SKIN));
                Assert.That(skinManager.IsCurrentSkinReady, Is.True);
            });
        }

        private void runWithScriptedSkin(Action<OsuGameBase, SkinManager, Storage> action)
        {
            using (HeadlessGameHost host = new PreparedScriptedSkinHost())
            {
                try
                {
                    var osu = LoadOsuIntoHost(host);
                    var ezConfig = osu.Dependencies.Get<Ez2ConfigManager>();
                    ezConfig.SetValue(Ez2Setting.EnableScriptedSkins, true);

                    var skinManager = new SkinManager(
                        osu.Dependencies.Get<Storage>(),
                        osu.Dependencies.Get<RealmAccess>(),
                        host,
                        osu.Resources,
                        osu.Audio,
                        host.UpdateThread.Scheduler,
                        ezConfig);

                    Assert.That(skinManager.ScriptedSkinsEnabled, Is.True);
                    action(osu, skinManager, host.Storage);
                }
                finally
                {
                    host.Exit();
                }
            }
        }

        private sealed class PreparedScriptedSkinHost : CleanRunHeadlessGameHost
        {
            protected override void SetupForRun()
            {
                base.SetupForRun();
                prepareScriptedSkinStorage(Storage);
            }
        }

        private static void prepareScriptedSkinStorage(Storage storage)
        {
            string scriptDirectory = storage.GetFullPath(Path.Combine(EzModifyPath.RESOURCES_PATH, "ScriptedSkin", scripted_skin_name));
            Directory.CreateDirectory(scriptDirectory);
            string scriptPath = Path.Combine(scriptDirectory, $"{scripted_skin_name}Skin.csx");
            File.WriteAllText(scriptPath, minimal_script);

            var compilation = ScriptedSkinCompilation.ApplyCompilationDefaults(ScriptedSkinCompilation.CreateScript(File.ReadAllText(scriptPath)).GetCompilation());
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.That(errors, Is.Empty, () => string.Join(Environment.NewLine, errors.Select(e => e.ToString())));
        }

        private static Live<SkinInfo> selectScriptedSkin(SkinManager skinManager)
        {
            skinManager.BeginScriptedSkinCatalogRefresh();

            Live<SkinInfo>? scripted = skinManager.GetAllUsableSkins().FirstOrDefault(s => s.PerformRead(ScriptedSkinSupport.IsScriptedSkin));

            Assert.That(scripted, Is.Not.Null);
            skinManager.CurrentSkinInfo.Value = scripted!;
            waitUntil(() => skinManager.IsCurrentSkinReady && skinManager.CurrentSkin.Value is ScriptedSkinWrapper);
            return scripted!;
        }

        private static void waitUntil(Func<bool> condition, int timeoutMs = 20000)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            while (DateTime.UtcNow < deadline)
            {
                if (condition())
                    return;

                Thread.Sleep(50);
            }

            Assert.Fail("Timed out waiting for scripted skin state.");
        }

        private const string minimal_script = """
                                              using osu.Framework.Audio.Sample;
                                              using osu.Framework.Bindables;
                                              using osu.Framework.Graphics;
                                              using osu.Framework.Graphics.Textures;
                                              using osu.Game.Audio;
                                              using osu.Game.IO;
                                              using osu.Game.Skinning;

                                              public class PersistSkinSkin : Skin
                                              {
                                                  public PersistSkinSkin(SkinInfo skin, IStorageResourceProvider resources)
                                                      : base(skin, resources)
                                                  {
                                                  }

                                                  public override Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;
                                                  public override Texture? GetTexture(string componentName, WrapMode wrapModeS, WrapMode wrapModeT) => null;
                                                  public override ISample? GetSample(ISampleInfo sampleInfo) => null;
                                                  public override IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) => null;
                                              }
                                              """;
    }
}
