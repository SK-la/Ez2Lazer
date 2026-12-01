// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.SkillTag;

namespace osu.Game.EzOsuGame.Skills.Dan
{
    /// <summary>
    /// In-memory DTO for <see cref="EzChartDan"/> (nomod baseline + skillset stamps).
    /// </summary>
    public sealed class EzPersistedChartDan
    {
        public const char ENTRY_SEPARATOR = '\u001e';
        public const char FIELD_SEPARATOR = '\u001f';

        public string BeatmapHash { get; init; } = string.Empty;

        public Guid BeatmapId { get; init; }

        public int AlgorithmVersion { get; init; } = EzDanEngine.VERSION;

        public int KeyCount { get; init; }

        public double HoldRatio { get; init; }

        public double OverallMsd { get; init; }

        public double RcRawDan { get; init; } = -1;

        public string RcLabel { get; init; } = string.Empty;

        public double LnRawDan { get; init; } = -1;

        public string LnLabel { get; init; } = string.Empty;

        public IReadOnlyDictionary<string, string> RcSkillsetLabels { get; init; }
            = new Dictionary<string, string>();

        public IReadOnlyDictionary<string, string> LnSkillsetLabels { get; init; }
            = new Dictionary<string, string>();

        public DateTimeOffset ComputedAt { get; init; }

        public bool HasSide(EzDanSide side) => side == EzDanSide.Ln ? LnRawDan >= 0 : RcRawDan >= 0;

        public string? LabelFor(EzDanSide side)
        {
            if (side == EzDanSide.Ln)
                return LnRawDan >= 0 && !string.IsNullOrEmpty(LnLabel) ? LnLabel : null;

            return RcRawDan >= 0 && !string.IsNullOrEmpty(RcLabel) ? RcLabel : null;
        }

        public IReadOnlyDictionary<string, string> SkillsetLabelsFor(EzDanSide side) => side == EzDanSide.Ln ? LnSkillsetLabels : RcSkillsetLabels;

        /// <summary>
        /// Nomod DualPanel overlay: keep baseline Sunny RC/LN when present; only take missing halves from <paramref name="live"/>.
        /// Avoids Mina <c>SrToRawDan</c> clamping to stellium (star badge) overwriting good Realm labels.
        /// </summary>
        public static EzPersistedChartDan MergeNomodBaselineWithLive(EzPersistedChartDan baseline, EzPersistedChartDan live)
        {
            bool keepRc = baseline.HasSide(EzDanSide.Rc);
            bool keepLn = baseline.HasSide(EzDanSide.Ln);

            return new EzPersistedChartDan
            {
                BeatmapHash = baseline.BeatmapHash,
                BeatmapId = baseline.BeatmapId,
                AlgorithmVersion = baseline.AlgorithmVersion,
                KeyCount = baseline.KeyCount > 0 ? baseline.KeyCount : live.KeyCount,
                HoldRatio = live.HoldRatio > 0 ? live.HoldRatio : baseline.HoldRatio,
                OverallMsd = baseline.OverallMsd > 0 ? baseline.OverallMsd : live.OverallMsd,
                RcRawDan = keepRc ? baseline.RcRawDan : live.RcRawDan,
                RcLabel = keepRc ? baseline.RcLabel : live.RcLabel,
                RcSkillsetLabels = keepRc ? baseline.RcSkillsetLabels : live.RcSkillsetLabels,
                LnRawDan = keepLn ? baseline.LnRawDan : live.LnRawDan,
                LnLabel = keepLn ? baseline.LnLabel : live.LnLabel,
                LnSkillsetLabels = keepLn ? baseline.LnSkillsetLabels : live.LnSkillsetLabels,
                ComputedAt = DateTimeOffset.UtcNow,
            };
        }

        public EzChartDanVerdict? ToVerdict(EzDanSide side)
        {
            string? label = LabelFor(side);
            if (label == null)
                return null;

            double raw = side == EzDanSide.Ln ? LnRawDan : RcRawDan;

            return new EzChartDanVerdict
            {
                RawDan = raw,
                Label = label,
                KeyCount = KeyCount,
                Side = side,
                OverallMsd = OverallMsd,
                HoldRatio = HoldRatio,
                AlgorithmVersion = AlgorithmVersion,
            };
        }

        /// <summary>
        /// Side and LN gate from beatmap object counts (ChartDan / radar / player nomod), not from this row's
        /// stored <see cref="HoldRatio"/>.
        /// </summary>
        public EzChartDanVerdict? ToPresentationVerdict(BeatmapInfo beatmapInfo)
        {
            ArgumentNullException.ThrowIfNull(beatmapInfo);

            int keyCount = KeyCount > 0 ? KeyCount : EzHoldMetrics.ResolveKeyCount(beatmapInfo);
            var side = EzDanAlgorithm.PreferredPresentationSide(beatmapInfo, keyCount);
            return ToVerdict(side) ?? ToVerdict(side == EzDanSide.Ln ? EzDanSide.Rc : EzDanSide.Ln);
        }

        /// <summary>
        /// Build nomod persisted chart dan from stored Mina (+ optional CSI / ssr). No playable / Mina / LeoBlack.
        /// RC and LN halves may both be written (Ez DualPanel). LN when
        /// <see cref="EzDanAlgorithm.AllowsPersistedChartLnHalf"/>; RC always attempted.
        /// </summary>
        /// <param name="holdCount">Column hold objects; pass &lt; 0 when unknown (ratio-only LN gate).</param>
        public static EzPersistedChartDan? TryComputeFromStored(
            string beatmapHash,
            Guid beatmapId,
            IReadOnlyDictionary<string, double> msd,
            int keyCount,
            double holdRatio,
            double? sunnySR,
            EzChartSkillInfo? chartInfo,
            int holdCount = -1)
        {
            if (string.IsNullOrEmpty(beatmapHash))
                return null;

            var set = EzDanSet.Create(msd, keyCount, holdRatio, sunnySR, chartInfo, holdCount);
            double overallMean = 0;

            if (set == null)
            {
                // A chart the tables cannot rate still has a rating axis; keep it so callers can display the
                // overall value even when no side resolves. Read straight off the axes, not re-derived.
                if (!msd.TryGetValue(EzMinaSkillAxis.Overall.ToMetaId(), out overallMean) || overallMean <= 0)
                    return null;
            }

            var rc = set?.For(EzDanSide.Rc);
            var ln = set?.For(EzDanSide.Ln);

            return new EzPersistedChartDan
            {
                BeatmapHash = beatmapHash,
                BeatmapId = beatmapId,
                AlgorithmVersion = EzDanEngine.VERSION,
                KeyCount = keyCount,
                HoldRatio = holdRatio,
                OverallMsd = set?.OverallMsd ?? overallMean,
                RcRawDan = rc?.RawDan ?? -1,
                RcLabel = rc?.Label ?? string.Empty,
                LnRawDan = ln?.RawDan ?? -1,
                LnLabel = ln?.Label ?? string.Empty,
                RcSkillsetLabels = rc?.SkillsetLabels ?? new Dictionary<string, string>(),
                LnSkillsetLabels = ln?.SkillsetLabels ?? new Dictionary<string, string>(),
                ComputedAt = DateTimeOffset.UtcNow,
            };
        }

        public static EzPersistedChartDan FromAnalysisResult(string beatmapHash, Guid beatmapId, EzDanSet dan)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(beatmapHash);
            ArgumentNullException.ThrowIfNull(dan);

            var rc = dan.For(EzDanSide.Rc);
            var ln = dan.For(EzDanSide.Ln);

            return new EzPersistedChartDan
            {
                BeatmapHash = beatmapHash,
                BeatmapId = beatmapId,
                AlgorithmVersion = EzDanEngine.VERSION,
                KeyCount = dan.KeyCount,
                HoldRatio = dan.HoldRatio,
                OverallMsd = dan.OverallMsd,
                RcRawDan = rc?.RawDan ?? -1,
                RcLabel = rc?.Label ?? string.Empty,
                RcSkillsetLabels = rc?.SkillsetLabels ?? new Dictionary<string, string>(),
                LnRawDan = ln?.RawDan ?? -1,
                LnLabel = ln?.Label ?? string.Empty,
                LnSkillsetLabels = ln?.SkillsetLabels ?? new Dictionary<string, string>(),
                ComputedAt = DateTimeOffset.UtcNow,
            };
        }

        public static string JoinSkillsetLabels(IReadOnlyDictionary<string, string>? labels)
        {
            if (labels == null || labels.Count == 0)
                return string.Empty;

            return string.Join(ENTRY_SEPARATOR, labels
                                                .Where(static kvp => !string.IsNullOrEmpty(kvp.Key) && !string.IsNullOrEmpty(kvp.Value))
                                                .Select(static kvp => kvp.Key + FIELD_SEPARATOR + kvp.Value));
        }

        public static IReadOnlyDictionary<string, string> ParseSkillsetLabels(string? joined)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(joined))
                return result;

            foreach (string entry in joined.Split(ENTRY_SEPARATOR, StringSplitOptions.RemoveEmptyEntries))
            {
                int sep = entry.IndexOf(FIELD_SEPARATOR);
                if (sep <= 0 || sep >= entry.Length - 1)
                    continue;

                string id = entry[..sep];
                string label = entry[(sep + 1)..];
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(label))
                    result[id] = label;
            }

            return result;
        }
    }
}
