// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.SongSelect
{
    [TestFixture]
    [Explicit("Large synthetic Song Select benchmark; use the paired runner.")]
    public partial class TestSceneSongSelectColdEntryBenchmark : SongSelectTestScene
    {
        private const int difficulties_per_set = 8;
        private const int small_library_chart_count = 640;
        private const int full_library_chart_count = 14752;
        private const int import_batch_size = 8;
        private const double visual_probe_interval_ms = 100;
        private const double minimum_observation_window_ms = 1500;
        private const double maximum_post_list_window_ms = 4000;
        private const double entry_cap_ms = 30000;

        private const string title_prefix = "冷歌-";

        private static readonly PropertyInfo? glyph_ready = typeof(SpriteText).GetProperty(
            "IsGlyphDrawReady",
            BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly PropertyInfo? awaiting_glyph_barrier = typeof(Screen).GetProperty(
            "IsAwaitingFirstPresentation",
            BindingFlags.Instance | BindingFlags.NonPublic);

        [Resolved]
        private GameHost host { get; set; } = null!;

        private readonly Stopwatch clock = new Stopwatch();
        private readonly List<FrameSample> frames = new List<FrameSample>(1024);
        private readonly HashSet<int> expectedOnlineIds = new HashSet<int>();

        private SoloSongSelect? entered;
        private BeatmapCarousel? activeCarousel;
        private int expectedChartCount;
        private int expectedSetCount;
        private bool measuring;
        private bool measurementComplete;
        private double nextVisualProbeMs;
        private double screenLoadedMs = -1;
        private double firstPanelMs = -1;
        private double visiblePanelsReadyMs = -1;
        private double laidOutTextMs = -1;
        private double glyphContentReadyMs = -1;
        private double glyphBarrierReleasedMs = -1;
        private double listReadyMs = -1;
        private double measuredEntryMs;
        private int visiblePanelCount;
        private int visibleSetPanelCount;
        private int visibleSpreadBeatmapCount;
        private int visibleSpreadDotCount;
        private int laidOutTextCount;
        private int glyphReadyTextCount;
        private bool visiblePanelsReady;
        private bool contentIntegrity;
        private int filteredOnlineIdCount;
        private int matchedBeatmapCount;
        private int importedSetCount;
        private int trackedItemCount;
        private int displayableItemCount;
        private long allocatedBytes;
        private int gen0Collections;
        private int gen1Collections;
        private int gen2Collections;
        private double gcPauseMs;
        private double maxGcPauseBetweenUpdatesMs;
        private TimeSpan previousGcPause;
        private long allocatedBytesAtEntry;
        private int gen0AtEntry;
        private int gen1AtEntry;
        private int gen2AtEntry;
        private TimeSpan gcPauseAtEntry;
        private string report = string.Empty;

        [Test]
        public void TestColdEntry640() => queueBenchmark(small_library_chart_count);

        [Test]
        public void TestColdEntry14752() => queueBenchmark(full_library_chart_count);

        protected override void Update()
        {
            base.Update();

            if (!measuring)
                return;

            double now = clock.Elapsed.TotalMilliseconds;
            double updateMs = host.UpdateThread.Clock.ElapsedFrameTime;
            double drawMs = host.DrawThread.Clock.ElapsedFrameTime;
            frames.Add(new FrameSample(updateMs, drawMs));

            TimeSpan currentGcPause = GC.GetTotalPauseDuration();
            maxGcPauseBetweenUpdatesMs = Math.Max(maxGcPauseBetweenUpdatesMs, (currentGcPause - previousGcPause).TotalMilliseconds);
            previousGcPause = currentGcPause;

            if (entered?.IsLoaded == true && screenLoadedMs < 0)
                screenLoadedMs = now;

            BeatmapCarousel? carousel = getCarousel();

            if (carousel != null)
            {
                if (firstPanelMs < 0 && carousel.VisibleItems > 0)
                    firstPanelMs = now;

                if (listReadyMs < 0
                    && entered is { CarouselItemsPresented: true, IsFiltering: false }
                    && carousel.MatchedBeatmapsCount == expectedChartCount)
                {
                    listReadyMs = now;
                    nextVisualProbeMs = now;
                }

                if (now >= nextVisualProbeMs)
                {
                    nextVisualProbeMs = now + visual_probe_interval_ms;
                    captureVisibleContent(carousel, now);
                }
            }

            if (entered?.IsLoaded == true
                && awaiting_glyph_barrier?.GetValue(entered) is false
                && glyphBarrierReleasedMs < 0)
            {
                glyphBarrierReleasedMs = now;
            }

            bool hitEntryCap = now >= entry_cap_ms;
            bool finishedPostListWindow = listReadyMs >= 0
                                          && now - listReadyMs >= minimum_observation_window_ms
                                          && (glyphContentReadyMs >= 0
                                              ? now - glyphContentReadyMs >= minimum_observation_window_ms
                                              : now - listReadyMs >= maximum_post_list_window_ms);

            if (!hitEntryCap && !finishedPostListWindow)
                return;

            measuredEntryMs = now;
            measuring = false;
            measurementComplete = true;
            capturePerformanceTotals();
        }

        private void queueBenchmark(int chartCount)
        {
            expectedChartCount = chartCount;
            expectedSetCount = chartCount / difficulties_per_set;
            expectedOnlineIds.Clear();
            frames.Clear();

            for (int batchStart = 0; batchStart < expectedSetCount; batchStart += import_batch_size)
            {
                int firstSet = batchStart;
                int batchEnd = Math.Min(firstSet + import_batch_size, expectedSetCount);

                AddStep($"import synthetic sets {firstSet}-{batchEnd - 1}", () => importSyntheticSets(firstSet, batchEnd));
            }

            AddUntilStep("synthetic library imported", () => Beatmaps.GetAllUsableBeatmapSets().Count == expectedSetCount);

            AddStep("push cold song select and start sampling", () =>
            {
                resetMeasurement();
                allocatedBytesAtEntry = GC.GetTotalAllocatedBytes();
                gen0AtEntry = GC.CollectionCount(0);
                gen1AtEntry = GC.CollectionCount(1);
                gen2AtEntry = GC.CollectionCount(2);
                gcPauseAtEntry = previousGcPause = GC.GetTotalPauseDuration();
                clock.Restart();
                measuring = true;
                entered = new SoloSongSelect();
                Stack.Push(entered);
            });

            AddUntilStep("cold entry sample completed", () => measurementComplete);
            AddStep("verify workload and write report", verifyAndWriteReport);
            AddAssert("complete filtered chart set", () => contentIntegrity);
            AddAssert("visible panels loaded", () => visiblePanelsReadyMs >= 0 && visiblePanelCount > 0);
            AddAssert("visible set spreads are complete", () => visibleSetPanelCount == 0 || visibleSpreadDotCount >= visibleSetPanelCount * difficulties_per_set);
        }

        private void importSyntheticSets(int firstSet, int endSet)
        {
            var osu = Rulesets.AvailableRulesets.Single(r => r.OnlineID == 0);

            for (int setIndex = firstSet; setIndex < endSet; setIndex++)
            {
                var set = TestResources.CreateTestBeatmapSetInfo(difficulties_per_set, new[] { osu });
                string title = string.Create(CultureInfo.InvariantCulture, $"{title_prefix}{setIndex:D5}");

                foreach (var beatmap in set.Beatmaps)
                {
                    beatmap.Metadata.Title = title;
                    beatmap.Metadata.TitleUnicode = title;
                    beatmap.Metadata.Artist = "艺人-冷启动基准";
                    beatmap.Metadata.ArtistUnicode = "艺人-冷启动基准";
                    expectedOnlineIds.Add(beatmap.OnlineID);
                }

                Beatmaps.Import(set);
            }
        }

        private BeatmapCarousel? getCarousel()
        {
            if (activeCarousel != null || entered?.IsLoaded != true)
                return activeCarousel;

            return activeCarousel = entered.ChildrenOfType<BeatmapCarousel>().FirstOrDefault();
        }

        private void captureVisibleContent(BeatmapCarousel carousel, double now)
        {
            var visiblePanels = entered!.ChildrenOfType<Panel>()
                                        .Where(panel => panel.Item is { IsVisible: true } && panel.IsPresent)
                                        .ToArray();

            visiblePanelCount = visiblePanels.Length;
            visiblePanelsReady = visiblePanels.Length > 0 && visiblePanels.All(panel => panel.IsLoaded && panel.Item != null);

            if (visiblePanelsReady && visiblePanelsReadyMs < 0)
                visiblePanelsReadyMs = now;

            if (firstPanelMs < 0 && visiblePanels.Length > 0)
                firstPanelMs = now;

            var visibleSetPanels = visiblePanels.OfType<PanelBeatmapSet>().ToArray();
            visibleSetPanelCount = visibleSetPanels.Length;
            visibleSpreadBeatmapCount = visibleSetPanels.Sum(panel => panel.VisibleBeatmaps.Value?.Count ?? 0);
            visibleSpreadDotCount = visibleSetPanels.Sum(panel =>
                panel.ChildrenOfType<PanelBeatmapSet.SpreadDisplay>().Sum(spread => spread.ChildrenOfType<Circle>().Count()));

            var visibleTexts = visiblePanels.SelectMany(panel => panel.ChildrenOfType<OsuSpriteText>())
                                            .Where(text => text.Alpha > 0 && !string.IsNullOrEmpty(text.Text.ToString()))
                                            .ToArray();

            laidOutTextCount = visibleTexts.Count(text => text.Width > 1);
            glyphReadyTextCount = visibleTexts.Count(text => glyph_ready?.GetValue(text) is true);

            if (visibleTexts.Length > 0 && laidOutTextCount == visibleTexts.Length && laidOutTextMs < 0)
                laidOutTextMs = now;

            if (visibleTexts.Length > 0
                && laidOutTextCount == visibleTexts.Length
                && glyph_ready != null
                && glyphReadyTextCount == visibleTexts.Length
                && glyphContentReadyMs < 0)
            {
                glyphContentReadyMs = now;
            }

            trackedItemCount = carousel.ItemsTracked;
            displayableItemCount = carousel.DisplayableItems;
        }

        private void capturePerformanceTotals()
        {
            allocatedBytes = GC.GetTotalAllocatedBytes() - allocatedBytesAtEntry;
            gen0Collections = GC.CollectionCount(0) - gen0AtEntry;
            gen1Collections = GC.CollectionCount(1) - gen1AtEntry;
            gen2Collections = GC.CollectionCount(2) - gen2AtEntry;
            gcPauseMs = (GC.GetTotalPauseDuration() - gcPauseAtEntry).TotalMilliseconds;
        }

        private void verifyAndWriteReport()
        {
            var carousel = getCarousel();
            var filteredBeatmaps = carousel?.GetFilteredBeatmaps() ?? Array.Empty<osu.Game.Beatmaps.BeatmapInfo>();
            var actualOnlineIds = filteredBeatmaps.Select(beatmap => beatmap.OnlineID).ToHashSet();

            filteredOnlineIdCount = actualOnlineIds.Count;
            matchedBeatmapCount = carousel?.MatchedBeatmapsCount ?? 0;
            importedSetCount = Beatmaps.GetAllUsableBeatmapSets().Count;
            contentIntegrity = expectedOnlineIds.Count == expectedChartCount
                               && importedSetCount == expectedSetCount
                               && filteredBeatmaps.Count == expectedChartCount
                               && actualOnlineIds.SetEquals(expectedOnlineIds)
                               && matchedBeatmapCount == expectedChartCount
                               && displayableItemCount >= expectedChartCount;

            report = buildReport();
            Logger.Log(report, LoggingTarget.Runtime, LogLevel.Important);
            TestContext.WriteLine(report);

            string? path = Environment.GetEnvironmentVariable("EZ_SONG_SELECT_COLD_REPORT");

            if (string.IsNullOrWhiteSpace(path))
                return;

            string? directory = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(path, report);
        }

        private string buildReport()
        {
            int meaningfulDrawSamples = frames.Count(frame => frame.DrawMs > 0.5);
            bool drawProbe = meaningfulDrawSamples >= 3;

            return string.Create(CultureInfo.InvariantCulture,
                $"[SS-COLD] charts={expectedChartCount} sets={expectedSetCount} difficultiesPerSet={difficulties_per_set} "
                + $"pair={Environment.GetEnvironmentVariable("EZ_SONG_SELECT_COLD_PAIR") ?? "direct"} "
                + $"repeat={Environment.GetEnvironmentVariable("EZ_SONG_SELECT_COLD_REPEAT") ?? "direct"} "
                + $"pid={Environment.ProcessId} processStartUtcTicks={Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks} "
                + $"screenLoadedMs={fmt(screenLoadedMs)} firstPanelMs={fmt(firstPanelMs)} listReadyMs={fmt(listReadyMs)} "
                + $"visiblePanelsReadyMs={fmt(visiblePanelsReadyMs)} laidOutTextMs={fmt(laidOutTextMs)} "
                + $"glyphContentReadyMs={fmt(glyphContentReadyMs)} glyphBarrierReleasedMs={fmt(glyphBarrierReleasedMs)} "
                + $"sampleDurationMs={measuredEntryMs:F1} timedOut={listReadyMs < 0 || listReadyMs >= entry_cap_ms} "
                + $"contentIntegrity={contentIntegrity} importedSets={importedSetCount} expectedIds={expectedOnlineIds.Count} "
                + $"filteredIds={filteredOnlineIdCount} matched={matchedBeatmapCount} trackedItems={trackedItemCount} "
                + $"displayableItems={displayableItemCount} visiblePanels={visiblePanelCount} visiblePanelsReady={visiblePanelsReady} "
                + $"visibleSetPanels={visibleSetPanelCount} visibleSpreadBeatmaps={visibleSpreadBeatmapCount} visibleSpreadDots={visibleSpreadDotCount} "
                + $"laidOutTexts={laidOutTextCount} glyphReadyTexts={glyphReadyTextCount} "
                + $"drawProbe={(drawProbe ? "available" : "unavailable")} drawSamples={meaningfulDrawSamples} gpuPresentationProbe=unavailable "
                + $"allocatedBytes={allocatedBytes} gen0={gen0Collections} gen1={gen1Collections} gen2={gen2Collections} "
                + $"gcPauseMs={gcPauseMs:F1} maxGcPauseBetweenUpdatesMs={maxGcPauseBetweenUpdatesMs:F1} "
                + $"updP95={percentile(frames.Select(frame => frame.UpdateMs)):F1} updMax={max(frames.Select(frame => frame.UpdateMs)):F1} "
                + $"drawP95={percentile(frames.Select(frame => frame.DrawMs)):F1} drawMax={max(frames.Select(frame => frame.DrawMs)):F1} "
                + $"framesOver16_7={frames.Count(frame => Math.Max(frame.UpdateMs, frame.DrawMs) > 16.7)} "
                + $"framesOver32={frames.Count(frame => Math.Max(frame.UpdateMs, frame.DrawMs) >= 32)} "
                + $"framesOver50={frames.Count(frame => Math.Max(frame.UpdateMs, frame.DrawMs) >= 50)}");
        }

        private void resetMeasurement()
        {
            frames.Clear();
            measuring = false;
            measurementComplete = false;
            measuredEntryMs = 0;
            activeCarousel = null;
            screenLoadedMs = firstPanelMs = visiblePanelsReadyMs = laidOutTextMs = glyphContentReadyMs = glyphBarrierReleasedMs = listReadyMs = -1;
            visiblePanelCount = visibleSetPanelCount = visibleSpreadBeatmapCount = visibleSpreadDotCount = 0;
            laidOutTextCount = glyphReadyTextCount = 0;
            visiblePanelsReady = contentIntegrity = false;
            filteredOnlineIdCount = matchedBeatmapCount = importedSetCount = trackedItemCount = displayableItemCount = 0;
            allocatedBytes = gen0Collections = gen1Collections = gen2Collections = 0;
            gcPauseMs = maxGcPauseBetweenUpdatesMs = 0;
            nextVisualProbeMs = 0;
            report = string.Empty;
        }

        private static string fmt(double value)
            => value < 0 ? "-" : value.ToString("F1", CultureInfo.InvariantCulture);

        private static double max(IEnumerable<double> values)
        {
            double peak = 0;

            foreach (double value in values)
                peak = Math.Max(peak, value);

            return peak;
        }

        private static double percentile(IEnumerable<double> values)
        {
            double[] sorted = values.Order().ToArray();

            if (sorted.Length == 0)
                return 0;

            return sorted[(int)Math.Ceiling(0.95 * sorted.Length) - 1];
        }

        private readonly struct FrameSample
        {
            public readonly double UpdateMs;
            public readonly double DrawMs;

            public FrameSample(double updateMs, double drawMs)
            {
                UpdateMs = updateMs;
                DrawMs = drawMs;
            }
        }
    }
}
