// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Extensions;
using osu.Game.Graphics;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking.Statistics;
using osuTK.Graphics;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Original / Now / V1 accuracy, score and judgement-count comparison for Ez results HUD layouts.
    /// </summary>
    public partial class EzResultsScoreComparison : EzResultsAnalysisComponent
    {
        public EzResultsScoreComparison()
        {
            Width = 260;
            Height = 240;
        }

        protected override bool RequiresPlayableBeatmap => true;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        internal long DisplayedNowScore { get; private set; }

        internal long DisplayedV1Score { get; private set; }

        protected override void ApplySnapshot(EzResultsScoreSnapshot snapshot, int generation)
        {
            if (!IsCurrentLoad(generation))
                return;

            if (snapshot.HitEvents.Count == 0 || snapshot.PlayableBeatmap == null)
            {
                ShowDataUnavailable();
                return;
            }

            ReplaceContent(createTable(buildComparison(snapshot)));
        }

        protected override void ShowPreviewFallback()
        {
            ReplaceContent(createTable(ComparisonSnapshot.Preview()));
        }

        private SimpleStatisticTable createTable(ComparisonSnapshot comparison)
        {
            var items = new List<SimpleStatisticItem<string>>
            {
                makeItem("Acc Original", comparison.OriginalAccuracy, colours.Blue1),
                makeItem("Acc Now Setting", comparison.NowAccuracy, colours.Blue1),
                makeItem("Acc v1 Algorithm", comparison.V1Accuracy, colours.Blue1),
                makeItem("Score Original", comparison.OriginalScore, colours.Orange1),
                makeItem("Score Now Setting", comparison.NowScore, colours.Orange1),
                makeItem("Score v1 Algorithm", comparison.V1Score, colours.Orange1),
                makeItem("Pauses", comparison.Pauses, Color4.White),
                makeItem("↓", "Now | V1", colours.Gray8),
            };

            foreach (var row in comparison.Judgements)
                items.Add(makeItem(row.Name, row.Value, row.Colour));

            return new SimpleStatisticTable(1, items.ToArray())
            {
                RelativeSizeAxes = Axes.X,
            };
        }

        private static SimpleStatisticItem<string> makeItem(string name, string value, Colour4 colour)
        {
            return new SimpleStatisticItem<string>(name)
            {
                Value = value,
                Colour = colour,
            };
        }

        private ComparisonSnapshot buildComparison(EzResultsScoreSnapshot snapshot)
        {
            var score = snapshot.Score;
            var beatmap = snapshot.PlayableBeatmap!;
            var ruleset = score.Ruleset.CreateInstance();
            var hitEvents = snapshot.HitEvents;
            var now = simulate(ruleset, beatmap, score, hitEvents, legacy: false, snapshot.JudgeMode);
            var v1 = simulate(ruleset, beatmap, score, hitEvents, legacy: true, null);
            DisplayedNowScore = now.Score;
            DisplayedV1Score = v1.Score;
            var judgements = new List<JudgementRow>();

            foreach (var result in ruleset.GetValidHitResults(score).Where(r => r.IsBasic() || r is HitResult.Miss or HitResult.Poor))
            {
                now.Counts.TryGetValue(result, out int nowCount);
                v1.Counts.TryGetValue(result, out int v1Count);

                if (nowCount == 0 && v1Count == 0)
                    continue;

                string name = snapshot.JudgeMode is { } judgeMode
                    ? result.GetJudgeModeDisplayName(judgeMode).ToString()
                    : result.GetJudgeModeDisplayName().ToString();

                judgements.Add(new JudgementRow(
                    name,
                    $"{nowCount} | {v1Count}",
                    colours.ForHitResult(result)));
            }

            double originalAccuracy = snapshot.IsHypothetical ? snapshot.Accuracy : snapshot.StoredScore.Accuracy;
            long originalScore = snapshot.IsHypothetical ? snapshot.TotalScore : snapshot.StoredScore.TotalScore;

            return new ComparisonSnapshot(
                formatAccuracy(originalAccuracy),
                formatAccuracy(now.Accuracy),
                formatAccuracy(v1.Accuracy),
                formatScore(originalScore),
                formatScore(now.Score),
                formatScore(v1.Score),
                snapshot.StoredScore.Pauses.Count.ToString(),
                judgements);
        }

        private static SimulatedScore simulate(Ruleset ruleset, IBeatmap beatmap, ScoreInfo score, IReadOnlyList<HitEvent> hitEvents, bool legacy, EzEnumJudgeMode? judgeMode)
        {
            var processor = ruleset.CreateScoreProcessor();
            processor.IsLegacyScore = legacy;

            if (!legacy)
                processor.ApplyJudgeModeOverride(judgeMode);

            processor.Mods.Value = score.Mods;
            processor.ApplyBeatmap(beatmap);

            var counts = new Dictionary<HitResult, int>();

            foreach (var hitEvent in hitEvents)
            {
                var result = hitEvent.Result;

                if (result == HitResult.None)
                    continue;

                counts[result] = counts.GetValueOrDefault(result) + 1;
                processor.ApplyResult(new JudgementResult(hitEvent.HitObject, hitEvent.HitObject.CreateJudgement())
                {
                    Type = result,
                    TimeOffset = hitEvent.TimeOffset,
                });
            }

            double accuracy = legacy ? processor.AccuracyClassic.Value : processor.Accuracy.Value;
            return new SimulatedScore(accuracy, processor.TotalScore.Value, counts);
        }

        private static string formatAccuracy(double accuracy) => (accuracy * 100).ToString("F1", CultureInfo.InvariantCulture) + "%";

        private static string formatScore(long score) => (score / 1000.0).ToString("F0", CultureInfo.InvariantCulture) + "k";

        private readonly record struct SimulatedScore(double Accuracy, long Score, Dictionary<HitResult, int> Counts);

        private readonly record struct JudgementRow(string Name, string Value, Colour4 Colour);

        private readonly record struct ComparisonSnapshot(
            string OriginalAccuracy,
            string NowAccuracy,
            string V1Accuracy,
            string OriginalScore,
            string NowScore,
            string V1Score,
            string Pauses,
            IReadOnlyList<JudgementRow> Judgements)
        {
            public static ComparisonSnapshot Preview() => new ComparisonSnapshot(
                "98.5%",
                "98.1%",
                "97.6%",
                "985k",
                "981k",
                "976k",
                "0",
                [
                    new JudgementRow("Perfect", "280 | 274", Color4.White),
                    new JudgementRow("Great", "32 | 36", Color4.White),
                    new JudgementRow("Miss", "1 | 2", Color4.White),
                ]);
        }
    }
}
