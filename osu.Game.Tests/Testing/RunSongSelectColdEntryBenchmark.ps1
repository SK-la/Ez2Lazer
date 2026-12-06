param(
    [ValidateRange(1, 20)]
    [int]$Pairs = 5,
    [ValidateSet('direct-cold', 'preloaded')]
    [string]$EntryPath = 'preloaded',
    [ValidateSet(640, 14752)]
    [int]$Charts = 14752,
    [ValidateRange(1, 16)]
    [int]$OptimizedPanelBudget = 4,
    [ValidateRange(0, 400)]
    [int]$OptimizedFilterDelayMs = 0,
    [switch]$CompareSpreadOnly,
    [ValidateRange(60, 600)]
    [int]$VSTestConnectionTimeoutSeconds = 180,
    [switch]$EnablePerformanceDiagnostics,
    [switch]$EnableProgressDiagnostics,
    [switch]$DisableComponentInstrumentation,
    [switch]$ForceFixtureCompactingGc,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repoRoot 'osu.Game.Tests\osu.Game.Tests.csproj'
$restoreProjects = @(
    $project,
    (Join-Path $repoRoot 'osu.Game\osu.Game.csproj'),
    (Join-Path $repoRoot 'osu.Game.Rulesets.Osu\osu.Game.Rulesets.Osu.csproj'),
    (Join-Path $repoRoot 'osu.Game.Rulesets.Catch\osu.Game.Rulesets.Catch.csproj'),
    (Join-Path $repoRoot 'osu.Game.Rulesets.Mania\osu.Game.Rulesets.Mania.csproj'),
    (Join-Path $repoRoot 'osu.Game.Rulesets.Taiko\osu.Game.Rulesets.Taiko.csproj')
)
$testResults = Join-Path $repoRoot 'TestResults'
$runId = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff', [Globalization.CultureInfo]::InvariantCulture)
$runDirectory = Join-Path $testResults "SongSelectColdEntry-$runId"
New-Item -ItemType Directory -Path $runDirectory -Force | Out-Null
$sourceRevision = (& git -C $repoRoot rev-parse HEAD).Trim()
$workingTreePatch = & git -C $repoRoot diff --binary HEAD --
$patchBytes = [Text.Encoding]::UTF8.GetBytes(($workingTreePatch -join "`n"))
$sha256 = [Security.Cryptography.SHA256]::Create()
try
{
    $sourcePatchSha256 = [BitConverter]::ToString($sha256.ComputeHash($patchBytes)).Replace('-', '')
}
finally
{
    $sha256.Dispose()
}

if (-not $SkipBuild)
{
    $oldMsBuildUseServer = $env:MSBUILDUSESERVER
    $oldMsBuildDisableNodeReuse = $env:MSBUILDDISABLENODEREUSE
    $env:MSBUILDUSESERVER = '0'
    $env:MSBUILDDISABLENODEREUSE = '1'

    try
    {
        foreach ($restoreProject in $restoreProjects)
        {
            & dotnet restore $restoreProject -p:UseEz2LazerLocalFrameworkProject=false -p:RestoreProjectReferences=false -p:RestoreBuildInParallel=false --no-dependencies --disable-parallel --verbosity minimal
            if ($LASTEXITCODE -ne 0)
            {
                throw "NuGet restore failed for $restoreProject with exit code $LASTEXITCODE."
            }
        }

        & dotnet build $project -c Release -m:1 -p:UseEz2LazerLocalFrameworkProject=false --no-restore --verbosity minimal
        if ($LASTEXITCODE -ne 0)
        {
            throw "Release build failed with exit code $LASTEXITCODE."
        }
    }
    finally
    {
        $env:MSBUILDUSESERVER = $oldMsBuildUseServer
        $env:MSBUILDDISABLENODEREUSE = $oldMsBuildDisableNodeReuse
    }
}

$oldMode = $env:EZ2OSU_SONG_SELECT_BENCHMARK_MODE
$oldPair = $env:EZ2OSU_SONG_SELECT_BENCHMARK_PAIR
$oldRunId = $env:EZ2OSU_SONG_SELECT_BENCHMARK_RUN_ID
$oldPath = $env:EZ2OSU_SONG_SELECT_BENCHMARK_PATH
$oldChartCount = $env:EZ2OSU_SONG_SELECT_BENCHMARK_CHART_COUNT
$oldPanelBudget = $env:EZ2OSU_SONG_SELECT_BENCHMARK_PANEL_BUDGET
$oldOptimizedFilterDelay = $env:EZ2OSU_SONG_SELECT_BENCHMARK_OPTIMIZED_FILTER_DELAY_MS
$oldThreadCpuSampling = $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING
$oldComponentInstrumentation = $env:EZ2OSU_SONG_SELECT_COMPONENT_PERF
$oldPerformanceDiagnostics = $env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS
$oldProgressDiagnostics = $env:EZ2OSU_SONG_SELECT_PROGRESS_DIAGNOSTICS
$oldForceFixtureCompactingGc = $env:EZ2OSU_SONG_SELECT_BENCHMARK_FORCE_FIXTURE_GC
$oldSpreadOnlyComparison = $env:EZ2OSU_SONG_SELECT_SPREAD_ONLY_COMPARISON
$oldVSTestConnectionTimeout = $env:VSTEST_CONNECTION_TIMEOUT
$oldMsBuildUseServer = $env:MSBUILDUSESERVER
$oldMsBuildDisableNodeReuse = $env:MSBUILDDISABLENODEREUSE
$env:MSBUILDUSESERVER = '0'
$env:MSBUILDDISABLENODEREUSE = '1'
$env:VSTEST_CONNECTION_TIMEOUT = [string]$VSTestConnectionTimeoutSeconds
$samples = [System.Collections.Generic.List[object]]::new()
$failures = [System.Collections.Generic.List[string]]::new()

function Get-Median([double[]]$Values)
{
    $ordered = @($Values | Sort-Object)
    if ($ordered.Count % 2 -eq 1)
    {
        return [double]$ordered[[int]($ordered.Count / 2)]
    }

    return ([double]$ordered[$ordered.Count / 2 - 1] + [double]$ordered[$ordered.Count / 2]) / 2
}

function ConvertTo-ReportValues([string]$Line)
{
    $values = @{ }

    foreach ($match in [regex]::Matches($Line, '(?<key>[A-Za-z][A-Za-z0-9]*)=(?<value>[^ ]+)'))
    {
        $values[$match.Groups['key'].Value] = $match.Groups['value'].Value
    }

    return $values
}

try
{
    if ($Pairs -lt 5)
    {
        throw 'At least five paired samples are required for performance acceptance.'
    }

    for ($pair = 1; $pair -le $Pairs; $pair++) {
        $modes = if ($pair % 2 -eq 1)
        {
            @('baseline', 'optimized')
        }
        else
        {
            @('optimized', 'baseline')
        }

        foreach ($mode in $modes)
        {
            $env:EZ2OSU_SONG_SELECT_BENCHMARK_MODE = $mode
            $env:EZ2OSU_SONG_SELECT_BENCHMARK_PAIR = [string]$pair
            $env:EZ2OSU_SONG_SELECT_BENCHMARK_RUN_ID = $runId
            $env:EZ2OSU_SONG_SELECT_BENCHMARK_PATH = $EntryPath
            $env:EZ2OSU_SONG_SELECT_BENCHMARK_CHART_COUNT = [string]$Charts
            $env:EZ2OSU_SONG_SELECT_BENCHMARK_PANEL_BUDGET = [string]$OptimizedPanelBudget
            $env:EZ2OSU_SONG_SELECT_BENCHMARK_OPTIMIZED_FILTER_DELAY_MS = [string]$OptimizedFilterDelayMs
            if ($CompareSpreadOnly)
            {
                $env:EZ2OSU_SONG_SELECT_SPREAD_ONLY_COMPARISON = '1'
            }
            else
            {
                Remove-Item Env:EZ2OSU_SONG_SELECT_SPREAD_ONLY_COMPARISON -ErrorAction SilentlyContinue
            }
            $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING = if ($EnablePerformanceDiagnostics)
            {
                '1'
            }
            else
            {
                '0'
            }
            if ($DisableComponentInstrumentation)
            {
                $env:EZ2OSU_SONG_SELECT_COMPONENT_PERF = '0'
            }
            else
            {
                Remove-Item Env:EZ2OSU_SONG_SELECT_COMPONENT_PERF -ErrorAction SilentlyContinue
            }
            if ($EnablePerformanceDiagnostics)
            {
                $env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS = '1'
            }
            else
            {
                Remove-Item Env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS -ErrorAction SilentlyContinue
            }
            if ($EnableProgressDiagnostics)
            {
                $env:EZ2OSU_SONG_SELECT_PROGRESS_DIAGNOSTICS = '1'
            }
            else
            {
                Remove-Item Env:EZ2OSU_SONG_SELECT_PROGRESS_DIAGNOSTICS -ErrorAction SilentlyContinue
            }
            if ($ForceFixtureCompactingGc)
            {
                $env:EZ2OSU_SONG_SELECT_BENCHMARK_FORCE_FIXTURE_GC = '1'
            }
            else
            {
                Remove-Item Env:EZ2OSU_SONG_SELECT_BENCHMARK_FORCE_FIXTURE_GC -ErrorAction SilentlyContinue
            }

            $sampleReport = Join-Path $testResults "SongSelectColdEntrySample-$runId-pair$pair-$mode-*.txt"
            $consoleLog = Join-Path $runDirectory "pair$pair-$mode.log"
            $testArguments = @(
                'test', $project, '-c', 'Release',
                '-m:1',
                '-p:UseEz2LazerLocalFrameworkProject=false',
                '--no-build', '--no-restore',
                '--filter', 'FullyQualifiedName~TestColdEntryPerformance',
                '--logger', 'console;verbosity=minimal',
                '--',
                'NUnit.ExplicitMode=Relaxed'
            )

            & dotnet @testArguments *> $consoleLog
            $testExitCode = $LASTEXITCODE
            $sampleFile = Get-ChildItem -Path $sampleReport -ErrorAction SilentlyContinue | Select-Object -First 1

            if ($testExitCode -ne 0 -or $null -eq $sampleFile)
            {
                $failureMessage = "pair $pair $mode failed (exit=$testExitCode, report=$( $sampleFile.FullName )); see $consoleLog"
                $failures.Add($failureMessage)
                throw $failureMessage
            }

            Add-Content -LiteralPath $sampleFile.FullName -Value "source revision=$sourceRevision workingTreePatchSha256=$sourcePatchSha256"

            $reportLines = Get-Content -LiteralPath $sampleFile.FullName
            $workloadLine = $reportLines | Where-Object { $_.StartsWith('workload ') } | Select-Object -First 1
            $sampleLine = $reportLines | Where-Object { $_.StartsWith('sample ') } | Select-Object -First 1

            if ([string]::IsNullOrWhiteSpace($workloadLine) -or [string]::IsNullOrWhiteSpace($sampleLine))
            {
                throw "Sample report is missing workload/sample metadata: $( $sampleFile.FullName )"
            }

            $workloadValues = ConvertTo-ReportValues $workloadLine
            $values = ConvertTo-ReportValues $sampleLine
            $expectedSets = [int]($Charts / 8)

            if (([int]$workloadValues['sets'] -ne $expectedSets) -or
                    ([int]$workloadValues['difficultiesPerSet'] -ne 8) -or
                    ([int]$workloadValues['expectedBeatmaps'] -ne $Charts) -or
                    ([int]$workloadValues['carouselItems'] -ne ($Charts + $expectedSets)))
            {
                throw "Sample workload does not match -Charts $Charts (sets=$( $workloadValues['sets'] ), difficultiesPerSet=$( $workloadValues['difficultiesPerSet'] ), beatmaps=$( $workloadValues['expectedBeatmaps'] ), carouselItems=$( $workloadValues['carouselItems'] )): $( $sampleFile.FullName )"
            }

            $expectedPanelBudget = if ($CompareSpreadOnly -or $mode -in @('optimized', 'control', 'candidate'))
            {
                $OptimizedPanelBudget
            }
            else
            {
                [int]::MaxValue
            }
            if ([int]$workloadValues['panelBudget'] -ne $expectedPanelBudget)
            {
                throw "Sample panel budget $( $workloadValues['panelBudget'] ) does not match expected $expectedPanelBudget for $mode`: $( $sampleFile.FullName )"
            }

            if (($values['mode'] -ne $mode) -or
                    ([int]$values['pair'] -ne $pair) -or
                    ($values['path'] -ne $EntryPath) -or
                    ([int]$values['pid'] -ne [int]$workloadValues['processId']) -or
                    ([int]$values['filterItems'] -ne [int]$workloadValues['carouselItems']) -or
                    ($workloadValues['sortCulture'] -ne 'zh-CN') -or
                    ($values['sortCulture'] -ne 'zh-CN'))
            {
                throw "Sample metadata does not match requested pair/mode/path/workload or fixed zh-CN culture: $( $sampleFile.FullName )"
            }

            $expectedFilterDelay = if ($CompareSpreadOnly -or $mode -eq 'optimized')
            {
                $OptimizedFilterDelayMs
            }
            else
            {
                400
            }
            if ([double]::Parse($values['filterDelayMs'], [Globalization.CultureInfo]::InvariantCulture) -ne $expectedFilterDelay)
            {
                throw "Sample filter delay $( $values['filterDelayMs'] ) does not match expected $expectedFilterDelay for $mode`: $( $sampleFile.FullName )"
            }

            $fixtureCompactingGcPerformed = [bool]::Parse($workloadValues['fixtureCompactingGc'])
            if ($fixtureCompactingGcPerformed -ne [bool]$ForceFixtureCompactingGc)
            {
                throw "Sample fixture GC mode does not match -ForceFixtureCompactingGc: $( $sampleFile.FullName )"
            }

            $expectedPoolInitialSize = if ($CompareSpreadOnly -or $mode -in @('optimized', 'control', 'candidate'))
            {
                '8,1,8,1,11,9,8'
            }
            else
            {
                '100,250,100,100,11,9,8'
            }
            if ($values['poolInitialSizes'] -ne $expectedPoolInitialSize)
            {
                throw "Sample used pool initial sizes $( $values['poolInitialSizes'] ), expected $expectedPoolInitialSize for $mode`: $( $sampleFile.FullName )"
            }

            $samples.Add([pscustomobject]@{
                Pair = [int]$values['pair']
                Mode = $values['mode']
                Path = $values['path']
                FilterDelayMs = [double]::Parse($values['filterDelayMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterDebounceDelayMs = [int]$values['filterDebounceDelayMs']
                ProcessId = [int]$values['pid']
                ProcessStartTimeUtcTicks = [long]$values['processStartTimeUtcTicks']
                Charts = [int]$workloadValues['expectedBeatmaps']
                Sets = [int]$workloadValues['sets']
                DifficultiesPerSet = [int]$workloadValues['difficultiesPerSet']
                PanelBudget = [int]$workloadValues['panelBudget']
                PoolInitialSizes = $values['poolInitialSizes']
                CarouselItems = [int]$workloadValues['carouselItems']
                SortCulture = $values['sortCulture']
                SetupAllocatedBytes = [long]$workloadValues['setupAllocatedBytes']
                SetupGen0 = [int]$workloadValues['setupGen0']
                SetupGen1 = [int]$workloadValues['setupGen1']
                SetupGen2 = [int]$workloadValues['setupGen2']
                SetupGcPauseMs = [double]::Parse($workloadValues['setupGcPauseMs'], [Globalization.CultureInfo]::InvariantCulture)
                FixtureCompactingGc = [bool]::Parse($workloadValues['fixtureCompactingGc'])
                CleanupGen0 = [int]$workloadValues['cleanupGen0']
                CleanupGen1 = [int]$workloadValues['cleanupGen1']
                CleanupGen2 = [int]$workloadValues['cleanupGen2']
                CleanupGcPauseMs = [double]::Parse($workloadValues['cleanupGcPauseMs'], [Globalization.CultureInfo]::InvariantCulture)
                PreloadReadyMs = [double]::Parse($values['preloadReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                PlayActionMs = [double]::Parse($values['playActionMs'], [Globalization.CultureInfo]::InvariantCulture)
                ShellReadyMs = [double]::Parse($values['shellReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                InteractiveMs = [double]::Parse($values['interactiveMs'], [Globalization.CultureInfo]::InvariantCulture)
                InputAcceptedMs = [double]::Parse($values['inputAcceptedMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterStartedMs = [double]::Parse($values['filterStartedMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselLoadedMs = [double]::Parse($values['carouselLoadedMs'], [Globalization.CultureInfo]::InvariantCulture)
                ListReadyMs = [double]::Parse($values['listReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                FirstPanelMs = [double]::Parse($values['firstPanelMs'], [Globalization.CultureInfo]::InvariantCulture)
                PendingPanelsDrainedMs = [double]::Parse($values['pendingPanelsDrainedMs'], [Globalization.CultureInfo]::InvariantCulture)
                DetailsReadyMs = [double]::Parse($values['detailsReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                VisualReadyMs = [double]::Parse($values['visualReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                AllocatedBytes = [long]$values['allocatedBytes']
                PreloadAllocatedBytes = [long]$values['preloadAllocatedBytes']
                EntryAllocatedBytes = [long]$values['entryAllocatedBytes']
                InteractiveAllocatedBytes = [long]$values['interactiveAllocatedBytes']
                FilterStartAllocatedBytes = [long]$values['filterStartAllocatedBytes']
                ListReadyAllocatedBytes = [long]$values['listReadyAllocatedBytes']
                FirstVisiblePanelAllocatedBytes = [long]$values['firstVisiblePanelAllocatedBytes']
                VisualReadyAllocatedBytes = [long]$values['visualReadyAllocatedBytes']
                PreloadGen0 = [int]$values['preloadGen0']
                PreloadGen1 = [int]$values['preloadGen1']
                PreloadGen2 = [int]$values['preloadGen2']
                PreloadGcPauseMs = [double]::Parse($values['preloadGcPauseMs'], [Globalization.CultureInfo]::InvariantCulture)
                PreloadMaxPauseIntervalMs = [double]::Parse($values['preloadMaxPauseIntervalMs'], [Globalization.CultureInfo]::InvariantCulture)
                PreloadMaxGcEventMs = [double]::Parse($values['preloadMaxGcEventMs'], [Globalization.CultureInfo]::InvariantCulture)
                PreloadMaxUpdateGapMs = [double]::Parse($values['preloadMaxUpdateGapMs'], [Globalization.CultureInfo]::InvariantCulture)
                TotalGen0 = [int]$values['totalGen0']
                TotalGen1 = [int]$values['totalGen1']
                TotalGen2 = [int]$values['totalGen2']
                EntryGen0 = [int]$values['entryGen0']
                EntryGen1 = [int]$values['entryGen1']
                EntryGen2 = [int]$values['entryGen2']
                EntryGcPauseMs = [double]::Parse($values['entryGcPauseMs'], [Globalization.CultureInfo]::InvariantCulture)
                EntryMaxPauseIntervalMs = [double]::Parse($values['entryMaxPauseIntervalMs'], [Globalization.CultureInfo]::InvariantCulture)
                EntryMaxPausePhase = $values['entryMaxPausePhase']
                EntryMaxPauseAtMs = [double]::Parse($values['entryMaxPauseAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                EntryMaxGcEventMs = [double]::Parse($values['entryMaxGcEventMs'], [Globalization.CultureInfo]::InvariantCulture)
                EntryMaxGcEventPhase = $values['entryMaxGcEventPhase']
                EntryMaxGcEventAtMs = [double]::Parse($values['entryMaxGcEventAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                EntryMaxUpdateGapMs = [double]::Parse($values['entryMaxUpdateGapMs'], [Globalization.CultureInfo]::InvariantCulture)
                EntryMaxUpdatePhase = $values['entryMaxUpdatePhase']
                EntryMaxUpdateAtMs = [double]::Parse($values['entryMaxUpdateAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterMs = [double]::Parse($values['filterMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterCountAtEntry = [int]$values['filterCountAtEntry']
                FilterCountAtListReady = [int]$values['filterCountAtListReady']
                FilterItems = [int]$values['filterItems']
                VisiblePanels = [int]$values['visiblePanels']
                FilterControlDependencyLoaderMs = [double]::Parse($values['filterControlDependencyLoaderMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlLoadCompleteMs = [double]::Parse($values['filterControlLoadCompleteMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlsInitialisationMs = [double]::Parse($values['filterControlsInitialisationMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlBindingsMs = [double]::Parse($values['filterControlBindingsMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlEventBindingsMs = [double]::Parse($values['filterControlEventBindingsMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlRefreshMs = [double]::Parse($values['filterControlRefreshMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlInitialCriteriaMs = [double]::Parse($values['filterControlInitialCriteriaMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlUpdateSubtreeMs = [double]::Parse($values['filterControlUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterControlUpdateSubtreeAtMs = [double]::Parse($values['filterControlUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                SongSelectUpdateSubtreeMs = [double]::Parse($values['songSelectUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                SongSelectUpdateSubtreeAtMs = [double]::Parse($values['songSelectUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselUpdateSubtreeMs = [double]::Parse($values['carouselUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselUpdateSubtreeAtMs = [double]::Parse($values['carouselUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                MainMenuUpdateSubtreeMs = [double]::Parse($values['mainMenuUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                MainMenuUpdateSubtreeAtMs = [double]::Parse($values['mainMenuUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                OsuScreenStackUpdateSubtreeMs = [double]::Parse($values['osuScreenStackUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                OsuScreenStackUpdateSubtreeAtMs = [double]::Parse($values['osuScreenStackUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                OsuGameUpdateSubtreeMs = [double]::Parse($values['osuGameUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                OsuGameUpdateSubtreeAtMs = [double]::Parse($values['osuGameUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                ScreenOffsetUpdateSubtreeMs = [double]::Parse($values['screenOffsetUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                ScreenOffsetUpdateSubtreeAtMs = [double]::Parse($values['screenOffsetUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                OverlayOffsetUpdateSubtreeMs = [double]::Parse($values['overlayOffsetUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                OverlayOffsetUpdateSubtreeAtMs = [double]::Parse($values['overlayOffsetUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                OverlayContentUpdateSubtreeMs = [double]::Parse($values['overlayContentUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                OverlayContentUpdateSubtreeAtMs = [double]::Parse($values['overlayContentUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                LeftFloatingOverlayUpdateSubtreeMs = [double]::Parse($values['leftFloatingOverlayUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                LeftFloatingOverlayUpdateSubtreeAtMs = [double]::Parse($values['leftFloatingOverlayUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                RightFloatingOverlayUpdateSubtreeMs = [double]::Parse($values['rightFloatingOverlayUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                RightFloatingOverlayUpdateSubtreeAtMs = [double]::Parse($values['rightFloatingOverlayUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                VolumeOverlayUpdateSubtreeMs = [double]::Parse($values['volumeOverlayUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                VolumeOverlayUpdateSubtreeAtMs = [double]::Parse($values['volumeOverlayUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                SettingsOverlayUpdateSubtreeMs = [double]::Parse($values['settingsOverlayUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                SettingsOverlayUpdateSubtreeAtMs = [double]::Parse($values['settingsOverlayUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                TopMostOverlayUpdateSubtreeMs = [double]::Parse($values['topMostOverlayUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                TopMostOverlayUpdateSubtreeAtMs = [double]::Parse($values['topMostOverlayUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselFilterStageMs = [double]::Parse($values['carouselFilterStageMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselFilterStageName = $values['carouselFilterStage']
                NewItemsPresentedMs = [double]::Parse($values['newItemsPresentedMs'], [Globalization.CultureInfo]::InvariantCulture)
                EnsureGlobalBeatmapValidMs = [double]::Parse($values['ensureGlobalBeatmapValidMs'], [Globalization.CultureInfo]::InvariantCulture)
                GetWorkingBeatmapForSelectionMs = [double]::Parse($values['getWorkingBeatmapForSelectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                CheckBeatmapValidForSelectionMs = [double]::Parse($values['checkBeatmapValidForSelectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                NextRandomForSelectionMs = [double]::Parse($values['nextRandomForSelectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                GlobalBeatmapPresenceCheckMs = [double]::Parse($values['globalBeatmapPresenceCheckMs'], [Globalization.CultureInfo]::InvariantCulture)
                DebouncedSelectionCommitMs = [double]::Parse($values['debouncedSelectionCommitMs'], [Globalization.CultureInfo]::InvariantCulture)
                DebouncedWorkingBeatmapLookupMs = [double]::Parse($values['debouncedWorkingBeatmapLookupMs'], [Globalization.CultureInfo]::InvariantCulture)
                DebouncedSelectionValidationMs = [double]::Parse($values['debouncedSelectionValidationMs'], [Globalization.CultureInfo]::InvariantCulture)
                BeatmapValueUpdateMs = [double]::Parse($values['beatmapValueUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselWorkerLayoutMs = [double]::Parse($values['carouselWorkerLayoutMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselFilterCompletionMs = [double]::Parse($values['carouselFilterCompletionMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselHandleFilterCompletedMs = [double]::Parse($values['carouselHandleFilterCompletedMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselFilterSelectionRefreshMs = [double]::Parse($values['carouselFilterSelectionRefreshMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselFilterScrollToSelectionMs = [double]::Parse($values['carouselFilterScrollToSelectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselNewItemsPresentedCallbackMs = [double]::Parse($values['carouselNewItemsPresentedCallbackMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselSelectionRefreshMs = [double]::Parse($values['carouselSelectionRefreshMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselSelectionRefreshCount = [int]$values['carouselSelectionRefreshCount']
                CarouselDisplayRangeUpdateMs = [double]::Parse($values['carouselDisplayRangeUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselDisplayedRangeCollectionMs = [double]::Parse($values['carouselDisplayedRangeCollectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselDisplayedRangeReconciliationMs = [double]::Parse($values['carouselDisplayedRangeReconciliationMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselPendingPanelCreationMs = [double]::Parse($values['carouselPendingPanelCreationMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselPendingPanelOrderingMs = [double]::Parse($values['carouselPendingPanelOrderingMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselUpdateBodyMs = [double]::Parse($values['carouselUpdateBodyMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselDependencyLoaderMs = [double]::Parse($values['carouselDependencyLoaderMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselPoolRegistrationMs = [double]::Parse($values['carouselPoolRegistrationMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselBeatmapSnapshotMs = [double]::Parse($values['carouselBeatmapSnapshotMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselSampleLoadMs = [double]::Parse($values['carouselSampleLoadMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselConfigurationBindingMs = [double]::Parse($values['carouselConfigurationBindingMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselLoadCompleteMs = [double]::Parse($values['carouselLoadCompleteMs'], [Globalization.CultureInfo]::InvariantCulture)
                PanelLoadCompleteMs = [double]::Parse($values['panelLoadCompleteMs'], [Globalization.CultureInfo]::InvariantCulture)
                PanelPrepareForUseMs = [double]::Parse($values['panelPrepareForUseMs'], [Globalization.CultureInfo]::InvariantCulture)
                PanelUpdateMs = [double]::Parse($values['panelUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
                PanelUpdateSubtreeMs = [double]::Parse($values['panelUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                PanelUpdateSubtreeAtMs = [double]::Parse($values['panelUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                SongSelectUpdateMs = [double]::Parse($values['songSelectUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelLoadCompleteMs = [double]::Parse($values['setPanelLoadCompleteMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelPrepareForUseMs = [double]::Parse($values['setPanelPrepareForUseMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelBackgroundRetrievalMs = [double]::Parse($values['setPanelBackgroundRetrievalMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelUpdateMs = [double]::Parse($values['setPanelUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelUpdateSubtreeMs = [double]::Parse($values['setPanelUpdateSubtreeMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelUpdateSubtreeAtMs = [double]::Parse($values['setPanelUpdateSubtreeAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselPresentedAtEntry = [bool]::Parse($values['presentedAtEntry'])
                FilteringAtEntry = [bool]::Parse($values['filteringAtEntry'])
                Report = $sampleFile.FullName
            })
            Write-Host "pair=$pair mode=$mode filterDelay=$( $values['filterDelayMs'] )ms poolInitialSizes=$( $values['poolInitialSizes'] ) pid=$( $values['pid'] ) push=$( $values['playActionMs'] )ms shell=$( $values['shellReadyMs'] )ms interactive=$( $values['interactiveMs'] )ms listReady=$( $values['listReadyMs'] )ms visualReady=$( $values['visualReadyMs'] )ms selectionCommit=$( $values['debouncedSelectionCommitMs'] )ms beatmapPresence=$( $values['globalBeatmapPresenceCheckMs'] )ms valueUpdate=$( $values['beatmapValueUpdateMs'] )ms filterControlLoad=$( $values['filterControlDependencyLoaderMs'] )ms filterControlsInit=$( $values['filterControlsInitialisationMs'] )ms filterControlTree=$( $values['filterControlUpdateSubtreeMs'] )ms songSelectTree=$( $values['songSelectUpdateSubtreeMs'] )ms carouselTree=$( $values['carouselUpdateSubtreeMs'] )ms filterStage=$( $values['carouselFilterStage'] ):$( $values['carouselFilterStageMs'] )ms carouselLoad=$( $values['carouselDependencyLoaderMs'] )ms snapshot=$( $values['carouselBeatmapSnapshotMs'] )ms loadComplete=$( $values['carouselLoadCompleteMs'] )ms displayRange=$( $values['carouselDisplayRangeUpdateMs'] )ms createPanels=$( $values['carouselPendingPanelCreationMs'] )ms orderPanels=$( $values['carouselPendingPanelOrderingMs'] )ms updateBody=$( $values['carouselUpdateBodyMs'] )ms"
        }
    }
}
finally
{
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_MODE = $oldMode
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_PAIR = $oldPair
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_RUN_ID = $oldRunId
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_PATH = $oldPath
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_CHART_COUNT = $oldChartCount
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_PANEL_BUDGET = $oldPanelBudget
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_OPTIMIZED_FILTER_DELAY_MS = $oldOptimizedFilterDelay
    $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING = $oldThreadCpuSampling
    $env:EZ2OSU_SONG_SELECT_SPREAD_ONLY_COMPARISON = $oldSpreadOnlyComparison
    $env:EZ2OSU_SONG_SELECT_COMPONENT_PERF = $oldComponentInstrumentation
    $env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS = $oldPerformanceDiagnostics
    $env:EZ2OSU_SONG_SELECT_PROGRESS_DIAGNOSTICS = $oldProgressDiagnostics
    $env:EZ2OSU_SONG_SELECT_BENCHMARK_FORCE_FIXTURE_GC = $oldForceFixtureCompactingGc
    $env:VSTEST_CONNECTION_TIMEOUT = $oldVSTestConnectionTimeout
    $env:MSBUILDUSESERVER = $oldMsBuildUseServer
    $env:MSBUILDDISABLENODEREUSE = $oldMsBuildDisableNodeReuse
}

$samples | Export-Csv -LiteralPath (Join-Path $runDirectory 'samples.csv') -NoTypeInformation
$controlMode = 'baseline'
$candidateMode = 'optimized'
$baseline = @($samples | Where-Object Mode -eq $controlMode)
$optimized = @($samples | Where-Object Mode -eq $candidateMode)
$summary = [System.Collections.Generic.List[string]]::new()
$independentProcessCount = @($samples | ForEach-Object { "$( $_.ProcessId )-$( $_.ProcessStartTimeUtcTicks )" } | Select-Object -Unique).Count
$comparison = if ($CompareSpreadOnly)
{
    'optimized-startup synchronous-spread-vs-deferred-spread'
}
else
{
    'baseline-vs-optimized'
}
$summary.Add("runId=$runId comparison=$comparison path=$EntryPath charts=$Charts sets=$( $Charts / 8 ) difficultiesPerSet=8 optimizedPanelBudget=$OptimizedPanelBudget optimizedFilterDelayMs=$OptimizedFilterDelayMs pairs=$Pairs successfulSamples=$( $samples.Count ) independentProcesses=$independentProcessCount")
$summary.Add("source revision=$sourceRevision workingTreePatchSha256=$sourcePatchSha256")

if ($samples.Count -gt 0)
{
    $cultures = @($samples.SortCulture | Select-Object -Unique) -join ','
    $summary.Add("verifiedWorkload charts=$( @($samples.Charts | Select-Object -Unique) -join ',' ) sets=$( @($samples.Sets | Select-Object -Unique) -join ',' ) carouselItems=$( @($samples.CarouselItems | Select-Object -Unique) -join ',' ) panelBudgets=$( @($samples.PanelBudget | Select-Object -Unique) -join ',' ) poolInitialSizes=$( @($samples.PoolInitialSizes | Select-Object -Unique) -join ',' ) sortCultures=$cultures")
    $summary.Add("synthetic setup allocatedBytes=$( @($samples.SetupAllocatedBytes | Select-Object -Unique) -join ',' ) gc=$( @($samples.SetupGen0 | Select-Object -Unique) -join ',' )/$( @($samples.SetupGen1 | Select-Object -Unique) -join ',' )/$( @($samples.SetupGen2 | Select-Object -Unique) -join ',' ) pausesMs=$( @($samples.SetupGcPauseMs | Select-Object -Unique) -join ',' )")
    $summary.Add("synthetic setup cleanup forcedCompactingGc=$( @($samples.FixtureCompactingGc | Select-Object -Unique) -join ',' ) gc=$( @($samples.CleanupGen0 | Select-Object -Unique) -join ',' )/$( @($samples.CleanupGen1 | Select-Object -Unique) -join ',' )/$( @($samples.CleanupGen2 | Select-Object -Unique) -join ',' ) pausesMs=$( @($samples.CleanupGcPauseMs | Select-Object -Unique) -join ',' )")
}

if ($baseline.Count -gt 0)
{
    $summary.Add("baseline median push=$((Get-Median ([double[]]$baseline.PlayActionMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms shell=$((Get-Median ([double[]]$baseline.ShellReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$baseline.InteractiveMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$((Get-Median ([double[]]$baseline.ListReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms allocated=$((Get-Median ([double[]]$baseline.AllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B entryAllocated=$((Get-Median ([double[]]$baseline.EntryAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B interactiveAllocated=$((Get-Median ([double[]]$baseline.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("baseline medians carouselLoaded=$((Get-Median ([double[]]$baseline.CarouselLoadedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms filterStarted=$((Get-Median ([double[]]$baseline.FilterStartedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms firstPanel=$((Get-Median ([double[]]$baseline.FirstPanelMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pendingDrained=$((Get-Median ([double[]]$baseline.PendingPanelsDrainedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms detailsReady=$((Get-Median ([double[]]$baseline.DetailsReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms visualReady=$((Get-Median ([double[]]$baseline.VisualReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("baseline median inputAccepted=$((Get-Median ([double[]]$baseline.InputAcceptedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms responseAfterShell=$((Get-Median ([double[]]@($baseline | ForEach-Object { $_.InputAcceptedMs - $_.ShellReadyMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAfterKeyboardReady=$((Get-Median ([double[]]@($baseline | ForEach-Object { $_.InputAcceptedMs - $_.InteractiveMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("baseline entry allocation checkpoint medians interactive=$((Get-Median ([double[]]$baseline.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B filterStart=$((Get-Median ([double[]]$baseline.FilterStartAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B listReady=$((Get-Median ([double[]]$baseline.ListReadyAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B firstPanel=$((Get-Median ([double[]]$baseline.FirstVisiblePanelAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B visualReady=$((Get-Median ([double[]]$baseline.VisualReadyAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("baseline median preloadReady=$((Get-Median ([double[]]$baseline.PreloadReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms preloadAllocated=$((Get-Median ([double[]]$baseline.PreloadAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B preloadGC=$((Get-Median ([double[]]$baseline.PreloadGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.PreloadGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.PreloadGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) preloadPause=$((Get-Median ([double[]]$baseline.PreloadGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("baseline entry medianGC=$((Get-Median ([double[]]$baseline.EntryGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.EntryGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.EntryGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) pause=$((Get-Median ([double[]]$baseline.EntryGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms maxUpdateGap=$(([double[]]$baseline.EntryMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
}

if ($optimized.Count -gt 0)
{
    $summary.Add("optimized median push=$((Get-Median ([double[]]$optimized.PlayActionMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms shell=$((Get-Median ([double[]]$optimized.ShellReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$optimized.InteractiveMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$((Get-Median ([double[]]$optimized.ListReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms allocated=$((Get-Median ([double[]]$optimized.AllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B entryAllocated=$((Get-Median ([double[]]$optimized.EntryAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B interactiveAllocated=$((Get-Median ([double[]]$optimized.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("optimized medians carouselLoaded=$((Get-Median ([double[]]$optimized.CarouselLoadedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms filterStarted=$((Get-Median ([double[]]$optimized.FilterStartedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms firstPanel=$((Get-Median ([double[]]$optimized.FirstPanelMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pendingDrained=$((Get-Median ([double[]]$optimized.PendingPanelsDrainedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms detailsReady=$((Get-Median ([double[]]$optimized.DetailsReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms visualReady=$((Get-Median ([double[]]$optimized.VisualReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized median inputAccepted=$((Get-Median ([double[]]$optimized.InputAcceptedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms responseAfterShell=$((Get-Median ([double[]]@($optimized | ForEach-Object { $_.InputAcceptedMs - $_.ShellReadyMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAfterKeyboardReady=$((Get-Median ([double[]]@($optimized | ForEach-Object { $_.InputAcceptedMs - $_.InteractiveMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized entry allocation checkpoint medians interactive=$((Get-Median ([double[]]$optimized.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B filterStart=$((Get-Median ([double[]]$optimized.FilterStartAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B listReady=$((Get-Median ([double[]]$optimized.ListReadyAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B firstPanel=$((Get-Median ([double[]]$optimized.FirstVisiblePanelAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B visualReady=$((Get-Median ([double[]]$optimized.VisualReadyAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("optimized median preloadReady=$((Get-Median ([double[]]$optimized.PreloadReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms preloadAllocated=$((Get-Median ([double[]]$optimized.PreloadAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B preloadGC=$((Get-Median ([double[]]$optimized.PreloadGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.PreloadGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.PreloadGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) preloadPause=$((Get-Median ([double[]]$optimized.PreloadGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized entry medianGC=$((Get-Median ([double[]]$optimized.EntryGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.EntryGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.EntryGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) pause=$((Get-Median ([double[]]$optimized.EntryGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms maxUpdateGap=$(([double[]]$optimized.EntryMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
}

if ($baseline.Count -eq $Pairs -and $optimized.Count -eq $Pairs)
{
    $pairedInteractiveDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).InteractiveMs - ($baseline | Where-Object Pair -eq $pair).InteractiveMs
    }
    $pairedListReadyDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).ListReadyMs - ($baseline | Where-Object Pair -eq $pair).ListReadyMs
    }
    $pairedInputAcceptedDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).InputAcceptedMs - ($baseline | Where-Object Pair -eq $pair).InputAcceptedMs
    }
    $pairedVisualReadyDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).VisualReadyMs - ($baseline | Where-Object Pair -eq $pair).VisualReadyMs
    }
    $pairedShellDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).ShellReadyMs - ($baseline | Where-Object Pair -eq $pair).ShellReadyMs
    }
    $summary.Add("paired median delta shell=$((Get-Median ([double[]]$pairedShellDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$pairedInteractiveDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$((Get-Median ([double[]]$pairedListReadyDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms fasterInteractivePairs=$( @($pairedInteractiveDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs fasterListPairs=$( @($pairedListReadyDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs")
    $summary.Add("paired median delta inputAccepted=$((Get-Median ([double[]]$pairedInputAcceptedDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms fasterInputAcceptedPairs=$( @($pairedInputAcceptedDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs")
    $summary.Add("paired median delta visualReady=$((Get-Median ([double[]]$pairedVisualReadyDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms fasterVisualReadyPairs=$( @($pairedVisualReadyDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs")
    $summary.Add("optimized preload maxima pauseInterval=$(([double[]]$optimized.PreloadMaxPauseIntervalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$(([double[]]$optimized.PreloadMaxGcEventMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$(([double[]]$optimized.PreloadMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized entry initial-state prePresented=$( @($optimized | Where-Object CarouselPresentedAtEntry).Count )/$Pairs preFiltering=$( @($optimized | Where-Object FilteringAtEntry).Count )/$Pairs medianFilterCountAtEntry=$((Get-Median ([double[]]$optimized.FilterCountAtEntry)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) medianFilterCountAtListReady=$((Get-Median ([double[]]$optimized.FilterCountAtListReady)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )")
    $summary.Add("optimized maxima interactive=$(([double[]]$optimized.InteractiveMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAccepted=$(([double[]]$optimized.InputAcceptedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$(([double[]]$optimized.ListReadyMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms firstPanel=$(([double[]]$optimized.FirstPanelMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pendingDrained=$(([double[]]$optimized.PendingPanelsDrainedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms visualReady=$(([double[]]$optimized.VisualReadyMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pauseInterval=$(([double[]]$optimized.EntryMaxPauseIntervalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$(([double[]]$optimized.EntryMaxGcEventMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$(([double[]]$optimized.EntryMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms entryGen2Samples=$( (@($optimized | Where-Object { $_.EntryGen2 -gt 0 }).Count) )/$Pairs preloadGen2Samples=$( (@($optimized | Where-Object { $_.PreloadGen2 -gt 0 }).Count) )/$Pairs panelBudget=$( @($optimized.PanelBudget | Select-Object -Unique) -join ',' )")
    $summary.Add("optimized carousel max workerLayout=$(([double[]]$optimized.CarouselWorkerLayoutMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms completion=$(([double[]]$optimized.CarouselFilterCompletionMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms handleCompleted=$(([double[]]$optimized.CarouselHandleFilterCompletedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms selectionRefresh=$(([double[]]$optimized.CarouselSelectionRefreshMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms refreshCount=$(([int[]]$optimized.CarouselSelectionRefreshCount | Measure-Object -Maximum).Maximum.ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) displayRange=$(([double[]]$optimized.CarouselDisplayRangeUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateBody=$(([double[]]$optimized.CarouselUpdateBodyMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized selection phase maxima presenceCheck=$(([double[]]$optimized.GlobalBeatmapPresenceCheckMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms commit=$(([double[]]$optimized.DebouncedSelectionCommitMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms workingBeatmapLookup=$(([double[]]$optimized.DebouncedWorkingBeatmapLookupMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms validation=$(([double[]]$optimized.DebouncedSelectionValidationMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms beatmapValueUpdate=$(([double[]]$optimized.BeatmapValueUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms ensureTotal=$(([double[]]$optimized.EnsureGlobalBeatmapValidMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms callback=$(([double[]]$optimized.NewItemsPresentedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized filter publish maxima selectionRefresh=$(([double[]]$optimized.CarouselFilterSelectionRefreshMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms scrollToSelection=$(([double[]]$optimized.CarouselFilterScrollToSelectionMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms newItemsCallback=$(([double[]]$optimized.CarouselNewItemsPresentedCallbackMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized display range subphases maxima collect=$(([double[]]$optimized.CarouselDisplayedRangeCollectionMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms reconcile=$(([double[]]$optimized.CarouselDisplayedRangeReconciliationMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms createPanels=$(([double[]]$optimized.CarouselPendingPanelCreationMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms orderPanels=$(([double[]]$optimized.CarouselPendingPanelOrderingMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized panel maxima loadComplete=$(([double[]]$optimized.PanelLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms prepareForUse=$(([double[]]$optimized.PanelPrepareForUseMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms update=$(([double[]]$optimized.PanelUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized set-panel maxima loadComplete=$(([double[]]$optimized.SetPanelLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms prepareForUse=$(([double[]]$optimized.SetPanelPrepareForUseMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms backgroundRetrieval=$(([double[]]$optimized.SetPanelBackgroundRetrievalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms update=$(([double[]]$optimized.SetPanelUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms songSelectUpdate=$(([double[]]$optimized.SongSelectUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized carousel load maxima dependency=$(([double[]]$optimized.CarouselDependencyLoaderMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms poolRegistration=$(([double[]]$optimized.CarouselPoolRegistrationMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms beatmapSnapshot=$(([double[]]$optimized.CarouselBeatmapSnapshotMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms sampleLoad=$(([double[]]$optimized.CarouselSampleLoadMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms configBinding=$(([double[]]$optimized.CarouselConfigurationBindingMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms loadComplete=$(([double[]]$optimized.CarouselLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $worstFilterStage = $optimized | Sort-Object CarouselFilterStageMs -Descending | Select-Object -First 1
    $summary.Add("optimized slowest filter stage=$( $worstFilterStage.CarouselFilterStageName ):$($worstFilterStage.CarouselFilterStageMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized filter-control maxima dependency=$(([double[]]$optimized.FilterControlDependencyLoaderMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms loadComplete=$(([double[]]$optimized.FilterControlLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms initialise=$(([double[]]$optimized.FilterControlsInitialisationMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized filter-control init phases bindings=$(([double[]]$optimized.FilterControlBindingsMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms eventBindings=$(([double[]]$optimized.FilterControlEventBindingsMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms refresh=$(([double[]]$optimized.FilterControlRefreshMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms initialCriteria=$(([double[]]$optimized.FilterControlInitialCriteriaMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized subtree maxima filterControl=$(([double[]]$optimized.FilterControlUpdateSubtreeMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms songSelect=$(([double[]]$optimized.SongSelectUpdateSubtreeMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms carousel=$(([double[]]$optimized.CarouselUpdateSubtreeMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $peakFilterTree = $optimized | Sort-Object FilterControlUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakSongSelectTree = $optimized | Sort-Object SongSelectUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakMainMenuTree = $optimized | Sort-Object MainMenuUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakOsuScreenStackTree = $optimized | Sort-Object OsuScreenStackUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakOsuGameTree = $optimized | Sort-Object OsuGameUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakScreenOffsetTree = $optimized | Sort-Object ScreenOffsetUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakOverlayOffsetTree = $optimized | Sort-Object OverlayOffsetUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakOverlayContentTree = $optimized | Sort-Object OverlayContentUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakLeftFloatingOverlayTree = $optimized | Sort-Object LeftFloatingOverlayUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakRightFloatingOverlayTree = $optimized | Sort-Object RightFloatingOverlayUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakVolumeOverlayTree = $optimized | Sort-Object VolumeOverlayUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakSettingsOverlayTree = $optimized | Sort-Object SettingsOverlayUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakTopMostOverlayTree = $optimized | Sort-Object TopMostOverlayUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakCarouselTree = $optimized | Sort-Object CarouselUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakPanelTree = $optimized | Sort-Object PanelUpdateSubtreeMs -Descending | Select-Object -First 1
    $peakSetPanelTree = $optimized | Sort-Object SetPanelUpdateSubtreeMs -Descending | Select-Object -First 1
    $summary.Add("optimized subtree peaks game=$($peakOsuGameTree.OsuGameUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakOsuGameTree.OsuGameUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms screenOffset=$($peakScreenOffsetTree.ScreenOffsetUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakScreenOffsetTree.ScreenOffsetUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms overlayOffset=$($peakOverlayOffsetTree.OverlayOffsetUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakOverlayOffsetTree.OverlayOffsetUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms topMostOverlay=$($peakTopMostOverlayTree.TopMostOverlayUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakTopMostOverlayTree.TopMostOverlayUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms screenStack=$($peakOsuScreenStackTree.OsuScreenStackUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakOsuScreenStackTree.OsuScreenStackUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms songSelect=$($peakSongSelectTree.SongSelectUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakSongSelectTree.SongSelectUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms filterControl=$($peakFilterTree.FilterControlUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakFilterTree.FilterControlUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms carousel=$($peakCarouselTree.CarouselUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakCarouselTree.CarouselUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms panel=$($peakPanelTree.PanelUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakPanelTree.PanelUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms setPanel=$($peakSetPanelTree.SetPanelUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakSetPanelTree.SetPanelUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized overlay descendant peaks content=$($peakOverlayContentTree.OverlayContentUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakOverlayContentTree.OverlayContentUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms leftFloating=$($peakLeftFloatingOverlayTree.LeftFloatingOverlayUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakLeftFloatingOverlayTree.LeftFloatingOverlayUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms rightFloating=$($peakRightFloatingOverlayTree.RightFloatingOverlayUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakRightFloatingOverlayTree.RightFloatingOverlayUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized left-floating descendants volume=$($peakVolumeOverlayTree.VolumeOverlayUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakVolumeOverlayTree.VolumeOverlayUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms settings=$($peakSettingsOverlayTree.SettingsOverlayUpdateSubtreeMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$($peakSettingsOverlayTree.SettingsOverlayUpdateSubtreeAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $worstPauseInterval = $optimized | Sort-Object EntryMaxPauseIntervalMs -Descending | Select-Object -First 1
    $worstGcEvent = $optimized | Sort-Object EntryMaxGcEventMs -Descending | Select-Object -First 1
    $worstUpdate = $optimized | Sort-Object EntryMaxUpdateGapMs -Descending | Select-Object -First 1
    $summary.Add("optimized worst pauseInterval=$($worstPauseInterval.EntryMaxPauseIntervalMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$( $worstPauseInterval.EntryMaxPausePhase ):$($worstPauseInterval.EntryMaxPauseAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$($worstGcEvent.EntryMaxGcEventMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$( $worstGcEvent.EntryMaxGcEventPhase ):$($worstGcEvent.EntryMaxGcEventAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$($worstUpdate.EntryMaxUpdateGapMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$( $worstUpdate.EntryMaxUpdatePhase ):$($worstUpdate.EntryMaxUpdateAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
}

$summary.AddRange($failures)
$summaryPath = Join-Path $runDirectory 'summary.txt'
Set-Content -LiteralPath $summaryPath -Value $summary
$summary | ForEach-Object { Write-Host $_ }

if ($failures.Count -gt 0 -or $baseline.Count -ne $Pairs -or $optimized.Count -ne $Pairs)
{
    throw "Benchmark did not produce all $Pairs independent $controlMode/$candidateMode pairs. See $summaryPath"
}

$distinctProcessCount = @($samples | ForEach-Object { "$( $_.ProcessId )-$( $_.ProcessStartTimeUtcTicks )" } | Select-Object -Unique).Count
if ($distinctProcessCount -ne $Pairs * 2)
{
    throw "Expected $( $Pairs * 2 ) independent test-host process instances, found $distinctProcessCount. See $summaryPath"
}

$pairedInteractiveMedian = Get-Median ([double[]]$pairedInteractiveDeltas)
$pairedListReadyMedian = Get-Median ([double[]]$pairedListReadyDeltas)
$pairedInputAcceptedMedian = Get-Median ([double[]]$pairedInputAcceptedDeltas)
$pairedVisualReadyMedian = Get-Median ([double[]]$pairedVisualReadyDeltas)
if ($CompareSpreadOnly)
{
    if (($pairedVisualReadyMedian -ge 0) -or ($pairedInteractiveMedian -gt 20) -or ($pairedInputAcceptedMedian -gt 20) -or ($pairedListReadyMedian -gt 20))
    {
        throw "Deferred spread did not improve full-content readiness without a material startup/list regression ($pairedVisualReadyMedian / $pairedInteractiveMedian / $pairedInputAcceptedMedian / $pairedListReadyMedian ms). See $summaryPath"
    }
}
elseif ($pairedInteractiveMedian -ge 0 -or $pairedInputAcceptedMedian -ge 0 -or $pairedListReadyMedian -ge 0 -or $pairedVisualReadyMedian -ge 0)
{
    throw "Optimized interactive/input/list-ready/visual-ready did not beat baseline by paired median ($pairedInteractiveMedian / $pairedInputAcceptedMedian / $pairedListReadyMedian / $pairedVisualReadyMedian ms). See $summaryPath"
}

$gates = @(
    @{ Name = 'UI-interactive-median'; Value = Get-Median ([double[]]$optimized.InteractiveMs); Limit = 200 },
    @{ Name = 'input-accepted-median'; Value = Get-Median ([double[]]$optimized.InputAcceptedMs); Limit = 200 },
    @{ Name = 'complete-list-median'; Value = Get-Median ([double[]]$optimized.ListReadyMs); Limit = 1000 },
    @{ Name = 'complete-visible-content-median'; Value = Get-Median ([double[]]$optimized.VisualReadyMs); Limit = 1000 },
    @{ Name = 'GC-pause-interval'; Value = ($optimized | Measure-Object EntryMaxPauseIntervalMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'GC-single-event'; Value = ($optimized | Measure-Object EntryMaxGcEventMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'Update-gap'; Value = ($optimized | Measure-Object EntryMaxUpdateGapMs -Maximum).Maximum; Limit = 50 },
    @{ Name = 'preload-GC-pause-interval'; Value = ($optimized | Measure-Object PreloadMaxPauseIntervalMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'preload-GC-single-event'; Value = ($optimized | Measure-Object PreloadMaxGcEventMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'preload-Update-gap'; Value = ($optimized | Measure-Object PreloadMaxUpdateGapMs -Maximum).Maximum; Limit = 50 }
)

$failedGates = @($gates | Where-Object { $_.Value -gt $_.Limit })
if (@($optimized | Where-Object { $_.EntryGen2 -gt 0 }).Count -gt 0)
{
    $failedGates += @{ Name = 'entry-Gen2'; Value = 1; Limit = 0 }
}
if ($EntryPath -eq 'preloaded' -and @($optimized | Where-Object { $_.PreloadGen2 -gt 0 }).Count -gt 0)
{
    $failedGates += @{ Name = 'preload-Gen2'; Value = 1; Limit = 0 }
}

if ($failedGates.Count -gt 0)
{
    throw "Performance gates failed: $( $failedGates.Name -join ', ' ). See $summaryPath"
}

Write-Host "All Song Select cold-entry performance gates passed. Reports: $runDirectory"
