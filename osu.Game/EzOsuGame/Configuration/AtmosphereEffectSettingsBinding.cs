// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using FrameworkAtmosphereContainer = osu.Framework.Graphics.Containers.AtmosphereEffectContainer;
using FrameworkAtmosphereEffect = osu.Framework.Graphics.Containers.AtmosphereEffect;

namespace osu.Game.EzOsuGame.Configuration
{
    internal enum AtmosphereConfigScope
    {
        Background,
        Playfield,
    }

    internal sealed class AtmosphereEffectSettingsBinding : IDisposable
    {
        private readonly FrameworkAtmosphereContainer atmosphereContainer;
        private readonly AtmosphereConfig config;
        private readonly Bindable<AtmosphereEffect> effect;
        private readonly Bindable<double> intensity;
        private readonly Bindable<double> animationSpeed;
        private readonly Bindable<bool> mainMenuAtmosphereEnabled;
        private readonly Bindable<bool> gameplayBackgroundAtmosphereEnabled;
        private bool isMainMenu;
        private bool isGameplay;

        public AtmosphereEffectSettingsBinding(
            FrameworkAtmosphereContainer atmosphereContainer,
            AtmosphereConfig config,
            AtmosphereConfigScope scope,
            bool observeMainMenuToggle = false,
            bool observeGameplayToggle = false)
        {
            this.atmosphereContainer = atmosphereContainer;
            this.config = config;

            if (scope == AtmosphereConfigScope.Background)
            {
                effect = config.BackgroundEffect;
                intensity = config.BackgroundIntensity;
                animationSpeed = config.BackgroundAnimationSpeed;
            }
            else
            {
                effect = config.PlayfieldEffect;
                intensity = config.PlayfieldIntensity;
                animationSpeed = config.PlayfieldAnimationSpeed;
            }

            mainMenuAtmosphereEnabled = observeMainMenuToggle ? config.MainMenuAtmosphereEnabled : null;
            gameplayBackgroundAtmosphereEnabled = observeGameplayToggle ? config.GameplayBackgroundAtmosphereEnabled : null;
            isGameplay = observeGameplayToggle;
            config.Changed += onConfigChanged;

            updateAtmosphere();
        }

        public void SetMainMenuContext(bool mainMenuContext)
        {
            isMainMenu = mainMenuContext;
            updateAtmosphere();
        }

        public void Dispose() => config.Changed -= onConfigChanged;

        private void onConfigChanged() => updateAtmosphere();

        private void updateAtmosphere()
        {
            bool enabled = (!isMainMenu || mainMenuAtmosphereEnabled.Value)
                           && (!isGameplay || gameplayBackgroundAtmosphereEnabled.Value);
            atmosphereContainer.Effect = enabled ? toFrameworkEffect(effect.Value) : FrameworkAtmosphereEffect.None;
            atmosphereContainer.Intensity = (float)intensity.Value;
            atmosphereContainer.AnimationSpeed = (float)animationSpeed.Value;
            atmosphereContainer.DesertHeat = DesertHeatSettings.Default with
            {
                Amplitude = (float)config.DesertHeatAmplitude.Value,
                Scale = (float)config.DesertHeatScale.Value,
                Tint = (float)config.DesertHeatTint.Value,
            };
            atmosphereContainer.Underwater = UnderwaterSettings.Default with
            {
                Scale = (float)config.UnderwaterScale.Value,
                Brightness = (float)config.UnderwaterBrightness.Value,
                Tint = (float)config.UnderwaterTint.Value,
            };
            atmosphereContainer.OvercastRain = OvercastRainSettings.Default with
            {
                Density = (float)config.OvercastRainDensity.Value,
                Wind = (float)config.OvercastRainWind.Value,
                Cloudiness = (float)config.OvercastRainCloudiness.Value,
            };
            atmosphereContainer.UnderwaterLightCurtain = UnderwaterLightCurtainSettings.Default with
            {
                Scale = (float)config.UnderwaterLightCurtainScale.Value,
                Brightness = (float)config.UnderwaterLightCurtainBrightness.Value,
                Falloff = (float)config.UnderwaterLightCurtainFalloff.Value,
                Sway = (float)config.UnderwaterLightCurtainSway.Value,
            };
            atmosphereContainer.RisingParticles = RisingParticlesSettings.Default with
            {
                Density = (float)config.RisingParticlesDensity.Value,
                SwayAmplitude = (float)config.RisingParticlesSwayAmplitude.Value,
                MinSize = (float)config.RisingParticlesMinSize.Value,
                MaxSize = (float)config.RisingParticlesMaxSize.Value,
                BreathingAmplitude = (float)config.RisingParticlesBreathingAmplitude.Value,
                BaseColour = config.RisingParticlesBaseColour.Value,
                ColourVariation = (float)config.RisingParticlesColourVariation.Value,
            };
            atmosphereContainer.Fireflies = FirefliesSettings.Default with
            {
                Density = (float)config.FirefliesDensity.Value,
                MovementRadius = (float)config.FirefliesMovementRadius.Value,
                MinSize = (float)config.FirefliesMinSize.Value,
                MaxSize = (float)config.FirefliesMaxSize.Value,
                BreathingAmplitude = (float)config.FirefliesBreathingAmplitude.Value,
                BaseColour = config.FirefliesBaseColour.Value,
                ColourVariation = (float)config.FirefliesColourVariation.Value,
            };
            atmosphereContainer.RainOnWater = RainOnWaterSettings.Default with
            {
                Density = (float)config.RainOnWaterDensity.Value,
                RippleSize = (float)config.RainOnWaterRippleSize.Value,
                RefractionStrength = (float)config.RainOnWaterRefractionStrength.Value,
            };
            atmosphereContainer.BlackHole = BlackHoleSettings.Default with
            {
                Radius = (float)config.BlackHoleRadius.Value,
                DiskWidth = (float)config.BlackHoleDiskWidth.Value,
                DiskBrightness = (float)config.BlackHoleDiskBrightness.Value,
                LensingStrength = (float)config.BlackHoleLensingStrength.Value,
                CentreX = (float)config.BlackHoleCentreX.Value,
                CentreY = (float)config.BlackHoleCentreY.Value,
                AccretionDiskEnabled = config.BlackHoleAccretionDiskEnabled.Value,
            };
        }

        private static FrameworkAtmosphereEffect toFrameworkEffect(AtmosphereEffect effect) => effect switch
        {
            AtmosphereEffect.None => FrameworkAtmosphereEffect.None,
            AtmosphereEffect.DesertHeat => FrameworkAtmosphereEffect.DesertHeat,
            AtmosphereEffect.Underwater => FrameworkAtmosphereEffect.Underwater,
            AtmosphereEffect.OvercastRain => FrameworkAtmosphereEffect.OvercastRain,
            AtmosphereEffect.UnderwaterLightCurtain => FrameworkAtmosphereEffect.UnderwaterLightCurtain,
            AtmosphereEffect.RisingParticles => FrameworkAtmosphereEffect.RisingParticles,
            AtmosphereEffect.Fireflies => FrameworkAtmosphereEffect.Fireflies,
            AtmosphereEffect.RainOnWater => FrameworkAtmosphereEffect.RainOnWater,
            AtmosphereEffect.BlackHole => FrameworkAtmosphereEffect.BlackHole,
            _ => FrameworkAtmosphereEffect.None,
        };
    }
}
