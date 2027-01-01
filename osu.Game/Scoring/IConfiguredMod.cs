// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Scoring
{
    /// <summary>
    /// Contains all information about the configuration of a mod in an <see cref="IScoreInfo"/>.
    /// </summary>
    /// <remarks>
    /// Note the difference between this interface and <see cref="IMod"/>.
    /// <see cref="IMod"/> represents a fully-working instance of a mod with mutable settings and full metadata for a given mod.
    /// <see cref="IConfiguredMod"/> only contains the information necessary to reconstruct a full <see cref="IMod"/> instance
    /// configured in a way that matches a recorded score.
    /// </remarks>
    public interface IConfiguredMod
    {
        /// <summary>
        /// The acronym of the mod.
        /// </summary>
        string Acronym { get; }

        /// <summary>
        /// The settings used with the mod.
        /// </summary>
        IReadOnlyDictionary<string, object> Settings { get; }
    }

    public static class ConfiguredModExtensions
    {
        private static readonly HashSet<string> logged_resolution_failures = new HashSet<string>();

        private static readonly Lock resolution_failure_lock = new Lock();

        public static Mod ToMod(this IConfiguredMod configuredMod, Ruleset ruleset)
        {
            if (configuredMod is Mod modAlready)
                return modAlready;

            Mod? resultMod = ruleset.CreateModFromAcronym(configuredMod.Acronym);

            if (resultMod == null)
                return new UnknownMod(configuredMod.Acronym);

            if (configuredMod.Settings.Count > 0)
            {
                foreach (var (_, property) in resultMod.GetSettingsSourceProperties())
                {
                    if (!configuredMod.Settings.TryGetValue(property.Name.ToSnakeCase(), out object? settingValue))
                        continue;

                    try
                    {
                        resultMod.CopyAdjustedSetting((IBindable)property.GetValue(resultMod)!, settingValue);
                    }
                    catch (Exception ex)
                    {
                        Logger.Log($@"Failed to copy mod setting value '{settingValue}' to ""{property.Name}"": {ex.Message}");
                    }
                }
            }

            return resultMod;
        }

        /// <summary>
        /// Resolves configured mods for score consumption, skipping mods that cannot be resolved by the ruleset.
        /// </summary>
        public static Mod[] ToMods(this IEnumerable<IConfiguredMod> configuredMods, Ruleset ruleset)
        {
            ArgumentNullException.ThrowIfNull(configuredMods);
            ArgumentNullException.ThrowIfNull(ruleset);

            return configuredMods.Select(configuredMod => tryResolve(configuredMod, ruleset))
                                 .Where(mod => mod != null)
                                 .Cast<Mod>()
                                 .ToArray();
        }

        private static Mod? tryResolve(IConfiguredMod configuredMod, Ruleset ruleset)
        {
            try
            {
                var mod = configuredMod.ToMod(ruleset);
                return mod is UnknownMod ? null : mod;
            }
            catch (Exception ex)
            {
                string key = $"{configuredMod.Acronym}:{ex.GetType().FullName}:{ex.Message}";
                bool shouldLog;

                lock (resolution_failure_lock)
                    shouldLog = logged_resolution_failures.Add(key);

                if (shouldLog)
                    Logger.Log(string.Concat(configuredMod.Acronym, ": ", ex), level: LogLevel.Debug);

                return null;
            }
        }

        public static bool TryCreateMod(this IConfiguredMod configuredMod, Ruleset ruleset, [NotNullWhen(true)] out Mod? mod)
        {
            if (configuredMod is Mod modAlready)
            {
                mod = modAlready;
                return true;
            }

            Mod? resultMod = ruleset.CreateModFromAcronym(configuredMod.Acronym);

            if (resultMod == null)
            {
                mod = null;
                return false;
            }

            if (configuredMod.Settings.Count > 0)
            {
                var unhandledSettings = new Dictionary<string, object>(configuredMod.Settings);

                foreach (var (_, property) in resultMod.GetSettingsSourceProperties())
                {
                    if (!unhandledSettings.Remove(property.Name.ToSnakeCase(), out object? settingValue))
                        continue;

                    IBindable bindable;

                    try
                    {
                        bindable = (IBindable)property.GetValue(resultMod)!;
                        resultMod.CopyAdjustedSetting(bindable, settingValue);
                    }
                    catch (Exception)
                    {
                        mod = null;
                        return false;
                    }

                    object value = bindable.GetUnderlyingSettingValue();

                    if (value.GetType().IsEnum && !Enum.IsDefined(value.GetType(), value))
                    {
                        mod = null;
                        return false;
                    }
                }

                if (unhandledSettings.Count > 0)
                {
                    mod = null;
                    return false;
                }
            }

            mod = resultMod;
            return true;
        }
    }
}
