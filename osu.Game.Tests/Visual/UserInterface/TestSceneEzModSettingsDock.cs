// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Overlays.Preview;
using osu.Game.Overlays.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Tests.Visual.UserInterface
{
    [TestFixture]
    public partial class TestSceneEzModSettingsDock : OsuTestScene
    {
        private readonly Bindable<IReadOnlyList<Mod>> mods = new Bindable<IReadOnlyList<Mod>>();
        private EzModSettingsDock dock = null!;

        [Test]
        public void TestBackgroundModChangesRebuildOnUpdateThread()
        {
            AddStep("create settings dock", () =>
            {
                mods.Value = [];
                Child = dock = new EzModSettingsDock
                {
                    RelativeSizeAxes = Axes.Y,
                    Mods = mods,
                };
            });

            AddUntilStep("wait for dock to load", () => dock.IsLoaded);
            AddStep("add mod from background thread", () =>
                Task.Run(() => mods.Value = new Mod[] { new OsuModDoubleTime() }).GetAwaiter().GetResult());
            AddUntilStep("settings section appears", () => dock.ChildrenOfType<ModCustomisationSection>().Count() == 1);
            AddStep("remove mod from background thread", () =>
                Task.Run(() => mods.Value = []).GetAwaiter().GetResult());
            AddUntilStep("settings section disappears", () => !dock.ChildrenOfType<ModCustomisationSection>().Any());
        }
    }
}
