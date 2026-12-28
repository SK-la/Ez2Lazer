// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.UserInterface;
using osu.Game.Rulesets.BMS.UI.BmsSongSelect;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BMS.Tests.BmsSongSelect
{
    [TestFixture]
    public class BmsSongSelectHudComponentsTest
    {
        private static readonly Type[] hud_component_types =
        {
            typeof(BmsScoreDataPanel),
            typeof(BmsGradeLampPanel),
            typeof(BmsScoreLeaderboardPanel),
            typeof(BmsNotesRadarPanel),
        };

        [Test]
        public void TestHudComponentsDiscoverableBySkinSystem()
        {
            var available = SerialisedDrawableInfo.GetAllAvailableDrawables(new BMSRuleset().RulesetInfo);

            foreach (Type type in hud_component_types)
                Assert.That(available, Does.Contain(type), $"{type.Name} should be discovered as a BMS ISerialisableDrawable");
        }

        [TestCase(typeof(BmsScoreDataPanel))]
        [TestCase(typeof(BmsGradeLampPanel))]
        [TestCase(typeof(BmsScoreLeaderboardPanel))]
        [TestCase(typeof(BmsNotesRadarPanel))]
        public void TestHudComponentContractAndDefaultSize(Type type)
        {
            var instance = (Drawable)Activator.CreateInstance(type)!;

            Assert.Multiple(() =>
            {
                Assert.That(instance, Is.InstanceOf<ISerialisableDrawable>());
                Assert.That(instance, Is.InstanceOf<IEzSceneHudComponent>());

                var sceneHud = (IEzSceneHudComponent)instance;
                Assert.That(sceneHud.LayoutTarget, Is.EqualTo(GlobalSkinnableContainers.SongSelect));

                var serialisable = (ISerialisableDrawable)instance;
                Assert.That(serialisable.CanBePlaced(Array.Empty<ISerialisableDrawable>()), Is.True);
                Assert.That(serialisable.CanBePlaced(new[] { serialisable }), Is.False);

                Assert.That(instance.Width, Is.GreaterThan(0));
                Assert.That(instance.Height, Is.GreaterThan(0));
            });
        }

        [Test]
        public void TestNotesRadarReusesExistingEzRadarChart()
        {
            var panel = new BmsNotesRadarPanel();
            var chart = panel.ChildrenOfType<EzRadarChart>().SingleOrDefault();

            Assert.That(chart, Is.Not.Null);
            Assert.That(chart!.AxisCount, Is.EqualTo(BmsNotesRadarSummary.AXIS_LABELS.Count));
        }
    }
}
