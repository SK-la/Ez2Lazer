// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Extensions;
using osu.Framework.Extensions.TypeExtensions;
using osu.Framework.Testing;
using osu.Framework.Testing.Drawables.Steps;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.UI;
using osu.Game.Screens;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Select;
using osu.Game.Tests.Beatmaps.IO;
using osu.Game.Tests.Resources;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Navigation
{
    public partial class TestSceneSongSelectNavigation : OsuGameTestScene
    {
        [Test]
        public void TestAspire19ZzCompletesAtNaturalTrackEnd()
        {
            Player? player = null;
            Track? gameplayTrack = null;
            MasterGameplayClockContainer? gameplayClock = null;
            SongProgressBar songProgressBar = null!;
            BeatmapSetInfo? importedSet = null;
            BeatmapInfo? selectedBeatmap = null;
            bool scoreWasCompleteAtTrackEnd = true;
            double trackTimeAtNaturalEnd = 0;

            PushAndConfirm(() => new SoloSongSelect());

            Task<IEnumerable<Live<BeatmapSetInfo>>>? importTask = null;
            MemoryStream? importArchive = null;
            var notification = new ImportProgressNotification();

            AddStep("start importing 19ZZ", () =>
            {
                importArchive = create19ZzArchive();
                importTask = Game.BeatmapManager.Import(notification, new[] { new ImportTask(importArchive, "19ZZ-Aspire.osz") });
            });

            addWaitStep("wait for 19ZZ import", () => importTask?.IsCompleted == true, TimeSpan.FromMinutes(3));

            AddStep("verify imported 19ZZ", () =>
            {
                Assert.That(importTask!.IsCompletedSuccessfully, Is.True);
                Assert.That(notification.State, Is.EqualTo(ProgressNotificationState.Completed));

                importedSet = importTask.GetAwaiter().GetResult().Single().Value;
                Assert.That(importedSet.Metadata.Title, Is.EqualTo("19ZZ"));
                Assert.That(importedSet.Beatmaps, Has.Count.EqualTo(1));

                selectedBeatmap = importedSet.Beatmaps.Single();
                Assert.That(selectedBeatmap.DifficultyName, Is.EqualTo("Aspire"));
                Assert.That(selectedBeatmap.TotalObjectCount, Is.EqualTo(4574));
                Assert.That(selectedBeatmap.Length, Is.EqualTo(4_294_965_495d));

                importArchive!.Dispose();
                importArchive = null;
            });

            AddStep("select imported 19ZZ Aspire", () => Game.PresentBeatmap(importedSet!, beatmap => beatmap.DifficultyName == "Aspire"));
            addWaitStep("wait for 19ZZ Aspire selection", () => Game.Beatmap.Value.BeatmapInfo.Equals(selectedBeatmap), TimeSpan.FromSeconds(30));

            AddStep("enable default Aspire settings", () => Game.SelectedMods.Value = new Mod[] { new OsuModAspire() });
            AddStep("verify default Aspire autoplay", () => Assert.That(Game.SelectedMods.Value.OfType<OsuModAspire>().Single().Autoplay.Value, Is.True));
            AddUntilStep("display chart length from the final object timestamp",
                () => Game.ChildrenOfType<BeatmapTitleWedge.Statistic>().Any(statistic => statistic.Text?.ToString() == "19190:00"),
                () => Is.True);

            pushEnter();

            addWaitStep("wait for player", () =>
            {
                DismissAnyNotifications();
                return (player = Game.ScreenStack.CurrentScreen as Player) != null;
            }, TimeSpan.FromSeconds(30));

            AddStep("capture the player's actual track", () =>
            {
                gameplayTrack = player!.Beatmap.Value.Track;
                Assert.That(gameplayTrack, Is.SameAs(Game.Beatmap.Value.Track));
                Assert.That(player.GameplayState.HasPassed, Is.False);
            });

            AddStep("verify loaded gameplay audio", () =>
            {
                Assert.That(player!.Beatmap.Value.TrackLoaded, Is.True);
                Assert.That(gameplayTrack!.Length, Is.EqualTo(163082).Within(1000));
                Assert.That(player!.LoadedBeatmapSuccessfully, Is.True);
                gameplayClock = player.ChildrenOfType<MasterGameplayClockContainer>().Single();
                var gameplayObjects = player.ChildrenOfType<DrawableRuleset>().Single().Objects.ToArray();
                Slider finalSlider = gameplayObjects.OfType<Slider>().Last();
                Assert.That(finalSlider.EndTime, Is.EqualTo(int.MinValue));
            });
            AddStep("show the gameplay HUD", () => player!.ChildrenOfType<HUDOverlay>().Single().ShowHud.Value = true);
            addWaitStep("wait for one interactive progress bar spanning the audio track", () =>
            {
                var progressComponents = player!.ChildrenOfType<SongProgress>()
                                                .Where(progress => progress.IsPresent && progress.Interactive.Value)
                                                .ToArray();

                if (progressComponents.Length != 1)
                    return false;

                SongProgress progress = progressComponents[0];
                songProgressBar = progress.ChildrenOfType<SongProgressBar>().Single();
                if (!progress.HandlePositionalInput)
                    return false;

                return songProgressBar.IsLoaded && songProgressBar.Interactive && songProgressBar.StartTime == 0 && songProgressBar.EndTime == gameplayTrack!.Length;
            }, TimeSpan.FromSeconds(30), describeProgressComponents);
            addWaitStep("wait for gameplay clock to start", () => gameplayClock?.IsRunning == true, TimeSpan.FromSeconds(30));
            AddStep("verify 19ZZ pre-roll state", () =>
            {
                Assert.That(gameplayClock!.CurrentTime, Is.LessThan(0));
                Assert.That(gameplayTrack!.IsRunning, Is.False);
            });
            addWaitStep("wait for gameplay track to run", () => gameplayTrack?.IsRunning == true, TimeSpan.FromSeconds(180),
                () => $"Gameplay clock: {gameplayClock?.CurrentTime}ms (running: {gameplayClock?.IsRunning}); track: {gameplayTrack?.CurrentTime}ms (completed: {gameplayTrack?.HasCompleted}).");
            addWaitStep("wait for gameplay track time to advance", () => gameplayTrack?.CurrentTime > 2000, TimeSpan.FromSeconds(30));

            const float clickPosition = 0.25f;
            const float dragPosition = 0.03125f;

            AddStep("click one quarter of the audio track", () =>
            {
                moveToProgress(clickPosition);
                InputManager.Click(MouseButton.Left);
            });
            addWaitStep("audio and gameplay seek to the click", () => clocksAt(clickPosition), TimeSpan.FromSeconds(8), describeClocks);

            AddStep("hold the progress bar", () => InputManager.PressButton(MouseButton.Left));
            AddStep("drag towards the beginning", () => moveToProgress(0.125f));
            addWaitStep("audio and gameplay follow the start of the drag", () => clocksAt(0.125f), TimeSpan.FromSeconds(4), describeClocks);
            AddStep("continue dragging to five seconds", () => moveToProgress(dragPosition));
            addWaitStep("audio and gameplay rewind while dragging", () => clocksAt(dragPosition), TimeSpan.FromSeconds(3), describeClocks);

            double trackTimeOnRelease = 0;
            double clockTimeOnRelease = 0;
            AddStep("release the progress bar", () =>
            {
                InputManager.ReleaseButton(MouseButton.Left);
                trackTimeOnRelease = gameplayTrack!.CurrentTime;
                clockTimeOnRelease = gameplayClock!.CurrentTime;
            });
            addWaitStep("both clocks advance after the drag", () =>
                gameplayTrack!.IsRunning && gameplayClock!.IsRunning && gameplayTrack.CurrentTime > trackTimeOnRelease + 1000 && gameplayClock.CurrentTime > clockTimeOnRelease + 1000,
                TimeSpan.FromSeconds(8), describeClocks);
            addWaitStep("wait for natural audio end", () => gameplayTrack?.HasCompleted == true, TimeSpan.FromSeconds(180),
                () => $"Track stopped at {gameplayTrack?.CurrentTime}ms of {gameplayTrack?.Length}ms.");

            AddStep("record gameplay state at audio end", () =>
            {
                scoreWasCompleteAtTrackEnd = player!.GameplayState.ScoreProcessor.HasCompleted.Value;
                trackTimeAtNaturalEnd = gameplayTrack!.CurrentTime;
            });

            addWaitStep("wait for results screen", () => Game.ScreenStack.CurrentScreen is ResultsScreen screen && screen.IsLoaded, TimeSpan.FromSeconds(30));

            AddStep("verify natural end reached results", () =>
            {
                Assert.That(player!.GameplayState.HasPassed, Is.True);
                Assert.That(scoreWasCompleteAtTrackEnd, Is.False);
                Assert.That(trackTimeAtNaturalEnd, Is.GreaterThan(gameplayTrack!.Length - 1000));
                Assert.That(Game.ScreenStack.CurrentScreen, Is.InstanceOf<ResultsScreen>());
            });

            void moveToProgress(float fraction) => InputManager.MoveMouseTo(songProgressBar.ToScreenSpace(new Vector2(songProgressBar.DrawWidth * fraction, songProgressBar.DrawHeight / 2)));

            bool clocksAt(float fraction)
            {
                double target = gameplayTrack!.Length * fraction;
                return Math.Abs(gameplayTrack.CurrentTime - target) < 1000 && Math.Abs(gameplayClock!.CurrentTime - target) < 1000;
            }

            string describeClocks() => $"Audio at {gameplayTrack?.CurrentTime:F0}ms, gameplay at {gameplayClock?.CurrentTime:F0}ms.";

            string describeProgressComponents() => string.Join("; ", player!.ChildrenOfType<SongProgress>().Select(progress =>
                $"{progress.GetType().Name}: present={progress.IsPresent}, interactive={progress.Interactive.Value}, input={progress.HandlePositionalInput}, bars={string.Join(",", progress.ChildrenOfType<SongProgressBar>().Select(bar => $"{bar.StartTime}..{bar.EndTime}:{bar.Interactive}:{bar.IsLoaded}"))}"));
        }

        [Test]
        public void TestRetryFromResults()
        {
            var getOriginalPlayer = playToResults();

            AddStep("attempt to retry", () => ((ResultsScreen)Game.ScreenStack.CurrentScreen).ChildrenOfType<HotkeyRetryOverlay>().First().Action());
            AddUntilStep("wait for player", () => Game.ScreenStack.CurrentScreen != getOriginalPlayer() && Game.ScreenStack.CurrentScreen is Player);
        }

        [Test]
        public void TestPushSongSelectAndClickBottomLeftCorner()
        {
            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));

            // TODO: without this step, a critical bug will be hit, see inline comment in `OsuGame.handleBackButton`.
            AddUntilStep("Wait for song select", () => Game.ScreenStack.CurrentScreen is SoloSongSelect select && select.IsLoaded);

            AddStep("click in corner", () =>
            {
                InputManager.MoveMouseTo(Game.ScreenSpaceDrawQuad.BottomLeft);
                InputManager.Click(MouseButton.Left);
            });

            ConfirmAtMainMenu();
        }

        [Test]
        public void TestPushSongSelectAndPressBackButtonImmediately()
        {
            AddStep("push song select", () => Game.ScreenStack.Push(new SoloSongSelect()));

            // TODO: without this step, a critical bug will be hit, see inline comment in `OsuGame.handleBackButton`.
            AddUntilStep("Wait for song select", () => Game.ScreenStack.CurrentScreen is SoloSongSelect select && select.IsLoaded);

            AddStep("press back button", () => Game.ChildrenOfType<ScreenBackButton>().First().TriggerClick());

            ConfirmAtMainMenu();
        }

        [Test]
        public void TestEditBeatmap()
        {
            PushAndConfirm(() => new SoloSongSelect());

            AddStep("import beatmap", () => BeatmapImportHelper.LoadOszIntoOsu(Game, virtualTrack: true).WaitSafely());

            AddUntilStep("wait for selected", () => !Game.Beatmap.IsDefault);

            AddStep("open menu", () => InputManager.Key(Key.F3));
            AddUntilStep("wait for footer focus", () => InputManager.FocusedDrawable is FooterButtonOptions.Popover);

            AddStep("trigger edit", () =>
            {
                // TODO: should be 5, not 4.
                InputManager.Key(Key.Number4);
            });

            waitForScreen<Editor>();

            pushEscape();
            waitForScreen<SoloSongSelect>();
        }

        [Test]
        public void TestPresentBeatmapFromMainMenuUsesPreviewPoint()
        {
            BeatmapSetInfo beatmapInfo = null!;

            AddStep("import beatmap", () =>
            {
                var task = BeatmapImportHelper.LoadOszIntoOsu(Game, virtualTrack: true);
                task.WaitSafely();
                beatmapInfo = task.GetResultSafely();
            });

            AddStep("present beatmap", () => Game.PresentBeatmap(beatmapInfo));

            AddUntilStep("wait for track playing", () => Game.MusicController.IsPlaying);

            AddAssert("ensure time is reset to preview point",
                () =>
                {
                    double timeFromPreviewPoint = Math.Abs(Game.MusicController.CurrentTrack.CurrentTime - beatmapInfo.Metadata.PreviewTime);
                    return timeFromPreviewPoint < 5000;
                });
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TestSongContinuesAfterExitPlayer(bool withUserPause)
        {
            Player? player = null;
            double trackTimeBeforeExit = 0;

            IWorkingBeatmap beatmap() => Game.Beatmap.Value;

            PushAndConfirm(() => new SoloSongSelect());

            AddStep("import beatmap", () => BeatmapImportHelper.LoadOszIntoOsu(Game, virtualTrack: true).WaitSafely());

            AddUntilStep("wait for selected", () => !Game.Beatmap.IsDefault);

            if (withUserPause)
                AddStep("pause", () => Game.Dependencies.Get<MusicController>().Stop(true));

            AddStep("press enter", () => InputManager.Key(Key.Enter));

            AddUntilStep("wait for player", () =>
            {
                DismissAnyNotifications();
                return (player = Game.ScreenStack.CurrentScreen as Player) != null;
            });

            AddUntilStep("wait for fail", () => player?.GameplayState.HasFailed, () => Is.True);

            AddUntilStep("wait for track stop", () => !Game.MusicController.IsPlaying);
            AddAssert("Ensure time before preview point", () => Game.MusicController.CurrentTrack.CurrentTime < beatmap().BeatmapInfo.Metadata.PreviewTime);
            AddStep("record stopped track time", () => trackTimeBeforeExit = Game.MusicController.CurrentTrack.CurrentTime);

            pushEscape();

            AddUntilStep("wait for track playing", () => Game.MusicController.IsPlaying);
            AddAssert("Ensure time wasn't reset to preview point",
                () => Game.MusicController.CurrentTrack.CurrentTime,
                () => Is.GreaterThanOrEqualTo(trackTimeBeforeExit - 50));
        }

        [Test]
        public void TestAutoplayShortcutReturnsInitialModsOnExit()
        {
            SoloSongSelect? songSelect = null;

            PushAndConfirm(() =>
            {
                songSelect = new SoloSongSelect();
                return songSelect;
            });

            AddStep("import beatmap", () => BeatmapImportHelper.LoadOszIntoOsu(Game, virtualTrack: true).WaitSafely());

            AddUntilStep("wait for selection", () => !Game.Beatmap.IsDefault);

            AddStep("select magnetised", () => songSelect!.Mods.Value = new Mod[] { new OsuModMagnetised() });

            AddAssert("magnetised selected", () => songSelect!.Mods.Value.Single(), Is.TypeOf<OsuModMagnetised>);
            AddStep("configure mod", () => ((OsuModMagnetised)songSelect!.Mods.Value.Single()).AttractionStrength.Value = 1.0f);

            AddStep("press ctrl+enter", () =>
            {
                InputManager.PressKey(Key.ControlLeft);
                InputManager.Key(Key.Enter);
                InputManager.ReleaseKey(Key.ControlLeft);
            });

            AddUntilStep("wait for player loader", () =>
            {
                DismissAnyNotifications();
                return Game.ScreenStack.CurrentScreen is PlayerLoader;
            });

            AddAssert("only autoplay selected", () => songSelect!.Mods.Value.Single(), Is.TypeOf<OsuModAutoplay>);

            pushEscape();
            waitForScreen<SoloSongSelect>();

            AddAssert("magnetised selected", () => songSelect!.Mods.Value.Single(), Is.TypeOf<OsuModMagnetised>);
            AddAssert("mod configured", () => ((OsuModMagnetised)songSelect!.Mods.Value.Single()).AttractionStrength.Value, () => Is.EqualTo(1.0f));
        }

        [Test]
        public void TestLeaderboardCorrectInPlayer()
        {
            IWorkingBeatmap beatmap() => Game.Beatmap.Value;

            PushAndConfirm(() => new SoloSongSelect());

            AddStep("import beatmap", () => BeatmapImportHelper.LoadOszIntoOsu(Game, virtualTrack: true).WaitSafely());

            AddUntilStep("wait for selected", () => !Game.Beatmap.IsDefault);
            AddStep("switch to next difficulty and immediately press enter", () =>
            {
                InputManager.Key(Key.Down);
                Schedule(() => InputManager.Key(Key.Enter));
            });

            AddUntilStep("wait for player", () =>
            {
                DismissAnyNotifications();
                return Game.ScreenStack.CurrentScreen is Player;
            });
            AddAssert("leaderboard matches gameplay beatmap", () => Game.ChildrenOfType<LeaderboardManager>().Single().CurrentCriteria?.Beatmap, () => Is.EqualTo(beatmap().BeatmapInfo));
        }

        [Test]
        public void TestEnterKeyProgressesToGameplayEvenIfCarouselFilteredOut()
        {
            PushAndConfirm(() => new SoloSongSelect());

            AddStep("import beatmap", () => BeatmapImportHelper.LoadOszIntoOsu(Game, virtualTrack: true).WaitSafely());
            AddUntilStep("wait for selected", () => !Game.Beatmap.IsDefault);

            AddStep("filter out active beatmap", () => this.ChildrenOfType<SearchTextBox>().First().Text = "abacadabadaeba");
            AddUntilStep("wait for filter", () => this.ChildrenOfType<BeatmapCarousel>().Single().IsFiltering, () => Is.False);

            AddStep("press enter", () => InputManager.Key(Key.Enter));

            AddUntilStep("player entered", () =>
            {
                DismissAnyNotifications();
                return Game.ScreenStack.CurrentScreen is Player;
            });
        }

        [Test]
        public void TestSelectionNotLostWithConvertedBeatmapsShown()
        {
            BeatmapSetInfo beatmapSet = null!;
            BeatmapInfo selectedBeatmap = null!;

            AddStep("import beatmap", () => beatmapSet = BeatmapImportHelper.LoadOszIntoOsu(Game).GetResultSafely());
            PushAndConfirm(() => new SoloSongSelect());

            AddUntilStep("wait for selected", () => !Game.Beatmap.IsDefault);
            AddStep("select osu! beatmap", () =>
            {
                selectedBeatmap = beatmapSet.Beatmaps.First(b => b.Ruleset.OnlineID == 0);
                Game.Beatmap.Value = Game.BeatmapManager.GetWorkingBeatmap(selectedBeatmap);
            });
            AddUntilStep("osu! beatmap selected", () => Game.Beatmap.Value.BeatmapInfo, () => Is.EqualTo(selectedBeatmap));
            AddStep("show converts while osu! beatmap is selected", () => Game.LocalConfig.SetValue(OsuSetting.ShowConvertedBeatmaps, true));
            AddUntilStep("selected osu! beatmap remains selected", () => Game.Beatmap.Value.BeatmapInfo, () => Is.EqualTo(selectedBeatmap));
            AddStep("hide converts while osu! beatmap is selected", () => Game.LocalConfig.SetValue(OsuSetting.ShowConvertedBeatmaps, false));
            AddUntilStep("selected osu! beatmap remains selected", () => Game.Beatmap.Value.BeatmapInfo, () => Is.EqualTo(selectedBeatmap));

            AddStep("change ruleset to taiko", () =>
            {
                InputManager.PressKey(Key.ControlLeft);
                InputManager.Key(Key.Number2);
                InputManager.ReleaseKey(Key.ControlLeft);
            });
            AddStep("show converts", () => Game.LocalConfig.SetValue(OsuSetting.ShowConvertedBeatmaps, true));
            AddStep("select osu! beatmap", () =>
            {
                Game.Beatmap.Value = Game.BeatmapManager.GetWorkingBeatmap(selectedBeatmap);
            });
            AddUntilStep("explicit osu! selection remains selected", () => Game.Beatmap.Value.BeatmapInfo, () => Is.EqualTo(selectedBeatmap));

            pushEscape();
            AddUntilStep("went back to main menu", () => Game.ScreenStack.CurrentScreen is MainMenu);
            PushAndConfirm(() => new SoloSongSelect());

            AddUntilStep("selected beatmap is still osu! ruleset", () => Game.Beatmap.Value.BeatmapInfo, () => Is.EqualTo(selectedBeatmap));
        }

        /// <summary>
        /// Note: This test was written to demonstrate the failure described at https://github.com/ppy/osu/issues/35023,
        /// but because the failure scenario there entailed a race condition, it was possible for the test to pass regardless
        /// unless <see cref="osu.Game.Screens.Select.SongSelect.SELECTION_DEBOUNCE"/> was increased.
        /// </summary>
        [Test]
        public void TestPresentFromResults()
        {
            BeatmapSetInfo beatmapToPresent = null!;
            BeatmapSetInfo beatmapToPlay = null!;
            AddStep("manually insert beatmap to be presented", () =>
            {
                Game.Realm.Write(r =>
                {
                    var beatmapSet = TestResources.CreateTestBeatmapSetInfo(3, [r.Find<RulesetInfo>("osu")]);
                    r.Add(beatmapSet);
                    beatmapToPresent = beatmapSet.Detach();
                });
            });
            AddStep("import beatmap", () => beatmapToPlay = BeatmapImportHelper.LoadQuickOszIntoOsu(Game).GetResultSafely());
            AddStep("set global beatmap", () => Game.Beatmap.Value = Game.BeatmapManager.GetWorkingBeatmap(beatmapToPlay.Beatmaps.First()));
            playToResults();
            AddStep("present beatmap from results", () => Game.PresentBeatmap(beatmapToPresent));
            AddUntilStep("back at song select", () => Game.ScreenStack.CurrentScreen is SoloSongSelect);
            AddUntilStep("presented beatmap is current", () => Game.Beatmap.Value.BeatmapSetInfo.Equals(beatmapToPresent));
        }

        private void addWaitStep(string description, Func<bool> condition, TimeSpan timeout, Func<string>? failureContext = null)
        {
            AddStep(new ConditionWaitStep(description, condition, timeout, failureContext)
            {
                IsSetupStep = false,
                Text = description,
            });
        }

        private sealed partial class ConditionWaitStep : StepButton
        {
            private readonly string description;
            private readonly Func<bool> condition;
            private readonly TimeSpan timeout;
            private readonly Func<string>? failureContext;
            private Stopwatch? elapsed;
            private bool completed;

            public override int RequiredRepetitions => completed ? 0 : int.MaxValue;

            public ConditionWaitStep(string description, Func<bool> condition, TimeSpan timeout, Func<string>? failureContext)
            {
                this.description = description;
                this.condition = condition;
                this.timeout = timeout;
                this.failureContext = failureContext;
                Action = checkCondition;
            }

            private void checkCondition()
            {
                elapsed ??= Stopwatch.StartNew();

                if (condition())
                {
                    completed = true;
                    Success();
                    return;
                }

                if (elapsed.Elapsed >= timeout)
                    throw new AssertionException($"{description} timed out after {timeout.TotalSeconds:0.#} seconds. {failureContext?.Invoke()}");
            }
        }

        private static MemoryStream create19ZzArchive()
        {
            var output = new MemoryStream();

            using (var source = TestResources.OpenResource("Archives/19ZZ-Aspire.osz"))
                source.CopyTo(output);

            output.Position = 0;
            return output;
        }

        private Func<Player> playToResults()
        {
            var player = playToCompletion();
            AddUntilStep("wait for results", () => (Game.ScreenStack.CurrentScreen as ResultsScreen)?.IsLoaded == true);
            return player;
        }

        private Func<Player> playToCompletion()
        {
            Player? player = null;

            IWorkingBeatmap beatmap() => Game.Beatmap.Value;

            PushAndConfirm(() => new SoloSongSelect());

            AddStep("import beatmap", () => BeatmapImportHelper.LoadQuickOszIntoOsu(Game).WaitSafely());

            AddUntilStep("wait for selected", () => !Game.Beatmap.IsDefault);

            AddStep("set mods", () => Game.SelectedMods.Value = new Mod[] { new OsuModNoFail(), new OsuModDoubleTime { SpeedChange = { Value = 2 } } });

            pushEnter();

            AddUntilStep("wait for player", () =>
            {
                DismissAnyNotifications();
                return (player = Game.ScreenStack.CurrentScreen as Player) != null;
            });

            AddUntilStep("wait for track playing", () => beatmap().Track.IsRunning);
            AddStep("seek to near end", () => player.ChildrenOfType<GameplayClockContainer>().First().Seek(beatmap().Beatmap.HitObjects[^1].StartTime - 1000));
            AddUntilStep("wait for complete", () => player?.GameplayState.HasPassed, () => Is.True);

            return () => player!;
        }

        private void waitForScreen<T>() where T : OsuScreen =>
            AddUntilStep($"Wait for {typeof(T).ReadableName()}", () => Game.ScreenStack.CurrentScreen is T screen && screen.IsLoaded);

        private void pushEnter() =>
            AddStep("Press enter", () => InputManager.Key(Key.Enter));

        private void pushEscape() =>
            AddStep("Press escape", () => InputManager.Key(Key.Escape));
    }
}
