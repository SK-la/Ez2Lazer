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
                atmosphere.BackgroundIntensity);
            SettingsItemV2 playfieldIntensity = createAtmosphereSlider(
                EzSettingsStrings.PLAYFIELD_ATMOSPHERE_INTENSITY,
                atmosphere.PlayfieldIntensity);

            SettingsItemV2 mainMenuAtmosphere = new SettingsItemV2(new FormCheckBox
            {
                Caption = EzSettingsStrings.MAIN_MENU_ATMOSPHERE_ENABLED,
                HintText = EzSettingsStrings.MAIN_MENU_ATMOSPHERE_ENABLED_TOOLTIP,
                Current = atmosphere.MainMenuAtmosphereEnabled,
            });
            SettingsItemV2 gameplayBackgroundAtmosphere = new SettingsItemV2(new FormCheckBox
            {
                Caption = EzSettingsStrings.GAMEPLAY_BACKGROUND_ATMOSPHERE_ENABLED,
                HintText = EzSettingsStrings.GAMEPLAY_BACKGROUND_ATMOSPHERE_ENABLED_TOOLTIP,
                Current = atmosphere.GameplayBackgroundAtmosphereEnabled,
            });

            SettingsItemV2 backgroundAnimationSpeed = createAtmosphereSlider(
                EzSettingsStrings.BACKGROUND_ATMOSPHERE_ANIMATION_SPEED,
                atmosphere.BackgroundAnimationSpeed);
            SettingsItemV2 playfieldAnimationSpeed = createAtmosphereSlider(
                EzSettingsStrings.PLAYFIELD_ATMOSPHERE_ANIMATION_SPEED,
                atmosphere.PlayfieldAnimationSpeed);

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
                }),
                backgroundIntensity,
                mainMenuAtmosphere,
                gameplayBackgroundAtmosphere,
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
                }),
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
                gameplayBackgroundAtmosphere.CanBeShown.Value = backgroundEnabled;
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
                (AtmosphereEffect.DesertHeat, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_DESERT_HEAT_AMPLITUDE, atmosphere.DesertHeatAmplitude),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_DESERT_HEAT_SCALE, atmosphere.DesertHeatScale),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_DESERT_HEAT_TINT, atmosphere.DesertHeatTint),
                }),
                (AtmosphereEffect.Underwater, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_UNDERWATER_SCALE, atmosphere.UnderwaterScale),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_UNDERWATER_BRIGHTNESS, atmosphere.UnderwaterBrightness),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_UNDERWATER_TINT, atmosphere.UnderwaterTint),
                }),
                (AtmosphereEffect.OvercastRain, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_OVERCAST_RAIN_DENSITY, atmosphere.OvercastRainDensity),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_OVERCAST_RAIN_WIND, atmosphere.OvercastRainWind),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_OVERCAST_RAIN_CLOUDINESS, atmosphere.OvercastRainCloudiness),
                }),
                (AtmosphereEffect.UnderwaterLightCurtain, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_SCALE, atmosphere.UnderwaterLightCurtainScale),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_BRIGHTNESS, atmosphere.UnderwaterLightCurtainBrightness),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_FALLOFF, atmosphere.UnderwaterLightCurtainFalloff),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_LIGHT_CURTAIN_SWAY, atmosphere.UnderwaterLightCurtainSway),
                }),
                (AtmosphereEffect.RisingParticles, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_DENSITY, atmosphere.RisingParticlesDensity),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_SWAY_AMPLITUDE, atmosphere.RisingParticlesSwayAmplitude),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_MIN_SIZE, atmosphere.RisingParticlesMinSize),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_MAX_SIZE, atmosphere.RisingParticlesMaxSize),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_BREATHING, atmosphere.RisingParticlesBreathingAmplitude),
                    createScopedAtmosphereColour(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_BASE_COLOUR, atmosphere.RisingParticlesBaseColour),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RISING_PARTICLES_COLOUR_VARIATION, atmosphere.RisingParticlesColourVariation),
                }),
                (AtmosphereEffect.Fireflies, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_DENSITY, atmosphere.FirefliesDensity),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_MOVEMENT_RADIUS, atmosphere.FirefliesMovementRadius),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_MIN_SIZE, atmosphere.FirefliesMinSize),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_MAX_SIZE, atmosphere.FirefliesMaxSize),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_BREATHING, atmosphere.FirefliesBreathingAmplitude),
                    createScopedAtmosphereColour(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_BASE_COLOUR, atmosphere.FirefliesBaseColour),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_FIREFLIES_COLOUR_VARIATION, atmosphere.FirefliesColourVariation),
                }),
                (AtmosphereEffect.RainOnWater, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RAIN_ON_WATER_DENSITY, atmosphere.RainOnWaterDensity),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RAIN_ON_WATER_RIPPLE_SIZE, atmosphere.RainOnWaterRippleSize),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_RAIN_ON_WATER_REFRACTION, atmosphere.RainOnWaterRefractionStrength),
                }),
                (AtmosphereEffect.BlackHole, new[]
                {
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_BLACK_HOLE_RADIUS, atmosphere.BlackHoleRadius),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_BLACK_HOLE_DISK_WIDTH, atmosphere.BlackHoleDiskWidth),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_BLACK_HOLE_DISK_BRIGHTNESS, atmosphere.BlackHoleDiskBrightness),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_BLACK_HOLE_LENSING_STRENGTH, atmosphere.BlackHoleLensingStrength),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_BLACK_HOLE_CENTRE_X, atmosphere.BlackHoleCentreX),
                    createScopedAtmosphereSlider(scope, EzSettingsStrings.ATMOSPHERE_BLACK_HOLE_CENTRE_Y, atmosphere.BlackHoleCentreY),
                    createScopedAtmosphereCheckBox(scope, EzSettingsStrings.ATMOSPHERE_BLACK_HOLE_ACCRETION_DISK, atmosphere.BlackHoleAccretionDiskEnabled),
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

        private static SettingsItemV2 createScopedAtmosphereSlider(LocalisableString scope, LocalisableString caption, Bindable<double> current)
        {
            LocalisableString scopedCaption = LocalisableString.Interpolate($"{scope} · {caption}");
            return createAtmosphereSlider(scopedCaption, current);
        }

        private static SettingsItemV2 createScopedAtmosphereColour(LocalisableString scope, LocalisableString caption, Bindable<Colour4> current)
        {
            LocalisableString scopedCaption = LocalisableString.Interpolate($"{scope} · {caption}");
            return new SettingsItemV2(new EzFormColour
            {
                Caption = scopedCaption,
                Current = current,
            });
        }

        private static SettingsItemV2 createScopedAtmosphereCheckBox(LocalisableString scope, LocalisableString caption, Bindable<bool> current)
        {
            LocalisableString scopedCaption = LocalisableString.Interpolate($"{scope} · {caption}");
            return new SettingsItemV2(new FormCheckBox
            {
                Caption = scopedCaption,
                Current = current,
            });
        }

        private static SettingsItemV2 createAtmosphereSlider(LocalisableString caption, Bindable<double> current, float keyboardStep = 0.01f) => new SettingsItemV2(
            new FormSliderBar<double>
            {
                Caption = caption,
                Current = current,
                KeyboardStep = keyboardStep,
            });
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
            AtmosphereEffect.BlackHole => EzSettingsStrings.ATMOSPHERE_EFFECT_BLACK_HOLE,
            _ => base.GenerateItemText(item),
        };
    }
}
