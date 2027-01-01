// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.Screens.Backgrounds;
using AtmosphereEffect = osu.Game.EzOsuGame.Configuration.AtmosphereEffect;
using FrameworkAtmosphereEffect = osu.Framework.Graphics.Containers.AtmosphereEffect;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzAtmosphereConfigStoreTest
    {
        [Test]
        public void TestRoundTripsAtmosphereSettings()
        {
            using var storage = new TemporaryNativeStorage("ez-atmosphere-config");
            var store = new EzConfigStore(storage);
            var atmosphere = store.Atmosphere;

            atmosphere.BackgroundEffect.Value = AtmosphereEffect.OvercastRain;
            atmosphere.BackgroundIntensity.Value = 0.35;
            atmosphere.MainMenuAtmosphereEnabled.Value = false;
            atmosphere.GameplayBackgroundAtmosphereEnabled.Value = true;
            atmosphere.PlayfieldEffect.Value = AtmosphereEffect.UnderwaterLightCurtain;
            atmosphere.PlayfieldAnimationSpeed.Value = 2.5;
            atmosphere.OvercastRainWind.Value = -3.25;
            atmosphere.UnderwaterLightCurtainSway.Value = 0.65;
            atmosphere.RisingParticlesDensity.Value = 0.55;
            atmosphere.RisingParticlesMinSize.Value = 2.5;
            atmosphere.RisingParticlesMaxSize.Value = 5.5;
            atmosphere.RisingParticlesBaseColour.Value = Colour4.FromHex("#7ACD88E6");
            atmosphere.FirefliesDensity.Value = 0.8;
            atmosphere.FirefliesBaseColour.Value = Colour4.FromHex("#FFE070FF");
            atmosphere.RainOnWaterRippleSize.Value = 72;
            atmosphere.RainOnWaterRefractionStrength.Value = 0.62;
            atmosphere.BlackHoleRadius.Value = 180;
            atmosphere.BlackHoleDiskWidth.Value = 38;
            atmosphere.BlackHoleDiskBrightness.Value = 2.2;
            atmosphere.BlackHoleLensingStrength.Value = 1.3;
            atmosphere.BlackHoleCentreX.Value = 0.35;
            atmosphere.BlackHoleCentreY.Value = 0.7;
            atmosphere.BlackHoleAccretionDiskEnabled.Value = false;
            store.Save();

            AtmosphereConfig loaded = new EzConfigStore(storage).Atmosphere;

            Assert.That(loaded.BackgroundEffect.Value, Is.EqualTo(AtmosphereEffect.OvercastRain));
            Assert.That(loaded.BackgroundIntensity.Value, Is.EqualTo(0.35).Within(0.001));
            Assert.That(loaded.MainMenuAtmosphereEnabled.Value, Is.False);
            Assert.That(loaded.GameplayBackgroundAtmosphereEnabled.Value, Is.True);
            Assert.That(loaded.PlayfieldEffect.Value, Is.EqualTo(AtmosphereEffect.UnderwaterLightCurtain));
            Assert.That(loaded.PlayfieldAnimationSpeed.Value, Is.EqualTo(2.5).Within(0.001));
            Assert.That(loaded.OvercastRainWind.Value, Is.EqualTo(-3.25).Within(0.001));
            Assert.That(loaded.UnderwaterLightCurtainSway.Value, Is.EqualTo(0.65).Within(0.001));
            Assert.That(loaded.RisingParticlesDensity.Value, Is.EqualTo(0.55).Within(0.001));
            Assert.That(loaded.RisingParticlesMinSize.Value, Is.EqualTo(2.5).Within(0.001));
            Assert.That(loaded.RisingParticlesMaxSize.Value, Is.EqualTo(5.5).Within(0.001));
            Assert.That(loaded.RisingParticlesBaseColour.Value.ToHex(), Is.EqualTo("#7ACD88E6"));
            Assert.That(loaded.FirefliesDensity.Value, Is.EqualTo(0.8).Within(0.001));
            Assert.That(loaded.FirefliesBaseColour.Value.ToHex(), Is.EqualTo("#FFE070"));
            Assert.That(loaded.RainOnWaterRippleSize.Value, Is.EqualTo(72).Within(0.001));
            Assert.That(loaded.RainOnWaterRefractionStrength.Value, Is.EqualTo(0.62).Within(0.001));
            Assert.That(loaded.BlackHoleRadius.Value, Is.EqualTo(180).Within(0.001));
            Assert.That(loaded.BlackHoleDiskWidth.Value, Is.EqualTo(38).Within(0.001));
            Assert.That(loaded.BlackHoleDiskBrightness.Value, Is.EqualTo(2.2).Within(0.001));
            Assert.That(loaded.BlackHoleLensingStrength.Value, Is.EqualTo(1.3).Within(0.001));
            Assert.That(loaded.BlackHoleCentreX.Value, Is.EqualTo(0.35).Within(0.001));
            Assert.That(loaded.BlackHoleCentreY.Value, Is.EqualTo(0.7).Within(0.001));
            Assert.That(loaded.BlackHoleAccretionDiskEnabled.Value, Is.False);
        }

        [TestCase(AtmosphereEffect.RisingParticles)]
        [TestCase(AtmosphereEffect.Fireflies)]
        [TestCase(AtmosphereEffect.RainOnWater)]
        [TestCase(AtmosphereEffect.BlackHole)]
        public void TestRoundTripsNewEffect(AtmosphereEffect effect)
        {
            using var storage = new TemporaryNativeStorage($"ez-atmosphere-effect-{effect}");
            var store = new EzConfigStore(storage);
            store.Atmosphere.BackgroundEffect.Value = effect;
            store.Save();

            Assert.That(new EzConfigStore(storage).Atmosphere.BackgroundEffect.Value, Is.EqualTo(effect));
        }

        [Test]
        public void TestBlackHoleSettingsReachFrameworkContainer()
        {
            var atmosphere = new AtmosphereConfig
            {
                BackgroundEffect =
                {
                    Value = AtmosphereEffect.BlackHole,
                },
                BlackHoleRadius =
                {
                    Value = 190,
                },
                BlackHoleDiskWidth =
                {
                    Value = 42,
                },
                BlackHoleDiskBrightness =
                {
                    Value = 2.1,
                },
                BlackHoleLensingStrength =
                {
                    Value = 1.2,
                },
                BlackHoleCentreX =
                {
                    Value = 0.3,
                },
                BlackHoleCentreY =
                {
                    Value = 0.65,
                },
                BlackHoleAccretionDiskEnabled =
                {
                    Value = false,
                },
            };

            var container = new AtmosphereEffectContainer();

            using var binding = new AtmosphereEffectSettingsBinding(container, atmosphere, AtmosphereConfigScope.Background);

            Assert.That(container.Effect, Is.EqualTo(FrameworkAtmosphereEffect.BlackHole));
            Assert.That(container.BlackHole, Is.EqualTo(new BlackHoleSettings(190, 42, 2.1f, 1.2f, 0.3f, 0.65f, false)));

            atmosphere.BlackHoleRadius.Value = 220;
            atmosphere.BlackHoleAccretionDiskEnabled.Value = true;

            Assert.That(container.BlackHole.Radius, Is.EqualTo(220));
            Assert.That(container.BlackHole.AccretionDiskEnabled, Is.True);
        }

        [Test]
        public void TestParticleSizeSettingsStayOrdered()
        {
            var atmosphere = new AtmosphereConfig
            {
                RisingParticlesMinSize =
                {
                    Value = 10,
                },
            };

            Assert.That(atmosphere.RisingParticlesMaxSize.Value, Is.EqualTo(10));

            atmosphere.RisingParticlesMaxSize.Value = 2;
            Assert.That(atmosphere.RisingParticlesMinSize.Value, Is.EqualTo(2));
        }

        [Test]
        public void TestMissingFileUsesDefaults()
        {
            using var storage = new TemporaryNativeStorage("ez-atmosphere-config-missing");
            AtmosphereConfig atmosphere = new EzConfigStore(storage).Atmosphere;

            Assert.That(atmosphere.BackgroundEffect.Value, Is.EqualTo(AtmosphereEffect.RisingParticles));
            Assert.That(atmosphere.BackgroundIntensity.Value, Is.EqualTo(1));
            Assert.That(atmosphere.MainMenuAtmosphereEnabled.Value, Is.True);
            Assert.That(atmosphere.PlayfieldEffect.Value, Is.EqualTo(AtmosphereEffect.RisingParticles));
            Assert.That(atmosphere.RisingParticlesDensity.Value, Is.EqualTo(0.35));
            Assert.That(atmosphere.FirefliesDensity.Value, Is.EqualTo(0.15));
            Assert.That(atmosphere.RainOnWaterDensity.Value, Is.EqualTo(0.35));
            Assert.That(atmosphere.BlackHoleRadius.Value, Is.EqualTo(120));
            Assert.That(atmosphere.BlackHoleDiskWidth.Value, Is.EqualTo(24));
            Assert.That(atmosphere.BlackHoleDiskBrightness.Value, Is.EqualTo(1.4));
            Assert.That(atmosphere.BlackHoleLensingStrength.Value, Is.EqualTo(0.6));
            Assert.That(atmosphere.BlackHoleAccretionDiskEnabled.Value, Is.True);
        }

        [Test]
        public void TestGameplayBackgroundAtmosphereToggle()
        {
            var atmosphere = new AtmosphereConfig
            {
                BackgroundEffect =
                {
                    Value = AtmosphereEffect.Fireflies,
                },
            };
            var container = new AtmosphereEffectContainer();

            using var binding = new AtmosphereEffectSettingsBinding(
                container,
                atmosphere,
                AtmosphereConfigScope.Background,
                observeGameplayToggle: true);

            Assert.That(container.Effect, Is.EqualTo(FrameworkAtmosphereEffect.None));

            atmosphere.GameplayBackgroundAtmosphereEnabled.Value = true;

            Assert.That(container.Effect, Is.EqualTo(FrameworkAtmosphereEffect.Fireflies));

            atmosphere.MainMenuAtmosphereEnabled.Value = false;

            Assert.That(container.Effect, Is.EqualTo(FrameworkAtmosphereEffect.Fireflies));
        }

        [Test]
        public void TestBeatmapBackgroundAtmosphereUsageAffectsEquality()
        {
            var songSelectBackground = new BackgroundScreenBeatmap(null, BackgroundAtmosphereUsage.SongSelect);
            var gameplayBackground = new BackgroundScreenBeatmap(null, BackgroundAtmosphereUsage.Gameplay);
            var sameUsageBackground = new BackgroundScreenBeatmap(null, BackgroundAtmosphereUsage.Gameplay);

            Assert.That(songSelectBackground.Equals(gameplayBackground), Is.False);
            Assert.That(gameplayBackground.Equals(sameUsageBackground), Is.True);
        }
    }
}
