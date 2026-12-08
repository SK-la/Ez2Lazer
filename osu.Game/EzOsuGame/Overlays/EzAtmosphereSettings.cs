// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Layout;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;

namespace osu.Game.EzOsuGame.Overlays
{
    public partial class EzAtmosphereSettings : SettingsSubsection
    {
        protected override LocalisableString Header => EzSettingsStrings.ATMOSPHERE_SETTINGS_HEADER;

        [BackgroundDependencyLoader]
        private void load(EzConfigStore configStore)
        {
            AtmosphereConfig atmosphere = configStore.Atmosphere;
            Bindable<AtmosphereEffect> backgroundEffect = atmosphere.BackgroundEffect;
            Bindable<AtmosphereEffect> playfieldEffect = atmosphere.PlayfieldEffect;

            SettingsItemV2 backgroundIntensity = createAtmosphereSlider(
                EzSettingsStrings.BACKGROUND_ATMOSPHERE_INTENSITY,
                atmosphere.BackgroundIntensity,
                0.05f,
                "background", "intensity", "strength");
            SettingsItemV2 playfieldIntensity = createAtmosphereSlider(
                EzSettingsStrings.PLAYFIELD_ATMOSPHERE_INTENSITY,
                atmosphere.PlayfieldIntensity,
                0.05f,
                "playfield", "intensity", "strength");

            SettingsItemV2 mainMenuAtmosphere = new SettingsItemV2(new FormCheckBox
            {
                Caption = EzSettingsStrings.MAIN_MENU_ATMOSPHERE_ENABLED,
                HintText = EzSettingsStrings.MAIN_MENU_ATMOSPHERE_ENABLED_TOOLTIP,
                Current = atmosphere.MainMenuAtmosphereEnabled,
            })
            {
                Keywords = new[] { "main menu", "background", "atmosphere" },
            };

            SettingsItemV2 backgroundAnimationSpeed = createAtmosphereSlider(
                EzSettingsStrings.BACKGROUND_ATMOSPHERE_ANIMATION_SPEED,
                atmosphere.BackgroundAnimationSpeed,
                0.1f,
                "background", "animation", "speed");
            SettingsItemV2 playfieldAnimationSpeed = createAtmosphereSlider(
                EzSettingsStrings.PLAYFIELD_ATMOSPHERE_ANIMATION_SPEED,
                atmosphere.PlayfieldAnimationSpeed,
                0.1f,
                "playfield", "animation", "speed");

            var backgroundTuningItems = createAtmosphereTuningItems(atmosphere, EzSettingsStrings.BACKGROUND_SCOPE);
            var playfieldTuningItems = createAtmosphereTuningItems(atmosphere, EzSettingsStrings.PLAYFIELD_SCOPE);

            backgroundEffect.BindValueChanged(_ => updateVisibility(), true);
            playfieldEffect.BindValueChanged(_ => updateVisibility(), true);

            var settingsItems = new List<Drawable>
            {
                new SettingsItemV2(new EzAtmosphereEffectDropdown
                {
                    Caption = EzSettingsStrings.BACKGROUND_ATMOSPHERE_EFFECT,
                    HintText = EzSettingsStrings.BACKGROUND_ATMOSPHERE_EFFECT_TOOLTIP,
                    Current = backgroundEffect,
                })
                {
                    Keywords = new[] { "atmosphere", "background", "rain", "underwater", "heat" },
                },
                backgroundIntensity,
                mainMenuAtmosphere,
                backgroundAnimationSpeed,
            };

            foreach (var group in backgroundTuningItems)
                settingsItems.AddRange(group.items);

            settingsItems.AddRange(new Drawable[]
            {
                new SettingsItemV2(new EzAtmosphereEffectDropdown
                {
                    Caption = EzSettingsStrings.PLAYFIELD_ATMOSPHERE_EFFECT,
                    HintText = EzSettingsStrings.PLAYFIELD_ATMOSPHERE_EFFECT_TOOLTIP,
                    Current = playfieldEffect,
                })
                {
                    Keywords = new[] { "atmosphere", "playfield", "rain", "underwater", "heat" },
                },
                playfieldIntensity,
                playfieldAnimationSpeed,
            });

            foreach (var group in playfieldTuningItems)
                settingsItems.AddRange(group.items);
            AddRange(settingsItems);

            void updateVisibility()
            {
                bool backgroundEnabled = backgroundEffect.Value != AtmosphereEffect.None;
                bool playfieldEnabled = playfieldEffect.Value != AtmosphereEffect.None;

                backgroundIntensity.CanBeShown.Value = backgroundEnabled;
                mainMenuAtmosphere.CanBeShown.Value = backgroundEnabled;
                backgroundAnimationSpeed.CanBeShown.Value = backgroundEnabled;
                playfieldIntensity.CanBeShown.Value = playfieldEnabled;
                playfieldAnimationSpeed.CanBeShown.Value = playfieldEnabled;

                updateAtmosphereTuningVisibility(backgroundTuningItems, backgroundEffect.Value, AtmosphereEffect.None);
                updateAtmosphereTuningVisibility(playfieldTuningItems, playfieldEffect.Value, backgroundEffect.Value);
            }
        }

        private static (AtmosphereEffect effect, SettingsItemV2[] items)[] createAtmosphereTuningItems(AtmosphereConfig atmosphere, LocalisableString scope)
        {
            return new (AtmosphereEffect effect, SettingsItemV2[] items)[]
            {
                (AtmosphereEffect.DesertHeat, new SettingsItemV2[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_DESERT_HEAT_AMPLITUDE, atmosphere.DesertHeatAmplitude, 0.1f, "desert heat", "amplitude"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_DESERT_HEAT_SCALE, atmosphere.DesertHeatScale, 0.1f, "desert heat", "scale"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_DESERT_HEAT_TINT, atmosphere.DesertHeatTint, 0.01f, "desert heat", "tint"),
                }),
                (AtmosphereEffect.Underwater, new SettingsItemV2[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_UNDERWATER_SCALE, atmosphere.UnderwaterScale, 0.1f, "underwater", "scale"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_UNDERWATER_BRIGHTNESS, atmosphere.UnderwaterBrightness, 0.05f, "underwater", "brightness"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_UNDERWATER_TINT, atmosphere.UnderwaterTint, 0.01f, "underwater", "tint"),
                }),
                (AtmosphereEffect.OvercastRain, new SettingsItemV2[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_OVERCAST_RAIN_DENSITY, atmosphere.OvercastRainDensity, 0.01f, "rain", "density"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_OVERCAST_RAIN_WIND, atmosphere.OvercastRainWind, 0.05f, "rain", "wind"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_OVERCAST_RAIN_CLOUDINESS, atmosphere.OvercastRainCloudiness, 0.01f, "rain", "cloudiness"),
                }),
                (AtmosphereEffect.UnderwaterLightCurtain, new SettingsItemV2[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_SCALE, atmosphere.UnderwaterLightCurtainScale, 0.1f, "light curtain", "scale"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_BRIGHTNESS, atmosphere.UnderwaterLightCurtainBrightness, 0.05f, "light curtain", "brightness"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_FALLOFF, atmosphere.UnderwaterLightCurtainFalloff, 0.1f, "light curtain", "falloff"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_SWAY, atmosphere.UnderwaterLightCurtainSway, 0.01f, "light curtain", "sway"),
                }),
                (AtmosphereEffect.RisingParticles, new SettingsItemV2[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_DENSITY, atmosphere.RisingParticlesDensity, 0.01f, "rising particles", "density"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_SWAY_AMPLITUDE, atmosphere.RisingParticlesSwayAmplitude, 1, "rising particles", "sway"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_MIN_SIZE, atmosphere.RisingParticlesMinSize, 0.5f, "rising particles", "minimum size"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_MAX_SIZE, atmosphere.RisingParticlesMaxSize, 0.5f, "rising particles", "maximum size"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_BREATHING, atmosphere.RisingParticlesBreathingAmplitude, 0.01f, "rising particles", "breathing"),
                    createScopedAtmosphereColour(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_BASE_COLOUR, atmosphere.RisingParticlesBaseColour, "rising particles", "base colour"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_COLOUR_VARIATION, atmosphere.RisingParticlesColourVariation, 0.01f, "rising particles",
                        "colour variation"),
                }),
                (AtmosphereEffect.Fireflies, new SettingsItemV2[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_DENSITY, atmosphere.FirefliesDensity, 0.01f, "fireflies", "density"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_MOVEMENT_RADIUS, atmosphere.FirefliesMovementRadius, 1, "fireflies", "movement radius"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_MIN_SIZE, atmosphere.FirefliesMinSize, 0.5f, "fireflies", "minimum size"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_MAX_SIZE, atmosphere.FirefliesMaxSize, 0.5f, "fireflies", "maximum size"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_BREATHING, atmosphere.FirefliesBreathingAmplitude, 0.01f, "fireflies", "breathing"),
                    createScopedAtmosphereColour(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_BASE_COLOUR, atmosphere.FirefliesBaseColour, "fireflies", "base colour"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_COLOUR_VARIATION, atmosphere.FirefliesColourVariation, 0.01f, "fireflies", "colour variation"),
                }),
                (AtmosphereEffect.RainOnWater, new SettingsItemV2[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RAIN_ON_WATER_DENSITY, atmosphere.RainOnWaterDensity, 0.01f, "rain on water", "density"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RAIN_ON_WATER_RIPPLE_SIZE, atmosphere.RainOnWaterRippleSize, 1, "rain on water", "ripple size"),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RAIN_ON_WATER_REFRACTION, atmosphere.RainOnWaterRefractionStrength, 0.01f, "rain on water", "refraction"),
                }),
            };
        }

        private static void updateAtmosphereTuningVisibility((AtmosphereEffect effect, SettingsItemV2[] items)[] groups, AtmosphereEffect selectedEffect, AtmosphereEffect effectToHide)
        {
            foreach (var group in groups)
            {
                bool visible = selectedEffect == group.effect && group.effect != effectToHide;

                foreach (SettingsItemV2 item in group.items)
                    item.CanBeShown.Value = visible;
            }
        }

        private static SettingsItemV2 createScopedAtmosphereSlider(LocalisableString scope, LocalisableString caption, Bindable<double> current, float keyboardStep, params string[] keywords)
        {
            LocalisableString scopedCaption = LocalisableString.Interpolate($"{scope} · {caption}");
            return createAtmosphereSlider(scopedCaption, current, keyboardStep, keywords);
        }

        private static SettingsItemV2 createScopedAtmosphereColour(LocalisableString scope, LocalisableString caption, Bindable<Colour4> current, params string[] keywords)
        {
            LocalisableString scopedCaption = LocalisableString.Interpolate($"{scope} · {caption}");
            return new SettingsItemV2(new EzFormColour
            {
                Caption = scopedCaption,
                Current = current,
            })
            {
                Keywords = keywords,
            };
        }

        private static SettingsItemV2 createAtmosphereSlider(LocalisableString caption, Bindable<double> current, float keyboardStep, params string[] keywords) => new SettingsItemV2(
            new FormSliderBar<double>
            {
                Caption = caption,
                Current = current,
                KeyboardStep = keyboardStep,
            })
        {
            Keywords = keywords,
        };
    }

    internal partial class EzAtmosphereEffectDropdown : FormEnumDropdown<AtmosphereEffect>
    {
        protected override LocalisableString GenerateItemText(AtmosphereEffect item) => item switch
        {
            AtmosphereEffect.None => EzSettingsStrings.ATMOSPHERE_EFFECT_NONE,
            AtmosphereEffect.DesertHeat => EzSettingsStrings.ATMOSPHERE_EFFECT_DESERT_HEAT,
            AtmosphereEffect.Underwater => EzSettingsStrings.ATMOSPHERE_EFFECT_UNDERWATER,
            AtmosphereEffect.OvercastRain => EzSettingsStrings.ATMOSPHERE_EFFECT_OVERCAST_RAIN,
            AtmosphereEffect.UnderwaterLightCurtain => EzSettingsStrings.ATMOSPHERE_EFFECT_LIGHT_CURTAIN,
            AtmosphereEffect.RisingParticles => EzSettingsStrings.ATMOSPHERE_EFFECT_RISING_PARTICLES,
            AtmosphereEffect.Fireflies => EzSettingsStrings.ATMOSPHERE_EFFECT_FIREFLIES,
            AtmosphereEffect.RainOnWater => EzSettingsStrings.ATMOSPHERE_EFFECT_RAIN_ON_WATER,
            _ => base.GenerateItemText(item),
        };
    }
}
