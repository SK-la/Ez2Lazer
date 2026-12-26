// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.BMS.UI.SongSelect;
using osu.Game.Rulesets.Mania;
using osu.Game.Screens.Select;
using osu.Game.Tests.Visual;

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

        private bool isStandardSoloSongSelectCurrent()
        {
            return Game.ScreenStack.CurrentScreen is SoloSongSelect select
                   && select.GetType() == typeof(SoloSongSelect)
                   && select.IsLoaded;
        }
    }
}
