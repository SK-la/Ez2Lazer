// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio.Track;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual;
using osuTK;
using NonGenericEnumerable = System.Collections.IEnumerable;

namespace osu.Game.Tests
{
    [TestFixture]
    [Platform("Win")]
    [NonParallelizable]
    public partial class Aspire19ZzGraphicsTest
    {
        [Test]
        [Explicit("Requires a Windows D3D11 device.")]
        public void TestAspire19ZzGameplayDrawsOnD3D11()
        {
            string storagePath = Path.Combine(Path.GetTempPath(), $"osu-aspire-19zz-{Guid.NewGuid():N}");
            Directory.CreateDirectory(storagePath);

            var host = new OffscreenGameHost($"Aspire19Zz-{Guid.NewGuid():N}", 1280, 720, storagePath);
            var game = new AspireGraphicsGame(host.GetStorage(Path.Combine(storagePath, "game")), Path.Combine(storagePath, "renderer-state.txt"));

            host.ExceptionThrown += game.HandleHostException;

            string deviceDescription;

            try
            {
                host.Run(game);
                deviceDescription = host.DeviceDescription;
            }
            finally
            {
                game.Dispose();
                host.Dispose();
            }

            Assert.That(deviceDescription, Does.Contain("Direct3D11"));
            Assert.That(game.CompletedGameplayRender, Is.True, game.Failure?.ToString());
            Assert.That(game.GameplayTrackStarted, Is.True);
            Assert.That(game.AspireProgressConfigured, Is.True);
            Assert.That(game.RenderedGameplayFrames > 3, Is.True);
            Assert.That(game.MaximumGameplayUpdateFrameTime, Is.LessThan(250), $"Maximum gameplay update frame: {game.MaximumGameplayUpdateFrameTime:F1}ms. Slow frames: {game.SlowGameplayFrames}");
            Assert.That(game.MaximumGameplayDrawFrameTime, Is.LessThan(250), $"Maximum gameplay draw frame: {game.MaximumGameplayDrawFrameTime:F1}ms. Slow frames: {game.SlowGameplayFrames}");
        }

        private sealed partial class AspireGraphicsGame : OsuGameTestScene.TestOsuGame
        {
            private static readonly TimeSpan run_timeout = TimeSpan.FromMinutes(10);

            private readonly System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
            private readonly string rendererStatePath;
            private readonly StringBuilder slowGameplayFrames = new StringBuilder();

            private TestSoloSongSelect? songSelect;
            private Task<IEnumerable<Live<BeatmapSetInfo>>>? importTask;
            private MemoryStream? archive;
            private BeatmapSetInfo? importedSet;
            private BeatmapInfo? selectedBeatmap;
            private Player? player;
            private Track? gameplayTrack;
            private int gameplayFrames;
            private double maximumGameplayUpdateFrameTime;
            private double maximumGameplayDrawFrameTime;
            private int state;
            private Exception? failure;
            private string currentPhase = "game startup";
            private double lastGameplayTrackTime;

            public bool CompletedGameplayRender { get; private set; }

            public Exception? Failure => Volatile.Read(ref failure);

            public int RenderedGameplayFrames => Volatile.Read(ref gameplayFrames);

            public double MaximumGameplayUpdateFrameTime => maximumGameplayUpdateFrameTime;

            public double MaximumGameplayDrawFrameTime => maximumGameplayDrawFrameTime;

            public string SlowGameplayFrames => slowGameplayFrames.ToString();

            public bool GameplayTrackStarted { get; private set; }

            public bool AspireProgressConfigured { get; private set; }

            public AspireGraphicsGame(Storage storage, string rendererStatePath)
                : base(storage, new DummyAPIAccess())
            {
                this.rendererStatePath = rendererStatePath;
            }

            protected override void Update()
            {
                base.Update();

                if (Failure != null || CompletedGameplayRender)
                    return;

                if (elapsed.Elapsed > run_timeout)
                {
                    fail(new TimeoutException($"Timed out during {currentPhase}."));
                    return;
                }

                try
                {
                    switch (state)
                    {
                        case 0:
                            currentPhase = "waiting for the main menu";

                            if (ScreenStack.CurrentScreen is not MainMenu { IsLoaded: true })
                                return;

                            songSelect = new TestSoloSongSelect();
                            ScreenStack.Push(songSelect);
                            state = 1;
                            return;

                        case 1:
                            currentPhase = "waiting for song select";

                            if (songSelect?.IsLoaded != true || ScreenStack.CurrentScreen != songSelect)
                                return;

                            archive = new MemoryStream();

                            using (var source = TestResources.OpenResource("Archives/19ZZ-Aspire.osz"))
                                source.CopyTo(archive);

                            archive.Position = 0;
                            importTask = BeatmapManager.Import(new ImportProgressNotification(), new[] { new ImportTask(archive, "19ZZ-Aspire.osz") });
                            state = 2;
                            return;

                        case 2:
                            currentPhase = "importing 19ZZ";

                            if (importTask?.IsCompleted != true)
                                return;

                            importedSet = importTask.GetAwaiter().GetResult().Single().Value;
                            selectedBeatmap = importedSet.Beatmaps.Single(beatmap => beatmap.DifficultyName == "Aspire");

                            archive?.Dispose();
                            archive = null;

                            PresentBeatmap(importedSet, beatmap => beatmap.DifficultyName == "Aspire");
                            state = 3;
                            return;

                        case 3:
                            currentPhase = "selecting Aspire";

                            if (!Beatmap.Value.BeatmapInfo.Equals(selectedBeatmap))
                                return;

                            SelectedMods.Value = new Mod[] { new OsuModAspire() };

                            if (!SelectedMods.Value.OfType<OsuModAspire>().Single().Autoplay.Value)
                                throw new InvalidOperationException("Default Aspire autoplay was not enabled.");

                            songSelect!.StartGameplay();
                            state = 4;
                            return;

                        case 4:
                            currentPhase = "loading gameplay";

                            if (ScreenStack.CurrentScreen is not Player { IsLoaded: true, LoadedBeatmapSuccessfully: true } loadedPlayer)
                                return;

                            player = loadedPlayer;
                            gameplayTrack = player.Beatmap.Value.Track;

                            if (!player.Beatmap.Value.TrackLoaded)
                                throw new InvalidOperationException("The 19ZZ gameplay track was not loaded.");

                            state = 5;
                            return;

                        case 5:
                            if (player?.IsLoaded != true)
                                return;

                            configureAspireProgress();

                            Interlocked.Increment(ref gameplayFrames);
                            double trackTime = gameplayTrack?.CurrentTime ?? 0;
                            double updateFrameTime = Host.UpdateThread.Clock.ElapsedFrameTime;
                            double drawFrameTime = Host.DrawThread.Clock.ElapsedFrameTime;

                            maximumGameplayUpdateFrameTime = Math.Max(maximumGameplayUpdateFrameTime, updateFrameTime);
                            maximumGameplayDrawFrameTime = Math.Max(maximumGameplayDrawFrameTime, drawFrameTime);

                            if (updateFrameTime > 100 || drawFrameTime > 100)
                                slowGameplayFrames.AppendLine($"{trackTime:F0}ms: update={updateFrameTime:F1}ms, draw={drawFrameTime:F1}ms");

                            Volatile.Write(ref lastGameplayTrackTime, trackTime);
                            GameplayTrackStarted |= gameplayTrack?.IsRunning == true;
                            currentPhase = GameplayTrackStarted
                                ? "playing 19ZZ to the natural track end"
                                : "rendering the opening playfield before the track starts";

                            if (ScreenStack.CurrentScreen is not ResultsScreen { IsLoaded: true })
                                return;

                            if (gameplayTrack?.HasCompleted != true || !player.GameplayState.HasPassed)
                                throw new InvalidOperationException($"Gameplay ended before the natural track end ({gameplayTrack?.CurrentTime}ms / {gameplayTrack?.Length}ms).");

                            CompletedGameplayRender = true;
                            Exit();
                            return;
                    }
                }
                catch (Exception exception)
                {
                    fail(exception);
                }
            }

            private void fail(Exception exception)
            {
                Interlocked.CompareExchange(ref failure, exception, null);
                Exit();
            }

            private void configureAspireProgress()
            {
                if (AspireProgressConfigured)
                    return;

                SongProgress[] progressComponents = player!.ChildrenOfType<SongProgress>().Where(progress => progress.IsPresent).ToArray();

                if (progressComponents.Length == 0)
                    return;

                if (progressComponents.Length != 1)
                    throw new InvalidOperationException($"Expected one gameplay progress component, found {progressComponents.Length}.");

                SongProgress progress = progressComponents[0];

                SongProgressBar bar = progress.ChildrenOfType<SongProgressBar>().Single();

                if (!progress.Interactive.Value)
                    throw new InvalidOperationException("The Aspire progress bar did not allow replay seeking.");

                if (!progress.HandlePositionalInput)
                    throw new InvalidOperationException("The Aspire progress component did not receive positional input.");

                if (bar.StartTime != 0 || bar.EndTime != gameplayTrack!.Length)
                    throw new InvalidOperationException($"The Aspire seek range was {bar.StartTime}..{bar.EndTime}, expected 0..{gameplayTrack!.Length}.");

                AspireProgressConfigured = true;
            }

            public bool HandleHostException(Exception exception)
            {
                string rendererState = describeRendererState();
                rendererState += Environment.NewLine + describeActiveSliderPaths();
                File.WriteAllText(rendererStatePath, rendererState);

                fail(new InvalidOperationException(
                    $"Unhandled exception during {Volatile.Read(ref currentPhase)} after {RenderedGameplayFrames} player updates at {Volatile.Read(ref lastGameplayTrackTime)}ms. Renderer state: {rendererStatePath}",
                    exception));
                return true;
            }

            private string describeRendererState()
            {
                object? pipeline = getMember(Host.Renderer, "graphicsPipeline");

                if (pipeline == null)
                    return "Renderer pipeline unavailable.";

                object? shader = getMember(pipeline, "currentShader");
                object? attachedTextures = getMember(pipeline, "attachedTextures");
                object? attachedUniformBuffers = getMember(pipeline, "attachedUniformBuffers");
                object? textureLayouts = getMember(shader, "textureLayouts");
                object? lastBoundTextures = getMember(Host.Renderer, "lastBoundTexture");
                object? lastActiveTextureUnit = getMember(Host.Renderer, "lastActiveTextureUnit");
                var description =
                    new StringBuilder(
                        $"Shader={describeFields(shader)}; layouts={describeCollection(textureLayouts)}; uniforms={describeCollection(attachedUniformBuffers)}; lastUnit={lastActiveTextureUnit}; lastTexture1={describeArrayEntry(lastBoundTextures, 1)}; textures=");

                if (attachedTextures is not NonGenericEnumerable entries)
                    return description.Append("unavailable").ToString();

                foreach (object entry in entries)
                {
                    object? resource = getMember(entry, "Value");

                    if (resource == null)
                        continue;

                    object? texture = getMember(resource, "Texture");
                    object? resourceSet = getMember(resource, "Set");
                    object? sampler = getMember(resource, "Sampler");

                    description.Append('[')
                               .Append(getMember(entry, "Key"))
                               .Append(':')
                               .Append(getMember(texture, "Width"))
                               .Append('x')
                               .Append(getMember(texture, "Height"))
                               .Append('/')
                               .Append(getMember(texture, "Format"))
                               .Append(", sampler=")
                               .Append(describeFields(sampler))
                               .Append(", set=")
                               .Append(describeFields(resourceSet))
                               .Append(", set resources=")
                               .Append(describeResourceSetResources(resourceSet))
                               .Append(", texture resources=")
                               .Append(describeNativeTextureResources(texture))
                               .Append(']');
                }

                return description.ToString();
            }

            private static string describeNativeTextureResources(object? texture)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                object? nativeTexture = getMember(texture, "NativeTexture");
                object? resources = nativeTexture?.GetType().GetMethod("GetResourceList", flags)?.Invoke(nativeTexture, null);
                return describeCollection(resources);
            }

            private static string describeArrayEntry(object? value, int index)
                => value is Array array && array.Length > index ? describeFields(array.GetValue(index)) : "unavailable";

            private static string describeCollection(object? collection)
            {
                if (collection is not NonGenericEnumerable values)
                    return "unavailable";

                return string.Join(";", values.Cast<object?>().Select(value => value == null ? "null" : describeFields(value)));
            }

            private string describeActiveSliderPaths()
            {
                if (player == null)
                    return "No active player.";

                var description = new StringBuilder("Slider paths=");

                foreach (DrawableSlider slider in player.ChildrenOfType<DrawableSlider>())
                {
                    object? body = slider.SliderBody;
                    object? path = getMember(body, "Path");
                    object? texture = getMember(path, "Texture");

                    description.Append('[')
                               .Append(slider.HitObject.StartTime)
                               .Append(":loaded=")
                               .Append(body?.GetType().Name)
                               .Append('/')
                               .Append(getMember(body, "IsLoaded"))
                               .Append(",stableViewport=")
                               .Append(getMember(slider, "UseStableViewportBody"))
                               .Append(",pathPresent=")
                               .Append(getMember(path, "IsPresent"))
                               .Append(",vertices=")
                               .Append((getMember(path, "Vertices") as IReadOnlyCollection<Vector2>)?.Count)
                               .Append(",radius=")
                               .Append(getMember(path, "PathRadius"))
                               .Append(",texture=")
                               .Append(getMember(texture, "Width"))
                               .Append('x')
                               .Append(getMember(texture, "Height"))
                               .Append(",available=")
                               .Append(getMember(texture, "Available"))
                               .Append(",uploaded=")
                               .Append(getMember(texture, "UploadComplete"))
                               .Append(",native=")
                               .Append(getMember(texture, "NativeTexture")?.GetType().Name ?? "null")
                               .Append(",resources=")
                               .Append(describeNativeTextureResources(texture))
                               .Append(']');
                }

                return description.ToString();
            }

            private static object? getMember(object? instance, string name)
            {
                if (instance == null)
                    return null;

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

                return instance.GetType().GetProperty(name, flags)?.GetValue(instance)
                       ?? instance.GetType().GetField(name, flags)?.GetValue(instance);
            }

            private static string describeFields(object? instance)
            {
                if (instance == null)
                    return "null";

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var description = new StringBuilder(instance.GetType().Name).Append('{');

                for (Type? type = instance.GetType(); type != null; type = type.BaseType)
                {
                    foreach (FieldInfo field in type.GetFields(flags))
                    {
                        object? value = field.GetValue(instance);

                        description.Append(field.Name)
                                   .Append('=')
                                   .Append(value switch
                                   {
                                       null => "null",
                                       string text => text,
                                       IntPtr pointer => pointer.ToString("X"),
                                       bool or byte or short or int or long or float or double or Enum => value,
                                       Array array => $"{array.GetType().GetElementType()?.Name}[{array.Length}]",
                                       _ => value.GetType().Name
                                   })
                                   .Append(';');
                    }
                }

                return description.Append('}').ToString();
            }

            private static string describeResourceSetResources(object? resourceSet)
            {
                if (getMember(resourceSet, "Resources") is not NonGenericEnumerable resources)
                    return "unavailable";

                return string.Join(";", resources.Cast<object?>().Select(describeFields));
            }

            protected override void Dispose(bool isDisposing)
            {
                archive?.Dispose();
                base.Dispose(isDisposing);
            }
        }

        private sealed partial class TestSoloSongSelect : SoloSongSelect
        {
            public void StartGameplay() => OnStart();
        }
    }
}
