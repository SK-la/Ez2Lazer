// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Text.Json;

namespace osu.Game.EzOsuGame.Courses.Evaluation
{
    /// <summary>
    /// Per-track pass criteria for a Dan definition.
    /// </summary>
    public sealed class DanTrackRequirement
    {
        public double? MinAccuracy { get; init; }

        public int? MaxMissCount { get; init; }

        public double? MinEndHealth { get; init; }

        public int? MinCombo { get; init; }

        public IReadOnlyList<string>? AllowedModAcronyms { get; init; }
    }

    /// <summary>
    /// Overall pass criteria across all tracks in a Dan run.
    /// </summary>
    public sealed class DanOverallRequirement
    {
        public double? MinOverallAccuracy { get; init; }

        public int? MaxTotalMissCount { get; init; }

        public double? MinFinalHealth { get; init; }

        public bool RequireAllTracksPassed { get; init; } = true;

        public bool RequirePositiveHealthThroughout { get; init; } = true;
    }

    /// <summary>
    /// Independent Dan rank tier and badge mapping.
    /// Intentionally distinct from <see cref="osu.Game.Scoring.ScoreRank"/>.
    /// </summary>
    public sealed class DanGradeTier
    {
        /// <summary>Independent Dan grade label (e.g. "Clear", "Clear+", "EX").</summary>
        public string GradeCode { get; init; } = string.Empty;

        /// <summary>Monotonically increasing rank integer used for best-grade comparison (higher is better).</summary>
        public int GradeRank { get; init; }

        public double MinOverallAccuracy { get; init; }

        public double MinFinalHealth { get; init; }

        public int? MaxTotalMissCount { get; init; }

        public string BadgeIdSuffix { get; init; } = string.Empty;

        public string BadgeDisplayName { get; init; } = string.Empty;
    }

    /// <summary>
    /// Independent Dan evaluation ruleset stored in <c>CourseDefinition.RequirementsJson</c>.
    /// Separate from environment presets and isolated from analytical Dan systems.
    /// </summary>
    public sealed class DanRuleDefinition
    {
        private static readonly JsonSerializerOptions json_options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        public Guid DanId { get; init; }

        public int RuleVersion { get; init; } = 1;

        public string ExpectedContentVersion { get; init; } = string.Empty;

        public bool RequireFrozenEnvironmentMatch { get; init; } = true;

        public bool RestrictToAllowedMods { get; init; } = true;

        public IReadOnlyList<string> AllowedModAcronyms { get; init; } = Array.Empty<string>();

        public IReadOnlyList<DanTrackRequirement> TrackRequirements { get; init; } = Array.Empty<DanTrackRequirement>();

        public DanOverallRequirement OverallRequirement { get; init; } = new DanOverallRequirement();

        public IReadOnlyList<DanGradeTier> GradeTiers { get; init; } = Array.Empty<DanGradeTier>();

        public string ToJson() => JsonSerializer.Serialize(this, json_options);

        public static DanRuleDefinition? TryFromJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                return JsonSerializer.Deserialize<DanRuleDefinition>(json, json_options);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
