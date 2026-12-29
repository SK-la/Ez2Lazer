// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using NUnit.Framework;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Input.States;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Screens.Select;
using osu.Game.EzOsuGame.ScriptedSkin;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Graphics.Carousel;
using osu.Game.Input.Bindings;
using osu.Game.IO;
using osu.Game.Online.API;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Skinning;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.Select;
using osu.Game.Skinning;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public partial class EzSongSelectThemeHostTest
    {
        [Test]
        public void TestComputeExScoreAndDjLevelMatchesIidxFormula()
        {
            var score = createScore(
                beatmapId: Guid.NewGuid(),
                rank: ScoreRank.S,
                perfect: 450,
                great: 40,
                good: 10,
                meh: 0,
                miss: 0);

            int ex = EzSongSelectLocalScoreCache.ComputeExScore(score);
            int maxEx = EzSongSelectLocalScoreCache.ComputeMaxExScore(score);

            Assert.That(ex, Is.EqualTo(940));
            Assert.That(maxEx, Is.EqualTo(1000));
            Assert.That(EzSongSelectLocalScoreCache.ComputeDjLevel((double)ex / maxEx), Is.EqualTo("AAA"));
            Assert.That(EzSongSelectLocalScoreCache.ComputeMissCount(score), Is.EqualTo(0));
            Assert.That(EzSongSelectLocalScoreCache.ComputeClearLamp(score), Is.EqualTo(EzIidxClearLamp.FullCombo));
        }

        [Test]
        public void TestClearLampPrecedenceAcrossModsAndFail()
        {
            Guid beatmapId = Guid.NewGuid();

            var fail = createScore(beatmapId, ScoreRank.F, 100, 50, 20, 10, 20);
            var assist = createScore(beatmapId, ScoreRank.C, 200, 50, 20, 5, 5, "NF");
            var easy = createScore(beatmapId, ScoreRank.B, 250, 50, 10, 2, 3, "EZ");
            var clear = createScore(beatmapId, ScoreRank.A, 300, 50, 10, 1, 2);
            var hard = createScore(beatmapId, ScoreRank.A, 320, 40, 10, 1, 1, "SD");
            var exHard = createScore(beatmapId, ScoreRank.S, 350, 30, 5, 0, 1, "HR");

            Assert.That(EzSongSelectLocalScoreCache.ComputeClearLamp(fail), Is.EqualTo(EzIidxClearLamp.Failed));
            Assert.That(EzSongSelectLocalScoreCache.ComputeClearLamp(assist), Is.EqualTo(EzIidxClearLamp.AssistClear));
            Assert.That(EzSongSelectLocalScoreCache.ComputeClearLamp(easy), Is.EqualTo(EzIidxClearLamp.EasyClear));
            Assert.That(EzSongSelectLocalScoreCache.ComputeClearLamp(clear), Is.EqualTo(EzIidxClearLamp.Clear));
            Assert.That(EzSongSelectLocalScoreCache.ComputeClearLamp(hard), Is.EqualTo(EzIidxClearLamp.HardClear));
            Assert.That(EzSongSelectLocalScoreCache.ComputeClearLamp(exHard), Is.EqualTo(EzIidxClearLamp.ExHardClear));
        }

        [Test]
        public void TestBuildFromScoresAggregatesBestLampExScoreAndPlayerSummary()
        {
            Guid mapA = Guid.NewGuid();
            Guid mapB = Guid.NewGuid();

            var scores = new[]
            {
                // mapA: first attempt failed with higher EX, second attempt cleared with lower EX
                createScore(mapA, ScoreRank.F, 400, 50, 10, 5, 35),
                createScore(mapA, ScoreRank.A, 380, 50, 20, 2, 3),
                // mapB: full combo AAA
                createScore(mapB, ScoreRank.S, 460, 40, 0, 0, 0),
            };

            var (byMap, summary) = EzSongSelectLocalScoreCache.BuildFromScores(scores);

            Assert.That(byMap.Count, Is.EqualTo(2));
            Assert.That(byMap[mapA].BestLamp, Is.EqualTo(EzIidxClearLamp.Clear));
            Assert.That(byMap[mapA].BestExScore, Is.EqualTo(850));
            Assert.That(byMap[mapA].BestMissCount, Is.EqualTo(5));
            Assert.That(byMap[mapA].PlayCount, Is.EqualTo(2));

            Assert.That(byMap[mapB].BestLamp, Is.EqualTo(EzIidxClearLamp.FullCombo));
            Assert.That(byMap[mapB].BestDjLevel, Is.EqualTo("AAA"));
            Assert.That(byMap[mapB].BestMissCount, Is.EqualTo(0));

            Assert.That(summary.PlayedCharts, Is.EqualTo(2));
            Assert.That(summary.ClearedCharts, Is.EqualTo(2));
            Assert.That(summary.FullComboCharts, Is.EqualTo(1));
            Assert.That(summary.AaaCharts, Is.EqualTo(2));
            Assert.That(summary.TotalDjPoint, Is.GreaterThan(0));
        }

        [Test]
        public void TestThemeTakeoverDoesNotDisableFooterContentAcrossScreenTransitions()
        {
            var songSelect = new TestTakeoverSongSelect();
            IBindable<ScreenFooterContent> stackFooter = new Bindable<ScreenFooterContent>(ScreenFooterContent.None);

            // Simulate ScreenStackFooter binding to SongSelect.
            stackFooter.BindTo(songSelect.FooterContent);
            Assert.That(songSelect.FooterContent.Value.Mode, Is.EqualTo(ScreenFooterContent.FooterMode.Argon));
            Assert.That(songSelect.FooterContent.Disabled, Is.False);
            Assert.That(stackFooter.Disabled, Is.False);

            // Enter takeover: FooterContent must hide without setting Disabled = true.
            using (songSelect.BeginThemeTakeover())
            {
                Assert.That(songSelect.IsThemeTakeoverActive, Is.True);
                Assert.That(songSelect.FooterContent.Value, Is.EqualTo(ScreenFooterContent.None));
                Assert.That(songSelect.FooterContent.Disabled, Is.False);
                Assert.That(stackFooter.Disabled, Is.False);

                // Simulate pushing PlayerLoader (ScreenStackFooter unbinds SongSelect and binds PlayerLoader).
                var playerLoaderFooter = new Bindable<ScreenFooterContent>(ScreenFooterContent.Argon(allowBackButton: true));
                Assert.DoesNotThrow(() =>
                {
                    stackFooter.UnbindFrom(songSelect.FooterContent);
                    stackFooter.BindTo(playerLoaderFooter);
                });
                Assert.That(stackFooter.Value.Mode, Is.EqualTo(ScreenFooterContent.FooterMode.Argon));

                // Simulate returning to SongSelect, then exiting back to MainMenu.
                var mainMenuFooter = new Bindable<ScreenFooterContent>(ScreenFooterContent.Legacy(showBackButton: false));
                Assert.DoesNotThrow(() =>
                {
                    stackFooter.UnbindFrom(playerLoaderFooter);
                    stackFooter.BindTo(songSelect.FooterContent);
                    stackFooter.UnbindFrom(songSelect.FooterContent);
                    stackFooter.BindTo(mainMenuFooter);
                });
                Assert.That(stackFooter.Value.Mode, Is.EqualTo(ScreenFooterContent.FooterMode.Legacy));

                // Rebind to SongSelect before releasing takeover.
                stackFooter.UnbindFrom(mainMenuFooter);
                stackFooter.BindTo(songSelect.FooterContent);
            }

            // Releasing takeover must restore the original Argon footer.
            Assert.That(songSelect.IsThemeTakeoverActive, Is.False);
            Assert.That(songSelect.FooterContent.Value.Mode, Is.EqualTo(ScreenFooterContent.FooterMode.Argon));
            Assert.That(songSelect.FooterContent.Disabled, Is.False);
        }

        [Test]
        public void TestPlayerLoaderTransitionProviderOnlyActiveDuringTakeover()
        {
            var songSelect = new TestTakeoverSongSelect();
            var stubTransition = new StubPlayerLoaderTransition();
            var beatmap = new BeatmapInfo { ID = Guid.NewGuid() };

            songSelect.SetPlayerLoaderTransitionProvider(_ => stubTransition);
            Assert.That(songSelect.InvokeCreateTransition(beatmap), Is.Null, "Transition provider must not fire when theme takeover is inactive.");

            using (songSelect.BeginThemeTakeover())
            {
                Assert.That(songSelect.InvokeCreateTransition(beatmap), Is.SameAs(stubTransition));
            }

            Assert.That(songSelect.InvokeCreateTransition(beatmap), Is.Null);
        }

        [Test]
        public void TestThemeTakeoverSuppressesGlobalSelectAndSupportsSpDpKeyModes()
        {
            var songSelect = new TestTakeoverSongSelect();

            using (songSelect.BeginThemeTakeover())
            {
                Assert.That(songSelect.BackgroundParallaxAmount, Is.EqualTo(0f),
                    "Theme takeover must zero background parallax so hidden parallax container does not invalidate transforms.");
                var selectEvent = new KeyBindingPressEvent<GlobalAction>(new InputState(), GlobalAction.Select);
                Assert.That(songSelect.OnPressed(selectEvent), Is.False,
                    "SongSelect must not launch gameplay on GlobalAction.Select while theme takeover is active.");
                Assert.That(songSelect.StartCount, Is.EqualTo(0));
            }

            Assert.That(songSelect.BackgroundParallaxAmount, Is.EqualTo(1f),
                "Releasing theme takeover must restore default background parallax.");

            var maniaModes = EzKeyModeSelector.GetModesForRuleset(3);
            Assert.That(maniaModes, Does.Contain(8));
            Assert.That(maniaModes, Does.Contain(16));

            var byRuleset = new Dictionary<int, HashSet<string>> { [3] = new HashSet<string> { "8" } };
            string serializedSp = EzSelectCsModePersistence.Serialize(byRuleset);
            var parsedSp = EzSelectCsModePersistence.Parse(serializedSp);
            Assert.That(EzKeyModeSelector.GetSelectedModeValues(3, EzSelectCsModePersistence.GetSelection(parsedSp, 3)), Is.EqualTo(new[] { 8 }));

            byRuleset[3] = new HashSet<string> { "16" };
            string serializedDp = EzSelectCsModePersistence.Serialize(byRuleset);
            var parsedDp = EzSelectCsModePersistence.Parse(serializedDp);
            Assert.That(EzKeyModeSelector.GetSelectedModeValues(3, EzSelectCsModePersistence.GetSelection(parsedDp, 3)), Is.EqualTo(new[] { 16 }));
        }

        private sealed partial class TestTakeoverSongSelect : SongSelect
        {
            public int StartCount { get; private set; }

            protected override void OnStart()
            {
                StartCount++;
            }

            public ISongSelectPlayerLoaderTransition? InvokeCreateTransition(BeatmapInfo beatmap) =>
                CreatePlayerLoaderTransition(beatmap);
        }

        [Test]
        public void TestThemeArrivalSnapshotTracksForegroundEntries()
        {
            var songSelect = new TestTakeoverSongSelect();
            var arrivals = new List<EzSongSelectArrival>();
            songSelect.Arrived += arrivals.Add;

            Assert.That(songSelect.LastArrival.Sequence, Is.Zero);
            Assert.That(songSelect.IsScreenActive, Is.False);
            using (songSelect.BeginThemeTakeover())
                Assert.That(arrivals, Is.Empty);

            MethodInfo recordArrival = typeof(SongSelect).GetMethod("recordThemeArrival", BindingFlags.Instance | BindingFlags.NonPublic)!;
            IScreen[] sources = { new MainMenu(), new SoloResultsScreenV2(new ScoreInfo()), new PlayerLoader(() => null!) };

            foreach (var source in sources)
                recordArrival.Invoke(songSelect, new object[] { source });

            Assert.That(arrivals.Select(a => a.Sequence), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(arrivals.Select(a => a.Reason), Is.EqualTo(new[]
            {
                EzSongSelectArrivalReason.MainMenu,
                EzSongSelectArrivalReason.Results,
                EzSongSelectArrivalReason.Other,
            }));
            Assert.That(arrivals.All(a => !a.DlbgClosedByCaller), Is.True);
            Assert.That(songSelect.LastArrival, Is.EqualTo(arrivals[^1]));

            // MarkNextArrivalDlbgClosedByCaller must set DlbgClosedByCaller only for the very next arrival and auto-reset afterwards.
            songSelect.MarkNextArrivalDlbgClosedByCaller();
            recordArrival.Invoke(songSelect, new object[] { sources[0] });
            Assert.That(songSelect.LastArrival.Sequence, Is.EqualTo(4));
            Assert.That(songSelect.LastArrival.Reason, Is.EqualTo(EzSongSelectArrivalReason.MainMenu));
            Assert.That(songSelect.LastArrival.DlbgClosedByCaller, Is.True);

            recordArrival.Invoke(songSelect, new object[] { sources[0] });
            Assert.That(songSelect.LastArrival.Sequence, Is.EqualTo(5));
            Assert.That(songSelect.LastArrival.DlbgClosedByCaller, Is.False);

            foreach (var source in sources)
                ((Drawable)source).Dispose();
        }

        private sealed class StubPlayerLoaderTransition : ISongSelectPlayerLoaderTransition
        {
            public Drawable Overlay { get; } = new osu.Framework.Graphics.Containers.Container();
            public bool IsReadyToEnterGameplay => true;
            public void OnPlayerReady() { }
            public void OnCancelled() { }
        }

        [Test]
        public async Task TestBeatmaniaIidxSongSelectScriptsCompileAndInstantiateCleanly()
        {
            const string skin_dir = @"D:\Program Files\Games\EzLazer\EzResources\ScriptedSkin\Beatmania IIDX";
            string mainScript = Path.Combine(skin_dir, "BeatmaniaIidxSkin.csx");
            string mainMenuScript = Path.Combine(skin_dir, "MainMenuBeatmaniaIidx.csx");
            string songSelectScript = Path.Combine(skin_dir, "SongSelectBeatmaniaIidx.csx");
            string maniaTransformerScript = Path.Combine(skin_dir, "ManiaBeatmaniaIidxSkinTransformer.csx");
            string nativeMenuTimeline = Path.Combine(skin_dir, "mainmenu", "native_menu.bin");

            if (!File.Exists(mainScript) || !File.Exists(mainMenuScript) || !File.Exists(songSelectScript)
                || !File.Exists(maniaTransformerScript) || !File.Exists(nativeMenuTimeline))
                Assert.Ignore("Local Beatmania IIDX scripted skin directory is not present on this machine.");

            string mainSource = File.ReadAllText(mainScript);
            Assert.That(mainSource, Does.Not.Contain("using osu.Game.EzOsuGame.Screens.Select;"),
                "BeatmaniaIidxSkin.csx must not statically reference Edge-only SongSelect types so SK-la Ez2Lazer loads cleanly.");
            Assert.That(mainSource, Does.Not.Contain("using osu.Game.EzOsuGame.Audio;"),
                "BeatmaniaIidxSkin.csx must not statically reference Edge-only EzSkinBgmController types so SK-la Ez2Lazer loads cleanly.");

            assertScriptCompilesWithZeroErrors(mainScript);
            assertScriptCompilesWithZeroErrors(mainMenuScript);
            assertScriptCompilesWithZeroErrors(songSelectScript);
            assertScriptCompilesWithZeroErrors(maniaTransformerScript);

            var runner = new SandboxedScriptRunner();
            var stubSkin = new StubScriptedSkin();
            Drawable instance = await runner.LoadScriptAsync<Drawable>(songSelectScript, stubSkin).ConfigureAwait(false);
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.GetType().Name, Is.EqualTo("SongSelectBeatmaniaIidx"));

            Drawable menuInstance = await runner.LoadScriptAsync<Drawable>(mainMenuScript, stubSkin).ConfigureAwait(false);
            Assert.That(menuInstance, Is.Not.Null);
            Assert.That(menuInstance.GetType().Name, Is.EqualTo("MainMenuBeatmaniaIidx"));
            Assert.That(menuInstance, Is.AssignableTo<IMainMenuThemeDrawable>());
            Assert.That(menuInstance, Is.AssignableTo<ISerialisableDrawable>());

            MethodInfo parseMenu = menuInstance.GetType().GetMethod("parseNativeMenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
            parseMenu.Invoke(menuInstance, new object[] { File.ReadAllBytes(nativeMenuTimeline) });
            var clips = (IDictionary)menuInstance.GetType().GetField("clips", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(menuInstance)!;
            Assert.That(clips.Count, Is.EqualTo(22));
            Assert.That(clips.Contains("common_ifs/info_mode_1p"), Is.True);
            Assert.That(clips.Contains("mode_ifs/mode_sel_stepup"), Is.True);
            Assert.That(clips.Contains("mode_ifs/mode_sel_dani"), Is.True);
            Assert.That(clips.Contains("mode_ifs/mode_sel_pfree"), Is.True);
            Assert.That(clips.Contains("mode_ifs/mode_sel_battle"), Is.True);
            Assert.That(clips.Contains("paseli_ifs/title"), Is.True);
            Assert.That(clips.Contains("paseli_ifs/paseli_window_p01"), Is.True);

            string[] allRingHostModes = new[] { "mode_ifs/mode_sel", "mode_ifs/mode_sel_stepup", "mode_ifs/mode_sel_dani", "mode_ifs/mode_sel_pfree", "mode_ifs/mode_sel_battle" }
                                        .SelectMany(clipName =>
                                        {
                                            object clip = clips[clipName]!;
                                            var definitions = (Array)clip.GetType().GetField("HostDefinitions")!.GetValue(clip)!;
                                            return definitions.Cast<object>()
                                                              .Select(definition => (string)definition.GetType().GetProperty("Name")!.GetValue(definition)!);
                                        })
                                        .Distinct()
                                        .ToArray();
            Assert.That(allRingHostModes, Is.EquivalentTo(new[] { "standard/on", "stepup/on", "dani/on", "pfree/on", "battle/on" }));

            object modeSelect = clips["mode_ifs/mode_sel"]!;
            var modeLabels = (Dictionary<string, int>)modeSelect.GetType().GetField("Labels")!.GetValue(modeSelect)!;
            int modeLeft = modeLabels["mode_left"];
            int modeRight = modeLabels["mode_right"];
            Assert.That(modeLeft, Is.EqualTo(280));
            Assert.That(modeRight, Is.EqualTo(556));

            var rootJumps = (Array)modeSelect.GetType().GetField("RootJumps")!.GetValue(modeSelect)!;
            Assert.That(rootJumps.Length, Is.EqualTo(3));
            foreach (object jump in rootJumps)
            {
                int sourceFrame = (int)jump.GetType().GetProperty("SourceFrame")!.GetValue(jump)!;
                int targetFrame = (int)jump.GetType().GetProperty("TargetFrame")!.GetValue(jump)!;
                string label = (string)jump.GetType().GetProperty("Label")!.GetValue(jump)!;
                Assert.That(sourceFrame - targetFrame + 1, Is.EqualTo(240), $"Steady loop segment '{label}' must span 240 frames.");
            }

            var hostDefinitions = (Array)modeSelect.GetType().GetField("HostDefinitions")!.GetValue(modeSelect)!;
            Assert.That(hostDefinitions.Length, Is.GreaterThanOrEqualTo(3));
            string[] hostModes = hostDefinitions.Cast<object>()
                                                .Select(definition => (string)definition.GetType().GetProperty("Name")!.GetValue(definition)!)
                                                .Distinct()
                                                .ToArray();
            Assert.That(hostModes, Is.EquivalentTo(new[] { "standard/on", "stepup/on", "battle/on" }));

            var hostFrames = (Array)modeSelect.GetType().GetField("HostFrames")!.GetValue(modeSelect)!;
            var modeFrames = (Array)modeSelect.GetType().GetField("Frames")!.GetValue(modeSelect)!;
            Assert.That(hostFrames.Length, Is.EqualTo(832));
            Assert.That(hostFrames.GetValue(modeLeft), Has.Length.EqualTo(2));

            string[] getHostModesAt(int frameIndex) =>
                ((Array)hostFrames.GetValue(frameIndex)!).Cast<object>()
                                                        .Select(host =>
                                                        {
                                                            int hostIndex = (int)host.GetType().GetProperty("HostIndex")!.GetValue(host)!;
                                                            object definition = hostDefinitions.GetValue(hostIndex)!;
                                                            return (string)definition.GetType().GetProperty("Name")!.GetValue(definition)!;
                                                        })
                                                        .ToArray();

            Assert.That(getHostModesAt(0), Is.EqualTo(new[] { "standard/on" }));
            Assert.That(getHostModesAt(modeLeft), Is.EquivalentTo(new[] { "standard/on", "stepup/on" }));
            Assert.That(getHostModesAt(modeLeft + 1), Is.EqualTo(new[] { "stepup/on" }));
            Assert.That(getHostModesAt(modeRight), Is.EqualTo(new[] { "standard/on" }));
            Assert.That(getHostModesAt(modeRight + 1), Is.EqualTo(new[] { "battle/on" }));

            foreach (int frameIndex in new[] { 0, modeLeft, modeLeft + 1, modeRight, modeRight + 1 })
            {
                var frameHosts = (Array)hostFrames.GetValue(frameIndex)!;
                int[] frameCommands = (int[])modeFrames.GetValue(frameIndex)!;
                foreach (object host in frameHosts)
                {
                    int commandIndex = (int)host.GetType().GetProperty("CommandIndex")!.GetValue(host)!;
                    int drawIndex = (int)host.GetType().GetProperty("DrawIndex")!.GetValue(host)!;
                    Assert.That(frameCommands[drawIndex], Is.EqualTo(commandIndex), $"Native host draw slot at frame {frameIndex}");
                }
            }

            string animBinPath = Path.Combine(skin_dir, "select", "select_anim.bin");
            Assert.That(File.Exists(animBinPath), Is.True, "select/select_anim.bin must be present for zero-black-box AFP playback.");
            byte[] animBytes = File.ReadAllBytes(animBinPath);
            string animAscii = System.Text.Encoding.ASCII.GetString(animBytes);
            Assert.That(animAscii, Does.Contain("x_ef_music_change"));
            Assert.That(animAscii, Does.Contain("music_decide_flash"));
            Assert.That(animAscii, Does.Contain("x_txt_e"));
            Assert.That(animAscii, Does.Contain("diff_h_on"));
            Assert.That(animAscii, Does.Contain("diff_h_off"));
            Assert.That(animAscii, Does.Contain("x_sort_window_clause"));
            Assert.That(animAscii, Does.Contain("category_sel_frame_decide"));
            Assert.That(Directory.Exists(Path.Combine(skin_dir, "select", "anim", "x_music_sel")), Is.False,
                "Opaque-black baked x_music_sel sequence must stay removed.");
            Assert.That(File.Exists(Path.Combine(skin_dir, "select", "sound", "music_decide.wav")), Is.True,
                "Core IIDX 33 decide SFX must be present in select/sound/.");
            Assert.That(File.Exists(Path.Combine(skin_dir, "select", "sound", "bgm_opening.mp3")), Is.True,
                "IIDX 33 opening theme BGM (syssd_bgm_opening) must be present in select/sound/.");
            Assert.That(File.Exists(Path.Combine(skin_dir, "select", "sound", "bgm_select.mp3")), Is.True,
                "IIDX 33 select BGM must be present in select/sound/.");
            Assert.That(File.Exists(Path.Combine(skin_dir, "select", "sound", "bgm_result.mp3")), Is.True,
                "IIDX 33 result BGM must be present in select/sound/.");
            Assert.That(File.Exists(Path.Combine(skin_dir, "select", "sound", "previews", "preview_manifest.csv")), Is.True,
                "IIDX 33 10s song preview manifest must be present in select/sound/previews/.");
        }

        private sealed class StubScriptedSkin : IScriptedSkin
        {
            public Dictionary<string, Texture> Textures { get; } = new Dictionary<string, Texture>();

            public void Initialize(ISkinSource baseSkin, IStorageResourceProvider resources) { }
            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => null;
            public Texture? GetTexture(string componentName, WrapMode wrapModeS = default, WrapMode wrapModeT = default) => Textures.GetValueOrDefault(componentName);
            public ISample? GetSample(ISampleInfo sampleInfo) => null;
            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) where TLookup : notnull where TValue : notnull => null;
            public string Name => "Stub";
            public string Author => "Test";
            public Version Version => new Version(1, 0, 0);
            public void Dispose() { }
        }

        [Test]
        public async Task TestBeatmaniaIidxSongListLevelsThrough15UseNativeDigits()
        {
            const string skin_directory = @"D:\Program Files\Games\EzLazer\EzResources\ScriptedSkin\Beatmania IIDX";
            string scriptPath = Path.Combine(skin_directory, "SongSelectBeatmaniaIidx.csx");

            if (!File.Exists(scriptPath))
                Assert.Ignore("Local Beatmania IIDX scripted skin directory is not present on this machine.");

            var renderer = new DummyRenderer();
            using var texture = renderer.CreateTexture(48, 30);
            var skin = new StubScriptedSkin();
            var difficulties = new[]
            {
                (Prefix: "g", Name: "BEGINNER"),
                (Prefix: "b", Name: "NORMAL"),
                (Prefix: "y", Name: "HYPER"),
                (Prefix: "a", Name: "ANOTHER"),
                (Prefix: "m", Name: "LEGGENDARIA"),
            };

            foreach (var difficulty in difficulties)
            {
                for (int level = 1; level <= 12; level++)
                {
                    string relativePath = $"select/mselect/list_{difficulty.Prefix}{level}.png";
                    Assert.That(File.Exists(Path.Combine(skin_directory, relativePath)), Is.True, relativePath);
                    skin.Textures[relativePath] = texture;
                }
            }

            using Drawable theme = await new SandboxedScriptRunner().LoadScriptAsync<Drawable>(scriptPath, skin).ConfigureAwait(false);

            foreach (string rowName in new[] { "Iidx33SongRow", "Iidx33FocusedRowOverlay" })
            {
                Type rowType = theme.GetType().GetNestedType(rowName, BindingFlags.NonPublic)!;
                using var row = (Drawable)Activator.CreateInstance(rowType, theme)!;
                var number = (Drawable)rowType.GetField("levelSprite", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(row)!;
                var fallback = (SpriteText)rowType.GetField("levelFallbackText", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(row)!;
                MethodInfo bind = rowType.GetMethod("BindItem")!;

                foreach (var difficulty in difficulties)
                {
                    foreach (int level in Enumerable.Range(1, 15).Concat(new[] { 99, 13, 12 }))
                    {
                        var beatmap = new BeatmapInfo { DifficultyName = $"{difficulty.Name} [{level}]" };
                        var item = new CarouselItem(new GroupedBeatmap(null, beatmap));
                        object?[] arguments = rowName == "Iidx33SongRow" ? new object?[] { item, 0, false } : new object?[] { item, beatmap };
                        bind.Invoke(row, arguments);

                        string context = $"{rowName} {difficulty.Prefix}{level}";
                        Assert.That(fallback.Alpha, Is.EqualTo(level <= 15 ? 0f : 1f), context);

                        if (level > 15)
                            continue;

                        Assert.That(number.Alpha, Is.EqualTo(1f), context);
                        if (level >= 13)
                        {
                            var digits = number.ChildrenOfType<Sprite>().Where(s => s.Alpha > 0 && s.Texture != null).ToArray();
                            Assert.That(digits, Has.Length.EqualTo(2), context);
                            Assert.That(digits.All(d => d.Width > 0 && d.X >= 0 && d.X + d.Width <= number.Width), Is.True, context);
                            Assert.That(digits.All(d => d.Height == 30 && d.Texture!.Height == 30), Is.True, context);
                        }

                        if (rowName == "Iidx33SongRow")
                        {
                            MethodInfo hide = rowType.GetMethod("SetHideTextForCursorOverlay")!;
                            hide.Invoke(row, new object[] { true });
                            Assert.That(number.Alpha, Is.Zero, context);
                            hide.Invoke(row, new object[] { false });
                            Assert.That(number.Alpha, Is.EqualTo(1f), context);
                        }
                    }
                }
            }
        }

        [Test]
        public async Task TestBeatmaniaIidxSp1PAnd2PGameplayAndResultsContracts()
        {
            const string skin_directory = @"D:\Program Files\Games\EzLazer\EzResources\ScriptedSkin\Beatmania IIDX";
            string mainScript = Path.Combine(skin_directory, "BeatmaniaIidxSkin.csx");
            string maniaTransformerScript = Path.Combine(skin_directory, "ManiaBeatmaniaIidxSkinTransformer.csx");
            string configPath = Path.Combine(skin_directory, "script-config.ini");

            if (!File.Exists(mainScript) || !File.Exists(maniaTransformerScript))
                Assert.Ignore("Local Beatmania IIDX scripted skin directory is not present on this machine.");

            bool configExisted = File.Exists(configPath);
            byte[]? originalConfigBytes = configExisted ? File.ReadAllBytes(configPath) : null;

            IScriptedSkin? skin = null;
            Drawable? resultsDrawable = null;

            try
            {
                var runner = new SandboxedScriptRunner();
                skin = await runner.LoadScriptAsync(mainScript).ConfigureAwait(false);
                Type skinType = skin.GetType();

                skinType.GetField("skinDirectory", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(skin, skin_directory);

                MethodInfo syncConfig = skinType.GetMethod("syncResultConfigBindables", BindingFlags.Instance | BindingFlags.NonPublic)!;
                PropertyInfo spPlayerSideProp = skinType.GetProperty("SpPlayerSide")!;
                PropertyInfo spLaneWidthProp = skinType.GetProperty("SpLaneWidth")!;
                PropertyInfo spLaneCenteringProp = skinType.GetProperty("SpLaneCentering")!;
                PropertyInfo resultPlayerSideProp = skinType.GetProperty("ResultPlayerSide")!;
                PropertyInfo spScoreGraphProp = skinType.GetProperty("SpScoreGraph")!;

                void setSpConfig(string side, string width, bool centering, string graph = "OFF", string resultSide = "Follow")
                {
                    spPlayerSideProp.SetValue(skin, side);
                    spLaneWidthProp.SetValue(skin, width);
                    spLaneCenteringProp.SetValue(skin, centering);
                    spScoreGraphProp.SetValue(skin, graph);
                    resultPlayerSideProp.SetValue(skin, resultSide);
                    syncConfig.Invoke(skin, null);
                }

                var beatmap8k = new ManiaBeatmap(new StageDefinition(8));
                var skinAdapter = new ScriptedSkinAsISkinAdapter(skin);

                async Task<ISkin> createTransformerAsync() =>
                    await runner.LoadScriptAsync<ISkin>(maniaTransformerScript, skinAdapter, beatmap8k).ConfigureAwait(false);

                // (a) SP 1P Arcade uncentered
                setSpConfig(side: "1P", width: "Arcade", centering: false, graph: "OFF");
                float? offset1pArcade = skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/8")?.Value;
                Assert.That(offset1pArcade, Is.EqualTo((75f + 216f - 960f) * 0.64f).Within(0.01f));
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/16"), Is.Null);

                byte[]? spAnimBin = skin.GetConfig<string, byte[]>("iidx/stage/sp_anim_bin")?.Value;
                Assert.That(spAnimBin, Is.Not.Null.And.Length.GreaterThanOrEqualTo(4));
                Assert.That(System.Text.Encoding.ASCII.GetString(spAnimBin!, 0, 4), Is.EqualTo("IIDX"));

                const float scale = 1.6f;
                ISkin transformer1p = await createTransformerAsync().ConfigureAwait(false);
                float col0_1p = transformer1p.GetConfig<ManiaSkinConfigurationLookup, float>(
                    new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.ColumnWidth, 0))!.Value;
                float col7_1p = transformer1p.GetConfig<ManiaSkinConfigurationLookup, float>(
                    new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.ColumnWidth, 7))!.Value;
                Assert.That(col0_1p, Is.EqualTo(36f * scale).Within(0.01f));
                Assert.That(col7_1p, Is.EqualTo(20.8f * scale).Within(0.01f));

                // (b) SP 2P Arcade uncentered
                setSpConfig(side: "2P", width: "Arcade", centering: false, graph: "OFF");
                float? offset2pArcade = skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/8")?.Value;
                Assert.That(offset2pArcade, Is.EqualTo((1413f + 216f - 960f) * 0.64f).Within(0.01f));

                ISkin transformer2p = await createTransformerAsync().ConfigureAwait(false);
                float col0_2p = transformer2p.GetConfig<ManiaSkinConfigurationLookup, float>(
                    new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.ColumnWidth, 0))!.Value;
                float col7_2p = transformer2p.GetConfig<ManiaSkinConfigurationLookup, float>(
                    new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.ColumnWidth, 7))!.Value;
                Assert.That(col0_2p, Is.EqualTo(20.8f * scale).Within(0.01f));
                Assert.That(col7_2p, Is.EqualTo(36f * scale).Within(0.01f));

                string? spVariant2p = skin.GetConfig<string, string>("iidx/stage/sp_variant")?.Value;
                Assert.That(spVariant2p, Is.Not.Null.And.Contain("sp2p"));

                // (c) Centered & Wide offsets
                setSpConfig(side: "1P", width: "Arcade", centering: true);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/8")?.Value, Is.EqualTo(-181.12f).Within(0.01f));

                setSpConfig(side: "2P", width: "Arcade", centering: true);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/8")?.Value, Is.EqualTo(181.12f).Within(0.01f));

                setSpConfig(side: "1P", width: "Wide", centering: false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/8")?.Value, Is.EqualTo(-382.08f).Within(0.01f));

                setSpConfig(side: "2P", width: "Wide", centering: false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/8")?.Value, Is.EqualTo(382.72f).Within(0.01f));

                // (d) Results side linkage: ResultPlayerSide = "Follow" + SpPlayerSide = "2P"
                setSpConfig(side: "2P", width: "Arcade", centering: false, resultSide: "Follow");
                Assert.DoesNotThrow(() =>
                {
                    resultsDrawable = skin.GetDrawableComponent(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.Results, null));
                });
                Assert.That(resultsDrawable, Is.Not.Null);
            }
            finally
            {
                resultsDrawable?.Dispose();
                skin?.Dispose();

                // (e) Strictly restore original script-config.ini bytes
                if (configExisted && originalConfigBytes != null)
                    File.WriteAllBytes(configPath, originalConfigBytes);
                else if (!configExisted && File.Exists(configPath))
                    File.Delete(configPath);
            }
        }

        [Test]
        public async Task TestBeatmaniaIidxAllElevenKeyModesPhysicalSlotsAndBypass()
        {
            const string skin_directory = @"D:\Program Files\Games\EzLazer\EzResources\ScriptedSkin\Beatmania IIDX";
            string mainScript = Path.Combine(skin_directory, "BeatmaniaIidxSkin.csx");
            string maniaTransformerScript = Path.Combine(skin_directory, "ManiaBeatmaniaIidxSkinTransformer.csx");
            string configPath = Path.Combine(skin_directory, "script-config.ini");

            if (!File.Exists(mainScript) || !File.Exists(maniaTransformerScript))
                Assert.Ignore("Local Beatmania IIDX scripted skin directory is not present on this machine.");

            bool configExisted = File.Exists(configPath);
            byte[]? originalConfigBytes = configExisted ? File.ReadAllBytes(configPath) : null;

            IScriptedSkin? skin = null;

            try
            {
                var runner = new SandboxedScriptRunner();
                skin = await runner.LoadScriptAsync(mainScript).ConfigureAwait(false);
                Type skinType = skin.GetType();

                skinType.GetField("skinDirectory", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(skin, skin_directory);

                var renderer = new DummyRenderer();
                using var localTextures = new TextureStore(
                    renderer,
                    new TextureLoaderStore(new osu.Framework.IO.Stores.StorageBackedResourceStore(new osu.Framework.Platform.NativeStorage(skin_directory))));
                skinType.GetField("localTextures", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(skin, localTextures);

                MethodInfo syncConfig = skinType.GetMethod("syncResultConfigBindables", BindingFlags.Instance | BindingFlags.NonPublic)!;
                PropertyInfo spPlayerSideProp = skinType.GetProperty("SpPlayerSide")!;
                PropertyInfo spLaneWidthProp = skinType.GetProperty("SpLaneWidth")!;
                PropertyInfo spLaneCenteringProp = skinType.GetProperty("SpLaneCentering")!;

                void setSpConfig(string side, string width = "Arcade", bool centering = false)
                {
                    spPlayerSideProp.SetValue(skin, side);
                    spLaneWidthProp.SetValue(skin, width);
                    spLaneCenteringProp.SetValue(skin, centering);
                    syncConfig.Invoke(skin, null);
                }

                var skinAdapter = new ScriptedSkinAsISkinAdapter(skin);

                async Task<ISkin> createTransformerAsync(int keyCount) =>
                    await runner.LoadScriptAsync<ISkin>(maniaTransformerScript, skinAdapter, new ManiaBeatmap(new StageDefinition(keyCount))).ConfigureAwait(false);

                float getColWidth(ISkin t, int col) =>
                    t.GetConfig<ManiaSkinConfigurationLookup, float>(
                        new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.ColumnWidth, col))!.Value;

                float getColLeft(ISkin t, int col) =>
                    t.GetConfig<ManiaSkinConfigurationLookup, float>(
                        new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.LeftColumnSpacing, col))!.Value;

                float getColRight(ISkin t, int col) =>
                    t.GetConfig<ManiaSkinConfigurationLookup, float>(
                        new ManiaSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.RightColumnSpacing, col))!.Value;

                void assertColWidths(ISkin t, float[] expected1920, string context)
                {
                    for (int i = 0; i < expected1920.Length; i++)
                        Assert.That(getColWidth(t, i), Is.EqualTo(expected1920[i] * 0.64f).Within(0.01f), $"{context} col {i} width");
                }

                // 4K 1P
                setSpConfig("1P", "Arcade", false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/4")?.Value,
                    Is.EqualTo(((75f + (92f + 432f) * 0.5f) - 960f) * 0.64f).Within(0.01f), "4K 1P offset");
                ISkin t4k1p = await createTransformerAsync(4).ConfigureAwait(false);
                assertColWidths(t4k1p, new[] { 52f, 52f, 52f, 52f }, "4K 1P");
                for (int i = 0; i < 3; i++)
                    Assert.That(getColRight(t4k1p, i) + getColLeft(t4k1p, i + 1), Is.EqualTo(44f * 0.64f).Within(0.01f), $"4K 1P gap {i}-{i + 1}");

                // 4K 2P
                setSpConfig("2P", "Arcade", false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/4")?.Value,
                    Is.EqualTo(((1413f + (0f + 340f) * 0.5f) - 960f) * 0.64f).Within(0.01f), "4K 2P offset");
                ISkin t4k2p = await createTransformerAsync(4).ConfigureAwait(false);
                assertColWidths(t4k2p, new[] { 52f, 52f, 52f, 52f }, "4K 2P");
                for (int i = 0; i < 3; i++)
                    Assert.That(getColRight(t4k2p, i) + getColLeft(t4k2p, i + 1), Is.EqualTo(44f * 0.64f).Within(0.01f), $"4K 2P gap {i}-{i + 1}");

                // 5K 1P / 2P
                setSpConfig("1P", "Arcade", false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/5")?.Value,
                    Is.EqualTo(-429.44f).Within(0.01f), "5K 1P offset");
                assertColWidths(await createTransformerAsync(5).ConfigureAwait(false), new[] { 52f, 40f, 52f, 40f, 52f }, "5K 1P");

                setSpConfig("2P", "Arcade", false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/5")?.Value,
                    Is.EqualTo(429.44f).Within(0.01f), "5K 2P offset");
                assertColWidths(await createTransformerAsync(5).ConfigureAwait(false), new[] { 52f, 40f, 52f, 40f, 52f }, "5K 2P");

                // 6K 1P / 2P
                setSpConfig("1P", "Arcade", false);
                assertColWidths(await createTransformerAsync(6).ConfigureAwait(false), new[] { 90f, 52f, 40f, 52f, 40f, 52f }, "6K 1P");

                setSpConfig("2P", "Arcade", false);
                assertColWidths(await createTransformerAsync(6).ConfigureAwait(false), new[] { 52f, 40f, 52f, 40f, 52f, 90f }, "6K 2P");

                // 7K 1P / 2P
                setSpConfig("1P", "Arcade", false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/7")?.Value,
                    Is.EqualTo(-398.72f).Within(0.01f), "7K 1P offset");
                assertColWidths(await createTransformerAsync(7).ConfigureAwait(false), new[] { 52f, 40f, 52f, 40f, 52f, 40f, 52f }, "7K 1P");

                setSpConfig("2P", "Arcade", false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/7")?.Value,
                    Is.EqualTo(398.72f).Within(0.01f), "7K 2P offset");
                assertColWidths(await createTransformerAsync(7).ConfigureAwait(false), new[] { 52f, 40f, 52f, 40f, 52f, 40f, 52f }, "7K 2P");

                // 5K cover textures
                Assert.That(skin.GetTexture("iidx/cover/5key_ac"), Is.Not.Null, "iidx/cover/5key_ac must load");
                Assert.That(skin.GetTexture("iidx/cover/5key_wide"), Is.Not.Null, "iidx/cover/5key_wide must load");

                // 10K DP
                setSpConfig("1P", "Arcade", false);
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/10"), Is.Null, "10K DP offset must be null");
                ISkin t10k = await createTransformerAsync(10).ConfigureAwait(false);
                assertColWidths(t10k, new[] { 52f, 40f, 52f, 40f, 52f, 52f, 40f, 52f, 40f, 52f }, "10K DP");
                Assert.That(getColRight(t10k, 4) + getColLeft(t10k, 5), Is.EqualTo(330f * 0.64f).Within(0.01f), "10K DP center gap");

                // 12K DP
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/12"), Is.Null, "12K DP offset must be null");
                ISkin t12k = await createTransformerAsync(12).ConfigureAwait(false);
                assertColWidths(t12k, new[] { 90f, 52f, 40f, 52f, 40f, 52f, 52f, 40f, 52f, 40f, 52f, 90f }, "12K DP");
                Assert.That(getColRight(t12k, 5) + getColLeft(t12k, 6), Is.EqualTo(330f * 0.64f).Within(0.01f), "12K DP center gap");

                // 14K DP
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/14"), Is.Null, "14K DP offset must be null");
                ISkin t14k = await createTransformerAsync(14).ConfigureAwait(false);
                assertColWidths(t14k, new[] { 52f, 40f, 52f, 40f, 52f, 40f, 52f, 52f, 40f, 52f, 40f, 52f, 40f, 52f }, "14K DP");
                Assert.That(getColRight(t14k, 6) + getColLeft(t14k, 7), Is.EqualTo(138f * 0.64f).Within(0.01f), "14K DP center gap");

                // 16K DP
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/16"), Is.Null, "16K DP offset must be null");
                ISkin t16k = await createTransformerAsync(16).ConfigureAwait(false);
                assertColWidths(t16k, new[] { 90f, 52f, 40f, 52f, 40f, 52f, 40f, 52f, 52f, 40f, 52f, 40f, 52f, 40f, 52f, 90f }, "16K DP");
                Assert.That(getColRight(t16k, 7) + getColLeft(t16k, 8), Is.EqualTo(138f * 0.64f).Within(0.01f), "16K DP center gap");

                // 9K & 18K bypass
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/9"), Is.Null, "9K offset must be null");
                Assert.That(skin.GetConfig<string, float>("ez/gameplay/stage_offset_x_px/18"), Is.Null, "18K offset must be null");
                ISkin t9k = await createTransformerAsync(9).ConfigureAwait(false);
                ISkin t18k = await createTransformerAsync(18).ConfigureAwait(false);
                Assert.That(t9k.GetDrawableComponent(new ManiaSkinComponentLookup(ManiaSkinComponents.StageBackground)), Is.Null, "9K must bypass StageBackground");
                Assert.That(t18k.GetDrawableComponent(new ManiaSkinComponentLookup(ManiaSkinComponents.StageBackground)), Is.Null, "18K must bypass StageBackground");
            }
            finally
            {
                skin?.Dispose();

                if (configExisted && originalConfigBytes != null)
                    File.WriteAllBytes(configPath, originalConfigBytes);
                else if (!configExisted && File.Exists(configPath))
                    File.Delete(configPath);
            }
        }

        private sealed class ScriptedSkinAsISkinAdapter : ISkin
        {
            private readonly IScriptedSkin scriptedSkin;

            public ScriptedSkinAsISkinAdapter(IScriptedSkin scriptedSkin)
            {
                this.scriptedSkin = scriptedSkin;
            }

            public Drawable? GetDrawableComponent(ISkinComponentLookup lookup) => scriptedSkin.GetDrawableComponent(lookup);
            public Texture? GetTexture(string componentName, WrapMode wrapModeS = default, WrapMode wrapModeT = default) => scriptedSkin.GetTexture(componentName, wrapModeS, wrapModeT);
            public ISample? GetSample(ISampleInfo sampleInfo) => scriptedSkin.GetSample(sampleInfo);
            public IBindable<TValue>? GetConfig<TLookup, TValue>(TLookup lookup) where TLookup : notnull where TValue : notnull => scriptedSkin.GetConfig<TLookup, TValue>(lookup);
        }

        private static void assertScriptCompilesWithZeroErrors(string path)
        {
            string source = File.ReadAllText(path);
            var script = ScriptedSkinCompilation.CreateScript(source);
            var compilation = ScriptedSkinCompilation.ApplyCompilationDefaults(script.GetCompilation());
            var errors = compilation.GetDiagnostics()
                                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                                    .Select(d => $"{Path.GetFileName(path)}({d.Location.GetLineSpan().StartLinePosition.Line + 1}): {d.Id}: {d.GetMessage()}")
                                    .ToArray();

            Assert.That(errors, Is.Empty, string.Join(Environment.NewLine, errors));
        }

        private static ScoreInfo createScore(
            Guid beatmapId,
            ScoreRank rank,
            int perfect,
            int great,
            int good,
            int meh,
            int miss,
            params string[] modAcronyms)
        {
            var score = new ScoreInfo
            {
                BeatmapInfo = new BeatmapInfo { ID = beatmapId },
                Rank = rank,
                Accuracy = 0.95,
                Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Perfect] = perfect,
                    [HitResult.Great] = great,
                    [HitResult.Good] = good,
                    [HitResult.Meh] = meh,
                    [HitResult.Miss] = miss,
                },
                APIMods = Array.ConvertAll(modAcronyms, a => new APIMod { Acronym = a }),
            };

            return score;
        }
    }
}
