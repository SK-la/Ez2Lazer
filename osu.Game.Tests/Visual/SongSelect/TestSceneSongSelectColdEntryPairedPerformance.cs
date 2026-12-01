// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Input;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Statistics;
using osu.Framework.Testing;
using osu.Framework.Testing.Input;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.EzOsuGame.Startup;
using osu.Game.Graphics.UserInterface;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;
using osu.Game.Tests.Resources;

namespace osu.Game.Tests.Visual.SongSelect
{
    [TestFixture]
    [System.ComponentModel.Description("Song Select paired cold-entry performance")]
    public partial class TestSceneSongSelectColdEntryPairedPerformance : OsuGameTestScene
    {
        [Cached(typeof(TextInputSource))]
        private readonly ManualTextInputSource manualTextInputSource = new ManualTextInputSource();

        private const int difficulties_per_set = 8;
        private const int default_chart_count = 640;
        private const int measured_pairs = 5;
        private const double baseline_filter_delay_ms = 400;
        private const double optimized_filter_delay_ms = 0;
        private const int baseline_filter_debounce_delay_ms = 100;
        private const int optimized_filter_debounce_delay_ms = 0;
        private const string synthetic_title_prefix = "SS Cold Entry ";
        private const string synthetic_search_query = "SS Cold Entry";
        private const string synthetic_selective_search_query = "SS Cold Entry SubsetProbe";
        private const string benchmark_mode_environment_variable = "EZ2OSU_SONG_SELECT_BENCHMARK_MODE";
        private const string benchmark_pair_environment_variable = "EZ2OSU_SONG_SELECT_BENCHMARK_PAIR";
        private const string benchmark_run_id_environment_variable = "EZ2OSU_SONG_SELECT_BENCHMARK_RUN_ID";
        private const string benchmark_path_environment_variable = "EZ2OSU_SONG_SELECT_BENCHMARK_PATH";
        private const string benchmark_chart_count_environment_variable = "EZ2OSU_SONG_SELECT_BENCHMARK_CHART_COUNT";
        private const string thread_cpu_sampling_environment_variable = "EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING";
        private const string performance_diagnostics_environment_variable = "EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS";
        private const string update_phase_statistics_group = "GameHost Update Phases";
        private const string update_type_statistics_group = "Update (Top CPU consumers)";
        private const string update_frame_type_statistics_group = "Update Frame (Top CPU consumers)";
        private const string drawable_lifecycle_statistics_group = "Drawable Lifecycle Phases";
        private static readonly string[] synthetic_title_suffixes = { "阿爸", "波纹", "测试", "爱", "词典", "风暴", "光辉", "海洋", "旋律", "未来" };
        private static int setCount = default_chart_count / difficulties_per_set;

        public TestSceneSongSelectColdEntryPairedPerformance()
        {
            EzStartupTuning.MainMenuUiSettleBeforeHeavyWorkMs = 1_000_000;
        }

        private CultureInfo originalUiCulture = null!;

        [SetUp]
        public void SetChineseUiCulture()
        {
            originalUiCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
        }

        [TearDown]
        public void RestoreUiCulture()
        {
            CultureInfo.CurrentUICulture = originalUiCulture;
        }

        protected override double TimePerAction => 0;
        protected override bool UseRealtimeTestHost => true;
        protected override bool MeasureTestHostUpdateFrames => true;

        [Resolved]
        private GameHost testHost { get; set; } = null!;

        private readonly double originalFilterDelay = EzStartupTuning.SongSelectEnterFilterDelayMs;
        private readonly int originalFilterDebounceDelay = EzStartupTuning.SongSelectEnterFilterDebounceDelayMs;
        private readonly bool originalDeferModOverlayInitialisation = EzStartupTuning.DeferSongSelectModOverlayInitialisation;
        private readonly bool originalDeferFooterInitialisation = EzStartupTuning.DeferSongSelectFooterInitialisation;
        private readonly bool originalDeferDetailsInitialisation = EzStartupTuning.DeferSongSelectDetailsInitialisation;
        private readonly bool originalDeferDetailsAreaInitialisation = EzStartupTuning.DeferSongSelectDetailsAreaInitialisation;
        private readonly bool originalDeferSecondaryFilterInitialisation = EzStartupTuning.DeferSongSelectSecondaryFilterInitialisation;
        private readonly bool originalDeferCarouselInitialisation = EzStartupTuning.DeferSongSelectCarouselInitialisation;
        private readonly int originalInitialPanelCreationBudget = EzStartupTuning.SongSelectInitialPanelCreationBudgetPerUpdate;
        private readonly double originalMainMenuUiSettleDelay = EzStartupTuning.MainMenuUiSettleBeforeHeavyWorkMs;
        private readonly List<EntryMeasurement> measurements = new List<EntryMeasurement>();
        private List<BeatmapSetInfo> syntheticBeatmapSets = null!;
        private HashSet<Guid> expectedBeatmapIds = null!;
        private HashSet<Guid> expectedBeatmapSetIds = null!;
        private IBindableList<BeatmapSetInfo> detachedBeatmapSets = null!;
        private Stopwatch workloadPreparationStopwatch = null!;
        private Stopwatch? detachedLibraryBarrierStopwatch;
        private SoloSongSelect activeSongSelect = null!;
        private BeatmapCarousel activeCarousel = null!;
        private FilterControl activeFilterControl = null!;
        private MainMenu mainMenu = null!;
        private HashSet<Guid> expectedSubsetBeatmapIds = null!;
        private bool measuring;
        private bool measurementComplete;
        private bool preloadMetricsCaptured;
        private int preloadReadyFrameCount;
        private double preloadReadyMs;
        private double shellReadyMs;
        private double interactiveMs;
        private double searchFocusMs;
        private double inputAcceptedMs;
        private double playActionDurationMs;
        private double filterStartMs;
        private double contentReadyMs;
        private double firstVisiblePanelMs;
        private double filterProcessingMs;
        private int filterItemCount;
        private int filterPanelCount;
        private long preloadStartTimestamp;
        private long entryStartTimestamp;
        private long previousUpdateTimestamp;
        private long previousUpdateThreadCpuTicks;
        private long allocatedBytesAtPreloadStart;
        private long allocatedBytesAtEntryStart;
        private long allocatedBytesAtInteractive;
        private bool interactiveInputTextSent;
        private bool screenCurrentMilestoneRecorded;
        private bool screenLoadedMilestoneRecorded;
        private bool screenPresentMilestoneRecorded;
        private bool filterLoadedMilestoneRecorded;
        private bool filterPresentMilestoneRecorded;
        private bool filterBoundsMilestoneRecorded;
        private bool searchPresentMilestoneRecorded;
        private bool searchBoundsMilestoneRecorded;
        private bool interactiveVerified;
        private bool carouselLoadedAtInteractive;
        private bool contentMeasurementCaptured;
        private TimeSpan gcPauseAtPreloadStart;
        private TimeSpan gcPauseAtEntryStart;
        private TimeSpan previousGcPause;
        private long lastGcInfoIndex;
        private int gen0AtPreloadStart;
        private int gen1AtPreloadStart;
        private int gen2AtPreloadStart;
        private int gen0AtEntryStart;
        private int gen1AtEntryStart;
        private int gen2AtEntryStart;
        private long totalAllocatedBytes;
        private long preloadAllocatedBytes;
        private long entryAllocatedBytes;
        private int totalGen0Collections;
        private int totalGen1Collections;
        private int totalGen2Collections;
        private int preloadGen0Collections;
        private int preloadGen1Collections;
        private int preloadGen2Collections;
        private int entryGen0Collections;
        private int entryGen1Collections;
        private int entryGen2Collections;
        private double totalGcPauseMs;
        private double preloadGcPauseMs;
        private double entryGcPauseMs;
        private double maximumGcPauseBetweenUpdatesMs;
        private double preloadMaximumGcPauseBetweenUpdatesMs;
        private double entryMaximumGcPauseBetweenUpdatesMs;
        private string entryMaximumGcPausePhase = string.Empty;
        private double entryMaximumGcPauseAtMs;
        private double maximumSingleGcPauseMs;
        private double preloadMaximumSingleGcPauseMs;
        private double entryMaximumSingleGcPauseMs;
        private string entryMaximumSingleGcPausePhase = string.Empty;
        private double entryMaximumSingleGcPauseAtMs;
        private double maximumUpdateGapMs;
        private double preloadMaximumUpdateGapMs;
        private double entryMaximumUpdateGapMs;
        private string entryMaximumUpdateGapPhase = string.Empty;
        private double entryMaximumUpdateGapAtMs;
        private double preloadMaximumHostFrameMs;
        private double preloadMaximumHostFrameAtMs;
        private double entryMaximumHostFrameMs;
        private string entryMaximumHostFramePhase = string.Empty;
        private double entryMaximumHostFrameAtMs;
        private readonly List<string> entrySlowFrames = new List<string>();
        private int filterCountAtEntry;
        private int filterCountAtContentReady;
        private int filterRunsAtEntry;
        private bool carouselPresentedAtEntry;
        private bool filteringAtEntry;
        private string? singleSampleMode;
        private string benchmarkPath = "direct-cold";
        private string sampleRunId = string.Empty;
        private bool threadCpuSamplingEnabled;
        private bool performanceDiagnosticsEnabled;
        private bool originalPerformanceLogging;
        private string setupProgressPath = string.Empty;
        private long testStartTimestamp;
        private Stopwatch? audioStartupWaitStopwatch;
        private SoloSongSelect? expectedPreloadedSongSelect;

        protected override void Update()
        {
            base.Update();

            if (!measuring)
                return;

            long updateTimestamp = Stopwatch.GetTimestamp();
            captureLatestGcPause();

            if (previousUpdateTimestamp != 0)
            {
                double updateGapMs = Stopwatch.GetElapsedTime(previousUpdateTimestamp, updateTimestamp).TotalMilliseconds;
                maximumUpdateGapMs = Math.Max(maximumUpdateGapMs, updateGapMs);

                TimeSpan gcPause = GC.GetTotalPauseDuration();
                double gcPauseMs = (gcPause - previousGcPause).TotalMilliseconds;
                maximumGcPauseBetweenUpdatesMs = Math.Max(maximumGcPauseBetweenUpdatesMs, gcPauseMs);
                previousGcPause = gcPause;

                if (entryStartTimestamp == 0)
                {
                    preloadMaximumUpdateGapMs = Math.Max(preloadMaximumUpdateGapMs, updateGapMs);
                    preloadMaximumGcPauseBetweenUpdatesMs = Math.Max(preloadMaximumGcPauseBetweenUpdatesMs, gcPauseMs);
                }
                else
                {
                    double entryElapsedMs = Stopwatch.GetElapsedTime(entryStartTimestamp, updateTimestamp).TotalMilliseconds;
                    string phase = getEntryPhase();

                    if (updateGapMs > entryMaximumUpdateGapMs)
                    {
                        entryMaximumUpdateGapMs = updateGapMs;
                        entryMaximumUpdateGapPhase = phase;
                        entryMaximumUpdateGapAtMs = entryElapsedMs;
                    }

                    if (updateGapMs >= 50)
                        entrySlowFrames.Add($"gap:{updateGapMs:F1}@{entryElapsedMs:F1}:{phase}");

                    if (gcPauseMs > entryMaximumGcPauseBetweenUpdatesMs)
                    {
                        entryMaximumGcPauseBetweenUpdatesMs = gcPauseMs;
                        entryMaximumGcPausePhase = phase;
                        entryMaximumGcPauseAtMs = entryElapsedMs;
                    }
                }
            }

            previousUpdateTimestamp = updateTimestamp;

            if (entryStartTimestamp == 0)
            {
                if (!preloadMetricsCaptured && mainMenu.ReadyPreloadedSongSelect != null)
                {
                    preloadReadyMs = Stopwatch.GetElapsedTime(preloadStartTimestamp, updateTimestamp).TotalMilliseconds;
                    capturePreloadMetrics();
                }

                return;
            }

            double milestoneElapsedMs = Stopwatch.GetElapsedTime(entryStartTimestamp, updateTimestamp).TotalMilliseconds;

            if (Game?.ScreenStack.CurrentScreen is SoloSongSelect currentSongSelect)
            {
                recordEntryMilestone(ref screenCurrentMilestoneRecorded, "screenCurrent", milestoneElapsedMs);

                if (currentSongSelect.IsLoaded)
                    recordEntryMilestone(ref screenLoadedMilestoneRecorded, "screenLoaded", milestoneElapsedMs);

                if (currentSongSelect.IsPresent)
                    recordEntryMilestone(ref screenPresentMilestoneRecorded, "screenPresent", milestoneElapsedMs);

                FilterControl? currentFilterControl = currentSongSelect.FilterControlForTest;

                if (currentFilterControl?.IsLoaded == true)
                {
                    recordEntryMilestone(ref filterLoadedMilestoneRecorded, "filterLoaded", milestoneElapsedMs);

                    if (currentFilterControl.IsPresent)
                        recordEntryMilestone(ref filterPresentMilestoneRecorded, "filterPresent", milestoneElapsedMs);

                    var filterBounds = currentFilterControl.ScreenSpaceDrawQuad.AABBFloat;
                    if (filterBounds.Width > 0 && filterBounds.Height > 0)
                        recordEntryMilestone(ref filterBoundsMilestoneRecorded, "filterBounds", milestoneElapsedMs);

                    ShearedFilterTextBox? currentSearchTextBox = currentFilterControl.SearchTextBoxForTest;

                    if (currentSearchTextBox?.IsPresent == true)
                    {
                        recordEntryMilestone(ref searchPresentMilestoneRecorded, "searchPresent", milestoneElapsedMs);

                        var searchBounds = currentSearchTextBox.ScreenSpaceDrawQuad.AABBFloat;

                        if (searchBounds.Width > 0 && searchBounds.Height > 0)
                        {
                            recordEntryMilestone(ref searchBoundsMilestoneRecorded, "searchBounds", milestoneElapsedMs);

                            if (currentSongSelect.IsPresent
                                && currentFilterControl.IsPresent
                                && filterBounds.Width > 0
                                && filterBounds.Height > 0
                                && double.IsNaN(shellReadyMs))
                            {
                                shellReadyMs = milestoneElapsedMs;
                                carouselLoadedAtInteractive = currentSongSelect.CarouselForTest.IsLoaded;
                            }

                            if (currentSearchTextBox.HasFocus && double.IsNaN(searchFocusMs))
                            {
                                searchFocusMs = milestoneElapsedMs;

                                if (double.IsNaN(interactiveMs))
                                {
                                    interactiveMs = milestoneElapsedMs;
                                    allocatedBytesAtInteractive = GC.GetTotalAllocatedBytes(false) - allocatedBytesAtEntryStart;
                                }
                            }
                        }
                    }
                }
            }

            if (activeSongSelect == null
                || Game?.ScreenStack.CurrentScreen != activeSongSelect
                || !activeSongSelect.IsLoaded
                || !activeSongSelect.IsPresent
                || activeFilterControl == null
                || !activeFilterControl.IsLoaded
                || !activeFilterControl.IsPresent
                || activeFilterControl.ScreenSpaceDrawQuad.AABBFloat.Width <= 0
                || activeFilterControl.ScreenSpaceDrawQuad.AABBFloat.Height <= 0)
                return;

            ShearedFilterTextBox? searchTextBox = activeFilterControl.SearchTextBoxForTest;
            if (searchTextBox == null
                || !searchTextBox.IsPresent
                || searchTextBox.ScreenSpaceDrawQuad.AABBFloat.Width <= 0
                || searchTextBox.ScreenSpaceDrawQuad.AABBFloat.Height <= 0)
                return;

            double elapsedMs = Stopwatch.GetElapsedTime(entryStartTimestamp, updateTimestamp).TotalMilliseconds;

            if (double.IsNaN(filterStartMs) && activeCarousel.FilterRuns > filterRunsAtEntry)
                filterStartMs = elapsedMs;

            if (searchTextBox.HasFocus && double.IsNaN(searchFocusMs))
            {
                searchFocusMs = elapsedMs;

                if (double.IsNaN(interactiveMs))
                {
                    interactiveMs = elapsedMs;
                    allocatedBytesAtInteractive = GC.GetTotalAllocatedBytes(false) - allocatedBytesAtEntryStart;
                }
            }

            if (!interactiveInputTextSent && searchTextBox.HasFocus)
            {
                manualTextInputSource.Text(synthetic_search_query);
                interactiveInputTextSent = true;
            }

            if (!interactiveVerified
                && interactiveInputTextSent
                && searchTextBox.Current.Value == synthetic_search_query)
            {
                inputAcceptedMs = elapsedMs;
                interactiveVerified = true;
                entrySlowFrames.Add($"keyboardReadyMs={interactiveMs:F1}:inputAcceptedMs={inputAcceptedMs:F1}");
            }

            if (contentMeasurementCaptured)
            {
                if (interactiveVerified)
                    captureEntryAndTotalMetrics();

                measurementComplete = activeSongSelect.InitialDetailsAreaReadyForTest;
                return;
            }

            if (double.IsNaN(firstVisiblePanelMs)
                && activeSongSelect.CarouselVisibleForTest
                && hasVisibleBeatmapPanel())
                firstVisiblePanelMs = elapsedMs;

            if (!activeSongSelect.CarouselItemsPresented || activeSongSelect.IsFiltering)
                return;

            if (!activeSongSelect.CarouselVisibleForTest)
                return;

            if (double.IsNaN(firstVisiblePanelMs)
                || activeCarousel.LastFilterItems != expectedBeatmapIds.Count + setCount)
                return;

            if (activeCarousel.PendingPanelCountForTest > 0)
                return;

            if (activeCarousel.MatchedBeatmapsCount != expectedBeatmapIds.Count)
                return;

            contentReadyMs = elapsedMs;
            filterCountAtContentReady = activeCarousel.FilterCount;
            filterProcessingMs = activeCarousel.LastFilterMs;
            filterItemCount = activeCarousel.LastFilterItems;
            filterPanelCount = activeCarousel.VisibleItems;
            captureEntryAndTotalMetrics();
            contentMeasurementCaptured = true;
            measurementComplete = activeSongSelect.InitialDetailsAreaReadyForTest;
        }

        private void recordEntryMilestone(ref bool recorded, string name, double elapsedMs)
        {
            if (recorded)
                return;

            recorded = true;
            entrySlowFrames.Add($"milestone_{name}={elapsedMs:F1}");
        }

        private bool hasVisibleBeatmapPanel()
        {
            var carouselBounds = activeCarousel.ScreenSpaceDrawQuad.AABBFloat;

            return activeCarousel.ChildrenOfType<PanelBeatmap>().Any(panel =>
            {
                var panelBounds = panel.ScreenSpaceDrawQuad.AABBFloat;
                return panel.IsPresent
                       && panel.IsLoaded
                       && panel.Alpha > 0
                       && panelBounds.Width > 0
                       && panelBounds.Height > 0
                       && panelBounds.IntersectsWith(carouselBounds);
            });
        }

        protected override void OnTestHostUpdateFrame(long startTimestamp, long endTimestamp)
        {
            if (!measuring)
                return;

            double updateThreadCpuMs = double.NaN;

            if (threadCpuSamplingEnabled || performanceDiagnosticsEnabled)
            {
                long updateThreadCpuTicks = getCurrentThreadCpuTicks();

                if (updateThreadCpuTicks >= 0 && previousUpdateThreadCpuTicks >= 0)
                    updateThreadCpuMs = TimeSpan.FromTicks(updateThreadCpuTicks - previousUpdateThreadCpuTicks).TotalMilliseconds;

                previousUpdateThreadCpuTicks = updateThreadCpuTicks;
            }

            if (entryStartTimestamp == 0)
            {
                long preloadFrameStart = Math.Max(startTimestamp, preloadStartTimestamp);
                double preloadFrameDurationMs = Stopwatch.GetElapsedTime(preloadFrameStart, endTimestamp).TotalMilliseconds;
                double preloadElapsedMs = Stopwatch.GetElapsedTime(preloadStartTimestamp, endTimestamp).TotalMilliseconds;

                if (preloadFrameDurationMs > preloadMaximumHostFrameMs)
                {
                    preloadMaximumHostFrameMs = preloadFrameDurationMs;
                    preloadMaximumHostFrameAtMs = preloadElapsedMs;
                }

                if (preloadFrameDurationMs >= 50)
                    entrySlowFrames.Add($"preload-frame:{preloadFrameDurationMs:F1}@{preloadElapsedMs:F1}");

                return;
            }

            long measuredFrameStart = Math.Max(startTimestamp, entryStartTimestamp);
            double durationMs = Stopwatch.GetElapsedTime(measuredFrameStart, endTimestamp).TotalMilliseconds;
            double elapsedMs = Stopwatch.GetElapsedTime(entryStartTimestamp).TotalMilliseconds;

            if (durationMs > entryMaximumHostFrameMs)
            {
                entryMaximumHostFrameMs = durationMs;
                entryMaximumHostFramePhase = getEntryPhase();
                entryMaximumHostFrameAtMs = elapsedMs;
            }

            if (durationMs >= 50)
            {
                string diagnosticStatistics = performanceDiagnosticsEnabled
                    ? string.Join(',', GlobalStatistics.GetStatistics()
                                                       .Where(statistic => statistic.Group == update_phase_statistics_group
                                                                           || statistic.Group == update_type_statistics_group
                                                                           || statistic.Group == update_frame_type_statistics_group
                                                                           || statistic.Group == drawable_lifecycle_statistics_group)
                                                       .Select(statistic => $"{statistic.Name}={statistic.DisplayValue}"))
                    : string.Empty;
                string carouselDiagnostics = performanceDiagnosticsEnabled && activeCarousel != null
                    ? $",carouselWorkerY={activeCarousel.MaxFilterWorkerLayoutMs:F1}ms"
                      + $",carouselFilterComplete={activeCarousel.MaxFilterCompletionMs:F1}ms"
                      + $",carouselHandleComplete={activeCarousel.MaxHandleFilterCompletedMs:F1}ms"
                      + $",carouselSelectionRefresh={activeCarousel.SelectionRefreshCount}/{activeCarousel.MaxSelectionRefreshMs:F1}ms"
                      + $",carouselDisplayRange={activeCarousel.MaxDisplayRangeUpdateMs:F1}ms"
                      + $",carouselUpdateBody={activeCarousel.MaxUpdateBodyMs:F1}ms"
                    : string.Empty;

                entrySlowFrames.Add($"frame:{durationMs:F1}@{elapsedMs:F1}:{getEntryPhase()}:updateThreadCpu={updateThreadCpuMs:F1}ms:{diagnosticStatistics}{carouselDiagnostics}");
            }

            if (measurementComplete && interactiveVerified)
                measuring = false;
        }

        [Test]
        [Explicit("Manual paired cold-entry benchmark; uses the test game's fresh storage and a synthetic beatmap library.")]
        public void TestColdEntryPerformance()
        {
            singleSampleMode = Environment.GetEnvironmentVariable(benchmark_mode_environment_variable)?.Trim().ToLowerInvariant();

            if (singleSampleMode is not null && singleSampleMode is not ("baseline" or "optimized"))
                throw new ArgumentException($"{benchmark_mode_environment_variable} must be 'baseline' or 'optimized'.");

            benchmarkPath = Environment.GetEnvironmentVariable(benchmark_path_environment_variable)?.Trim().ToLowerInvariant() ?? "direct-cold";

            if (benchmarkPath is not ("direct-cold" or "preloaded"))
                throw new ArgumentException($"{benchmark_path_environment_variable} must be 'direct-cold' or 'preloaded'.");

            string chartCountValue = Environment.GetEnvironmentVariable(benchmark_chart_count_environment_variable)
                                     ?? default_chart_count.ToString(CultureInfo.InvariantCulture);
            if (!int.TryParse(chartCountValue, NumberStyles.None, CultureInfo.InvariantCulture, out int chartCount)
                || chartCount < difficulties_per_set
                || chartCount % difficulties_per_set != 0)
                throw new ArgumentException($"{benchmark_chart_count_environment_variable} must be a positive multiple of {difficulties_per_set}.");

            setCount = chartCount / difficulties_per_set;

            if (benchmarkPath == "preloaded" && singleSampleMode == null)
                throw new ArgumentException("The preloaded benchmark path requires one isolated baseline or optimized process.");

            performanceDiagnosticsEnabled = Environment.GetEnvironmentVariable(performance_diagnostics_environment_variable) == "1";
            threadCpuSamplingEnabled = Environment.GetEnvironmentVariable(thread_cpu_sampling_environment_variable) == "1";

            string? pairValue = Environment.GetEnvironmentVariable(benchmark_pair_environment_variable);
            int samplePair = singleSampleMode == null || !int.TryParse(pairValue, out int parsedPair) ? 1 : parsedPair;

            if (samplePair < 1)
                throw new ArgumentOutOfRangeException(benchmark_pair_environment_variable, "The benchmark pair number must be positive.");

            sampleRunId = Environment.GetEnvironmentVariable(benchmark_run_id_environment_variable)
                          ?? DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");

            if (sampleRunId.Length == 0 || sampleRunId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
                throw new ArgumentException($"{benchmark_run_id_environment_variable} may only contain letters, digits, '-' and '_'.");

            testStartTimestamp = Stopwatch.GetTimestamp();
            string progressDirectory = findRepositoryRoot() is string repositoryRoot
                ? Path.Combine(repositoryRoot, "TestResults")
                : TestContext.CurrentContext.WorkDirectory;
            Directory.CreateDirectory(progressDirectory);
            setupProgressPath = Path.Combine(progressDirectory,
                $"SongSelectColdEntryProgress-{sampleRunId}-pair{samplePair}-{Environment.ProcessId}.log");
            logSetupProgress($"phase=test-configured mode={singleSampleMode ?? "paired"}");

            AddStep("use deterministic Song Select defaults", () =>
            {
                Game.LocalConfig.SetValue(OsuSetting.SongSelectSortingMode, SortMode.Title);
                Game.LocalConfig.SetValue(OsuSetting.SongSelectGroupMode, GroupMode.None);
                mainMenu = (MainMenu)Game.ScreenStack.CurrentScreen!;
                logSetupProgress("phase=main-menu-ready");
            });

            logSetupProgress("phase=await-audio-startup");
            AddUntilStep("wait for audio startup to finish", waitForAudioStartup);

            AddStep("create synthetic library", () =>
            {
                workloadPreparationStopwatch = Stopwatch.StartNew();
                logSetupProgress($"phase=synthetic-generation-start sets={setCount} difficultiesPerSet={difficulties_per_set}");

                var ruleset = Game.Ruleset.Value;
                syntheticBeatmapSets = new List<BeatmapSetInfo>(setCount);

                for (int i = 0; i < setCount; i++)
                {
                    var beatmapSet = makeSyntheticLocalBeatmapSet(
                        TestResources.CreateTestBeatmapSetInfo(difficulties_per_set, new[] { ruleset }));

                    foreach (var beatmap in beatmapSet.Beatmaps)
                    {
                        string titleSuffix = synthetic_title_suffixes[(i / 32) % synthetic_title_suffixes.Length];
                        string subsetProbe = i == 0 ? " SubsetProbe" : string.Empty;
                        beatmap.Metadata.Title = $"{titleSuffix} {synthetic_title_prefix}{i:D5}{subsetProbe}";
                    }

                    syntheticBeatmapSets.Add(beatmapSet);
                }

                logSetupProgress($"phase=synthetic-generation-complete elapsedMs={workloadPreparationStopwatch.Elapsed.TotalMilliseconds:F1}");
            });

            const int sets_per_import_batch = 8;
            int totalImportBatches = (setCount + sets_per_import_batch - 1) / sets_per_import_batch;

            AddStep("import synthetic library in batches", () =>
            {
                for (int batchNumber = 0; batchNumber < totalImportBatches; batchNumber++)
                {
                    int start = batchNumber * sets_per_import_batch;
                    int end = Math.Min(start + sets_per_import_batch, setCount);
                    logSetupProgress(
                        $"phase=import-batch-start batch={batchNumber + 1} sets={start}-{end - 1} elapsedMs={workloadPreparationStopwatch.Elapsed.TotalMilliseconds:F1}");

                    for (int i = start; i < end; i++)
                        Game.BeatmapManager.Import(syntheticBeatmapSets[i]);

                    logSetupProgress($"phase=import-batch-complete batch={batchNumber + 1} elapsedMs={workloadPreparationStopwatch.Elapsed.TotalMilliseconds:F1}");
                }
            });

            AddStep("capture expected beatmap ids", () =>
            {
                var expectedBeatmapSets = syntheticBeatmapSets;
                expectedBeatmapSetIds = expectedBeatmapSets.Select(set => set.ID).ToHashSet();
                expectedBeatmapIds = expectedBeatmapSets.SelectMany(set => set.Beatmaps)
                                                        .Select(beatmap => beatmap.ID)
                                                        .ToHashSet();
                expectedSubsetBeatmapIds = expectedBeatmapSets[0].Beatmaps.Select(beatmap => beatmap.ID).ToHashSet();

                Assert.That(expectedBeatmapIds, Has.Count.EqualTo(setCount * difficulties_per_set));
                Assert.That(expectedBeatmapSetIds, Has.Count.EqualTo(setCount));
                detachedBeatmapSets = Game.BeatmapStore.GetBeatmapSets(CancellationToken.None);
                logSetupProgress(
                    $"phase=realm-workload-complete sets={expectedBeatmapSetIds.Count} beatmaps={expectedBeatmapIds.Count} elapsedMs={workloadPreparationStopwatch.Elapsed.TotalMilliseconds:F1}");
            });

            AddUntilStep("wait for complete detached synthetic library", waitForCompleteDetachedLibrary);
            AddStep("release synthetic library verification snapshots", () =>
            {
                syntheticBeatmapSets = null!;
                detachedBeatmapSets = null!;
            });

            if (singleSampleMode != null)
            {
                addEntryMeasurement(samplePair, singleSampleMode == "optimized");
                AddStep("write isolated performance sample", writeSingleSampleReport);
            }
            else
            {
                for (int pair = 1; pair <= measured_pairs; pair++)
                {
                    bool optimizedFirst = pair % 2 == 0;
                    addEntryMeasurement(pair, optimizedFirst);
                    addEntryMeasurement(pair, !optimizedFirst);
                }

                AddStep("write paired performance report", writeReportAndAssertTargets);
            }
        }

        private void addEntryMeasurement(int pair, bool optimized)
        {
            string mode = optimized ? "optimized" : "baseline";
            double filterDelay = optimized ? optimized_filter_delay_ms : baseline_filter_delay_ms;
            int filterDebounceDelay = optimized ? optimized_filter_debounce_delay_ms : baseline_filter_debounce_delay_ms;

            AddUntilStep($"pair {pair} {mode} wait for startup preload completion", () => !mainMenu.SongSelectPreloadScheduled);

            AddStep($"pair {pair} {mode} discard background preload", () =>
            {
                if (mainMenu.TryConsumePreloadedSongSelect(out var unusedPreload))
                    unusedPreload?.Expire();

                Assert.That(mainMenu.ReadyPreloadedSongSelect, Is.Null,
                    "The cold-entry sample must take MainMenu.loadSongSelect()'s new-screen path.");
            });

            AddStep($"pair {pair} {mode} configure entry workload", () =>
            {
                if (performanceDiagnosticsEnabled)
                {
                    originalPerformanceLogging = testHost.PerformanceLogging.Value;
                    testHost.PerformanceLogging.Value = true;
                }

                EzStartupTuning.SongSelectEnterFilterDelayMs = filterDelay;
                EzStartupTuning.SongSelectEnterFilterDebounceDelayMs = filterDebounceDelay;
                EzStartupTuning.DeferSongSelectModOverlayInitialisation = optimized;
                EzStartupTuning.DeferSongSelectFooterInitialisation = optimized;
                EzStartupTuning.DeferSongSelectDetailsInitialisation = optimized;
                EzStartupTuning.DeferSongSelectDetailsAreaInitialisation = optimized;
                EzStartupTuning.DeferSongSelectSecondaryFilterInitialisation = optimized;
                EzStartupTuning.DeferSongSelectCarouselInitialisation = optimized;
                EzStartupTuning.SongSelectInitialPanelCreationBudgetPerUpdate = optimized
                    ? originalInitialPanelCreationBudget
                    : int.MaxValue;
                resetMeasurement();

                if (benchmarkPath == "preloaded")
                    mainMenu.ScheduleSongSelectPreload();
            });

            if (benchmarkPath == "preloaded")
            {
                AddUntilStep($"pair {pair} {mode} fully populated Song Select preload ready", () =>
                {
                    var screen = mainMenu.ReadyPreloadedSongSelect;

                    if (screen == null || screen.ChildrenOfType<BeatmapCarousel>().FirstOrDefault() == null)
                    {
                        preloadReadyFrameCount = 0;
                        return false;
                    }

                    expectedPreloadedSongSelect = screen;
                    if (preloadReadyFrameCount == 0)
                        logSetupProgress("phase=preloaded-screen-ready");

                    preloadReadyFrameCount++;
                    return preloadReadyFrameCount >= 2 && preloadMetricsCaptured;
                });
            }

            AddStep($"pair {pair} {mode} start entry window", () =>
            {
                SoloSongSelect? preloadedScreen = mainMenu.ReadyPreloadedSongSelect;
                Assert.That(preloadedScreen != null, Is.EqualTo(benchmarkPath == "preloaded"));

                if (preloadedScreen != null && !preloadMetricsCaptured)
                {
                    if (preloadReadyMs == 0)
                        preloadReadyMs = Stopwatch.GetElapsedTime(preloadStartTimestamp).TotalMilliseconds;

                    capturePreloadMetrics();
                }

                activeSongSelect = null!;
                activeCarousel = null!;
                activeFilterControl = null!;
                filterCountAtEntry = preloadedScreen?.CarouselForTest.FilterCount ?? 0;
                filterRunsAtEntry = preloadedScreen?.CarouselForTest.FilterRuns ?? 0;
                carouselPresentedAtEntry = preloadedScreen?.CarouselItemsPresented ?? false;
                filteringAtEntry = preloadedScreen?.IsFiltering ?? false;

                entryStartTimestamp = Stopwatch.GetTimestamp();
                previousUpdateTimestamp = entryStartTimestamp;
                if (threadCpuSamplingEnabled || performanceDiagnosticsEnabled)
                    previousUpdateThreadCpuTicks = getCurrentThreadCpuTicks();
                previousGcPause = GC.GetTotalPauseDuration();
                allocatedBytesAtEntryStart = GC.GetTotalAllocatedBytes(false);
                gcPauseAtEntryStart = GC.GetTotalPauseDuration();
                gen0AtEntryStart = GC.CollectionCount(0);
                gen1AtEntryStart = GC.CollectionCount(1);
                gen2AtEntryStart = GC.CollectionCount(2);

                long playActionStartTimestamp = Stopwatch.GetTimestamp();
                Game.ChildrenOfType<ButtonSystem>().Single().OnSolo?.Invoke();
                playActionDurationMs = Stopwatch.GetElapsedTime(playActionStartTimestamp).TotalMilliseconds;
            });

            AddUntilStep($"pair {pair} {mode} direct Song Select loaded", () =>
            {
                if (Game.ScreenStack.CurrentScreen is not SoloSongSelect screen || !screen.IsLoaded)
                    return false;

                BeatmapCarousel carousel = screen.CarouselForTest;
                FilterControl? filterControl = screen.FilterControlForTest;

                if (filterControl == null)
                    return false;

                if (benchmarkPath == "preloaded" && !ReferenceEquals(screen, expectedPreloadedSongSelect))
                    return false;

                activeSongSelect = screen;
                activeCarousel = carousel;
                activeFilterControl = filterControl;
                return true;
            });

            AddUntilStep($"pair {pair} {mode} first user input accepted", () => interactiveVerified);
            AddUntilStep($"pair {pair} {mode} footer buttons loaded", () =>
                Game.ChildrenOfType<ScreenFooter>().Single().ChildrenOfType<ScreenFooterButton>().Count(button => button is not ScreenBackButton) == 5);
            AddUntilStep($"pair {pair} {mode} complete list ready", () => measurementComplete);
            AddAssert($"pair {pair} {mode} used the requested Song Select path", () =>
            {
                Assert.That(Game.ScreenStack.CurrentScreen, Is.SameAs(activeSongSelect));
                Assert.That(ReferenceEquals(activeSongSelect, expectedPreloadedSongSelect), Is.EqualTo(benchmarkPath == "preloaded"));
                return true;
            });

            AddStep($"pair {pair} {mode} verify complete content", () =>
            {
                var actualBeatmapIds = activeCarousel.GetFilteredBeatmaps().Select(beatmap => beatmap.ID).ToHashSet();

                Assert.That(filterCountAtContentReady, Is.GreaterThan(0));
                Assert.That(filterCountAtContentReady, Is.GreaterThanOrEqualTo(filterCountAtEntry));
                if (filterCountAtEntry == 0)
                    Assert.That(filterCountAtContentReady, Is.GreaterThan(filterCountAtEntry));

                if (carouselPresentedAtEntry && !filteringAtEntry)
                    Assert.That(filterCountAtEntry, Is.GreaterThan(0), "Preloaded content must have completed at least one filter.");
                Assert.That(firstVisiblePanelMs, Is.LessThanOrEqualTo(contentReadyMs));
                Assert.That(actualBeatmapIds, Is.EquivalentTo(expectedBeatmapIds));
                Assert.That(actualBeatmapIds, Has.Count.EqualTo(expectedBeatmapIds.Count));
                Assert.That(filterItemCount, Is.EqualTo(expectedBeatmapIds.Count + setCount),
                    "The filtered list should include each synthetic beatmap and one set header per set.");
                Assert.That(activeCarousel.PendingPanelCountForTest, Is.Zero,
                    "The initial visible panel range must be fully materialised before content is complete.");
                Assert.That(filterProcessingMs, Is.GreaterThan(0));

                double appliedFilterDelayMs = activeSongSelect.EzInitialCarouselFilterDelayAppliedMs
                                              ?? throw new InvalidOperationException("Song Select did not schedule its initial filter from MainMenu.");
                Assert.That(appliedFilterDelayMs, Is.EqualTo(filterDelay), "The measured entry must use the requested first-filter delay.");
                int appliedFilterDebounceDelayMs = activeSongSelect.EzInitialCarouselFilterDebounceDelayAppliedMs
                                                   ?? throw new InvalidOperationException("Song Select did not configure its initial filter debounce.");
                Assert.That(appliedFilterDebounceDelayMs, Is.EqualTo(filterDebounceDelay), "The measured entry must use the requested first-filter debounce.");
                Assert.That(EzStartupTuning.DeferSongSelectModOverlayInitialisation, Is.EqualTo(optimized),
                    "The measured entry must use the requested eager/lazy mod-overlay mode.");
                Assert.That(EzStartupTuning.DeferSongSelectFooterInitialisation, Is.EqualTo(optimized),
                    "The measured entry must use the requested immediate/deferred footer button mode.");
                Assert.That(EzStartupTuning.DeferSongSelectDetailsInitialisation, Is.EqualTo(optimized),
                    "The measured entry must use the requested immediate/deferred details-content mode.");
                Assert.That(EzStartupTuning.DeferSongSelectDetailsAreaInitialisation, Is.EqualTo(optimized),
                    "The measured entry must use the requested immediate/deferred details-area mode.");
                Assert.That(EzStartupTuning.DeferSongSelectSecondaryFilterInitialisation, Is.EqualTo(optimized),
                    "The measured entry must use the requested immediate/deferred secondary-filter mode.");
                Assert.That(activeSongSelect.CarouselInitialisationDeferred, Is.EqualTo(optimized),
                    "The measured entry must use the requested immediate/deferred carousel mode.");
                Assert.That(activeCarousel.InitialPanelCreationBudgetPerUpdate,
                    Is.EqualTo(optimized ? originalInitialPanelCreationBudget : int.MaxValue),
                    "The measured entry must use the requested initial panel creation budget.");

                measurements.Add(new EntryMeasurement(
                    pair,
                    mode,
                    benchmarkPath,
                    filterDelay,
                    filterDebounceDelay,
                    appliedFilterDelayMs,
                    preloadReadyMs,
                    shellReadyMs,
                    interactiveMs,
                    inputAcceptedMs,
                    playActionDurationMs,
                    filterStartMs,
                    contentReadyMs,
                    firstVisiblePanelMs,
                    totalAllocatedBytes,
                    preloadAllocatedBytes,
                    entryAllocatedBytes,
                    totalGen0Collections,
                    totalGen1Collections,
                    totalGen2Collections,
                    preloadGen0Collections,
                    preloadGen1Collections,
                    preloadGen2Collections,
                    entryGen0Collections,
                    entryGen1Collections,
                    entryGen2Collections,
                    totalGcPauseMs,
                    preloadGcPauseMs,
                    entryGcPauseMs,
                    maximumGcPauseBetweenUpdatesMs,
                    preloadMaximumGcPauseBetweenUpdatesMs,
                    entryMaximumGcPauseBetweenUpdatesMs,
                    entryMaximumGcPausePhase,
                    entryMaximumGcPauseAtMs,
                    maximumSingleGcPauseMs,
                    preloadMaximumSingleGcPauseMs,
                    entryMaximumSingleGcPauseMs,
                    entryMaximumSingleGcPausePhase,
                    entryMaximumSingleGcPauseAtMs,
                    maximumUpdateGapMs,
                    preloadMaximumUpdateGapMs,
                    entryMaximumUpdateGapMs,
                    entryMaximumUpdateGapPhase,
                    entryMaximumUpdateGapAtMs,
                    preloadMaximumHostFrameMs,
                    preloadMaximumHostFrameAtMs,
                    entryMaximumHostFrameMs,
                    entryMaximumHostFramePhase,
                    entryMaximumHostFrameAtMs,
                    filterCountAtEntry,
                    filterCountAtContentReady,
                    filterProcessingMs,
                    filterItemCount,
                    filterPanelCount,
                    allocatedBytesAtInteractive,
                    carouselPresentedAtEntry,
                    filteringAtEntry,
                    carouselLoadedAtInteractive,
                    string.Join(',', entrySlowFrames)));
            });

            if (singleSampleMode != null || pair == 1 && optimized)
            {
                addFilterInteractionCheck();
                addDetailsHeaderLazyLoadCheck();
            }

            AddStep($"pair {pair} {mode} exit Song Select", () => Game.ScreenStack.Exit());
            AddUntilStep("wait for MainMenu resume", () => Game.ScreenStack.CurrentScreen == mainMenu);
            AddUntilStep($"pair {pair} {mode} wait for Song Select exit", () => !activeSongSelect.IsAlive);
        }

        private bool waitForCompleteDetachedLibrary()
        {
            detachedLibraryBarrierStopwatch ??= Stopwatch.StartNew();

            if (expectedBeatmapSetIds.IsSubsetOf(detachedBeatmapSets.Select(set => set.ID)))
            {
                var availableBeatmapIds = detachedBeatmapSets.SelectMany(set => set.Beatmaps)
                                                             .Select(beatmap => beatmap.ID)
                                                             .ToHashSet();

                if (expectedBeatmapIds.IsSubsetOf(availableBeatmapIds))
                {
                    logSetupProgress(
                        $"phase=detached-workload-complete sets={expectedBeatmapSetIds.Count} beatmaps={availableBeatmapIds.Count} elapsedMs={workloadPreparationStopwatch.Elapsed.TotalMilliseconds:F1} barrierMs={detachedLibraryBarrierStopwatch.Elapsed.TotalMilliseconds:F1}");
                    return true;
                }
            }

            if (detachedLibraryBarrierStopwatch.Elapsed >= TimeSpan.FromSeconds(8))
            {
                var availableSetIds = detachedBeatmapSets.Select(set => set.ID).ToHashSet();
                var availableBeatmapIds = detachedBeatmapSets.SelectMany(set => set.Beatmaps)
                                                             .Select(beatmap => beatmap.ID)
                                                             .ToHashSet();
                int missingSets = expectedBeatmapSetIds.Count(id => !availableSetIds.Contains(id));
                int missingBeatmaps = expectedBeatmapIds.Count(id => !availableBeatmapIds.Contains(id));

                throw new InvalidOperationException(
                    $"Detached beatmap store did not catch up within {detachedLibraryBarrierStopwatch.Elapsed.TotalSeconds:F1}s: "
                    + $"availableSets={availableSetIds.Count} expectedSets={expectedBeatmapSetIds.Count} missingSyntheticSets={missingSets} "
                    + $"availableBeatmaps={availableBeatmapIds.Count} expectedBeatmaps={expectedBeatmapIds.Count} missingSyntheticBeatmaps={missingBeatmaps}.");
            }

            return false;
        }

        private bool waitForAudioStartup()
        {
            audioStartupWaitStopwatch ??= Stopwatch.StartNew();

            if (Audio.IsLoaded)
            {
                logSetupProgress($"phase=audio-ready waitMs={audioStartupWaitStopwatch.Elapsed.TotalMilliseconds:F1}");
                return true;
            }

            if (audioStartupWaitStopwatch.Elapsed >= TimeSpan.FromSeconds(45))
                throw new InvalidOperationException($"Audio startup did not finish within {audioStartupWaitStopwatch.Elapsed.TotalSeconds:F1}s.");

            return false;
        }

        private void logSetupProgress(string message)
        {
            string line = $"[SS-COLD-ENTRY] elapsedMs={Stopwatch.GetElapsedTime(testStartTimestamp).TotalMilliseconds:F1} {message}";
            File.AppendAllText(setupProgressPath, line + Environment.NewLine);
            TestContext.Progress.WriteLine(line);
        }

        private void writeSingleSampleReport()
        {
            if (performanceDiagnosticsEnabled)
                testHost.PerformanceLogging.Value = originalPerformanceLogging;

            Assert.That(measurements, Has.Count.EqualTo(1));
            EntryMeasurement measurement = measurements.Single();
            string reportDirectory = findRepositoryRoot() is string repositoryRoot
                ? Path.Combine(repositoryRoot, "TestResults")
                : TestContext.CurrentContext.WorkDirectory;
            Directory.CreateDirectory(reportDirectory);

            string reportPath = Path.Combine(reportDirectory,
                $"SongSelectColdEntrySample-{sampleRunId}-pair{measurement.Pair}-{measurement.Mode}-{Environment.ProcessId}.txt");
            string[] reportLines =
            {
                $"workload sets={setCount} difficultiesPerSet={difficulties_per_set} expectedBeatmaps={expectedBeatmapIds.Count} carouselItems={measurement.FilterItemCount} sortCulture={CultureInfo.CurrentUICulture.Name} processId={Environment.ProcessId}",
                measurement.ToResultLine(),
            };

            File.WriteAllLines(reportPath, reportLines);
            Logger.Log($"[SS-COLD-ENTRY] {reportLines[1]}", LoggingTarget.Runtime, LogLevel.Important);
            TestContext.Progress.WriteLine($"Song Select cold-entry sample: {reportPath}");
        }

        private static BeatmapSetInfo makeSyntheticLocalBeatmapSet(BeatmapSetInfo beatmapSet)
        {
            beatmapSet.OnlineID = 0;

            foreach (var beatmap in beatmapSet.Beatmaps)
                beatmap.OnlineID = 0;

            return beatmapSet;
        }

        private void addFilterInteractionCheck()
        {
            AddStep("search one synthetic beatmap set", () =>
                activeFilterControl.Search(synthetic_selective_search_query));
            AddUntilStep("wait for selective search result", () =>
                !activeSongSelect.IsFiltering && activeCarousel.LastFilterItems == expectedSubsetBeatmapIds.Count + 1);
            AddStep("verify selective search content", () =>
            {
                var actualBeatmapIds = activeCarousel.GetFilteredBeatmaps().Select(beatmap => beatmap.ID).ToHashSet();
                Assert.That(actualBeatmapIds, Is.EquivalentTo(expectedSubsetBeatmapIds));
            });
            AddStep("clear search", () => activeFilterControl.Search(string.Empty));
            AddUntilStep("wait for complete list after clearing search", () =>
                !activeSongSelect.IsFiltering && activeCarousel.LastFilterItems == expectedBeatmapIds.Count + setCount);
            AddStep("verify complete list restored", () =>
            {
                var actualBeatmapIds = activeCarousel.GetFilteredBeatmaps().Select(beatmap => beatmap.ID).ToHashSet();
                Assert.That(actualBeatmapIds, Is.EquivalentTo(expectedBeatmapIds));
            });
        }

        private void addDetailsHeaderLazyLoadCheck()
        {
            BeatmapDetailsArea? detailsArea = null;

            AddStep("resolve loaded Song Select details area", () =>
                detailsArea = activeSongSelect.ChildrenOfType<BeatmapDetailsArea>().Single());
            AddAssert("defer unused EzAnalysis header controls", () => detailsArea != null && !detailsArea.EzAnalysisControlsReadyForTest);
            AddStep("select the EzAnalysis detail tab", () =>
                detailsArea!.ChildrenOfType<BeatmapDetailsArea.WedgeSelector<BeatmapDetailsArea.Header.Selection>>()
                            .Single()
                            .SelectItem(BeatmapDetailsArea.Header.Selection.EzAnalysis));
            AddUntilStep("load EzAnalysis header controls", () => detailsArea?.EzAnalysisControlsReadyForTest == true);
            AddUntilStep("load EzAnalysis detail content", () => detailsArea?.InitialContentReadyForTest == true);
        }

        private void resetMeasurement()
        {
            preloadStartTimestamp = Stopwatch.GetTimestamp();
            previousUpdateThreadCpuTicks = threadCpuSamplingEnabled || performanceDiagnosticsEnabled
                ? getCurrentThreadCpuTicks()
                : 0;
            entryStartTimestamp = 0;
            previousUpdateTimestamp = 0;
            preloadReadyMs = 0;
            shellReadyMs = double.NaN;
            interactiveMs = double.NaN;
            searchFocusMs = double.NaN;
            inputAcceptedMs = double.NaN;
            interactiveInputTextSent = false;
            screenPresentMilestoneRecorded = false;
            filterPresentMilestoneRecorded = false;
            screenCurrentMilestoneRecorded = false;
            screenLoadedMilestoneRecorded = false;
            filterLoadedMilestoneRecorded = false;
            searchPresentMilestoneRecorded = false;
            searchBoundsMilestoneRecorded = false;
            playActionDurationMs = 0;
            filterStartMs = double.NaN;
            contentReadyMs = double.NaN;
            firstVisiblePanelMs = double.NaN;
            filterProcessingMs = 0;
            filterItemCount = 0;
            filterPanelCount = 0;
            allocatedBytesAtInteractive = 0;
            interactiveVerified = false;
            contentMeasurementCaptured = false;
            measurementComplete = false;
            preloadMetricsCaptured = false;
            preloadReadyFrameCount = 0;

            allocatedBytesAtPreloadStart = GC.GetTotalAllocatedBytes(false);
            gcPauseAtPreloadStart = GC.GetTotalPauseDuration();
            previousGcPause = gcPauseAtPreloadStart;
            gen0AtPreloadStart = GC.CollectionCount(0);
            gen1AtPreloadStart = GC.CollectionCount(1);
            gen2AtPreloadStart = GC.CollectionCount(2);

            preloadAllocatedBytes = 0;
            entryAllocatedBytes = 0;
            totalAllocatedBytes = 0;
            preloadGen0Collections = 0;
            preloadGen1Collections = 0;
            preloadGen2Collections = 0;
            entryGen0Collections = 0;
            entryGen1Collections = 0;
            entryGen2Collections = 0;
            totalGen0Collections = 0;
            totalGen1Collections = 0;
            totalGen2Collections = 0;
            preloadGcPauseMs = 0;
            entryGcPauseMs = 0;
            totalGcPauseMs = 0;
            maximumGcPauseBetweenUpdatesMs = 0;
            preloadMaximumGcPauseBetweenUpdatesMs = 0;
            entryMaximumGcPauseBetweenUpdatesMs = 0;
            maximumSingleGcPauseMs = 0;
            preloadMaximumSingleGcPauseMs = 0;
            entryMaximumSingleGcPauseMs = 0;
            entryMaximumSingleGcPausePhase = string.Empty;
            entryMaximumSingleGcPauseAtMs = 0;
            lastGcInfoIndex = GC.GetGCMemoryInfo().Index;
            maximumUpdateGapMs = 0;
            preloadMaximumUpdateGapMs = 0;
            entryMaximumUpdateGapMs = 0;
            entryMaximumGcPausePhase = string.Empty;
            entryMaximumGcPauseAtMs = 0;
            entryMaximumUpdateGapPhase = string.Empty;
            entryMaximumUpdateGapAtMs = 0;
            entryMaximumHostFrameMs = 0;
            entryMaximumHostFramePhase = string.Empty;
            entryMaximumHostFrameAtMs = 0;
            preloadMaximumHostFrameMs = 0;
            preloadMaximumHostFrameAtMs = 0;
            entrySlowFrames.Clear();
            measuring = true;
        }

        private static long getCurrentThreadCpuTicks()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return -1;

            if (!GetThreadTimes(GetCurrentThread(), out _, out _, out var kernelTime, out var userTime))
                return -1;

            return kernelTime.ToTicks() + userTime.ToTicks();
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetThreadTimes(IntPtr threadHandle, out NativeFileTime creationTime, out NativeFileTime exitTime, out NativeFileTime kernelTime, out NativeFileTime userTime);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeFileTime
        {
            private uint lowDateTime;
            private uint highDateTime;

            public long ToTicks() => ((long)highDateTime << 32) | lowDateTime;
        }

        private void capturePreloadMetrics()
        {
            preloadAllocatedBytes = GC.GetTotalAllocatedBytes(false) - allocatedBytesAtPreloadStart;
            preloadGen0Collections = GC.CollectionCount(0) - gen0AtPreloadStart;
            preloadGen1Collections = GC.CollectionCount(1) - gen1AtPreloadStart;
            preloadGen2Collections = GC.CollectionCount(2) - gen2AtPreloadStart;
            preloadGcPauseMs = (GC.GetTotalPauseDuration() - gcPauseAtPreloadStart).TotalMilliseconds;
            preloadMetricsCaptured = true;
        }

        private void captureEntryAndTotalMetrics()
        {
            long currentAllocatedBytes = GC.GetTotalAllocatedBytes(false);
            TimeSpan currentGcPause = GC.GetTotalPauseDuration();

            entryAllocatedBytes = currentAllocatedBytes - allocatedBytesAtEntryStart;
            totalAllocatedBytes = currentAllocatedBytes - allocatedBytesAtPreloadStart;
            entryGen0Collections = GC.CollectionCount(0) - gen0AtEntryStart;
            entryGen1Collections = GC.CollectionCount(1) - gen1AtEntryStart;
            entryGen2Collections = GC.CollectionCount(2) - gen2AtEntryStart;
            totalGen0Collections = GC.CollectionCount(0) - gen0AtPreloadStart;
            totalGen1Collections = GC.CollectionCount(1) - gen1AtPreloadStart;
            totalGen2Collections = GC.CollectionCount(2) - gen2AtPreloadStart;
            entryGcPauseMs = (currentGcPause - gcPauseAtEntryStart).TotalMilliseconds;
            totalGcPauseMs = (currentGcPause - gcPauseAtPreloadStart).TotalMilliseconds;
        }

        private void captureLatestGcPause()
        {
            var gcInfo = GC.GetGCMemoryInfo();

            if (gcInfo.Index == lastGcInfoIndex)
                return;

            lastGcInfoIndex = gcInfo.Index;

            foreach (TimeSpan pause in gcInfo.PauseDurations)
            {
                double pauseMs = pause.TotalMilliseconds;
                maximumSingleGcPauseMs = Math.Max(maximumSingleGcPauseMs, pauseMs);

                if (entryStartTimestamp == 0)
                    preloadMaximumSingleGcPauseMs = Math.Max(preloadMaximumSingleGcPauseMs, pauseMs);
                else if (pauseMs > entryMaximumSingleGcPauseMs)
                {
                    entryMaximumSingleGcPauseMs = pauseMs;
                    entryMaximumSingleGcPausePhase = getEntryPhase();
                    entryMaximumSingleGcPauseAtMs = Stopwatch.GetElapsedTime(entryStartTimestamp).TotalMilliseconds;
                }
            }
        }

        private string getEntryPhase()
        {
            if (Game.ScreenStack.CurrentScreen != activeSongSelect)
                return "screen-transition";

            if (!activeSongSelect.IsLoaded || !activeSongSelect.IsPresent)
                return "screen-loading";

            if (!activeFilterControl.IsLoaded || !activeFilterControl.IsPresent)
                return "controls-loading";

            if (activeSongSelect.IsFiltering)
                return "filtering";

            return activeSongSelect.CarouselItemsPresented ? "results-published" : "waiting-for-filter";
        }

        private void writeReportAndAssertTargets()
        {
            var baseline = measurements.Where(m => m.Mode == "baseline").ToArray();
            var optimized = measurements.Where(m => m.Mode == "optimized").ToArray();
            double baselineMedianShell = median(baseline.Select(m => m.ShellReadyMs));
            double baselineMedianInteractive = median(baseline.Select(m => m.InteractiveMs));
            double baselineMedianContent = median(baseline.Select(m => m.ContentReadyMs));
            double optimizedMedianShell = median(optimized.Select(m => m.ShellReadyMs));
            double optimizedMedianInteractive = median(optimized.Select(m => m.InteractiveMs));
            double optimizedMedianContent = median(optimized.Select(m => m.ContentReadyMs));
            long baselineMedianAllocated = (long)median(baseline.Select(m => (double)m.AllocatedBytes));
            long optimizedMedianAllocated = (long)median(optimized.Select(m => (double)m.AllocatedBytes));
            long baselineMedianEntryAllocated = (long)median(baseline.Select(m => (double)m.EntryAllocatedBytes));
            long optimizedMedianEntryAllocated = (long)median(optimized.Select(m => (double)m.EntryAllocatedBytes));
            double baselineMedianPreloadReady = median(baseline.Select(m => m.PreloadReadyMs));
            double optimizedMedianPreloadReady = median(optimized.Select(m => m.PreloadReadyMs));
            long baselineMedianPreloadAllocated = (long)median(baseline.Select(m => (double)m.PreloadAllocatedBytes));
            long optimizedMedianPreloadAllocated = (long)median(optimized.Select(m => (double)m.PreloadAllocatedBytes));
            double pairedMedianShellDelta = median(Enumerable.Range(1, measured_pairs)
                                                             .Select(pair => optimized.Single(m => m.Pair == pair).ShellReadyMs
                                                                             - baseline.Single(m => m.Pair == pair).ShellReadyMs));
            double pairedMedianInteractiveDelta = median(Enumerable.Range(1, measured_pairs)
                                                                   .Select(pair => optimized.Single(m => m.Pair == pair).InteractiveMs
                                                                                   - baseline.Single(m => m.Pair == pair).InteractiveMs));
            double pairedMedianContentDelta = median(Enumerable.Range(1, measured_pairs)
                                                               .Select(pair => optimized.Single(m => m.Pair == pair).ContentReadyMs
                                                                               - baseline.Single(m => m.Pair == pair).ContentReadyMs));
            double optimizedMaximumGcPause = optimized.Max(m => m.EntryMaximumGcPauseBetweenUpdatesMs);
            double optimizedMaximumObservedGcPause = optimized.Max(m => m.EntryMaximumSingleGcPauseMs);
            double optimizedMaximumUpdateGap = optimized.Max(m => m.EntryMaximumUpdateGapMs);
            double optimizedMaximumHostFrame = optimized.Max(m => m.EntryMaximumHostFrameMs);
            double optimizedMaximumPreloadGcPause = optimized.Max(m => m.PreloadMaximumGcPauseBetweenUpdatesMs);
            double optimizedMaximumPreloadObservedGcPause = optimized.Max(m => m.PreloadMaximumSingleGcPauseMs);
            double optimizedMaximumPreloadUpdateGap = optimized.Max(m => m.PreloadMaximumUpdateGapMs);
            double optimizedMaximumPreloadHostFrame = optimized.Max(m => m.PreloadMaximumHostFrameMs);
            int optimizedMaximumGen2 = optimized.Max(m => m.Gen2Collections);
            int fasterPairs = Enumerable.Range(1, measured_pairs).Count(pair =>
                optimized.Single(m => m.Pair == pair).ContentReadyMs < baseline.Single(m => m.Pair == pair).ContentReadyMs);

            var reportLines = new List<string>
            {
                $"workload path={benchmarkPath} sets={setCount} difficultiesPerSet={difficulties_per_set} expectedBeatmaps={expectedBeatmapIds.Count} sortCulture={CultureInfo.CurrentUICulture.Name} pairedRuns={measured_pairs}",
                $"baseline median shell={baselineMedianShell:F1}ms interactive={baselineMedianInteractive:F1}ms content={baselineMedianContent:F1}ms allocated={baselineMedianAllocated}B entryAllocated={baselineMedianEntryAllocated}B",
                $"optimized median shell={optimizedMedianShell:F1}ms interactive={optimizedMedianInteractive:F1}ms content={optimizedMedianContent:F1}ms allocated={optimizedMedianAllocated}B entryAllocated={optimizedMedianEntryAllocated}B",
                $"paired median delta shell={pairedMedianShellDelta:+0.0;-0.0;0.0}ms interactive={pairedMedianInteractiveDelta:+0.0;-0.0;0.0}ms content={pairedMedianContentDelta:+0.0;-0.0;0.0}ms fasterPairs={fasterPairs}/{measured_pairs}",
                $"baseline preload median ready={baselineMedianPreloadReady:F1}ms allocated={baselineMedianPreloadAllocated}B gc={median(baseline.Select(m => (double)m.PreloadGen0Collections)):F0}/{median(baseline.Select(m => (double)m.PreloadGen1Collections)):F0}/{median(baseline.Select(m => (double)m.PreloadGen2Collections)):F0}",
                $"optimized preload median ready={optimizedMedianPreloadReady:F1}ms allocated={optimizedMedianPreloadAllocated}B gc={median(optimized.Select(m => (double)m.PreloadGen0Collections)):F0}/{median(optimized.Select(m => (double)m.PreloadGen1Collections)):F0}/{median(optimized.Select(m => (double)m.PreloadGen2Collections)):F0}",
                $"optimized preload maxPauseInterval={optimizedMaximumPreloadGcPause:F1}ms maxGcEvent={optimizedMaximumPreloadObservedGcPause:F1}ms maxUpdateGap={optimizedMaximumPreloadUpdateGap:F1}ms hostFrame={optimizedMaximumPreloadHostFrame:F1}ms",
                $"optimized entry maxUpdateGap={optimizedMaximumUpdateGap:F1}ms maxUpdateAt={optimized.OrderByDescending(m => m.EntryMaximumUpdateGapMs).First().EntryMaximumUpdateGapPhase}@{optimized.OrderByDescending(m => m.EntryMaximumUpdateGapMs).First().EntryMaximumUpdateGapAtMs:F1}ms "
                + $"hostFrame={optimizedMaximumHostFrame:F1}ms maxPauseInterval={optimizedMaximumGcPause:F1}ms maxPauseAt={optimized.OrderByDescending(m => m.EntryMaximumGcPauseBetweenUpdatesMs).First().EntryMaximumGcPausePhase}@{optimized.OrderByDescending(m => m.EntryMaximumGcPauseBetweenUpdatesMs).First().EntryMaximumGcPauseAtMs:F1}ms "
                + $"maxObservedGcEvent={optimizedMaximumObservedGcPause:F1}ms maxGen2={optimizedMaximumGen2}",
            };

            reportLines.AddRange(measurements
                                 .OrderBy(m => m.Pair)
                                 .ThenBy(m => m.Mode == "baseline" ? 0 : 1)
                                 .Select(m => m.ToString()));

            string reportDirectory = findRepositoryRoot() is string repositoryRoot
                ? Path.Combine(repositoryRoot, "TestResults")
                : TestContext.CurrentContext.WorkDirectory;
            Directory.CreateDirectory(reportDirectory);
            string reportPath = Path.Combine(reportDirectory, $"SongSelectColdEntryPerformance-{DateTime.UtcNow:yyyyMMdd-HHmmss}.txt");
            File.WriteAllLines(reportPath, reportLines);

            Logger.Log($"[SS-COLD-ENTRY] {reportLines[1]}; {reportLines[2]}; {reportLines[3]}; {reportLines[4]}; {reportLines[5]}; {reportLines[6]}; {reportLines[7]}", LoggingTarget.Runtime,
                LogLevel.Important);
            TestContext.Progress.WriteLine($"Song Select cold-entry measurements: {reportPath}");

            Assert.That(baseline, Has.Length.EqualTo(measured_pairs));
            Assert.That(optimized, Has.Length.EqualTo(measured_pairs));
            Assert.That(optimizedMedianInteractive, Is.LessThanOrEqualTo(200));
            Assert.That(optimizedMedianInteractive, Is.LessThan(baselineMedianInteractive));
            Assert.That(pairedMedianInteractiveDelta, Is.LessThan(0));
            Assert.That(optimizedMedianContent, Is.LessThanOrEqualTo(1000));
            Assert.That(optimizedMedianContent, Is.LessThan(baselineMedianContent));
            Assert.That(pairedMedianContentDelta, Is.LessThan(0));
            Assert.That(optimized.Max(m => m.FirstVisiblePanelMs), Is.LessThanOrEqualTo(1000));
            Assert.That(optimizedMaximumGen2, Is.Zero);
            Assert.That(Math.Max(optimizedMaximumGcPause, optimizedMaximumPreloadGcPause), Is.LessThanOrEqualTo(20),
                "The accumulated GC pause in any preload or entry Update interval must stay within 20 ms.");
            Assert.That(Math.Max(optimizedMaximumObservedGcPause, optimizedMaximumPreloadObservedGcPause), Is.LessThanOrEqualTo(20));
            Assert.That(Math.Max(optimizedMaximumUpdateGap, optimizedMaximumPreloadUpdateGap), Is.LessThanOrEqualTo(50));
            Assert.That(Math.Max(optimizedMaximumHostFrame, optimizedMaximumPreloadHostFrame), Is.LessThanOrEqualTo(50));
        }

        private static double median(IEnumerable<double> values)
        {
            var ordered = values.Order().ToArray();
            return ordered[ordered.Length / 2];
        }

        private static string? findRepositoryRoot()
        {
            foreach (string startingDirectory in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                for (DirectoryInfo? directory = new DirectoryInfo(startingDirectory); directory != null; directory = directory.Parent)
                {
                    if (File.Exists(Path.Combine(directory.FullName, "osu.sln"))
                        && Directory.Exists(Path.Combine(directory.FullName, "osu.Game.Tests")))
                        return directory.FullName;
                }
            }

            return null;
        }

        protected override void Dispose(bool isDisposing)
        {
            EzStartupTuning.SongSelectEnterFilterDelayMs = originalFilterDelay;
            EzStartupTuning.SongSelectEnterFilterDebounceDelayMs = originalFilterDebounceDelay;
            EzStartupTuning.DeferSongSelectModOverlayInitialisation = originalDeferModOverlayInitialisation;
            EzStartupTuning.DeferSongSelectFooterInitialisation = originalDeferFooterInitialisation;
            EzStartupTuning.DeferSongSelectDetailsInitialisation = originalDeferDetailsInitialisation;
            EzStartupTuning.DeferSongSelectDetailsAreaInitialisation = originalDeferDetailsAreaInitialisation;
            EzStartupTuning.DeferSongSelectSecondaryFilterInitialisation = originalDeferSecondaryFilterInitialisation;
            EzStartupTuning.DeferSongSelectCarouselInitialisation = originalDeferCarouselInitialisation;
            EzStartupTuning.SongSelectInitialPanelCreationBudgetPerUpdate = originalInitialPanelCreationBudget;
            EzStartupTuning.MainMenuUiSettleBeforeHeavyWorkMs = originalMainMenuUiSettleDelay;
            base.Dispose(isDisposing);
        }

        private record EntryMeasurement(
            int Pair,
            string Mode,
            string Path,
            double FilterDelayMs,
            int FilterDebounceDelayMs,
            double FilterDelayAppliedMs,
            double PreloadReadyMs,
            double ShellReadyMs,
            double InteractiveMs,
            double InputAcceptedMs,
            double PlayActionDurationMs,
            double FilterStartMs,
            double ContentReadyMs,
            double FirstVisiblePanelMs,
            long AllocatedBytes,
            long PreloadAllocatedBytes,
            long EntryAllocatedBytes,
            int Gen0Collections,
            int Gen1Collections,
            int Gen2Collections,
            int PreloadGen0Collections,
            int PreloadGen1Collections,
            int PreloadGen2Collections,
            int EntryGen0Collections,
            int EntryGen1Collections,
            int EntryGen2Collections,
            double TotalGcPauseMs,
            double PreloadGcPauseMs,
            double EntryGcPauseMs,
            double MaximumGcPauseBetweenUpdatesMs,
            double PreloadMaximumGcPauseBetweenUpdatesMs,
            double EntryMaximumGcPauseBetweenUpdatesMs,
            string EntryMaximumGcPausePhase,
            double EntryMaximumGcPauseAtMs,
            double MaximumSingleGcPauseMs,
            double PreloadMaximumSingleGcPauseMs,
            double EntryMaximumSingleGcPauseMs,
            string EntryMaximumSingleGcPausePhase,
            double EntryMaximumSingleGcPauseAtMs,
            double MaximumUpdateGapMs,
            double PreloadMaximumUpdateGapMs,
            double EntryMaximumUpdateGapMs,
            string EntryMaximumUpdateGapPhase,
            double EntryMaximumUpdateGapAtMs,
            double PreloadMaximumHostFrameMs,
            double PreloadMaximumHostFrameAtMs,
            double EntryMaximumHostFrameMs,
            string EntryMaximumHostFramePhase,
            double EntryMaximumHostFrameAtMs,
            int FilterCountAtEntry,
            int FilterCountAtContentReady,
            double FilterProcessingMs,
            int FilterItemCount,
            int FilterPanelCount,
            long InteractiveAllocatedBytes,
            bool CarouselPresentedAtEntry,
            bool FilteringAtEntry,
            bool CarouselLoadedAtInteractive,
            string SlowFrames)
        {
            public string ToResultLine() =>
                $"sample pair={Pair} mode={Mode} path={Path} pid={Environment.ProcessId} "
                + $"preloadReadyMs={PreloadReadyMs:F1} "
                + $"playActionMs={PlayActionDurationMs:F1} shellReadyMs={ShellReadyMs:F1} interactiveMs={InteractiveMs:F1} inputAcceptedMs={InputAcceptedMs:F1} carouselLoadedAtInteractive={CarouselLoadedAtInteractive} filterStartedMs={FilterStartMs:F1} contentReadyMs={ContentReadyMs:F1} firstPanelMs={FirstVisiblePanelMs:F1} "
                + $"interactionBasis=search-focus sortCulture={CultureInfo.CurrentUICulture.Name} "
                + $"allocatedBytes={AllocatedBytes} preloadAllocatedBytes={PreloadAllocatedBytes} entryAllocatedBytes={EntryAllocatedBytes} "
                + $"interactiveAllocatedBytes={InteractiveAllocatedBytes} "
                + $"totalGen0={Gen0Collections} totalGen1={Gen1Collections} totalGen2={Gen2Collections} "
                + $"preloadGen0={PreloadGen0Collections} preloadGen1={PreloadGen1Collections} preloadGen2={PreloadGen2Collections} "
                + $"entryGen0={EntryGen0Collections} entryGen1={EntryGen1Collections} entryGen2={EntryGen2Collections} "
                + $"totalGcPauseMs={TotalGcPauseMs:F1} preloadGcPauseMs={PreloadGcPauseMs:F1} entryGcPauseMs={EntryGcPauseMs:F1} "
                + $"preloadMaxPauseIntervalMs={PreloadMaximumGcPauseBetweenUpdatesMs:F1} entryMaxPauseIntervalMs={EntryMaximumGcPauseBetweenUpdatesMs:F1} "
                + $"entryMaxPausePhase={EntryMaximumGcPausePhase} entryMaxPauseAtMs={EntryMaximumGcPauseAtMs:F1} "
                + $"preloadMaxGcEventMs={PreloadMaximumSingleGcPauseMs:F1} entryMaxGcEventMs={EntryMaximumSingleGcPauseMs:F1} "
                + $"entryMaxGcEventPhase={EntryMaximumSingleGcPausePhase} entryMaxGcEventAtMs={EntryMaximumSingleGcPauseAtMs:F1} "
                + $"preloadMaxUpdateGapMs={PreloadMaximumUpdateGapMs:F1} entryMaxUpdateGapMs={EntryMaximumUpdateGapMs:F1} "
                + $"entryMaxUpdatePhase={EntryMaximumUpdateGapPhase} entryMaxUpdateAtMs={EntryMaximumUpdateGapAtMs:F1} "
                + $"preloadMaxHostFrameMs={PreloadMaximumHostFrameMs:F1} entryMaxHostFrameMs={EntryMaximumHostFrameMs:F1} filterMs={FilterProcessingMs:F1} "
                + $"entryMaxHostFramePhase={EntryMaximumHostFramePhase} entryMaxHostFrameAtMs={EntryMaximumHostFrameAtMs:F1} "
                + $"filterCountAtEntry={FilterCountAtEntry} filterCountAtContentReady={FilterCountAtContentReady} "
                + $"presentedAtEntry={CarouselPresentedAtEntry} filteringAtEntry={FilteringAtEntry} filterItems={FilterItemCount} visiblePanels={FilterPanelCount} "
                + $"slowFrames={SlowFrames}";

            public override string ToString() =>
                $"pair={Pair} mode={Mode} path={Path} delay={FilterDelayMs:F0}ms debounce={FilterDebounceDelayMs}ms preloadReady={PreloadReadyMs:F1}ms playAction={PlayActionDurationMs:F1}ms shell={ShellReadyMs:F1}ms filterStarted={FilterStartMs:F1}ms "
                + $"filterDelayApplied={FilterDelayAppliedMs:F0}ms "
                + $"content={ContentReadyMs:F1}ms firstPanel={FirstVisiblePanelMs:F1}ms beatmaps={FilterItemCount - setCount} carouselItems={FilterItemCount} visiblePanels={FilterPanelCount} "
                + $"allocated={AllocatedBytes}B (preload={PreloadAllocatedBytes}B entry={EntryAllocatedBytes}B) "
                + $"inputAcceptedAllocated={InteractiveAllocatedBytes}B filter={FilterProcessingMs:F1}ms "
                + $"gc={Gen0Collections}/{Gen1Collections}/{Gen2Collections} "
                + $"preloadGc={PreloadGen0Collections}/{PreloadGen1Collections}/{PreloadGen2Collections} "
                + $"entryGc={EntryGen0Collections}/{EntryGen1Collections}/{EntryGen2Collections} "
                + $"pause={TotalGcPauseMs:F1}ms (preload={PreloadGcPauseMs:F1}ms entry={EntryGcPauseMs:F1}ms) "
                + $"maxGcEventPause={MaximumSingleGcPauseMs:F1}ms (preload={PreloadMaximumSingleGcPauseMs:F1}ms entry={EntryMaximumSingleGcPauseMs:F1}ms) "
                + $"maxPauseInUpdateInterval={MaximumGcPauseBetweenUpdatesMs:F1}ms maxUpdateGap={MaximumUpdateGapMs:F1}ms "
                + $"entryMaxPauseInterval={EntryMaximumGcPauseBetweenUpdatesMs:F1}ms@{EntryMaximumGcPausePhase}:{EntryMaximumGcPauseAtMs:F1}ms "
                + $"entryMaxGcEvent={EntryMaximumSingleGcPauseMs:F1}ms@{EntryMaximumSingleGcPausePhase}:{EntryMaximumSingleGcPauseAtMs:F1}ms "
                + $"preloadMaxUpdateGap={PreloadMaximumUpdateGapMs:F1}ms entryMaxUpdateGap={EntryMaximumUpdateGapMs:F1}ms@{EntryMaximumUpdateGapPhase}:{EntryMaximumUpdateGapAtMs:F1}ms "
                + $"preloadMaxHostFrame={PreloadMaximumHostFrameMs:F1}ms@{PreloadMaximumHostFrameAtMs:F1}ms "
                + $"entryMaxHostFrame={EntryMaximumHostFrameMs:F1}ms@{EntryMaximumHostFramePhase}:{EntryMaximumHostFrameAtMs:F1}ms "
                + $"filters={FilterCountAtEntry}->{FilterCountAtContentReady} presentedAtEntry={CarouselPresentedAtEntry} filteringAtEntry={FilteringAtEntry}";
        }
    }
}
