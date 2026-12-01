// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.EzOsuGame.Analysis;

namespace osu.Game.EzOsuGame.Skills
{
    internal sealed class EzSkillTagAxisReadBatcher
    {
        private const int default_batch_window_milliseconds = 8;

        private readonly record struct BatchKey(EzAnalysisSystem System, int RulesetOnlineId, int AlgorithmVersion, string AxisSet);

        private sealed class PendingRequest
        {
            private readonly TaskCompletionSource<IReadOnlyDictionary<string, double>> completion
                = new TaskCompletionSource<IReadOnlyDictionary<string, double>>(TaskCreationOptions.RunContinuationsAsynchronously);

            private readonly CancellationTokenRegistration cancellationRegistration;

            public Task<IReadOnlyDictionary<string, double>> Task => completion.Task;

            public bool IsPending => !completion.Task.IsCompleted;

            public PendingRequest(CancellationToken cancellationToken)
            {
                if (cancellationToken.CanBeCanceled)
                    cancellationRegistration = cancellationToken.Register(static state => ((TaskCompletionSource<IReadOnlyDictionary<string, double>>)state!).TrySetCanceled(), completion);
            }

            public void Complete(IReadOnlyDictionary<string, double> axes)
            {
                completion.TrySetResult(axes);
                cancellationRegistration.Dispose();
            }

            public void Fail(Exception exception)
            {
                completion.TrySetException(exception);
                cancellationRegistration.Dispose();
            }
        }

        private sealed class PendingBatch
        {
            public string[] AxisIds { get; }
            public Dictionary<string, List<PendingRequest>> RequestsByHash { get; } = new Dictionary<string, List<PendingRequest>>(StringComparer.Ordinal);

            public PendingBatch(string[] axisIds)
            {
                AxisIds = axisIds;
            }
        }

        private readonly Lock gate = new Lock();
        private readonly Func<string[], EzAnalysisSystem, int, string[], IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>> readBatch;
        private readonly int batchWindowMilliseconds;
        private readonly Dictionary<BatchKey, PendingBatch> pendingBatches = new Dictionary<BatchKey, PendingBatch>();
        private bool flushRunning;

        public EzSkillTagAxisReadBatcher(
            Func<string[], EzAnalysisSystem, int, string[], IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>> readBatch,
            int batchWindowMilliseconds = default_batch_window_milliseconds)
        {
            this.readBatch = readBatch ?? throw new ArgumentNullException(nameof(readBatch));
            this.batchWindowMilliseconds = Math.Max(1, batchWindowMilliseconds);
        }

        public Task<IReadOnlyDictionary<string, double>> ReadAsync(
            string beatmapHash,
            EzAnalysisSystem system,
            int rulesetOnlineId,
            IReadOnlyList<string> axisIds,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(axisIds);

            if (string.IsNullOrEmpty(beatmapHash) || system == EzAnalysisSystem.None)
                return Task.FromResult(emptyAxes());

            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled<IReadOnlyDictionary<string, double>>(cancellationToken);

            string[] requestedAxisIds = axisIds
                                        .Where(static axisId => !string.IsNullOrWhiteSpace(axisId))
                                        .Distinct(StringComparer.Ordinal)
                                        .OrderBy(static axisId => axisId, StringComparer.Ordinal)
                                        .ToArray();

            if (requestedAxisIds.Length == 0)
                return Task.FromResult(emptyAxes());

            var request = new PendingRequest(cancellationToken);
            var key = new BatchKey(system, rulesetOnlineId, system.CurrentVersion(), string.Join("\u001f", requestedAxisIds));
            bool startFlush;

            lock (gate)
            {
                if (!pendingBatches.TryGetValue(key, out var batch))
                    pendingBatches[key] = batch = new PendingBatch(requestedAxisIds);

                if (!batch.RequestsByHash.TryGetValue(beatmapHash, out var requests))
                    batch.RequestsByHash[beatmapHash] = requests = new List<PendingRequest>();

                requests.Add(request);
                startFlush = !flushRunning;
                flushRunning = true;
            }

            if (startFlush)
                _ = flushAsync();

            return request.Task;
        }

        private async Task flushAsync()
        {
            while (true)
            {
                await Task.Delay(batchWindowMilliseconds).ConfigureAwait(false);

                KeyValuePair<BatchKey, PendingBatch>[] batches;

                lock (gate)
                {
                    if (pendingBatches.Count == 0)
                    {
                        flushRunning = false;
                        return;
                    }

                    batches = pendingBatches.ToArray();
                    pendingBatches.Clear();
                }

                foreach (var (key, batch) in batches)
                    flushBatch(key, batch);
            }
        }

        private void flushBatch(BatchKey key, PendingBatch batch)
        {
            string[] hashes = batch.RequestsByHash
                                   .Where(static entry => entry.Value.Any(static request => request.IsPending))
                                   .Select(static entry => entry.Key)
                                   .ToArray();

            if (hashes.Length == 0)
            {
                completeAll(batch, emptyAxes());
                return;
            }

            try
            {
                var axesByHash = readBatch(hashes, key.System, key.RulesetOnlineId, batch.AxisIds);

                foreach (var (hash, requests) in batch.RequestsByHash)
                {
                    IReadOnlyDictionary<string, double> axes = axesByHash.TryGetValue(hash, out var storedAxes)
                        ? storedAxes
                        : emptyAxes();

                    foreach (var request in requests)
                        request.Complete(axes);
                }
            }
            catch (Exception exception)
            {
                foreach (var requests in batch.RequestsByHash.Values)
                {
                    foreach (var request in requests)
                        request.Fail(exception);
                }
            }
        }

        private static void completeAll(PendingBatch batch, IReadOnlyDictionary<string, double> axes)
        {
            foreach (var requests in batch.RequestsByHash.Values)
            {
                foreach (var request in requests)
                    request.Complete(axes);
            }
        }

        private static IReadOnlyDictionary<string, double> emptyAxes()
            => new Dictionary<string, double>(StringComparer.Ordinal);
    }
}
