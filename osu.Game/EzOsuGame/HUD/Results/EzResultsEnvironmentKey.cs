// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Cache identity for a results score under one live gameplay environment.
    /// </summary>
    public readonly record struct EzResultsEnvironmentKey(
        Guid ScoreId,
        string ScoreHash,
        int RulesetId,
        EzEnumJudgeMode JudgeMode,
        EzEnumHealthMode HealthMode,
        EzEnumJudgePrecedence JudgePrecedence,
        double OffsetPlusMania,
        double OffsetPlusNonMania,
        bool BmsPoorHitResultEnable)
    {
        public static EzResultsEnvironmentKey From(ScoreInfo score, GameplayEnvironment environment)
            => new EzResultsEnvironmentKey(
                score.ID,
                score.Hash ?? string.Empty,
                score.Ruleset.OnlineID,
                environment.JudgeMode,
                environment.HealthMode,
                environment.JudgePrecedence,
                environment.OffsetPlusMania,
                environment.OffsetPlusNonMania,
                environment.BmsPoorHitResultEnable);
    }
}
