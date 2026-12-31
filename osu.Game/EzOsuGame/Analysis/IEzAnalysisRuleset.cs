// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Analysis
{
    /// <summary>
    /// Declares which <see cref="EzAnalysisSystem"/> capabilities a ruleset participates in.
    /// </summary>
    /// <remarks>
    /// Any ruleset implements this single interface to advertise its supported analysis systems
    /// rather than introducing per-layout or per-system marker interfaces. Register the ruleset
    /// via <see cref="EzRulesetAnalysisSupport.Register(Rulesets.Ruleset)"/> so call sites holding
    /// only an <see cref="Rulesets.IRulesetInfo"/> or explicit OnlineID resolve capabilities uniformly.
    /// </remarks>
    public interface IEzAnalysisRuleset
    {
        /// <summary>
        /// The set of <see cref="EzAnalysisSystem"/> values supported by this ruleset.
        /// </summary>
        EzAnalysisSystem SupportedAnalysisSystems { get; }
    }
}
