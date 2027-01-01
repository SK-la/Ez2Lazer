// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Game.EzOsuGame.HUD;
using osu.Game.EzOsuGame.Layout;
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
            typeof(BmsChartAnalysisPanel),
        };

        private static readonly Type[] dedicated_hud_component_types =
        {
            typeof(BmsScoreDataHudComponent),
            typeof(BmsGradeLampHudComponent),
            typeof(BmsScoreLeaderboardHudComponent),
            typeof(BmsSkillAxisHudComponent),
            typeof(BmsSongListHudComponent),
            typeof(BmsSongHeaderHudComponent),
            typeof(BmsBottomControlHudComponent),
            typeof(BmsSearchHudComponent),
            typeof(BmsSongSelectTitleHudComponent),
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
        [TestCase(typeof(BmsChartAnalysisPanel))]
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
        public void TestDedicatedHudComponentsDeclareTightBoundsAndSurviveSerialisation()
        {
            foreach (Type type in dedicated_hud_component_types)
            {
                var instance = (Drawable)Activator.CreateInstance(type)!;

                Assert.Multiple(() =>
                {
                    Assert.That(instance.Width, Is.GreaterThan(0), $"{type.Name} Width should be positive");
                    Assert.That(instance.Height, Is.GreaterThan(0), $"{type.Name} Height should be positive");
                    Assert.That(instance.Margin, Is.EqualTo(new MarginPadding()), $"{type.Name} should use Position rather than Margin");

                    // No dedicated region should wrap the full screen (1.0 x 1.0 relative).
                    if (instance.RelativeSizeAxes == Axes.Both)
                    {
                        Assert.That(instance.Width < 1f || instance.Height < 1f, Is.True,
                            $"{type.Name} should not span the entire screen");
                    }

                    // RelativeSizeAxes is not serialised by SerialisedDrawableInfo, so a round-tripped instance
                    // must preserve its constructor-declared RelativeSizeAxes and tight dimensions.
                    var serialised = instance.CreateSerialisedInfo();
                    var restored = serialised.CreateInstance();

                    Assert.That(restored.RelativeSizeAxes, Is.EqualTo(instance.RelativeSizeAxes), $"{type.Name} RelativeSizeAxes");
                    Assert.That(restored.Size, Is.EqualTo(instance.Size), $"{type.Name} Size");
                    Assert.That(restored.Anchor, Is.EqualTo(instance.Anchor), $"{type.Name} Anchor");
                    Assert.That(restored.Origin, Is.EqualTo(instance.Origin), $"{type.Name} Origin");
                    Assert.That(restored.Position, Is.EqualTo(instance.Position), $"{type.Name} Position");
                });
            }
        }

        [Test]
        public void TestDedicatedSongListAndTitleRegionsAreTight()
        {
            var list = new BmsSongListHudComponent();
            var title = new BmsSongSelectTitleHudComponent();

            Assert.Multiple(() =>
            {
                Assert.That(list.RelativeSizeAxes, Is.EqualTo(Axes.Both));
                Assert.That(list.Width, Is.LessThan(0.5f));
                Assert.That(list.Height, Is.LessThan(0.9f));

                Assert.That(title.RelativeSizeAxes, Is.EqualTo(Axes.X));
                Assert.That(title.Width, Is.LessThan(0.6f));
                Assert.That(title.Height, Is.LessThanOrEqualTo(80f));
            });
        }

        [Test]
        public void TestSharedRadarComponentIsUnifiedEzHudRadarPanel()
        {
            var panel = new EzHUDRadarPanel();
            Assert.That(panel, Is.InstanceOf<ISerialisableDrawable>());
            Assert.That(panel.RadarDisplayMode, Is.Not.Null);
        }

        [Test]
        public void TestDedicatedSongSelectRegistersGenericTitleWedgeAndChartPreviewHuds()
        {
            var wedge = new EzHUDBeatmapTitleWedge();
            var preview = new EzHUDChartPreview();

            Assert.Multiple(() =>
            {
                Assert.That(wedge, Is.InstanceOf<ISerialisableDrawable>());
                Assert.That(preview, Is.InstanceOf<ISerialisableDrawable>());
                Assert.That(wedge.LayoutTarget, Is.EqualTo(GlobalSkinnableContainers.SongSelect));
                Assert.That(preview.LayoutTarget, Is.EqualTo(GlobalSkinnableContainers.SongSelect));
            });
        }
    }
}

