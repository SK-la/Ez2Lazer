// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsScoreDataCacheTest
    {
        [Test]
        public async Task TestEmptyHitEventsAreBackfilledAndSimulated()
        {
            var loader = new CountingBackfillLoader();
            var cache = new EzResultsScoreDataCache();
            cache.Attach(loader);

            var score = createEmptyScore();
            var snapshot = await cache.EnsureAsync(score, CancellationToken.None);

            Assert.That(loader.HitEventGenerations, Is.EqualTo(1));
            Assert.That(snapshot.HitEvents, Is.Not.Empty);
            Assert.That(snapshot.HealthGraph, Is.Not.Empty);

            EzResultsScoreDataCache.ApplyToScore(score, snapshot);

            Assert.That(score.HitEvents, Is.Not.Empty);
            Assert.That(score.HealthGraph, Is.Not.Empty);
            Assert.That(score.HealthGraph, Has.Count.EqualTo(snapshot.HealthGraph.Count));
        }

        [Test]
        public async Task TestConcurrentConsumersShareSingleBackfill()
        {
            var loader = new GatedBackfillLoader();
            var cache = new EzResultsScoreDataCache();
            cache.Attach(loader);

            var score = createEmptyScore();
            var first = cache.EnsureAsync(score, CancellationToken.None);
            var second = cache.EnsureAsync(score, CancellationToken.None);

            await loader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(loader.HitEventGenerations, Is.EqualTo(1));
            Assert.That(first.IsCompleted, Is.False);
            Assert.That(second.IsCompleted, Is.False);

            loader.Release.TrySetResult();

            var snapshots = await Task.WhenAll(first, second);

            Assert.That(loader.HitEventGenerations, Is.EqualTo(1));
            Assert.That(snapshots[0].HitEvents, Is.Not.Empty);
            Assert.That(snapshots[1].HitEvents, Is.EqualTo(snapshots[0].HitEvents));

            var third = await cache.EnsureAsync(score, CancellationToken.None);
            Assert.That(loader.HitEventGenerations, Is.EqualTo(1));
            Assert.That(third.HitEvents, Is.Not.Empty);
        }

        [Test]
        public async Task TestScoreSwitchDiscardsStaleResults()
        {
            var loader = new GatedBackfillLoader();
            var cache = new EzResultsScoreDataCache();
            cache.Attach(loader);

            var firstScore = createEmptyScore();
            var secondScore = createEmptyScore();

            var firstLoad = cache.EnsureAsync(firstScore, CancellationToken.None);
            await loader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var secondLoad = cache.EnsureAsync(secondScore, CancellationToken.None);

            try
            {
                await firstLoad.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Fail("Expected the stale score load to cancel.");
            }
            catch (OperationCanceledException)
            {
            }

            await waitUntil(() => Volatile.Read(ref loader.HitEventGenerations) >= 2);
            loader.Release.TrySetResult();

            var snapshot = await secondLoad.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(snapshot.Score, Is.SameAs(secondScore));
            Assert.That(cache.CurrentSnapshot?.Score, Is.SameAs(secondScore));
            Assert.That(firstScore.HitEvents, Is.Empty);
            Assert.That(secondScore.HitEvents, Is.Empty);

            EzResultsScoreDataCache.ApplyToScore(secondScore, snapshot);
            Assert.That(secondScore.HitEvents, Is.Not.Empty);
            Assert.That(firstScore.HitEvents, Is.Empty);
        }

        [Test]
        public void TestNotifyBackfilledIncrementsVersion()
        {
            var cache = new EzResultsScoreDataCache();
            var version = cache.BackfillVersion.GetBoundCopy();
            int changes = 0;
            version.BindValueChanged(_ => changes++);

            cache.NotifyBackfilled();
            cache.NotifyBackfilled();

            Assert.That(cache.BackfillVersion.Value, Is.EqualTo(2));
            Assert.That(version.Value, Is.EqualTo(2));
            Assert.That(changes, Is.EqualTo(2));
        }

        [Test]
        public async Task TestInPlaceScoreFillReloadsStaleSnapshot()
        {
            var loader = new EmptyBackfillLoader();
            var cache = new EzResultsScoreDataCache();
            cache.Attach(loader);

            var score = createEmptyScore();
            var emptySnapshot = await cache.EnsureAsync(score, CancellationToken.None);

            Assert.That(loader.HitEventGenerations, Is.EqualTo(1));
            Assert.That(emptySnapshot.HitEvents, Is.Empty);

            score.HitEvents = createHitEvents();
            score.HealthGraph.Add(new HealthValue(0, 1));

            var reloaded = await cache.EnsureAsync(score, CancellationToken.None);

            Assert.That(reloaded.HitEvents, Has.Count.EqualTo(score.HitEvents.Count));
            Assert.That(reloaded.HealthGraph, Is.Not.Empty);
            Assert.That(cache.CurrentSnapshot?.HitEvents, Has.Count.EqualTo(score.HitEvents.Count));
        }

        [Test]
        public async Task TestInPlaceFillDuringInflightReloads()
        {
            var loader = new GatedEmptyUntilFilledLoader();
            var cache = new EzResultsScoreDataCache();
            cache.Attach(loader);

            var score = createEmptyScore();
            var first = cache.EnsureAsync(score, CancellationToken.None);

            await loader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

            score.HitEvents = createHitEvents();
            score.HealthGraph.Add(new HealthValue(0, 1));

            var second = cache.EnsureAsync(score, CancellationToken.None);
            loader.Release.TrySetResult();

            var snapshot = await second.WaitAsync(TimeSpan.FromSeconds(5));
            await first.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(snapshot.HitEvents, Has.Count.EqualTo(score.HitEvents.Count));
            Assert.That(cache.CurrentSnapshot?.HitEvents, Has.Count.EqualTo(score.HitEvents.Count));
        }

        [Test]
        public async Task TestCancelledWaiterDoesNotThrowOnCache()
        {
            var loader = new GatedBackfillLoader();
            var cache = new EzResultsScoreDataCache();
            cache.Attach(loader);

            var score = createEmptyScore();
            using var cancellation = new CancellationTokenSource();
            var load = cache.EnsureAsync(score, cancellation.Token);

            await loader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
            await cancellation.CancelAsync();

            try
            {
                await load.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
                Assert.Fail("Expected the waiter to cancel.");
            }
            catch (OperationCanceledException)
            {
            }

            loader.Release.TrySetResult();
            var snapshot = await cache.EnsureAsync(score, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

            Assert.That(snapshot.HitEvents, Is.Not.Empty);
            Assert.That(cache.CurrentSnapshot, Is.Not.Null);
        }

        private static async Task waitUntil(Func<bool> condition)
        {
            var timeout = DateTime.UtcNow + TimeSpan.FromSeconds(5);

            while (!condition())
            {
                if (DateTime.UtcNow > timeout)
                    Assert.Fail("Timed out waiting for backfill state.");

                await Task.Delay(10);
            }
        }

        private static ScoreInfo createEmptyScore()
        {
            var score = TestResources.CreateTestScoreInfo();
            score.HitEvents.Clear();
            score.HealthGraph.Clear();
            return score;
        }

        private class CountingBackfillLoader : EzResultsScoreDataLoader
        {
            public int HitEventGenerations;

            public CountingBackfillLoader()
                : base(null, null, null, true)
            {
            }

            internal override Task<IBeatmap?> LoadPlayableBeatmapAsync(ScoreInfo score, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<IBeatmap?>(new Beatmap());
            }

            internal override Task<List<HitEvent>?> GenerateHitEventsAsync(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref HitEventGenerations);
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<List<HitEvent>?>(createHitEvents());
            }
        }

        private class EmptyBackfillLoader : CountingBackfillLoader
        {
            internal override Task<List<HitEvent>?> GenerateHitEventsAsync(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref HitEventGenerations);
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<List<HitEvent>?>(score.HitEvents.Count > 0 ? score.HitEvents.ToList() : []);
            }
        }

        private class GatedEmptyUntilFilledLoader : CountingBackfillLoader
        {
            public readonly TaskCompletionSource Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            internal override async Task<List<HitEvent>?> GenerateHitEventsAsync(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref HitEventGenerations);
                Started.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return score.HitEvents.Count > 0 ? score.HitEvents.ToList() : [];
            }
        }

        private class GatedBackfillLoader : CountingBackfillLoader
        {
            public readonly TaskCompletionSource Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            internal override async Task<List<HitEvent>?> GenerateHitEventsAsync(ScoreInfo score, IBeatmap playableBeatmap, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref HitEventGenerations);
                Started.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return createHitEvents();
            }
        }

        private static List<HitEvent> createHitEvents()
        {
            var hitObject = new HitCircle();
            return
            [
                new HitEvent(0, 1, HitResult.Great, hitObject, hitObject, null),
                new HitEvent(-12, 0.8, HitResult.Ok, hitObject, hitObject, null),
            ];
        }
    }
}
