// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;

namespace osu.Game.EzOsuGame.Courses.Models
{
    /// <summary>
    /// Frozen gameplay environment parameters captured for a Course/Dan definition or run.
    /// </summary>
    public sealed class CourseEnvironmentSnapshot
    {
        public string HitMode { get; init; } = string.Empty;

        public string HealthMode { get; init; } = string.Empty;

        public double InitialHealth { get; init; } = 1.0;

        public double TimingOffsetMs { get; init; }

        public double Rate { get; init; } = 1.0;

        public IReadOnlyList<string> AllowedModAcronyms { get; init; } = Array.Empty<string>();

        public int RuleVersion { get; init; } = 1;

        public string ExtraJson { get; init; } = string.Empty;
    }

    /// <summary>
    /// A single ordered track entry inside a <see cref="CourseDefinition"/>.
    /// </summary>
    public sealed class CourseTrackEntry
    {
        /// <summary>Zero-based position of this track inside the course.</summary>
        public int Order { get; init; }

        public string BeatmapMd5 { get; init; } = string.Empty;

        public Guid? BeatmapId { get; init; }

        public string RulesetShortName { get; init; } = string.Empty;

        public string TitleSnapshot { get; init; } = string.Empty;

        public string ArtistSnapshot { get; init; } = string.Empty;

        public string DifficultyNameSnapshot { get; init; } = string.Empty;

        public string MapperSnapshot { get; init; } = string.Empty;

        public int KeyCount { get; init; }

        public double? MinAccuracy { get; init; }

        public string ExtraRequirementsJson { get; init; } = string.Empty;
    }

    /// <summary>
    /// Persistent Course or Dan definition stored in <c>ez-local-profile.sqlite</c>.
    /// Supports an arbitrary number of ordered tracks without any four-track cap.
    /// </summary>
    public sealed class CourseDefinition
    {
        public Guid Id { get; init; }

        public CourseDefinitionKind Kind { get; init; } = CourseDefinitionKind.Course;

        public string Name { get; init; } = string.Empty;

        public string Description { get; init; } = string.Empty;

        public IReadOnlyList<CourseTrackEntry> Tracks { get; init; } = Array.Empty<CourseTrackEntry>();

        public CourseEnvironmentSnapshot? Environment { get; init; }

        public CourseIntermissionPolicy IntermissionPolicy { get; init; } = CourseIntermissionPolicy.ManualContinue;

        public int IntermissionCountdownSeconds { get; init; }

        public int RuleVersion { get; init; } = 1;

        /// <summary>
        /// Deterministic SHA-256 content version derived from the ordered track list.
        /// Changing track identity, ruleset, count, or order produces a new content version.
        /// </summary>
        public string ContentVersion { get; init; } = string.Empty;

        public string CoverBeatmapMd5 { get; init; } = string.Empty;

        public string RequirementsJson { get; init; } = string.Empty;

        public long CreatedAtMs { get; init; }

        public long UpdatedAtMs { get; init; }
    }
}
