// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.HUD.Results
{
    internal static class EzResultsEditorPreviewScore
    {
        private const int synthetic_count = 48;

        private static readonly double[] offsets =
        {
            -18, -12, -6, 4, 9, 16, -20, 8, 14, -3, 11, -9, 2, 19, -15, 7,
        };

        public static ScoreInfo Create(WorkingBeatmap working, RulesetInfo rulesetInfo, IReadOnlyList<Mod> mods, APIUser? user = null)
        {
            IBeatmap? playable = null;

            if (working is not DummyWorkingBeatmap)
            {
                try
                {
                    playable = working.GetPlayableBeatmap(rulesetInfo, mods);
                }
                catch
                {
                    playable = null;
                }
            }

            if (playable == null || playable.HitObjects.Count == 0)
                playable = CreateSyntheticBeatmap(working.BeatmapInfo);

            try
            {
                return CreateFromBeatmap(playable, rulesetInfo, mods, user);
            }
            catch
            {
                return CreateFromBeatmap(CreateSyntheticBeatmap(working.BeatmapInfo), rulesetInfo, mods, user);
            }
        }

        public static ScoreInfo CreateSynthetic(RulesetInfo rulesetInfo, BeatmapInfo beatmapInfo, APIUser? user = null)
            => CreateFromBeatmap(CreateSyntheticBeatmap(beatmapInfo), rulesetInfo, Array.Empty<Mod>(), user);

        public static Beatmap CreateSyntheticBeatmap(BeatmapInfo beatmapInfo)
        {
            var info = new BeatmapInfo(
                beatmapInfo.Ruleset?.Clone(),
                beatmapInfo.Difficulty?.Clone() ?? new BeatmapDifficulty(),
                beatmapInfo.Metadata?.DeepClone() ?? new BeatmapMetadata())
            {
                DifficultyName = beatmapInfo.DifficultyName,
                Hash = beatmapInfo.Hash,
                MD5Hash = beatmapInfo.MD5Hash,
                OnlineMD5Hash = beatmapInfo.OnlineMD5Hash,
                OnlineID = beatmapInfo.OnlineID,
                Length = beatmapInfo.Length,
                BPM = beatmapInfo.BPM,
                StarRating = beatmapInfo.StarRating,
                StatusInt = beatmapInfo.StatusInt,
            };

            var beatmap = new Beatmap { BeatmapInfo = info };

            for (int i = 0; i < synthetic_count; i++)
            {
                var hitObject = new HitObject { StartTime = i * 500 };
                hitObject.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
                beatmap.HitObjects.Add(hitObject);
            }

            return beatmap;
        }

        public static ScoreInfo CreateFromBeatmap(IBeatmap playable, RulesetInfo rulesetInfo, IReadOnlyList<Mod> mods, APIUser? user)
        {
            var ruleset = rulesetInfo.CreateInstance();
            var processor = ruleset.CreateScoreProcessor();
            processor.Mods.Value = mods;
            processor.ApplyBeatmap(playable);

            foreach (var hitEvent in CreateSampleHitEvents(playable.HitObjects))
            {
                var result = new JudgementResult(hitEvent.HitObject, hitEvent.HitObject.Judgement)
                {
                    Type = hitEvent.Result,
                };

                result.GameplayRate = 1;
                result.TimeOffset = hitEvent.TimeOffset;
                processor.ApplyResult(result);
            }

            var score = new ScoreInfo(playable.BeatmapInfo ?? new BeatmapInfo(), rulesetInfo)
            {
                Mods = mods.ToArray(),
                Date = DateTimeOffset.Now,
                Position = 1,
            };

            if (user != null)
                score.User = user;

            processor.PopulateScore(score);

            score.HealthGraph.Clear();

            foreach (var point in EzResultsHealthSeries.Simulate(score.HitEvents))
                score.HealthGraph.Add(point);

            return score;
        }

        public static List<HitEvent> CreateSampleHitEvents(IEnumerable<HitObject>? hitObjects)
        {
            var source = hitObjects == null ? new List<HitObject>() : enumerate(hitObjects).ToList();

            if (source.Count == 0)
                source = CreateSyntheticBeatmap(new BeatmapInfo()).HitObjects;

            var events = new List<HitEvent>(source.Count);
            HitObject? last = null;

            for (int i = 0; i < source.Count; i++)
            {
                var hitObject = source[i];
                events.Add(new HitEvent(offsets[i % offsets.Length], 1, sampleResult(hitObject, i), hitObject, last, null));
                last = hitObject;
            }

            return events;
        }

        private static HitResult sampleResult(HitObject hitObject, int index)
        {
            HitResult max = hitObject.Judgement.MaxResult;

            if (!max.IsBasic() || max == HitResult.Miss)
                return max;

            if (index % 41 == 40)
                return HitResult.Miss;

            if (index % 29 == 28 && max >= HitResult.Ok)
                return HitResult.Ok;

            if (index % 17 == 16 && max >= HitResult.Great)
                return HitResult.Great;

            return max;
        }

        private static IEnumerable<HitObject> enumerate(IEnumerable<HitObject> hitObjects)
        {
            foreach (var hitObject in hitObjects)
            {
                foreach (var nested in enumerate(hitObject.NestedHitObjects))
                    yield return nested;

                yield return hitObject;
            }
        }
    }
}
