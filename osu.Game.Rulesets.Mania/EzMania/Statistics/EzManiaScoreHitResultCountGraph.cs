// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Statistics;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Mania.EzMania.Helper;
using osu.Game.Rulesets.Mania.EzMania.ReplayJudge.Mappings;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Mania.EzMania.Statistics
{
    public partial class EzManiaScoreHitResultCountGraph : EzScoreHitResultCountGraph
    {
        private readonly EzEnumJudgeMode judgeMode;

        public EzManiaScoreHitResultCountGraph(ScoreInfo score)
            : base(score)
        {
            RulesetInstance = (ManiaRuleset)score.Ruleset.CreateInstance();
            judgeMode = Enum.IsDefined(typeof(EzEnumJudgeMode), score.JudgeMode)
                ? (EzEnumJudgeMode)score.JudgeMode
                : EzEnumJudgeMode.Lazer;
        }

        protected override Drawable? CreateColumnAccuracyDisplay(IReadOnlyList<HitEvent> columnHitEvents)
        {
            double? accuracy = CalculateColumnAccuracy(columnHitEvents, judgeMode);

            return accuracy is double value
                ? new OsuSpriteText
                {
                    Text = LocalisableString.Interpolate($"ACC: {value.FormatAccuracy()}"),
                    Font = OsuFont.GetFont(size: StatisticItem.FONT_SIZE, weight: FontWeight.Bold),
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre
                }
                : null;
        }

        internal static double? CalculateColumnAccuracy(IReadOnlyList<HitEvent> columnHitEvents, EzEnumJudgeMode judgeMode)
        {
            double totalBaseScore = 0;
            double totalMaximumBaseScore = 0;

            foreach (var hitEvent in columnHitEvents)
            {
                if (StableClassicJudgeModeJudgement.IsSelected(judgeMode))
                {
                    if (hitEvent.HitObject is not Note || hitEvent.HitObject is HeadNote)
                        continue;

                    totalBaseScore += JudgeModeHelper.GetBaseScoreForResult(judgeMode, hitEvent.Result);
                    totalMaximumBaseScore += JudgeModeHelper.GetBaseScoreForResult(judgeMode, HitResult.Perfect);
                    continue;
                }

                if (hitEvent.Result.AffectsAccuracy())
                    totalBaseScore += JudgeModeHelper.GetBaseScoreForResult(judgeMode, hitEvent.Result);

                HitResult maxResult = hitEvent.HitObject.Judgement.MaxResult;

                if (maxResult.AffectsAccuracy())
                    totalMaximumBaseScore += JudgeModeHelper.GetBaseScoreForResult(judgeMode, maxResult);
            }

            return totalMaximumBaseScore > 0 ? totalBaseScore / totalMaximumBaseScore : null;
        }
    }
}
