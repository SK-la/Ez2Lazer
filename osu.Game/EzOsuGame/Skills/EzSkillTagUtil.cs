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
    /// <summary>A named chart-skill axis and its current value.</summary>
    public readonly record struct EzSkillTag(string Id, EzSkillChip Chip, double Value);

    /// <summary>Resolves the prominent chart-skill axes for a selected skill system.</summary>
    public static class EzSkillTagUtil
    {
        private readonly record struct AxisDefinition(string Id, EzSkillChip Chip);

        /// <summary>Axis ids that can be presented as tags for one system and ruleset.</summary>
        public static IReadOnlyList<string> AxisIds(EzAnalysisSystem system, int rulesetOnlineId)
            => axesFor(system, rulesetOnlineId).Select(static axis => axis.Id).ToArray();

        /// <summary>Builds positive, finite axis tags in descending value order.</summary>
        public static IReadOnlyList<EzSkillTag> FromAxes(
            EzAnalysisSystem system,
            int rulesetOnlineId,
            IReadOnlyDictionary<string, double> values,
            int maxTags = int.MaxValue)
        {
            ArgumentNullException.ThrowIfNull(values);

            if (maxTags <= 0)
                return Array.Empty<EzSkillTag>();

            return axesFor(system, rulesetOnlineId)
                   .Select(axis => (Axis: axis, Value: values.GetValueOrDefault(axis.Id)))
                   .Where(static entry => double.IsFinite(entry.Value) && entry.Value > 0)
                   .OrderByDescending(static entry => entry.Value)
                   .Take(maxTags)
                   .Select(static entry => new EzSkillTag(entry.Axis.Id, entry.Axis.Chip, entry.Value))
                   .ToArray();
        }

        /// <summary>Reads a system's chart axes from an analysis result and orders the corresponding tags.</summary>
        public static IReadOnlyList<EzSkillTag> FromAnalysis(
            EzAnalysisSystem system,
            int rulesetOnlineId,
            in EzAnalysisResult analysis,
            int maxTags = int.MaxValue)
        {
            if (system == EzAnalysisSystem.SSR && analysis.SsrPatternRadar is { } radar)
            {
                var values = new Dictionary<string, double>(radar.Count, StringComparer.Ordinal);

                for (int i = 0; i < radar.Count; i++)
                    values[radar[i].Axis] = radar[i].Value;

                return FromAxes(system, rulesetOnlineId, values, maxTags);
            }

            return FromAxes(system, rulesetOnlineId, analysis.AxesOf(system), maxTags);
        }

        private static IReadOnlyList<AxisDefinition> axesFor(EzAnalysisSystem system, int rulesetOnlineId)
        {
            switch (system)
            {
                case EzAnalysisSystem.Mina when rulesetOnlineId == EzLocalProfileConstants.MANIA_RULESET_ID:
                    return EzMinaSkillAxisExtensions.RadarAxes
                                             .Select(static axis => new AxisDefinition(axis.ToMetaId(), axis.Chip()))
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
