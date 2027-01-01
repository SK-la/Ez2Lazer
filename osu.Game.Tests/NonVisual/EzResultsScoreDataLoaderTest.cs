// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.EzOsuGame.HUD.Results;
using osu.Game.EzOsuGame.Scoring;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class EzResultsScoreDataLoaderTest
    {
        [SetUp]
        public void Setup()
        {
            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.Zero);
        }

        [Test]
        public async Task TestAllWaitersCancelledStopsLoadAndClearsCache()
        {
            var loader = new BlockingLoader();
            var score = TestResources.CreateTestScoreInfo();
            using var first = new CancellationTokenSource();
            using var second = new CancellationTokenSource();

            var firstLoad = loader.LoadAsync(score, true, first.Token);
            var secondLoad = loader.LoadAsync(score, true, second.Token);

            await loader.Started.Task.WaitAsync(CancellationToken.None);
            await waitUntil(() => EzResultsScoreDataLoader.InflightWaiterCount == 2);
            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.EqualTo(1));

            await first.CancelAsync();

            try
            {
                await firstLoad;
                Assert.Fail("Expected the first waiter to cancel.");
            }
            catch (OperationCanceledException)
            {
            }

            Assert.That(loader.ObservedToken.IsCancellationRequested, Is.False);

            await second.CancelAsync();

            try
            {
                await secondLoad;
                Assert.Fail("Expected the second waiter to cancel.");
            }
            catch (OperationCanceledException)
            {
            }

            await loader.Finished.Task.WaitAsync(CancellationToken.None);
            Assert.That(loader.ObservedToken.IsCancellationRequested, Is.True);
            await waitUntil(() => EzResultsScoreDataLoader.InflightLoadCount == 0);
        }

        [Test]
        public async Task TestExistingHitEventsSkipPlayableBeatmapWhenNotRequired()
        {
            var loader = new CountingLoader();
            var score = TestResources.CreateTestScoreInfo();
            var hitObject = new HitCircle();
            score.HitEvents.Add(new HitEvent(0, 1, HitResult.Great, hitObject, hitObject, null));

            var snapshot = await loader.LoadAsync(score, false, CancellationToken.None);

            Assert.That(loader.PlayableBeatmapLoads, Is.Zero);
            Assert.That(snapshot.PlayableBeatmap, Is.Null);
            Assert.That(snapshot.HitEvents, Has.Count.EqualTo(1));
            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.Zero);
        }

        [Test]
        public async Task TestDifferentLoaderDependenciesDoNotShareResults()
        {
            var firstReplay = new Mock<IEzReplaySession>();
            var secondReplay = new Mock<IEzReplaySession>();
            var firstLoader = new GateLoader(firstReplay.Object);
            var secondLoader = new GateLoader(secondReplay.Object);
            var score = TestResources.CreateTestScoreInfo();
            score.HitEvents.Clear();

            var firstTask = firstLoader.LoadAsync(score, true, CancellationToken.None);
            await firstLoader.Started.Task.WaitAsync(CancellationToken.None);
            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.EqualTo(1));

            var secondTask = secondLoader.LoadAsync(score, true, CancellationToken.None);
            await secondLoader.Started.Task.WaitAsync(CancellationToken.None);

            Assert.That(firstLoader.PlayableBeatmapLoads, Is.EqualTo(1));
            Assert.That(secondLoader.PlayableBeatmapLoads, Is.EqualTo(1));
            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.EqualTo(2));
            Assert.That(firstTask.IsCompleted, Is.False);
            Assert.That(secondTask.IsCompleted, Is.False);

            firstLoader.Release.TrySetResult();
            secondLoader.Release.TrySetResult();

            await Task.WhenAll(firstTask, secondTask);

            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.Zero);
        }

        [Test]
        public async Task TestNewWaiterAfterCancelStartsFreshLoad()
        {
            var loader = new GateLoader();
            var score = TestResources.CreateTestScoreInfo();
            score.HitEvents.Clear();
            using var firstCancellation = new CancellationTokenSource();

            var firstLoad = loader.LoadAsync(score, true, firstCancellation.Token);
            await loader.Started.Task.WaitAsync(CancellationToken.None);
            Assert.That(loader.PlayableBeatmapLoads, Is.EqualTo(1));

            await firstCancellation.CancelAsync();

            try
            {
                await firstLoad;
                Assert.Fail("Expected the first waiter to cancel.");
            }
            catch (OperationCanceledException)
            {
            }

            await waitUntil(() => EzResultsScoreDataLoader.InflightLoadCount == 0);

            var secondLoad = loader.LoadAsync(score, true, CancellationToken.None);
            await waitUntil(() => loader.PlayableBeatmapLoads == 2);
            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.EqualTo(1));

            loader.Release.TrySetResult();
            var snapshot = await secondLoad;

            Assert.That(snapshot, Is.Not.Null);
            Assert.That(EzResultsScoreDataLoader.InflightLoadCount, Is.Zero);
        }

        private static async Task waitUntil(Func<bool> condition)
        {
            var timeout = DateTime.UtcNow + TimeSpan.FromSeconds(5);

            while (!condition())
            {
                if (DateTime.UtcNow > timeout)
                    Assert.Fail("Timed out waiting for loader state.");

                await Task.Delay(10);
            }
        }

        private class CountingLoader : EzResultsScoreDataLoader
        {
            public int PlayableBeatmapLoads;

            public CountingLoader(IEzReplaySession? replaySession = null)
                : base(null, null, replaySession, true)
            {
            }

            internal override Task<IBeatmap?> LoadPlayableBeatmapAsync(ScoreInfo score, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref PlayableBeatmapLoads);
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<IBeatmap?>(null);
            }
        }

        private class GateLoader : EzResultsScoreDataLoader
        {
            public readonly TaskCompletionSource Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public int PlayableBeatmapLoads;

            public GateLoader(IEzReplaySession? replaySession = null)
                : base(null, null, replaySession, true)
            {
            }

            internal override async Task<IBeatmap?> LoadPlayableBeatmapAsync(ScoreInfo score, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref PlayableBeatmapLoads);
                Started.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        private class BlockingLoader : EzResultsScoreDataLoader
        {
            public readonly TaskCompletionSource Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public CancellationToken ObservedToken;

            public BlockingLoader()
                : base(null, null, null, true)
            {
            }

            internal override async Task<IBeatmap?> LoadPlayableBeatmapAsync(ScoreInfo score, CancellationToken cancellationToken)
            {
                ObservedToken = cancellationToken;
                Started.TrySetResult();

                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                    return null;
                }
                finally
                {
                    Finished.TrySetResult();
                }
            }
        }
    }
}
