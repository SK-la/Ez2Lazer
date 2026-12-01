// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.PPP;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SkillTag.KeyPattern;
using osu.Game.EzOsuGame.Skills.SSR;

namespace osu.Game.EzOsuGame.Skills
{
    /// <summary>A named chart-skill axis, its value, and its relative strength within the selected system.</summary>
    public readonly record struct EzSkillTag(string Id, EzSkillChip Chip, double Value, double RelativeStrength);

    /// <summary>Resolves the prominent chart-skill axes for a selected skill system.</summary>
    public static class EzSkillTagUtil
    {
        public const int MAX_PROMINENT_TAGS = 3;

        private readonly record struct AxisDefinition(string Id, EzSkillChip Chip, double DisplayMinimum = 0);

        /// <summary>Axis ids that can be presented as tags for one system and ruleset.</summary>
        public static IReadOnlyList<string> AxisIds(EzAnalysisSystem system, int rulesetOnlineId)
            => axesFor(system, rulesetOnlineId).Select(static axis => axis.Id).ToArray();

        /// <summary>Builds visible axis tags in descending relative strength.</summary>
        public static IReadOnlyList<EzSkillTag> FromAxes(
            EzAnalysisSystem system,
            int rulesetOnlineId,
            IReadOnlyDictionary<string, double> values,
            int maxTags = int.MaxValue)
        {
            ArgumentNullException.ThrowIfNull(values);

            if (maxTags <= 0)
                return Array.Empty<EzSkillTag>();

            var axes = axesFor(system, rulesetOnlineId)
                       .Select(axis => (Axis: axis, Value: values.GetValueOrDefault(axis.Id)))
                       .Where(static entry => double.IsFinite(entry.Value) && entry.Value > 0 && entry.Value >= entry.Axis.DisplayMinimum)
                       .ToArray();

            double sharedMaximum = axes.Select(static entry => entry.Value).DefaultIfEmpty(0).Max();

            return axes
                   .Select(entry => new EzSkillTag(
                       entry.Axis.Id,
                       entry.Axis.Chip,
                       entry.Value,
                       sharedMaximum > 0 ? entry.Value / sharedMaximum : 0))
                   .OrderByDescending(static tag => tag.RelativeStrength)
                   .Take(maxTags)
                   .ToArray();
        }

        /// <summary>Returns a dominant cluster of up to <paramref name="maxTags"/> tags; ties stay with the higher cluster.</summary>
        public static IReadOnlyList<EzSkillTag> SelectProminent(IReadOnlyList<EzSkillTag> tags, int maxTags)
        {
            ArgumentNullException.ThrowIfNull(tags);

            if (maxTags <= 0 || tags.Count == 0)
                return Array.Empty<EzSkillTag>();

            var ordered = tags.OrderByDescending(static tag => tag.RelativeStrength).ToArray();
            var selected = new List<EzSkillTag>(Math.Min(maxTags, ordered.Length));

            for (int i = 0; i < ordered.Length && selected.Count < maxTags; i++)
            {
                if (i > 0 && i + 1 < ordered.Length)
                {
                    double gapToHigher = ordered[i - 1].RelativeStrength - ordered[i].RelativeStrength;
                    double gapToLower = ordered[i].RelativeStrength - ordered[i + 1].RelativeStrength;

                    if (gapToLower < gapToHigher)
                        break;
                }

                selected.Add(ordered[i]);
            }

            return selected;
        }

        /// <summary>Reads a system's chart axes from an analysis result and orders the corresponding tags.</summary>
        public static IReadOnlyList<EzSkillTag> FromAnalysis(
            EzAnalysisSystem system,
            int rulesetOnlineId,
            in EzAnalysisResult analysis,
            int maxTags = int.MaxValue)
            => FromAxes(system, rulesetOnlineId, AxesFromAnalysis(system, analysis), maxTags);

        /// <summary>Reads the taggable skill axes from a live analysis result.</summary>
        public static IReadOnlyDictionary<string, double> AxesFromAnalysis(EzAnalysisSystem system, in EzAnalysisResult analysis)
        {
            if (system != EzAnalysisSystem.SSR || analysis.SsrPatternRadar is not { } radar)
                return analysis.AxesOf(system);

            var values = new Dictionary<string, double>(radar.Count, StringComparer.Ordinal);

            for (int i = 0; i < radar.Count; i++)
            {
                string label = radar[i].Axis;

                if (EzSunnySrSkillAxisExtensions.TryParse(label, out var parsed))
                {
                    values[parsed.ToMetaId()] = radar[i].Value;
                    continue;
                }

                foreach (var axis in EzSunnySrSkillAxisExtensions.ChartAxes)
                {
                    var meta = axis.Meta();

                    if (string.Equals(label, meta.NameZh, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(label, meta.NameEn, StringComparison.OrdinalIgnoreCase))
                    {
                        values[axis.ToMetaId()] = radar[i].Value;
                        break;
                    }
                }
            }

            return values;
        }

        /// <summary>Builds LN tags from the same normalized spokes and subtype substitutions used by the mania radar.</summary>
        public static IReadOnlyList<EzSkillTag> FromLnAxes(
            IReadOnlyDictionary<string, double> values,
            double holdRatio,
            int keyCount,
            int maxTags = int.MaxValue)
        {
            ArgumentNullException.ThrowIfNull(values);

            if (maxTags <= 0)
                return Array.Empty<EzSkillTag>();

            var axes = new List<(EzSkillTag Tag, float Normalized)>();

            foreach (var axis in EzLnSkillRadar.BuildAxes(holdRatio, values, keyCount))
            {
                if (axis.Id == null || axis.Normalized <= 0 || !EzManiaLNAxisExtensions.TryParse(axis.Id, out var parsedAxis))
                    continue;

                axes.Add((new EzSkillTag(axis.Id, parsedAxis.Meta().Chip, axis.RawValue, 0), axis.Normalized));
            }

            double sharedMaximum = axes.Select(static entry => entry.Normalized).DefaultIfEmpty(0).Max();

            return axes
                   .Select(entry => entry.Tag with { RelativeStrength = sharedMaximum > 0 ? entry.Normalized / sharedMaximum : 0 })
                   .OrderByDescending(static tag => tag.RelativeStrength)
                   .Take(maxTags)
                   .ToArray();
        }

        private static IReadOnlyList<AxisDefinition> axesFor(EzAnalysisSystem system, int rulesetOnlineId)
        {
            switch (system)
            {
                case EzAnalysisSystem.Mina when rulesetOnlineId == EzLocalProfileConstants.MANIA_RULESET_ID:
                    return EzMinaSkillAxisExtensions.RadarAxes
                                                    .Select(static axis => new AxisDefinition(axis.ToMetaId(), axis.Chip(), EzMinaPlayerSkillModeData.DISPLAY_MIN))
                                                    .ToArray();

                case EzAnalysisSystem.PPP when EzPPPSkillCatalog.SupportsRuleset(rulesetOnlineId):
                    return EzPPPSkillCatalog.MetricsFor(rulesetOnlineId)
                                            .Where(static spec => spec.InRadar && !spec.MetricId.StartsWith("_pad", StringComparison.Ordinal))
                                            .Select(static spec => new AxisDefinition(spec.ChartSkillId, new EzSkillChip(spec.DisplayName, spec.AccentHex)))
                                            .ToArray();

                case EzAnalysisSystem.SSR when EzSSRUnit.SupportsRuleset(rulesetOnlineId):
                    return EzSunnySrSkillAxisExtensions.ChartAxes
                                                       .Select(static axis => new AxisDefinition(axis.ToMetaId(), axis.Meta().Chip))
                                                       .ToArray();

                case EzAnalysisSystem.KeyPattern when EzKeyPatternUnit.SupportsRuleset(rulesetOnlineId):
                    return EzKeyPatternAxisExtensions.RadarAxes
                                                     .Select(static axis => new AxisDefinition(axis.ToMetaId(), axis.Meta().Chip))
                                                     .ToArray();

                default:
                    return Array.Empty<AxisDefinition>();
            }
        }
    }
}
