// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.EzOsuGame.HUD.Results
{
    /// <summary>
    /// Screen-scoped cache that backfills <see cref="ScoreInfo.HitEvents"/> and a simulated
    /// <see cref="ScoreInfo.HealthGraph"/> once per selected results score.
    /// </summary>
    public sealed class EzResultsScoreDataCache : IDisposable
    {
        private readonly object sync = new object();

        private EzResultsScoreDataLoader? loader;
        private ScoreInfo? currentScore;
        private EzResultsScoreSnapshot? snapshot;
        private Task<EzResultsScoreSnapshot>? inflight;
        private CancellationTokenSource? loadCancellation;
        private int generation;
        private int inflightHitEvents;
        private int inflightHealthGraph;
        private bool disposed;
        private readonly BindableInt backfillVersion = new BindableInt();

        /// <summary>
        /// Increments after a completed backfill is applied to the current score.
        /// Consumers should subscribe through a bound copy.
        /// </summary>
        public IBindable<int> BackfillVersion => backfillVersion;

        public EzResultsScoreSnapshot? CurrentSnapshot
        {
            get
            {
                lock (sync)
                    return snapshot;
            }
        }

        internal EzResultsScoreDataLoader? Loader => loader;

        public void Attach(BeatmapManager beatmapManager, ScoreManager? scoreManager, IEzReplaySession? replaySession)
            => Attach(new EzResultsScoreDataLoader(beatmapManager, scoreManager, replaySession));

        internal void Attach(EzResultsScoreDataLoader loader)
        {
            lock (sync)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                this.loader = loader;
            }
        }

        public Task<EzResultsScoreSnapshot> EnsureAsync(ScoreInfo score, CancellationToken cancellationToken)
        {
            Task<EzResultsScoreSnapshot> task;

            lock (sync)
            {
                ObjectDisposedException.ThrowIf(disposed, this);

                if (loader == null)
                    throw new InvalidOperationException($"{nameof(EzResultsScoreDataCache)} has not been attached.");

                if (snapshot != null && ReferenceEquals(currentScore, score) && snapshotMatchesScore(score, snapshot))
                    return Task.FromResult(snapshot);

                if (inflight != null && ReferenceEquals(currentScore, score) && inflightMatchesScore(score) && loadCancellation is { IsCancellationRequested: false } && !inflight.IsCompleted)
                    task = inflight;
                else
                {
                    if (!ReferenceEquals(currentScore, score))
                        cancelLocked();

                    currentScore = score;
                    snapshot = null;
                    inflightHitEvents = score.HitEvents.Count;
                    inflightHealthGraph = score.HealthGraph.Count;
                    loadCancellation?.Dispose();
                    loadCancellation = new CancellationTokenSource();
                    int loadGeneration = ++generation;
                    var loadToken = loadCancellation.Token;
                    inflight = task = loadAndStoreAsync(score, loadGeneration, loadToken);
                }
            }

            return task.WaitAsync(cancellationToken);
        }

        public static bool NeedsBackfill(ScoreInfo score) => score.HitEvents.Count == 0 || score.HealthGraph.Count == 0;

        private static bool snapshotMatchesScore(ScoreInfo score, EzResultsScoreSnapshot snapshot)
            => score.HitEvents.Count <= snapshot.HitEvents.Count && score.HealthGraph.Count <= snapshot.HealthGraph.Count;

        private bool inflightMatchesScore(ScoreInfo score)
            => score.HitEvents.Count == inflightHitEvents && score.HealthGraph.Count == inflightHealthGraph;

        public static void ApplyToScore(ScoreInfo score, EzResultsScoreSnapshot snapshot)
        {
            if (!ReferenceEquals(score, snapshot.Score))
                return;

            if (score.HitEvents.Count == 0 && snapshot.HitEvents.Count > 0)
                score.HitEvents = snapshot.HitEvents as List<HitEvent> ?? snapshot.HitEvents.ToList();

            if (score.HealthGraph.Count == 0 && snapshot.HealthGraph.Count > 0)
                score.HealthGraph = snapshot.HealthGraph as List<HealthValue> ?? snapshot.HealthGraph.ToList();
        }

        /// <summary>
        /// Notifies HUD consumers that the current score was mutated in place after backfill.
        /// </summary>
        public void NotifyBackfilled() => backfillVersion.Value++;

        public void Cancel()
        {
            lock (sync)
                cancelLocked();
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed)
                    return;

                disposed = true;
                cancelLocked();
            }
        }

        private async Task<EzResultsScoreSnapshot> loadAndStoreAsync(ScoreInfo score, int loadGeneration, CancellationToken cancellationToken)
        {
            var loaded = await loader!.LoadAsync(score, true, cancellationToken).ConfigureAwait(false);

            lock (sync)
            {
                if (loadGeneration == generation && ReferenceEquals(currentScore, score) && !cancellationToken.IsCancellationRequested)
                    snapshot = loaded;
            }

            return loaded;
        }

        private void cancelLocked()
        {
            generation++;
            snapshot = null;
            inflight = null;
            currentScore = null;

            if (loadCancellation == null)
                return;

            try
            {
                loadCancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            loadCancellation.Dispose();
            loadCancellation = null;
        }
    }
}
