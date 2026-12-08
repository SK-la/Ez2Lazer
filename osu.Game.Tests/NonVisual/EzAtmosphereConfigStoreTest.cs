// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;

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
            atmosphere.PlayfieldEffect.Value = AtmosphereEffect.UnderwaterLightCurtain;
            atmosphere.PlayfieldAnimationSpeed.Value = 2.5;
            atmosphere.OvercastRainWind.Value = -3.25;
            atmosphere.UnderwaterLightCurtainSway.Value = 0.65;
            store.Save();

            AtmosphereConfig loaded = new EzConfigStore(storage).Atmosphere;

            Assert.That(loaded.BackgroundEffect.Value, Is.EqualTo(AtmosphereEffect.OvercastRain));
            Assert.That(loaded.BackgroundIntensity.Value, Is.EqualTo(0.35).Within(0.001));
            Assert.That(loaded.MainMenuAtmosphereEnabled.Value, Is.False);
            Assert.That(loaded.PlayfieldEffect.Value, Is.EqualTo(AtmosphereEffect.UnderwaterLightCurtain));
            Assert.That(loaded.PlayfieldAnimationSpeed.Value, Is.EqualTo(2.5).Within(0.001));
            Assert.That(loaded.OvercastRainWind.Value, Is.EqualTo(-3.25).Within(0.001));
            Assert.That(loaded.UnderwaterLightCurtainSway.Value, Is.EqualTo(0.65).Within(0.001));
        }

        [Test]
        public void TestMissingFileUsesDefaults()
        {
            using var storage = new TemporaryNativeStorage("ez-atmosphere-config-missing");
            AtmosphereConfig atmosphere = new EzConfigStore(storage).Atmosphere;

            Assert.That(atmosphere.BackgroundEffect.Value, Is.EqualTo(AtmosphereEffect.None));
            Assert.That(atmosphere.BackgroundIntensity.Value, Is.EqualTo(1));
            Assert.That(atmosphere.MainMenuAtmosphereEnabled.Value, Is.True);
            Assert.That(atmosphere.PlayfieldEffect.Value, Is.EqualTo(AtmosphereEffect.None));
        }
    }
}
