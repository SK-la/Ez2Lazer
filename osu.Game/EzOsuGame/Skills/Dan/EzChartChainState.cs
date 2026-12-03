// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Analysis;
using osu.Game.EzOsuGame.LocalProfile;
using osu.Game.EzOsuGame.Skills.Mina;
using osu.Game.EzOsuGame.Skills.SkillTag;
using osu.Game.EzOsuGame.Skills.SSR;
using Realms;

namespace osu.Game.EzOsuGame.Skills.Dan
{
    /// <summary>
    /// One read of the chart skill chain's persisted state, plus every per-stage answer derived from it: the
    /// charts the chain may rate, which charts each stage still owes a row, and which are settled without one.
    /// <para>
    /// The three backfill stages, the status readout and the player-chain debt all consume this single
    /// derivation. They previously each re-stated "does this chart still need X" against their own set of
    /// queries, so one rule - or one fix to it - had to be applied per reader and the readers could disagree
    /// (the dan stage retrying charts it could never rate is what that cost). Here the rules live once, the
    /// candidate universe is scanned once per read, and a stage that settles a chart without a row is settled
    /// for every consumer at the same time.
    /// </para>
    /// <para>
    /// Everything is derived from the rows themselves, so a verdict retires itself the moment those rows
    /// change. Nothing here is persisted, and the sets are already filtered to rateable charts.
    /// </para>
    /// </summary>
    public sealed class EzChartChainState
    {
        private readonly struct RateableChartMeta
        {
            public readonly int KeyCount;
            public readonly double? SunnyStarRating;
            public readonly double HoldRatio;
            public readonly bool MissingMinaRating;

            public RateableChartMeta(int keyCount, double? sunnyStarRating, double holdRatio, bool missingMinaRating)
            {
                KeyCount = keyCount;
                SunnyStarRating = sunnyStarRating;
                HoldRatio = holdRatio;
                MissingMinaRating = missingMinaRating;
            }
        }

        private EzChartChainState(
            IReadOnlyDictionary<string, Guid> rateableBeatmapIds,
            IReadOnlyList<EzDataStateFacet> facets,
            IReadOnlySet<string> settledMsd,
            IReadOnlySet<string> minaRatingOwed,
            IReadOnlySet<string> completeMsd,
            IReadOnlySet<string> unrateableMsd,
            IReadOnlySet<string> settledCsi,
            IReadOnlySet<string> completeCsi,
            IReadOnlySet<string> completeDan,
            IReadOnlySet<string> unresolvableDan,
            bool danStale)
        {
            RateableBeatmapIds = rateableBeatmapIds;
            Facets = facets;

            RateableCharts = rateableBeatmapIds.Keys.ToHashSet(StringComparer.Ordinal);
            SettledMsd = settledMsd;
            CompleteMsd = completeMsd;
            UnrateableMsd = unrateableMsd;
            SettledChartSkillInfo = settledCsi;
            CompleteChartSkillInfo = completeCsi;
            CompleteChartDan = completeDan;
            UnresolvableChartDan = unresolvableDan;

            MsdOwed = RateableCharts.Where(h => !settledMsd.Contains(h)).ToHashSet(StringComparer.Ordinal);
            MinaRatingOwed = minaRatingOwed;
            MsdWorkOwed = MsdOwed.Union(MinaRatingOwed, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);

            // CSI is chart structure only, so it is owed for every rateable chart without a settled row - Mina
            // settlement is no longer a precondition. The second term is a CSI row an unrateable Mina invalidated:
            // it came from the stub axis rather than from real axes, so it is re-queued to be replaced by the stub
            // form the chain settles with - it counts as settled, so nothing else would ever revisit it.
            ChartSkillInfoOwed = RateableCharts.Where(h => !settledCsi.Contains(h))
                                               .Union(completeCsi.Where(unrateableMsd.Contains), StringComparer.Ordinal)
                                               .ToHashSet(StringComparer.Ordinal);

            // Dan has no settled-miss row form. Owed means missing a row or inputs are stale — not "hide existing rows".
            ChartDanOwed = completeMsd.Where(h => !unresolvableDan.Contains(h))
                                      .Where(h => danStale || !completeDan.Contains(h))
                                      .ToHashSet(StringComparer.Ordinal);

            SettledChartDan = unrateableMsd.Union(unresolvableDan, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        }

        /// <summary>Mania charts the chain may rate at all (<see cref="EzChartChainCoverage.IsRateableChart"/>).</summary>
        public IReadOnlySet<string> RateableCharts { get; }

        /// <summary>Rateable charts grouped by hash to their Realm id, so a stage can load the beatmap it rates.</summary>
        public IReadOnlyDictionary<string, Guid> RateableBeatmapIds { get; }

        public int RateableChartCount => RateableBeatmapIds.Count;

        /// <summary>Charts Mina settled - with a complete axis set or as a settled unrateable.</summary>
        public IReadOnlySet<string> SettledMsd { get; }

        /// <summary>Charts with a complete current Mina axis set.</summary>
        public IReadOnlySet<string> CompleteMsd { get; }

        /// <summary>Charts Mina settled as unrateable; no later facet can produce a row for them.</summary>
        public IReadOnlySet<string> UnrateableMsd { get; }

        /// <summary>Charts with a current CSI row (a result or the unavailable stub).</summary>
        public IReadOnlySet<string> SettledChartSkillInfo { get; }

        /// <summary>Charts with a current CSI row that is a result rather than a stub.</summary>
        public IReadOnlySet<string> CompleteChartSkillInfo { get; }

        /// <summary>Charts with a stored ChartDan row (readable even when <see cref="EzDataStateFacet.IsStale"/>).</summary>
        public IReadOnlySet<string> CompleteChartDan { get; }

        /// <summary>
        /// Charts that have a complete Mina but whose stored inputs resolve to no dan at all, so the dan stage can
        /// never write a row for them.
        /// </summary>
        public IReadOnlySet<string> UnresolvableChartDan { get; }

        /// <summary>Charts the dan stage is settled for without holding a row.</summary>
        public IReadOnlySet<string> SettledChartDan { get; }

        /// <summary>Charts Mina still owes a result for - the Mina stage's missing set.</summary>
        public IReadOnlySet<string> MsdOwed { get; }

        /// <summary>Charts with current Mina axes but missing the corresponding Realm Mina SR or PP scalar.</summary>
        public IReadOnlySet<string> MinaRatingOwed { get; }

        /// <summary>Charts the Mina maintenance stage must process for either axes or Realm rating scalars.</summary>
        public IReadOnlySet<string> MsdWorkOwed { get; }

        /// <summary>Charts the CSI stage still owes a result for, heal set included.</summary>
        public IReadOnlySet<string> ChartSkillInfoOwed { get; }

        /// <summary>Charts the dan stage still owes a row for.</summary>
        public IReadOnlySet<string> ChartDanOwed { get; }

        /// <summary>
        /// The facets this state declares, in dependency order, ready for the generic
        /// <see cref="EzDataStateChecker"/>. A facet added to the chain shows up in the readout without touching it.
        /// </summary>
        public IReadOnlyList<EzDataStateFacet> Facets { get; }

        /// <summary>
        /// The completeness report for this state. Counted from the same rows the stages filter on, so
        /// "Pending &gt; 0" and "the next backfill has work" cannot disagree.
        /// </summary>
        public EzDataStateReport ToReport(DateTimeOffset measuredAt) => new EzDataStateReport
        {
            UniverseCount = RateableChartCount,
            Facets = Facets.Select(EzDataStateChecker.Count).ToList(),
            MeasuredAt = measuredAt,
        };

        /// <summary>
        /// Derives the whole state in one Realm read. Call inside <c>RealmAccess.Run</c>; the returned state holds
        /// no Realm references, so it outlives the transaction.
        /// </summary>
        internal static EzChartChainState Build(Realm r)
        {
            ArgumentNullException.ThrowIfNull(r);

            int minaRevision = EzMinaEngine.VERSION;
            int csiRevision = EzCSIEngine.VERSION;
            int danRevision = EzDanEngine.VERSION;

            // A system is current only when the systems it reads are current too. Its stored rows were derived from
            // their values, so a bump upstream makes the rows stale even though this system's own revision did not
            // move. What is recorded per system stays its own algorithm revision: recomputing downstream re-stamps
            // the same number, and the chain settles because the upstream really is current by then.
            //
            // The edges are the ones the maintenance catalog declares, restated here as the chain's own reading:
            // CSI reads Mina, and dan reads CSI, Mina and the Sunny rating.
            bool minaStale = !isApplied(r, EzAnalysisSystem.Mina, minaRevision);
            bool ssrStale = isSsrStale(r);
            bool csiStale = !isApplied(r, EzAnalysisSystem.CSI, csiRevision) || minaStale;
            bool danStale = !isApplied(r, EzAnalysisSystem.Dan, danRevision) || csiStale || minaStale || ssrStale;

            var rateableBeatmapIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
            var rateableChartMeta = new Dictionary<string, RateableChartMeta>(StringComparer.Ordinal);

            foreach (var beatmap in r.All<BeatmapInfo>().Where(b => b.BeatmapSet != null).AsEnumerable())
            {
                if (beatmap.Ruleset.OnlineID != EzLocalProfileConstants.MANIA_RULESET_ID)
                    continue;

                if (string.IsNullOrEmpty(beatmap.Hash))
                    continue;

                if (!EzChartChainCoverage.IsRateableKeyCount((int)Math.Round(beatmap.Difficulty.CircleSize)))
                    continue;

                rateableBeatmapIds[beatmap.Hash] = beatmap.ID;

                int keyCount = (int)Math.Round(beatmap.Difficulty.CircleSize);
                double? sunnySR = beatmap.EzRatingData.SunnySR >= 0 ? beatmap.EzRatingData.SunnySR : null;
                double holdRatio = EzHoldMetrics.HoldRatio(beatmap);

                if (double.IsNaN(holdRatio))
                    holdRatio = 0;

                bool missingMinaRating = beatmap.EzRatingData.MinaSR < 0 || beatmap.EzRatingData.MinaPP < 0;
                rateableChartMeta[beatmap.Hash] = new RateableChartMeta(keyCount, sunnySR, holdRatio, missingMinaRating);
            }

            var msdRowsForReader = new List<EzBeatmapSkillValue>();
            var msdSkillsAtRevision = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
            string msdSystemId = EzAnalysisSystem.Mina.ToStorageId();

            foreach (var value in r.All<EzBeatmapSkillValue>()
                                   .Where(v => v.SystemId == msdSystemId)
                                   .AsEnumerable())
            {
                if (!rateableBeatmapIds.ContainsKey(value.BeatmapHash))
                    continue;

                msdRowsForReader.Add(value);

                if ((EzSkillRowState)value.State != EzSkillRowState.Current)
                    continue;

                if (!msdSkillsAtRevision.TryGetValue(value.BeatmapHash, out var skills))
                {
                    skills = new Dictionary<string, double>(StringComparer.Ordinal);
                    msdSkillsAtRevision[value.BeatmapHash] = skills;
                }

                skills[value.SkillId] = value.Value;
            }

            var msdRows = EzRealmFacetReader.Read(
                msdRowsForReader,
                static v => v.BeatmapHash,
                static v => (EzSkillRowState)v.State == EzSkillRowState.Unrateable);

            var csiInfoRows = r.All<EzBeatmapChartSkillInfo>()
                               .AsEnumerable()
                               .Where(v => rateableBeatmapIds.ContainsKey(v.BeatmapHash))
                               .ToArray();

            var currentCsiAxes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            string csiSystemId = EzAnalysisSystem.CSI.ToStorageId();

            foreach (var value in r.All<EzBeatmapSkillValue>()
                                   .Where(v => v.SystemId == csiSystemId
                                               && v.RulesetOnlineId == EzLocalProfileConstants.MANIA_RULESET_ID
                                               && v.AlgorithmVersion == csiRevision
                                               && (EzSkillRowState)v.State == EzSkillRowState.Current)
                                   .AsEnumerable())
            {
                if (!rateableBeatmapIds.ContainsKey(value.BeatmapHash) || !double.IsFinite(value.Value))
                    continue;

                if (!currentCsiAxes.TryGetValue(value.BeatmapHash, out var axisIds))
                    currentCsiAxes[value.BeatmapHash] = axisIds = new HashSet<string>(StringComparer.Ordinal);

                axisIds.Add(value.SkillId);
            }

            bool hasCompleteCsiAxes(string hash)
                => currentCsiAxes.TryGetValue(hash, out var axisIds)
                   && EzManiaLNAxisExtensions.StructureIds.All(axisIds.Contains);

            var csiRows = EzRealmFacetReader.Read(
                csiStale
                    ? csiInfoRows
                    : csiInfoRows.Where(v => v.KeyCount < 0 || (v.InfoVersion == csiRevision && hasCompleteCsiAxes(v.BeatmapHash))),
                static v => v.BeatmapHash,
                static v => v.KeyCount < 0);

            // ChartDan has no settled-miss row form, so no row of it is a stub.
            var danRows = EzRealmFacetReader.Read(
                r.All<EzChartDan>()
                 .AsEnumerable()
                 .Where(v => rateableBeatmapIds.ContainsKey(v.BeatmapHash)),
                static v => v.BeatmapHash,
                static _ => false);

            // Mina settles either with a complete axis set or as the unrateable stub. Completeness is a property of
            // the whole axis set, so it is read separately from the per-row revision state above.
            var unrateableMsd = msdRows.Where(static kv => kv.Value.CurrentStub).Select(static kv => kv.Key).ToHashSet(StringComparer.Ordinal);
            var completeMsdSkills = readCompleteMsdSkills(msdRows, msdSkillsAtRevision);
            var completeMsd = completeMsdSkills.Keys.ToHashSet(StringComparer.Ordinal);
            string overallId = EzMinaSkillAxis.Overall.ToMetaId();
            var minaRatingOwed = completeMsd.Where(hash => rateableChartMeta[hash].MissingMinaRating
                                                           && completeMsdSkills[hash].TryGetValue(overallId, out double overall)
                                                           && overall > 0)
                                            .ToHashSet(StringComparer.Ordinal);

            var settledMsd = minaStale
                ? new HashSet<string>(StringComparer.Ordinal)
                : completeMsd.Union(unrateableMsd, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);

            var settledCsi = csiStale
                ? new HashSet<string>(StringComparer.Ordinal)
                : csiRows.Select(static kv => kv.Key).ToHashSet(StringComparer.Ordinal);
            var completeCsi = csiStale
                ? new HashSet<string>(StringComparer.Ordinal)
                : csiRows.Where(static kv => !kv.Value.CurrentStub).Select(static kv => kv.Key).ToHashSet(StringComparer.Ordinal);
            var completeDan = danRows.Select(static kv => kv.Key).ToHashSet(StringComparer.Ordinal);

            var unresolvableDan = deriveUnresolvableChartDan(completeMsdSkills, rateableChartMeta);
            var settledChartDan = unrateableMsd.Union(unresolvableDan, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);

            int universe = rateableBeatmapIds.Count;

            var facets = new[]
            {
                new EzDataStateFacet
                {
                    Id = "Mina",
                    CurrentRevision = minaRevision,
                    UniverseCount = universe,
                    Rows = msdRows,
                    IsStale = minaStale,
                },
                new EzDataStateFacet
                {
                    Id = "CSI",
                    CurrentRevision = csiRevision,
                    UniverseCount = universe,
                    Rows = csiRows,
                    SettledWithoutRow = unrateableMsd,
                    IsStale = csiStale,
                },
                new EzDataStateFacet
                {
                    Id = "Dan",
                    CurrentRevision = danRevision,
                    UniverseCount = universe,
                    Rows = danRows,
                    SettledWithoutRow = settledChartDan,
                    IsStale = danStale,
                },
            };

            return new EzChartChainState(
                rateableBeatmapIds,
                facets,
                settledMsd,
                minaRatingOwed,
                completeMsd,
                unrateableMsd,
                settledCsi,
                completeCsi,
                completeDan,
                unresolvableDan,
                danStale);
        }

        /// <summary>Whether a system has run at <paramref name="revision"/>; a missing stamp reads as out of date.</summary>
        private static bool isApplied(Realm r, EzAnalysisSystem system, int revision)
            => (r.Find<EzAnalysisState>(system.ToStorageId())?.AppliedVersion ?? 0) == revision;

        /// <summary>
        /// Whether the Sunny ratings the chain reads are behind.
        /// </summary>
        /// <remarks>
        /// The tuning coefficients are part of the algorithm even though editing them never bumps its revision, so a
        /// library rated with another pair is stale for the same reason a version bump makes it stale.
        /// </remarks>
        private static bool isSsrStale(Realm r)
            => !isApplied(r, EzAnalysisSystem.SSR, EzSSRUnit.VERSION) || EzSSRTuningSnapshot.IsPending;

        /// <summary>
        /// Chart Mina axis sets that are complete at the current revision, keyed by hash, for the two verdicts that
        /// need the axes rather than a row's revision: whether Mina settled, and whether a dan resolves from them.
        /// </summary>
        private static Dictionary<string, IReadOnlyDictionary<string, double>> readCompleteMsdSkills(
            IReadOnlyDictionary<string, EzFacetRowState> msdRows,
            IReadOnlyDictionary<string, Dictionary<string, double>> msdSkillsAtRevision)
        {
            var complete = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);

            foreach (var (hash, skills) in msdSkillsAtRevision)
            {
                if (!msdRows.TryGetValue(hash, out var state) || state.CurrentStub)
                    continue;

                if (EzMinaUnit.IsCurrentMinaCache(skills))
                    complete[hash] = skills;
            }

            return complete;
        }

        /// <summary>
        /// Charts whose complete Mina resolves to no dan: the dan stage's own write gate
        /// (<see cref="EzDanEngine.FromMsd"/> resolving nothing) applied to the inputs that stage reads.
        /// </summary>
        private static HashSet<string> deriveUnresolvableChartDan(
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> completeMsdSkills,
            IReadOnlyDictionary<string, RateableChartMeta> rateableChartMeta)
        {
            var unresolvable = new HashSet<string>(StringComparer.Ordinal);

            foreach (var (hash, msd) in completeMsdSkills)
            {
                if (!rateableChartMeta.TryGetValue(hash, out var meta))
                    continue;

                int keyCount = meta.KeyCount;
                if (keyCount <= 0)
                    keyCount = 4;

                // The hold ratio is a hitobject ratio carried on the scan-time meta, not a stored metric.
                double holdRatio = meta.HoldRatio;

                if (EzDanEngine.FromMsd(msd, keyCount, holdRatio, meta.SunnyStarRating) == null)
                    unresolvable.Add(hash);
            }

            return unresolvable;
        }
    }
}
