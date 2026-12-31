// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Courses.Models;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Rulesets.Mods;

namespace osu.Game.EzOsuGame.Courses.Gameplay
{
    public sealed class CourseModValidationResult
    {
        public bool IsValid => RejectedModAcronyms.Count == 0;

        public IReadOnlyList<string> RejectedModAcronyms { get; init; } = Array.Empty<string>();

        public LocalisableString? Reason { get; init; }

        public static CourseModValidationResult Valid() => new CourseModValidationResult();

        public static CourseModValidationResult Invalid(IReadOnlyList<string> rejectedAcronyms, LocalisableString reason) => new CourseModValidationResult
        {
            RejectedModAcronyms = rejectedAcronyms,
            Reason = reason,
        };
    }

    /// <summary>
    /// Validates active gameplay mods against Course / Dan rules so mods that break fail/health semantics,
    /// automate gameplay, or violate fixed environment constraints cannot enter a run.
    /// </summary>
    public static class CourseModValidator
    {
        /// <summary>
        /// Mod acronyms that always violate Course/Dan health, fail, or player-input semantics.
        /// </summary>
        private static readonly HashSet<string> always_blocked_acronyms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "NF", // NoFail
            "AT", // Autoplay
            "CN", // Cinema
            "RX", // Relax
            "AP", // Autopilot
        };

        /// <summary>
        /// Mod acronyms that alter playback rate and conflict with a fixed environment rate unless explicitly allowed.
        /// </summary>
        private static readonly HashSet<string> rate_adjust_acronyms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DT",
            "NC",
            "HT",
            "DC",
            "WU",
            "WD",
            "AS",
        };

        public static CourseModValidationResult Validate(
            IEnumerable<Mod> activeMods,
            CourseEnvironmentSnapshot? environment = null,
            IReadOnlyList<string>? explicitAllowedAcronyms = null,
            bool restrictToAllowedList = false)
        {
            ArgumentNullException.ThrowIfNull(activeMods);

            var modList = activeMods.Where(m => m != null).ToList();
            var rejected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var mod in modList)
            {
                if (mod.Type == ModType.Automation || mod is ModNoFail || mod is ModAutoplay || mod is ModRelax)
                    rejected.Add(normaliseAcronym(mod.Acronym));
            }

            var acronymResult = ValidateAcronyms(
                modList.Select(m => m.Acronym),
                environment,
                explicitAllowedAcronyms,
                restrictToAllowedList);

            foreach (string acronym in acronymResult.RejectedModAcronyms)
                rejected.Add(acronym);

            if (rejected.Count == 0)
                return CourseModValidationResult.Valid();

            return CourseModValidationResult.Invalid(
                rejected.OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToArray(),
                EzCourseStrings.MOD_BLOCKED_IN_COURSE);
        }

        public static CourseModValidationResult ValidateAcronyms(
            IEnumerable<string> activeModAcronyms,
            CourseEnvironmentSnapshot? environment = null,
            IReadOnlyList<string>? explicitAllowedAcronyms = null,
            bool restrictToAllowedList = false)
        {
            ArgumentNullException.ThrowIfNull(activeModAcronyms);

            var allowedSet = buildAllowedSet(environment, explicitAllowedAcronyms);
            bool enforceAllowlist = restrictToAllowedList || allowedSet.Count > 0;
            bool hasFixedRate = environment != null && Math.Abs(environment.Rate - 1.0) < 1e-6;

            var rejected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string raw in activeModAcronyms)
            {
                string acronym = normaliseAcronym(raw);
                if (string.IsNullOrEmpty(acronym))
                    continue;

                if (always_blocked_acronyms.Contains(acronym))
                {
                    rejected.Add(acronym);
                    continue;
                }

                if (enforceAllowlist && !allowedSet.Contains(acronym))
                {
                    rejected.Add(acronym);
                    continue;
                }

                if (hasFixedRate && rate_adjust_acronyms.Contains(acronym) && !allowedSet.Contains(acronym))
                {
                    rejected.Add(acronym);
                }
            }

            if (rejected.Count == 0)
                return CourseModValidationResult.Valid();

            return CourseModValidationResult.Invalid(
                rejected.OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToArray(),
                EzCourseStrings.MOD_BLOCKED_IN_COURSE);
        }

        private static HashSet<string> buildAllowedSet(CourseEnvironmentSnapshot? environment, IReadOnlyList<string>? explicitAllowedAcronyms)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (explicitAllowedAcronyms != null)
            {
                foreach (string acronym in explicitAllowedAcronyms)
                {
                    string norm = normaliseAcronym(acronym);
                    if (!string.IsNullOrEmpty(norm))
                        set.Add(norm);
                }
            }
            else if (environment?.AllowedModAcronyms != null)
            {
                foreach (string acronym in environment.AllowedModAcronyms)
                {
                    string norm = normaliseAcronym(acronym);
                    if (!string.IsNullOrEmpty(norm))
                        set.Add(norm);
                }
            }

            return set;
        }

        private static string normaliseAcronym(string? acronym) =>
            string.IsNullOrWhiteSpace(acronym) ? string.Empty : acronym.Trim().ToUpperInvariant();
    }
}
