// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using osu.Game.EzOsuGame.ExternalRulesets;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.Rulesets;

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// Resolves which <see cref="EzAnalysisSystem"/> capabilities a ruleset supports.
    /// </summary>
    public static class EzRulesetAnalysisSupport
    {
        /// <summary>
        /// Baseline systems available to rulesets that have not registered custom capabilities.
        /// </summary>
        public const EzAnalysisSystem DEFAULT_SYSTEMS = EzAnalysisSystem.Official | EzAnalysisSystem.PPP;

        private const EzAnalysisSystem default_official_non_mania_systems =
            DEFAULT_SYSTEMS | EzAnalysisSystem.MetadataTags | EzAnalysisSystem.Scores;

        private static readonly ConcurrentDictionary<string, EzAnalysisSystem> short_name_systems =
            new ConcurrentDictionary<string, EzAnalysisSystem>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<int, EzAnalysisSystem> online_id_systems =
            new ConcurrentDictionary<int, EzAnalysisSystem>();

        static EzRulesetAnalysisSupport()
        {
            online_id_systems[EzLocalProfileConstants.MANIA_RULESET_ID] = EzAnalysisSystem.All;
            online_id_systems[EzLocalProfileConstants.OSU_RULESET_ID] = default_official_non_mania_systems;
            online_id_systems[EzLocalProfileConstants.TAIKO_RULESET_ID] = default_official_non_mania_systems;
            online_id_systems[EzLocalProfileConstants.CATCH_RULESET_ID] = default_official_non_mania_systems;
        }

        /// <summary>
        /// Records the analysis systems declared by an <see cref="IEzAnalysisRuleset"/>. Safe to call repeatedly.
        /// </summary>
        public static void Register(Ruleset ruleset)
        {
            ArgumentNullException.ThrowIfNull(ruleset);

            if (ruleset is not IEzAnalysisRuleset analysisRuleset)
                return;

            Register(ruleset.RulesetInfo, analysisRuleset.SupportedAnalysisSystems);
        }

        /// <summary>
        /// Records the analysis systems supported by a ruleset descriptor. Safe to call repeatedly.
        /// </summary>
        public static void Register(IRulesetInfo rulesetInfo, EzAnalysisSystem supportedSystems)
        {
            ArgumentNullException.ThrowIfNull(rulesetInfo);

            if (!string.IsNullOrEmpty(rulesetInfo.ShortName))
                short_name_systems[rulesetInfo.ShortName] = supportedSystems;

            int onlineId = rulesetInfo.OnlineID;

            // Never register the shared default custom OnlineID (-1): it would apply to every
            // unmapped custom ruleset. Explicit mapped ids are fine.
            if (onlineId == EzLocalProfileConstants.MANIA_RULESET_ID
                || EzExternalRulesetMapping.HasExplicitOnlineId(onlineId))
            {
                online_id_systems[onlineId] = supportedSystems;
            }
        }

        public static EzAnalysisSystem GetSupportedSystems(int rulesetOnlineId)
            => online_id_systems.TryGetValue(rulesetOnlineId, out var systems) ? systems : DEFAULT_SYSTEMS;

        public static EzAnalysisSystem GetSupportedSystems(IRulesetInfo? rulesetInfo)
        {
            if (rulesetInfo == null)
                return EzAnalysisSystem.None;

            if (!string.IsNullOrEmpty(rulesetInfo.ShortName) && short_name_systems.TryGetValue(rulesetInfo.ShortName, out var byName))
                return byName;

            if (online_id_systems.TryGetValue(rulesetInfo.OnlineID, out var byId))
                return byId;

            return DEFAULT_SYSTEMS;
        }

        public static EzAnalysisSystem GetSupportedSystems(Ruleset? ruleset)
        {
            if (ruleset == null)
                return EzAnalysisSystem.None;

            if (ruleset is IEzAnalysisRuleset analysisRuleset)
                return analysisRuleset.SupportedAnalysisSystems;

            return GetSupportedSystems(ruleset.RulesetInfo);
        }

        public static bool Supports(int rulesetOnlineId, EzAnalysisSystem system)
            => system != EzAnalysisSystem.None && (GetSupportedSystems(rulesetOnlineId) & system) == system;

        public static bool Supports(IRulesetInfo? rulesetInfo, EzAnalysisSystem system)
            => system != EzAnalysisSystem.None && (GetSupportedSystems(rulesetInfo) & system) == system;

        public static bool Supports(Ruleset? ruleset, EzAnalysisSystem system)
            => system != EzAnalysisSystem.None && (GetSupportedSystems(ruleset) & system) == system;

        public static bool SupportsAny(int rulesetOnlineId, EzAnalysisSystem systems)
            => systems != EzAnalysisSystem.None && (GetSupportedSystems(rulesetOnlineId) & systems) != EzAnalysisSystem.None;

        public static bool SupportsAny(IRulesetInfo? rulesetInfo, EzAnalysisSystem systems)
            => systems != EzAnalysisSystem.None && (GetSupportedSystems(rulesetInfo) & systems) != EzAnalysisSystem.None;
    }
}
