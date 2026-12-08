// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;

namespace osu.Game.EzOsuGame.Configuration
{
    public enum AtmosphereEffect
    {
        None,
        DesertHeat,
        Underwater,
        OvercastRain,
        UnderwaterLightCurtain,
    }

    public sealed class AtmosphereConfig
    {
        public const string FILENAME = "Atmosphere.json";

        public Bindable<AtmosphereEffect> BackgroundEffect { get; } = new Bindable<AtmosphereEffect>(AtmosphereEffect.None);

        public BindableNumber<double> BackgroundIntensity { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public Bindable<bool> MainMenuAtmosphereEnabled { get; } = new Bindable<bool>(true);

        public BindableNumber<double> BackgroundAnimationSpeed { get; } = new BindableDouble(1)
        {
            MinValue = 0,
            MaxValue = 10,
        };

        public Bindable<AtmosphereEffect> PlayfieldEffect { get; } = new Bindable<AtmosphereEffect>(AtmosphereEffect.None);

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
            MinValue = 0.1,
            MaxValue = 8,
        };

        public BindableNumber<double> DesertHeatTint { get; } = new BindableDouble(0.15)
        {
            MinValue = 0,
            MaxValue = 1,
        };

        public BindableNumber<double> UnderwaterScale { get; } = new BindableDouble(0.1)
        {
            MinValue = 0.1,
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
            MinValue = 0.1,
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

        internal event Action? Changed;

        public AtmosphereConfig()
        {
            bind(BackgroundEffect);
            bind(BackgroundIntensity);
            bind(MainMenuAtmosphereEnabled);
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
        }

        internal void ApplyDocument(AtmosphereConfigDocument? document) => document?.ApplyTo(this);

        private void bind<T>(Bindable<T> bindable) =>
            bindable.BindValueChanged(_ => Changed?.Invoke(), false);
    }

    internal sealed class AtmosphereConfigDocument
    {
        public string? BackgroundEffect { get; set; }

        public double? BackgroundIntensity { get; set; }

        public bool? MainMenuAtmosphereEnabled { get; set; }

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

        public static AtmosphereConfigDocument From(AtmosphereConfig config) => new AtmosphereConfigDocument
        {
            BackgroundEffect = config.BackgroundEffect.Value.ToString(),
            BackgroundIntensity = config.BackgroundIntensity.Value,
            MainMenuAtmosphereEnabled = config.MainMenuAtmosphereEnabled.Value,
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
        };

        public void ApplyTo(AtmosphereConfig config)
        {
            config.BackgroundEffect.Value = parseEffect(BackgroundEffect);
            config.BackgroundIntensity.Value = BackgroundIntensity ?? config.BackgroundIntensity.Value;
            config.MainMenuAtmosphereEnabled.Value = MainMenuAtmosphereEnabled ?? config.MainMenuAtmosphereEnabled.Value;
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
        }

        private static AtmosphereEffect parseEffect(string? value) =>
            Enum.TryParse(value, out AtmosphereEffect effect) && Enum.IsDefined(effect)
                ? effect
                : AtmosphereEffect.None;
    }
}
