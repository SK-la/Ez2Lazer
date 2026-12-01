param(
    [ValidateRange(5, 20)]
    [int]$Pairs = 5,
    [ValidateSet('direct-cold', 'preloaded')]
    [string]$EntryPath = 'preloaded',
    [ValidateSet(640, 14752)]
    [int]$Charts = 14752,
    [ValidateRange(1, 16)]
    [int]$OptimizedPanelBudget = 4,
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
$oldThreadCpuSampling = $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING
$oldPerformanceDiagnostics = $env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS
$oldVSTestConnectionTimeout = $env:VSTEST_CONNECTION_TIMEOUT
$oldMsBuildUseServer = $env:MSBUILDUSESERVER
$oldMsBuildDisableNodeReuse = $env:MSBUILDDISABLENODEREUSE
$env:MSBUILDUSESERVER = '0'
$env:MSBUILDDISABLENODEREUSE = '1'
$env:VSTEST_CONNECTION_TIMEOUT = '180'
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
            $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING = '1'
            Remove-Item Env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS -ErrorAction SilentlyContinue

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
                $failures.Add("pair $pair $mode failed (exit=$testExitCode, report=$( $sampleFile.FullName )); see $consoleLog")
                continue
            }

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

            if (($values['mode'] -ne $mode) -or
                    ([int]$values['pair'] -ne $pair) -or
                    ($values['path'] -ne $EntryPath) -or
                    ([int]$values['pid'] -ne [int]$workloadValues['processId']) -or
                    ([int]$values['filterItems'] -ne [int]$workloadValues['carouselItems']))
            {
                throw "Sample metadata does not match requested pair/mode/path or workload: $( $sampleFile.FullName )"
            }

            $expectedPoolInitialSize = if ($mode -eq 'optimized')
            {
                '16,16,16,16,11,9,8'
            }
            else
            {
                '32,32,32,32,11,9,8'
            }
            if ($values['poolInitialSizes'] -ne $expectedPoolInitialSize)
            {
                throw "Sample used pool initial sizes $( $values['poolInitialSizes'] ), expected $expectedPoolInitialSize for $mode`: $( $sampleFile.FullName )"
            }

            $samples.Add([pscustomobject]@{
                Pair = [int]$values['pair']
                Mode = $values['mode']
                Path = $values['path']
                ProcessId = [int]$values['pid']
                ProcessStartTimeUtcTicks = [long]$values['processStartTimeUtcTicks']
                Charts = [int]$workloadValues['expectedBeatmaps']
                Sets = [int]$workloadValues['sets']
                DifficultiesPerSet = [int]$workloadValues['difficultiesPerSet']
                PanelBudget = [int]$workloadValues['panelBudget']
                PoolInitialSizes = $values['poolInitialSizes']
                CarouselItems = [int]$workloadValues['carouselItems']
                SortCulture = $workloadValues['sortCulture']
                SetupAllocatedBytes = [long]$workloadValues['setupAllocatedBytes']
                SetupGen0 = [int]$workloadValues['setupGen0']
                SetupGen1 = [int]$workloadValues['setupGen1']
                SetupGen2 = [int]$workloadValues['setupGen2']
                SetupGcPauseMs = [double]::Parse($workloadValues['setupGcPauseMs'], [Globalization.CultureInfo]::InvariantCulture)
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
                CarouselFilterStageMs = [double]::Parse($values['carouselFilterStageMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselFilterStageName = $values['carouselFilterStage']
                NewItemsPresentedMs = [double]::Parse($values['newItemsPresentedMs'], [Globalization.CultureInfo]::InvariantCulture)
                EnsureGlobalBeatmapValidMs = [double]::Parse($values['ensureGlobalBeatmapValidMs'], [Globalization.CultureInfo]::InvariantCulture)
                GetWorkingBeatmapForSelectionMs = [double]::Parse($values['getWorkingBeatmapForSelectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                CheckBeatmapValidForSelectionMs = [double]::Parse($values['checkBeatmapValidForSelectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                NextRandomForSelectionMs = [double]::Parse($values['nextRandomForSelectionMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselWorkerLayoutMs = [double]::Parse($values['carouselWorkerLayoutMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselFilterCompletionMs = [double]::Parse($values['carouselFilterCompletionMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselHandleFilterCompletedMs = [double]::Parse($values['carouselHandleFilterCompletedMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselSelectionRefreshMs = [double]::Parse($values['carouselSelectionRefreshMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselSelectionRefreshCount = [int]$values['carouselSelectionRefreshCount']
                CarouselDisplayRangeUpdateMs = [double]::Parse($values['carouselDisplayRangeUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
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
                SongSelectUpdateMs = [double]::Parse($values['songSelectUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelLoadCompleteMs = [double]::Parse($values['setPanelLoadCompleteMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelPrepareForUseMs = [double]::Parse($values['setPanelPrepareForUseMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelBackgroundRetrievalMs = [double]::Parse($values['setPanelBackgroundRetrievalMs'], [Globalization.CultureInfo]::InvariantCulture)
                SetPanelUpdateMs = [double]::Parse($values['setPanelUpdateMs'], [Globalization.CultureInfo]::InvariantCulture)
                CarouselPresentedAtEntry = [bool]::Parse($values['presentedAtEntry'])
                FilteringAtEntry = [bool]::Parse($values['filteringAtEntry'])
                Report = $sampleFile.FullName
            })
            Write-Host "pair=$pair mode=$mode poolInitialSizes=$( $values['poolInitialSizes'] ) pid=$( $values['pid'] ) push=$( $values['playActionMs'] )ms shell=$( $values['shellReadyMs'] )ms interactive=$( $values['interactiveMs'] )ms listReady=$( $values['listReadyMs'] )ms visualReady=$( $values['visualReadyMs'] )ms filterControlLoad=$( $values['filterControlDependencyLoaderMs'] )ms filterControlsInit=$( $values['filterControlsInitialisationMs'] )ms filterStage=$( $values['carouselFilterStage'] ):$( $values['carouselFilterStageMs'] )ms carouselLoad=$( $values['carouselDependencyLoaderMs'] )ms snapshot=$( $values['carouselBeatmapSnapshotMs'] )ms loadComplete=$( $values['carouselLoadCompleteMs'] )ms displayRange=$( $values['carouselDisplayRangeUpdateMs'] )ms updateBody=$( $values['carouselUpdateBodyMs'] )ms"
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
    $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING = $oldThreadCpuSampling
    $env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS = $oldPerformanceDiagnostics
    $env:VSTEST_CONNECTION_TIMEOUT = $oldVSTestConnectionTimeout
    $env:MSBUILDUSESERVER = $oldMsBuildUseServer
    $env:MSBUILDDISABLENODEREUSE = $oldMsBuildDisableNodeReuse
}

$samples | Export-Csv -LiteralPath (Join-Path $runDirectory 'samples.csv') -NoTypeInformation
$baseline = @($samples | Where-Object Mode -eq 'baseline')
$optimized = @($samples | Where-Object Mode -eq 'optimized')
$summary = [System.Collections.Generic.List[string]]::new()
$independentProcessCount = @($samples | ForEach-Object { "$( $_.ProcessId )-$( $_.ProcessStartTimeUtcTicks )" } | Select-Object -Unique).Count
$summary.Add("runId=$runId path=$EntryPath charts=$Charts sets=$( $Charts / 8 ) difficultiesPerSet=8 optimizedPanelBudget=$OptimizedPanelBudget pairs=$Pairs successfulSamples=$( $samples.Count ) independentProcesses=$independentProcessCount")

if ($samples.Count -gt 0)
{
    $cultures = @($samples.SortCulture | Select-Object -Unique) -join ','
    $summary.Add("verifiedWorkload charts=$( @($samples.Charts | Select-Object -Unique) -join ',' ) sets=$( @($samples.Sets | Select-Object -Unique) -join ',' ) carouselItems=$( @($samples.CarouselItems | Select-Object -Unique) -join ',' ) panelBudgets=$( @($samples.PanelBudget | Select-Object -Unique) -join ',' ) poolInitialSizes=$( @($samples.PoolInitialSizes | Select-Object -Unique) -join ',' ) sortCultures=$cultures")
    $summary.Add("synthetic setup allocatedBytes=$( @($samples.SetupAllocatedBytes | Select-Object -Unique) -join ',' ) gc=$( @($samples.SetupGen0 | Select-Object -Unique) -join ',' )/$( @($samples.SetupGen1 | Select-Object -Unique) -join ',' )/$( @($samples.SetupGen2 | Select-Object -Unique) -join ',' ) pausesMs=$( @($samples.SetupGcPauseMs | Select-Object -Unique) -join ',' )")
}

if ($baseline.Count -gt 0)
{
    $summary.Add("baseline median push=$((Get-Median ([double[]]$baseline.PlayActionMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms shell=$((Get-Median ([double[]]$baseline.ShellReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$baseline.InteractiveMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$((Get-Median ([double[]]$baseline.ListReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms allocated=$((Get-Median ([double[]]$baseline.AllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B entryAllocated=$((Get-Median ([double[]]$baseline.EntryAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B interactiveAllocated=$((Get-Median ([double[]]$baseline.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("baseline medians carouselLoaded=$((Get-Median ([double[]]$baseline.CarouselLoadedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms filterStarted=$((Get-Median ([double[]]$baseline.FilterStartedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms firstPanel=$((Get-Median ([double[]]$baseline.FirstPanelMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pendingDrained=$((Get-Median ([double[]]$baseline.PendingPanelsDrainedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms detailsReady=$((Get-Median ([double[]]$baseline.DetailsReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms visualReady=$((Get-Median ([double[]]$baseline.VisualReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("baseline median inputAccepted=$((Get-Median ([double[]]$baseline.InputAcceptedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms responseAfterShell=$((Get-Median ([double[]]@($baseline | ForEach-Object { $_.InputAcceptedMs - $_.ShellReadyMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAfterKeyboardReady=$((Get-Median ([double[]]@($baseline | ForEach-Object { $_.InputAcceptedMs - $_.InteractiveMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("baseline median preloadReady=$((Get-Median ([double[]]$baseline.PreloadReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms preloadAllocated=$((Get-Median ([double[]]$baseline.PreloadAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B preloadGC=$((Get-Median ([double[]]$baseline.PreloadGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.PreloadGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.PreloadGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) preloadPause=$((Get-Median ([double[]]$baseline.PreloadGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
}

if ($optimized.Count -gt 0)
{
    $summary.Add("optimized median push=$((Get-Median ([double[]]$optimized.PlayActionMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms shell=$((Get-Median ([double[]]$optimized.ShellReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$optimized.InteractiveMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$((Get-Median ([double[]]$optimized.ListReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms allocated=$((Get-Median ([double[]]$optimized.AllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B entryAllocated=$((Get-Median ([double[]]$optimized.EntryAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B interactiveAllocated=$((Get-Median ([double[]]$optimized.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("optimized medians carouselLoaded=$((Get-Median ([double[]]$optimized.CarouselLoadedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms filterStarted=$((Get-Median ([double[]]$optimized.FilterStartedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms firstPanel=$((Get-Median ([double[]]$optimized.FirstPanelMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pendingDrained=$((Get-Median ([double[]]$optimized.PendingPanelsDrainedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms detailsReady=$((Get-Median ([double[]]$optimized.DetailsReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms visualReady=$((Get-Median ([double[]]$optimized.VisualReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized median inputAccepted=$((Get-Median ([double[]]$optimized.InputAcceptedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms responseAfterShell=$((Get-Median ([double[]]@($optimized | ForEach-Object { $_.InputAcceptedMs - $_.ShellReadyMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAfterKeyboardReady=$((Get-Median ([double[]]@($optimized | ForEach-Object { $_.InputAcceptedMs - $_.InteractiveMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized median preloadReady=$((Get-Median ([double[]]$optimized.PreloadReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms preloadAllocated=$((Get-Median ([double[]]$optimized.PreloadAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B preloadGC=$((Get-Median ([double[]]$optimized.PreloadGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.PreloadGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.PreloadGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) preloadPause=$((Get-Median ([double[]]$optimized.PreloadGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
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
    $pairedShellDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).ShellReadyMs - ($baseline | Where-Object Pair -eq $pair).ShellReadyMs
    }
    $summary.Add("paired median delta shell=$((Get-Median ([double[]]$pairedShellDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$pairedInteractiveDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$((Get-Median ([double[]]$pairedListReadyDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms fasterInteractivePairs=$( @($pairedInteractiveDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs fasterListPairs=$( @($pairedListReadyDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs")
    $summary.Add("paired median delta inputAccepted=$((Get-Median ([double[]]$pairedInputAcceptedDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms fasterInputAcceptedPairs=$( @($pairedInputAcceptedDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs")
    $summary.Add("optimized preload maxima pauseInterval=$(([double[]]$optimized.PreloadMaxPauseIntervalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$(([double[]]$optimized.PreloadMaxGcEventMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$(([double[]]$optimized.PreloadMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized entry initial-state prePresented=$( @($optimized | Where-Object CarouselPresentedAtEntry).Count )/$Pairs preFiltering=$( @($optimized | Where-Object FilteringAtEntry).Count )/$Pairs medianFilterCountAtEntry=$((Get-Median ([double[]]$optimized.FilterCountAtEntry)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) medianFilterCountAtListReady=$((Get-Median ([double[]]$optimized.FilterCountAtListReady)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )")
    $summary.Add("optimized maxima interactive=$(([double[]]$optimized.InteractiveMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAccepted=$(([double[]]$optimized.InputAcceptedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms listReady=$(([double[]]$optimized.ListReadyMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms firstPanel=$(([double[]]$optimized.FirstPanelMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pendingDrained=$(([double[]]$optimized.PendingPanelsDrainedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms visualReady=$(([double[]]$optimized.VisualReadyMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pauseInterval=$(([double[]]$optimized.EntryMaxPauseIntervalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$(([double[]]$optimized.EntryMaxGcEventMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$(([double[]]$optimized.EntryMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms entryGen2Samples=$( (@($optimized | Where-Object { $_.EntryGen2 -gt 0 }).Count) )/$Pairs preloadGen2Samples=$( (@($optimized | Where-Object { $_.PreloadGen2 -gt 0 }).Count) )/$Pairs panelBudget=$( @($optimized.PanelBudget | Select-Object -Unique) -join ',' )")
    $summary.Add("optimized carousel max workerLayout=$(([double[]]$optimized.CarouselWorkerLayoutMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms completion=$(([double[]]$optimized.CarouselFilterCompletionMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms handleCompleted=$(([double[]]$optimized.CarouselHandleFilterCompletedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms selectionRefresh=$(([double[]]$optimized.CarouselSelectionRefreshMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms refreshCount=$(([int[]]$optimized.CarouselSelectionRefreshCount | Measure-Object -Maximum).Maximum.ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) displayRange=$(([double[]]$optimized.CarouselDisplayRangeUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateBody=$(([double[]]$optimized.CarouselUpdateBodyMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized panel maxima loadComplete=$(([double[]]$optimized.PanelLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms prepareForUse=$(([double[]]$optimized.PanelPrepareForUseMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms update=$(([double[]]$optimized.PanelUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized set-panel maxima loadComplete=$(([double[]]$optimized.SetPanelLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms prepareForUse=$(([double[]]$optimized.SetPanelPrepareForUseMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms backgroundRetrieval=$(([double[]]$optimized.SetPanelBackgroundRetrievalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms update=$(([double[]]$optimized.SetPanelUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms songSelectUpdate=$(([double[]]$optimized.SongSelectUpdateMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized carousel load maxima dependency=$(([double[]]$optimized.CarouselDependencyLoaderMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms poolRegistration=$(([double[]]$optimized.CarouselPoolRegistrationMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms beatmapSnapshot=$(([double[]]$optimized.CarouselBeatmapSnapshotMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms sampleLoad=$(([double[]]$optimized.CarouselSampleLoadMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms configBinding=$(([double[]]$optimized.CarouselConfigurationBindingMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms loadComplete=$(([double[]]$optimized.CarouselLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $worstFilterStage = $optimized | Sort-Object CarouselFilterStageMs -Descending | Select-Object -First 1
    $summary.Add("optimized slowest filter stage=$( $worstFilterStage.CarouselFilterStageName ):$($worstFilterStage.CarouselFilterStageMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized filter-control maxima dependency=$(([double[]]$optimized.FilterControlDependencyLoaderMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms loadComplete=$(([double[]]$optimized.FilterControlLoadCompleteMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms initialise=$(([double[]]$optimized.FilterControlsInitialisationMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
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
    throw "Benchmark did not produce all $Pairs independent baseline/optimized pairs. See $summaryPath"
}

$distinctProcessCount = @($samples.ProcessId | Select-Object -Unique).Count
if ($distinctProcessCount -ne $Pairs * 2)
{
    throw "Expected $( $Pairs * 2 ) independent test-host processes, found $distinctProcessCount. See $summaryPath"
}

$pairedInteractiveMedian = Get-Median ([double[]]$pairedInteractiveDeltas)
$pairedListReadyMedian = Get-Median ([double[]]$pairedListReadyDeltas)
$pairedInputAcceptedMedian = Get-Median ([double[]]$pairedInputAcceptedDeltas)
if ($pairedInteractiveMedian -ge 0 -or $pairedInputAcceptedMedian -ge 0 -or $pairedListReadyMedian -ge 0)
{
    throw "Optimized interactive/input/list-ready did not beat baseline by paired median ($pairedInteractiveMedian / $pairedInputAcceptedMedian / $pairedListReadyMedian ms). See $summaryPath"
}

$gates = @(
    @{ Name = 'UI-interactive-median'; Value = Get-Median ([double[]]$optimized.InteractiveMs); Limit = 200 },
    @{ Name = 'input-accepted-median'; Value = Get-Median ([double[]]$optimized.InputAcceptedMs); Limit = 200 },
    @{ Name = 'complete-list-median'; Value = Get-Median ([double[]]$optimized.ListReadyMs); Limit = 1000 },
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
