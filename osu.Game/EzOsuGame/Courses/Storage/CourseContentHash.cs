// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using osu.Game.EzOsuGame.Courses.Models;

namespace osu.Game.EzOsuGame.Courses.Storage
{
    /// <summary>
    /// Computes the deterministic content version hash for a <see cref="CourseDefinition"/>.
    /// </summary>
    /// <remarks>
    /// The hash depends strictly on the ordered track list (normalised beatmap MD5 and ruleset short name).
    /// Editing display metadata such as name or description keeps the same content version,
    /// whereas adding, removing, replacing, or reordering tracks produces a new content version.
    /// </remarks>
    public static class CourseContentHash
    {
        public const int ALGORITHM_VERSION = 1;

        public static string Compute(CourseDefinition definition)
        {
            ArgumentNullException.ThrowIfNull(definition);
            return Compute(definition.Tracks);
        }

        public static string Compute(IReadOnlyList<CourseTrackEntry> tracks)
        {
            ArgumentNullException.ThrowIfNull(tracks);

            var builder = new StringBuilder(64 + tracks.Count * 48);
            builder.Append("ezcourse|v").Append(ALGORITHM_VERSION);

            for (int i = 0; i < tracks.Count; i++)
            {
                var track = tracks[i];
                builder.Append('|').Append(track.BeatmapMd5.Trim().ToLowerInvariant());
                builder.Append('|').Append(track.RulesetShortName.Trim().ToLowerInvariant());
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
        }
    }
}
