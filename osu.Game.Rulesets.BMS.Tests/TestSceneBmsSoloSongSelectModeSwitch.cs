// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.EzOsuGame.Overlays;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Rulesets.Mania;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Select;
using osu.Game.Tests.Visual;
using osuTK.Input;

namespace osu.Game.Rulesets.BMS.Tests
{
    public partial class TestSceneBmsSoloSongSelectModeSwitch : OsuGameTestScene
    {
        [Test]
        public void TestSwitchingToBmsUsesBmsSoloSongSelect()
        {
            AddStep("select mania", () => Game.Ruleset.Value = new ManiaRuleset().RulesetInfo);
            AddStep("open solo song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("wait for standard solo song select", isStandardSoloSongSelectCurrent);

            AddStep("select BMS", () => Game.Ruleset.Value = new BMSRuleset().RulesetInfo);
            AddUntilStep("wait for BMS solo song select", () => Game.ScreenStack.CurrentScreen is BmsSoloSongSelect { IsLoaded: true });

            AddStep("switch back to mania", () => Game.Ruleset.Value = new ManiaRuleset().RulesetInfo);
            AddUntilStep("wait for standard solo song select to resume", isStandardSoloSongSelectCurrent);
        }

        [Test]
        public void TestOpeningSoloWithBmsAlreadySelectedUsesBmsSoloSongSelect()
        {
            AddStep("select BMS", () => Game.Ruleset.Value = new BMSRuleset().RulesetInfo);
            AddStep("open solo song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("wait for BMS solo song select", () => Game.ScreenStack.CurrentScreen is BmsSoloSongSelect { IsLoaded: true });

            AddStep("switch back to mania", () => Game.Ruleset.Value = new ManiaRuleset().RulesetInfo);
            AddUntilStep("wait for standard solo song select to resume", isStandardSoloSongSelectCurrent);
        }

        [Test]
        public void TestEscapeExitsRoutedBmsSoloSongSelect()
        {
            AddStep("select mania", () => Game.Ruleset.Value = new ManiaRuleset().RulesetInfo);
            AddStep("open solo song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("wait for standard solo song select", isStandardSoloSongSelectCurrent);

            AddStep("select BMS", () => Game.Ruleset.Value = new BMSRuleset().RulesetInfo);
            AddUntilStep("wait for BMS solo song select", () => Game.ScreenStack.CurrentScreen is BmsSoloSongSelect { IsLoaded: true });

            AddStep("press escape", () => InputManager.Key(Key.Escape));
            AddUntilStep("return to main menu", () => Game.ScreenStack.CurrentScreen is MainMenu);
        }

        [Test]
        public void TestFooterBackExitsRoutedBmsSoloSongSelect()
        {
            AddStep("select mania", () => Game.Ruleset.Value = new ManiaRuleset().RulesetInfo);
            AddStep("open solo song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("wait for standard solo song select", isStandardSoloSongSelectCurrent);

            AddStep("select BMS", () => Game.Ruleset.Value = new BMSRuleset().RulesetInfo);
            AddUntilStep("wait for BMS solo song select", () => Game.ScreenStack.CurrentScreen is BmsSoloSongSelect { IsLoaded: true });

            AddStep("press footer back", () => Game.ChildrenOfType<ScreenBackButton>().Single().TriggerClickWithSound());
            AddUntilStep("return to main menu", () => Game.ScreenStack.CurrentScreen is MainMenu);
        }

        [Test]
        public void TestBmsPreviewTimelineFollowsAndSeeksPlaybackSource()
        {
            EzBeatmapPreviewOverlay? overlay = null;
            var source = new TestExternalPreviewPlaybackSource
            {
                CurrentTime = 2500,
                EndTime = 10_000,
                IsRunning = true,
            };

            AddStep("select BMS", () => Game.Ruleset.Value = new BMSRuleset().RulesetInfo);
            AddStep("open solo song select", () => Game.ScreenStack.Push(new SoloSongSelect()));
            AddUntilStep("wait for BMS solo song select", () => Game.ScreenStack.CurrentScreen is BmsSoloSongSelect { IsLoaded: true });

            AddStep("connect external preview source", () =>
            {
                var screen = (BmsSoloSongSelect)Game.ScreenStack.CurrentScreen!;
                overlay = screen.ChildrenOfType<EzBeatmapPreviewOverlay>().Single();
                overlay.SetExternalPlaybackSource(source);
                overlay.Toggle();
            });

            AddUntilStep("wait for preview overlay to expand", () => overlay!.ExpandedState.Value);
            AddUntilStep("progress follows external playback", () => Math.Abs(getTimeline(overlay!).Current.Value - source.CurrentTime) < 0.5);

            AddStep("advance playback source", () => source.CurrentTime = 4000);
            AddUntilStep("progress follows updated playback", () => Math.Abs(getTimeline(overlay!).Current.Value - source.CurrentTime) < 0.5);

            AddStep("seek preview timeline", () => getTimeline(overlay!).OnSeek?.Invoke(7500));
            AddAssert("seek reaches external playback source", () => source.LastSeekTime, () => Is.EqualTo(7500));
        }

        private static ProgressBar getTimeline(EzBeatmapPreviewOverlay overlay) => overlay.ChildrenOfType<ProgressBar>().Single();

        private bool isStandardSoloSongSelectCurrent()
        {
            return Game.ScreenStack.CurrentScreen is SoloSongSelect select
                   && select.GetType() == typeof(SoloSongSelect)
                   && select.IsLoaded;
        }

        private sealed class TestExternalPreviewPlaybackSource : IExternalPreviewPlaybackSource
        {
            public double CurrentTime { get; set; }

            public double EndTime { get; init; }

            public bool IsRunning { get; set; }

            public double LastSeekTime { get; private set; }

            public void Seek(double time)
            {
                CurrentTime = LastSeekTime = time;
            }

            public void Restart() => Seek(0);

            public void SetPlaying(bool playing) => IsRunning = playing;
        }
    }
}
