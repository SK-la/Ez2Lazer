// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;
using osu.Framework.Graphics;

namespace osu.Game.EzOsuGame.Configuration
{
    public enum AtmosphereEffect
    {
        None,
        DesertHeat,
        Underwater,
        OvercastRain,
        UnderwaterLightCurtain,
        RisingParticles,
        Fireflies,
        RainOnWater,
        BlackHole,
    }

    public sealed class AtmosphereConfig
    {
        public const string FILENAME = "Atmosphere.json";

        public Bindable<AtmosphereEffect> BackgroundEffect { get; } = new Bindable<AtmosphereEffect>(AtmosphereEffect.RisingParticles);

        public BindableNumber<double> BackgroundIntensity { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public Bindable<bool> MainMenuAtmosphereEnabled { get; } = new Bindable<bool>(true);

        public Bindable<bool> GameplayBackgroundAtmosphereEnabled { get; } = new Bindable<bool>();

        public BindableNumber<double> BackgroundAnimationSpeed { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 10,
        };

        public Bindable<AtmosphereEffect> PlayfieldEffect { get; } = new Bindable<AtmosphereEffect>(AtmosphereEffect.RisingParticles);

        public BindableNumber<double> PlayfieldIntensity { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> PlayfieldAnimationSpeed { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 10,
        };

        public BindableNumber<double> DesertHeatAmplitude { get; } = new BindableDouble(4)
        {
            MinValue = 0,
            MaxValue = 32,
        };

        public BindableNumber<double> DesertHeatScale { get; } = new BindableDouble(0.5)
        {
            MinValue = 0,
            MaxValue = 8,
        };

        public BindableNumber<double> DesertHeatTint { get; } = new BindableDouble(0.15)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> UnderwaterScale { get; } = new BindableDouble(0.1)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> UnderwaterBrightness { get; } = new BindableDouble(0.65)
        {
            MinValue = 0,
            MaxValue = 2,
        };

        public BindableNumber<double> UnderwaterTint { get; } = new BindableDouble(0.2)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> OvercastRainDensity { get; } = new BindableDouble(0.2)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> OvercastRainWind { get; } = new BindableDouble(4.5)
        {
            MinValue = -10,
            MaxValue = 10,
        };

        public BindableNumber<double> OvercastRainCloudiness { get; } = new BindableDouble(0.4)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> UnderwaterLightCurtainScale { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 8,
        };

        public BindableNumber<double> UnderwaterLightCurtainBrightness { get; } = new BindableDouble(0.5)
        {
            MinValue = 0,
            MaxValue = 2,
        };

        public BindableNumber<double> UnderwaterLightCurtainFalloff { get; } = new BindableDouble(2)
        {
            MinValue = 0.1,
            MaxValue = 8,
        };

        public BindableNumber<double> UnderwaterLightCurtainSway { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> RisingParticlesDensity { get; } = new BindableDouble(0.35)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> RisingParticlesSwayAmplitude { get; } = new BindableDouble(16)
        {
            MinValue = 0,
            MaxValue = 32,
        };

        public BindableNumber<double> RisingParticlesMinSize { get; } = new BindableDouble(1)
        {
            MinValue = 0.5,
            MaxValue = 32,
        };

        public BindableNumber<double> RisingParticlesMaxSize { get; } = new BindableDouble(3.5)
        {
            MinValue = 0.5,
            MaxValue = 32,
        };

        public BindableNumber<double> RisingParticlesBreathingAmplitude { get; } = new BindableDouble(0.3)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableColour4 RisingParticlesBaseColour { get; } = new BindableColour4(new Colour4(0.65f, 0.9f, 0.72f, 0.8f));

        public BindableNumber<double> RisingParticlesColourVariation { get; } = new BindableDouble(0.15)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> FirefliesDensity { get; } = new BindableDouble(0.15)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> FirefliesMovementRadius { get; } = new BindableDouble(24)
        {
            MinValue = 0,
            MaxValue = 32,
        };

        public BindableNumber<double> FirefliesMinSize { get; } = new BindableDouble(1)
        {
            MinValue = 0.5,
            MaxValue = 32,
        };

        public BindableNumber<double> FirefliesMaxSize { get; } = new BindableDouble(3.5)
        {
            MinValue = 0.5,
            MaxValue = 32,
        };

        public BindableNumber<double> FirefliesBreathingAmplitude { get; } = new BindableDouble(0.7)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableColour4 FirefliesBaseColour { get; } = new BindableColour4(new Colour4(0.95f, 1, 0.45f, 1));

        public BindableNumber<double> FirefliesColourVariation { get; } = new BindableDouble(0.2)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> RainOnWaterDensity { get; } = new BindableDouble(0.35)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> RainOnWaterRippleSize { get; } = new BindableDouble(60)
        {
            MinValue = 1,
            MaxValue = 80,
        };

        public BindableNumber<double> RainOnWaterRefractionStrength { get; } = new BindableDouble(0.35)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> BlackHoleRadius { get; } = new BindableDouble(120)
        {
            MinValue = 0,
            MaxValue = 300,
        };

        public BindableNumber<double> BlackHoleDiskWidth { get; } = new BindableDouble(24)
        {
            MinValue = 0,
            MaxValue = 100,
        };

        public BindableNumber<double> BlackHoleDiskBrightness { get; } = new BindableDouble(1.4)
        {
            MinValue = 0,
            MaxValue = 3,
        };

        public BindableNumber<double> BlackHoleLensingStrength { get; } = new BindableDouble(0.6)
        {
            MinValue = 0,
            MaxValue = 2,
        };

        public BindableNumber<double> BlackHoleCentreX { get; } = new BindableDouble(0.5)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> BlackHoleCentreY { get; } = new BindableDouble(0.5)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public Bindable<bool> BlackHoleAccretionDiskEnabled { get; } = new Bindable<bool>(true);

        internal event Action? Changed;

        public AtmosphereConfig()
        {
            bindParticleSizeRange(RisingParticlesMinSize, RisingParticlesMaxSize);
            bindParticleSizeRange(FirefliesMinSize, FirefliesMaxSize);

            bind(BackgroundEffect);
            bind(BackgroundIntensity);
            bind(MainMenuAtmosphereEnabled);
            bind(GameplayBackgroundAtmosphereEnabled);
            bind(BackgroundAnimationSpeed);
            bind(PlayfieldEffect);
            bind(PlayfieldIntensity);
            bind(PlayfieldAnimationSpeed);
            bind(DesertHeatAmplitude);
            bind(DesertHeatScale);
            bind(DesertHeatTint);
            bind(UnderwaterScale);
            bind(UnderwaterBrightness);
            bind(UnderwaterTint);
            bind(OvercastRainDensity);
            bind(OvercastRainWind);
            bind(OvercastRainCloudiness);
            bind(UnderwaterLightCurtainScale);
            bind(UnderwaterLightCurtainBrightness);
            bind(UnderwaterLightCurtainFalloff);
            bind(UnderwaterLightCurtainSway);
            bind(RisingParticlesDensity);
            bind(RisingParticlesSwayAmplitude);
            bind(RisingParticlesMinSize);
            bind(RisingParticlesMaxSize);
            bind(RisingParticlesBreathingAmplitude);
            bind(RisingParticlesBaseColour);
            bind(RisingParticlesColourVariation);
            bind(FirefliesDensity);
            bind(FirefliesMovementRadius);
            bind(FirefliesMinSize);
            bind(FirefliesMaxSize);
            bind(FirefliesBreathingAmplitude);
            bind(FirefliesBaseColour);
            bind(FirefliesColourVariation);
            bind(RainOnWaterDensity);
            bind(RainOnWaterRippleSize);
            bind(RainOnWaterRefractionStrength);
            bind(BlackHoleRadius);
            bind(BlackHoleDiskWidth);
            bind(BlackHoleDiskBrightness);
            bind(BlackHoleLensingStrength);
            bind(BlackHoleCentreX);
            bind(BlackHoleCentreY);
            bind(BlackHoleAccretionDiskEnabled);
        }

        internal void ApplyDocument(AtmosphereConfigDocument? document) => document?.ApplyTo(this);

        private void bind<T>(Bindable<T> bindable) =>
            bindable.BindValueChanged(_ => Changed?.Invoke(), false);

        private void bind(BindableNumber<double> bindable)
        {
            bindable.Precision = 0.01;
            bind<double>(bindable);
        }

        private static void bindParticleSizeRange(BindableNumber<double> minSize, BindableNumber<double> maxSize)
        {
            minSize.BindValueChanged(change =>
            {
                if (change.NewValue > maxSize.Value)
                    maxSize.Value = change.NewValue;
            }, false);

            maxSize.BindValueChanged(change =>
            {
                if (change.NewValue < minSize.Value)
                    minSize.Value = change.NewValue;
            }, false);
        }
    }

    internal sealed class AtmosphereConfigDocument
    {
        public string? BackgroundEffect { get; set; }

        public double? BackgroundIntensity { get; set; }

        public bool? MainMenuAtmosphereEnabled { get; set; }

        public bool? GameplayBackgroundAtmosphereEnabled { get; set; }

        public double? BackgroundAnimationSpeed { get; set; }

        public string? PlayfieldEffect { get; set; }

        public double? PlayfieldIntensity { get; set; }

        public double? PlayfieldAnimationSpeed { get; set; }

        public double? DesertHeatAmplitude { get; set; }

        public double? DesertHeatScale { get; set; }

        public double? DesertHeatTint { get; set; }

        public double? UnderwaterScale { get; set; }

        public double? UnderwaterBrightness { get; set; }

        public double? UnderwaterTint { get; set; }

        public double? OvercastRainDensity { get; set; }

        public double? OvercastRainWind { get; set; }

        public double? OvercastRainCloudiness { get; set; }

        public double? UnderwaterLightCurtainScale { get; set; }

        public double? UnderwaterLightCurtainBrightness { get; set; }

        public double? UnderwaterLightCurtainFalloff { get; set; }

        public double? UnderwaterLightCurtainSway { get; set; }

        public double? RisingParticlesDensity { get; set; }

        public double? RisingParticlesSwayAmplitude { get; set; }

        public double? RisingParticlesMinSize { get; set; }

        public double? RisingParticlesMaxSize { get; set; }

        public double? RisingParticlesBreathingAmplitude { get; set; }

        public string? RisingParticlesBaseColour { get; set; }

        public double? RisingParticlesColourVariation { get; set; }

        public double? FirefliesDensity { get; set; }

        public double? FirefliesMovementRadius { get; set; }

        public double? FirefliesMinSize { get; set; }

        public double? FirefliesMaxSize { get; set; }

        public double? FirefliesBreathingAmplitude { get; set; }

        public string? FirefliesBaseColour { get; set; }

        public double? FirefliesColourVariation { get; set; }

        public double? RainOnWaterDensity { get; set; }

        public double? RainOnWaterRippleSize { get; set; }

        public double? RainOnWaterRefractionStrength { get; set; }

        public double? BlackHoleRadius { get; set; }

        public double? BlackHoleDiskWidth { get; set; }

        public double? BlackHoleDiskBrightness { get; set; }

        public double? BlackHoleLensingStrength { get; set; }

        public double? BlackHoleCentreX { get; set; }

        public double? BlackHoleCentreY { get; set; }

        public bool? BlackHoleAccretionDiskEnabled { get; set; }

        public static AtmosphereConfigDocument From(AtmosphereConfig config) => new AtmosphereConfigDocument
        {
            BackgroundEffect = config.BackgroundEffect.Value.ToString(),
            BackgroundIntensity = config.BackgroundIntensity.Value,
            MainMenuAtmosphereEnabled = config.MainMenuAtmosphereEnabled.Value,
            GameplayBackgroundAtmosphereEnabled = config.GameplayBackgroundAtmosphereEnabled.Value,
            BackgroundAnimationSpeed = config.BackgroundAnimationSpeed.Value,
            PlayfieldEffect = config.PlayfieldEffect.Value.ToString(),
            PlayfieldIntensity = config.PlayfieldIntensity.Value,
            PlayfieldAnimationSpeed = config.PlayfieldAnimationSpeed.Value,
            DesertHeatAmplitude = config.DesertHeatAmplitude.Value,
            DesertHeatScale = config.DesertHeatScale.Value,
            DesertHeatTint = config.DesertHeatTint.Value,
            UnderwaterScale = config.UnderwaterScale.Value,
            UnderwaterBrightness = config.UnderwaterBrightness.Value,
            UnderwaterTint = config.UnderwaterTint.Value,
            OvercastRainDensity = config.OvercastRainDensity.Value,
            OvercastRainWind = config.OvercastRainWind.Value,
            OvercastRainCloudiness = config.OvercastRainCloudiness.Value,
            UnderwaterLightCurtainScale = config.UnderwaterLightCurtainScale.Value,
            UnderwaterLightCurtainBrightness = config.UnderwaterLightCurtainBrightness.Value,
            UnderwaterLightCurtainFalloff = config.UnderwaterLightCurtainFalloff.Value,
            UnderwaterLightCurtainSway = config.UnderwaterLightCurtainSway.Value,
            RisingParticlesDensity = config.RisingParticlesDensity.Value,
            RisingParticlesSwayAmplitude = config.RisingParticlesSwayAmplitude.Value,
            RisingParticlesMinSize = config.RisingParticlesMinSize.Value,
            RisingParticlesMaxSize = config.RisingParticlesMaxSize.Value,
            RisingParticlesBreathingAmplitude = config.RisingParticlesBreathingAmplitude.Value,
            RisingParticlesBaseColour = config.RisingParticlesBaseColour.Value.ToHex(),
            RisingParticlesColourVariation = config.RisingParticlesColourVariation.Value,
            FirefliesDensity = config.FirefliesDensity.Value,
            FirefliesMovementRadius = config.FirefliesMovementRadius.Value,
            FirefliesMinSize = config.FirefliesMinSize.Value,
            FirefliesMaxSize = config.FirefliesMaxSize.Value,
            FirefliesBreathingAmplitude = config.FirefliesBreathingAmplitude.Value,
            FirefliesBaseColour = config.FirefliesBaseColour.Value.ToHex(),
            FirefliesColourVariation = config.FirefliesColourVariation.Value,
            RainOnWaterDensity = config.RainOnWaterDensity.Value,
            RainOnWaterRippleSize = config.RainOnWaterRippleSize.Value,
            RainOnWaterRefractionStrength = config.RainOnWaterRefractionStrength.Value,
            BlackHoleRadius = config.BlackHoleRadius.Value,
            BlackHoleDiskWidth = config.BlackHoleDiskWidth.Value,
            BlackHoleDiskBrightness = config.BlackHoleDiskBrightness.Value,
            BlackHoleLensingStrength = config.BlackHoleLensingStrength.Value,
            BlackHoleCentreX = config.BlackHoleCentreX.Value,
            BlackHoleCentreY = config.BlackHoleCentreY.Value,
            BlackHoleAccretionDiskEnabled = config.BlackHoleAccretionDiskEnabled.Value,
        };

        public void ApplyTo(AtmosphereConfig config)
        {
            config.BackgroundEffect.Value = parseEffect(BackgroundEffect);
            config.BackgroundIntensity.Value = BackgroundIntensity ?? config.BackgroundIntensity.Value;
            config.MainMenuAtmosphereEnabled.Value = MainMenuAtmosphereEnabled ?? config.MainMenuAtmosphereEnabled.Value;
            config.GameplayBackgroundAtmosphereEnabled.Value = GameplayBackgroundAtmosphereEnabled ?? config.GameplayBackgroundAtmosphereEnabled.Value;
            config.BackgroundAnimationSpeed.Value = BackgroundAnimationSpeed ?? config.BackgroundAnimationSpeed.Value;
            config.PlayfieldEffect.Value = parseEffect(PlayfieldEffect);
            config.PlayfieldIntensity.Value = PlayfieldIntensity ?? config.PlayfieldIntensity.Value;
            config.PlayfieldAnimationSpeed.Value = PlayfieldAnimationSpeed ?? config.PlayfieldAnimationSpeed.Value;
            config.DesertHeatAmplitude.Value = DesertHeatAmplitude ?? config.DesertHeatAmplitude.Value;
            config.DesertHeatScale.Value = DesertHeatScale ?? config.DesertHeatScale.Value;
            config.DesertHeatTint.Value = DesertHeatTint ?? config.DesertHeatTint.Value;
            config.UnderwaterScale.Value = UnderwaterScale ?? config.UnderwaterScale.Value;
            config.UnderwaterBrightness.Value = UnderwaterBrightness ?? config.UnderwaterBrightness.Value;
            config.UnderwaterTint.Value = UnderwaterTint ?? config.UnderwaterTint.Value;
            config.OvercastRainDensity.Value = OvercastRainDensity ?? config.OvercastRainDensity.Value;
            config.OvercastRainWind.Value = OvercastRainWind ?? config.OvercastRainWind.Value;
            config.OvercastRainCloudiness.Value = OvercastRainCloudiness ?? config.OvercastRainCloudiness.Value;
            config.UnderwaterLightCurtainScale.Value = UnderwaterLightCurtainScale ?? config.UnderwaterLightCurtainScale.Value;
            config.UnderwaterLightCurtainBrightness.Value = UnderwaterLightCurtainBrightness ?? config.UnderwaterLightCurtainBrightness.Value;
            config.UnderwaterLightCurtainFalloff.Value = UnderwaterLightCurtainFalloff ?? config.UnderwaterLightCurtainFalloff.Value;
            config.UnderwaterLightCurtainSway.Value = UnderwaterLightCurtainSway ?? config.UnderwaterLightCurtainSway.Value;
            config.RisingParticlesDensity.Value = RisingParticlesDensity ?? config.RisingParticlesDensity.Value;
            config.RisingParticlesSwayAmplitude.Value = RisingParticlesSwayAmplitude ?? config.RisingParticlesSwayAmplitude.Value;
            config.RisingParticlesMinSize.Value = RisingParticlesMinSize ?? config.RisingParticlesMinSize.Value;
            config.RisingParticlesMaxSize.Value = RisingParticlesMaxSize ?? config.RisingParticlesMaxSize.Value;
            config.RisingParticlesBreathingAmplitude.Value = RisingParticlesBreathingAmplitude ?? config.RisingParticlesBreathingAmplitude.Value;
            config.RisingParticlesBaseColour.Value = parseColour(RisingParticlesBaseColour, config.RisingParticlesBaseColour.Value);
            config.RisingParticlesColourVariation.Value = RisingParticlesColourVariation ?? config.RisingParticlesColourVariation.Value;
            config.FirefliesDensity.Value = FirefliesDensity ?? config.FirefliesDensity.Value;
            config.FirefliesMovementRadius.Value = FirefliesMovementRadius ?? config.FirefliesMovementRadius.Value;
            config.FirefliesMinSize.Value = FirefliesMinSize ?? config.FirefliesMinSize.Value;
            config.FirefliesMaxSize.Value = FirefliesMaxSize ?? config.FirefliesMaxSize.Value;
            config.FirefliesBreathingAmplitude.Value = FirefliesBreathingAmplitude ?? config.FirefliesBreathingAmplitude.Value;
            config.FirefliesBaseColour.Value = parseColour(FirefliesBaseColour, config.FirefliesBaseColour.Value);
            config.FirefliesColourVariation.Value = FirefliesColourVariation ?? config.FirefliesColourVariation.Value;
            config.RainOnWaterDensity.Value = RainOnWaterDensity ?? config.RainOnWaterDensity.Value;
            config.RainOnWaterRippleSize.Value = RainOnWaterRippleSize ?? config.RainOnWaterRippleSize.Value;
            config.RainOnWaterRefractionStrength.Value = RainOnWaterRefractionStrength ?? config.RainOnWaterRefractionStrength.Value;
            config.BlackHoleRadius.Value = BlackHoleRadius ?? config.BlackHoleRadius.Value;
            config.BlackHoleDiskWidth.Value = BlackHoleDiskWidth ?? config.BlackHoleDiskWidth.Value;
            config.BlackHoleDiskBrightness.Value = BlackHoleDiskBrightness ?? config.BlackHoleDiskBrightness.Value;
            config.BlackHoleLensingStrength.Value = BlackHoleLensingStrength ?? config.BlackHoleLensingStrength.Value;
            config.BlackHoleCentreX.Value = BlackHoleCentreX ?? config.BlackHoleCentreX.Value;
            config.BlackHoleCentreY.Value = BlackHoleCentreY ?? config.BlackHoleCentreY.Value;
            config.BlackHoleAccretionDiskEnabled.Value = BlackHoleAccretionDiskEnabled ?? config.BlackHoleAccretionDiskEnabled.Value;
        }

        private static AtmosphereEffect parseEffect(string? value) =>
            Enum.TryParse(value, out AtmosphereEffect effect) && Enum.IsDefined(effect)
                ? effect
                : AtmosphereEffect.None;

        private static Colour4 parseColour(string? value, Colour4 fallback)
        {
            if (string.IsNullOrWhiteSpace(value))
                return fallback;

            try
            {
                return Colour4.FromHex(value);
            }
            catch
            {
                return fallback;
            }
        }
    }
}
