// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.Skills;

namespace osu.Game.EzOsuGame.HUD
{
    public static class EzRadarDisplayModeExtensions
    {
        /// <summary>
        /// Analysis system whose skill axes match the given wedge radar mode, or <see cref="EzAnalysisSystem.None"/> when the mode is not skill-based.
        /// KeyPattern maps to <see cref="EzAnalysisSystem.KeyPattern"/> (chart structure), not player skill tags.
        /// </summary>
        public static EzAnalysisSystem SkillAxisSystem(this EzRadarDisplayMode mode) => mode switch
        {
            EzRadarDisplayMode.KeyPattern => EzAnalysisSystem.KeyPattern,
            EzRadarDisplayMode.SunnySRSkill => EzAnalysisSystem.SSR,
            EzRadarDisplayMode.MSDSkillDual or EzRadarDisplayMode.MSDSkillChart => EzAnalysisSystem.Mina,
            EzRadarDisplayMode.PPPSkillDual or EzRadarDisplayMode.PPPSkillChart => EzAnalysisSystem.PPP,
            _ => EzAnalysisSystem.None,
        };

        /// <summary>
        /// Analysis system used by skill radar modes for a chart's ruleset. The dual/chart mode selects presentation;
        /// the chart profile selects the skill system.
        /// </summary>
        public static EzAnalysisSystem SkillAxisSystemForChart(this EzRadarDisplayMode mode, int rulesetOnlineId)
        {
            if (mode is EzRadarDisplayMode.MSDSkillDual or EzRadarDisplayMode.MSDSkillChart
                                                        or EzRadarDisplayMode.PPPSkillDual or EzRadarDisplayMode.PPPSkillChart)
            {
                return EzSkillProfile.ForChart(rulesetOnlineId)?.DefaultSystem ?? EzAnalysisSystem.None;
            }

            return mode.SkillAxisSystem();
        }

        public static EzAnalysisSystem SkillAxisSystemForSkillTag(
            this EzRadarDisplayMode? wedgeRadarMode,
            int rulesetOnlineId,
            EzAnalysisSystem selectedReadoutSystem)
        {
            EzAnalysisSystem system = wedgeRadarMode?.SkillAxisSystemForChart(rulesetOnlineId) ?? EzAnalysisSystem.None;
            return system == EzAnalysisSystem.None ? selectedReadoutSystem : system;
        }
    }
}
