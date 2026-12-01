param(
    [ValidateRange(5, 20)]
    [int]$Pairs = 5,
    [ValidateSet('direct-cold', 'preloaded')]
    [string]$EntryPath = 'preloaded',
    [ValidateSet(640, 14752)]
    [int]$Charts = 14752,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repoRoot 'osu.Game.Tests\osu.Game.Tests.csproj'
$testResults = Join-Path $repoRoot 'TestResults'
$runId = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff', [Globalization.CultureInfo]::InvariantCulture)
$runDirectory = Join-Path $testResults "SongSelectColdEntry-$runId"
New-Item -ItemType Directory -Path $runDirectory -Force | Out-Null

if (-not $SkipBuild)
{
    & dotnet build $project -c Release -p:UseEz2LazerLocalFrameworkProject=true --no-restore --verbosity minimal
    if ($LASTEXITCODE -ne 0)
    {
        throw "Release build failed with exit code $LASTEXITCODE."
    }
}

$oldMode = $env:EZ2OSU_SONG_SELECT_BENCHMARK_MODE
$oldPair = $env:EZ2OSU_SONG_SELECT_BENCHMARK_PAIR
$oldRunId = $env:EZ2OSU_SONG_SELECT_BENCHMARK_RUN_ID
$oldPath = $env:EZ2OSU_SONG_SELECT_BENCHMARK_PATH
$oldChartCount = $env:EZ2OSU_SONG_SELECT_BENCHMARK_CHART_COUNT
$oldThreadCpuSampling = $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING
$oldPerformanceDiagnostics = $env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS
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
            $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING = '1'
            Remove-Item Env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS -ErrorAction SilentlyContinue

            $sampleReport = Join-Path $testResults "SongSelectColdEntrySample-$runId-pair$pair-$mode-*.txt"
            $consoleLog = Join-Path $runDirectory "pair$pair-$mode.log"
            $testArguments = @(
                'test', $project, '-c', 'Release',
                '-p:UseEz2LazerLocalFrameworkProject=true',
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

            $samples.Add([pscustomobject]@{
                Pair = [int]$values['pair']
                Mode = $values['mode']
                Path = $values['path']
                ProcessId = [int]$values['pid']
                Charts = [int]$workloadValues['expectedBeatmaps']
                Sets = [int]$workloadValues['sets']
                DifficultiesPerSet = [int]$workloadValues['difficultiesPerSet']
                CarouselItems = [int]$workloadValues['carouselItems']
                SortCulture = $workloadValues['sortCulture']
                PreloadReadyMs = [double]::Parse($values['preloadReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                PlayActionMs = [double]::Parse($values['playActionMs'], [Globalization.CultureInfo]::InvariantCulture)
                ShellReadyMs = [double]::Parse($values['shellReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                InteractiveMs = [double]::Parse($values['interactiveMs'], [Globalization.CultureInfo]::InvariantCulture)
                InputAcceptedMs = [double]::Parse($values['inputAcceptedMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterStartedMs = [double]::Parse($values['filterStartedMs'], [Globalization.CultureInfo]::InvariantCulture)
                ContentReadyMs = [double]::Parse($values['contentReadyMs'], [Globalization.CultureInfo]::InvariantCulture)
                FirstPanelMs = [double]::Parse($values['firstPanelMs'], [Globalization.CultureInfo]::InvariantCulture)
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
                PreloadMaxHostFrameMs = [double]::Parse($values['preloadMaxHostFrameMs'], [Globalization.CultureInfo]::InvariantCulture)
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
                EntryMaxHostFrameMs = [double]::Parse($values['entryMaxHostFrameMs'], [Globalization.CultureInfo]::InvariantCulture)
                EntryMaxHostFramePhase = $values['entryMaxHostFramePhase']
                EntryMaxHostFrameAtMs = [double]::Parse($values['entryMaxHostFrameAtMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterMs = [double]::Parse($values['filterMs'], [Globalization.CultureInfo]::InvariantCulture)
                FilterCountAtEntry = [int]$values['filterCountAtEntry']
                FilterCountAtContentReady = [int]$values['filterCountAtContentReady']
                FilterItems = [int]$values['filterItems']
                VisiblePanels = [int]$values['visiblePanels']
                CarouselPresentedAtEntry = [bool]::Parse($values['presentedAtEntry'])
                FilteringAtEntry = [bool]::Parse($values['filteringAtEntry'])
                Report = $sampleFile.FullName
            })
            Write-Host "pair=$pair mode=$mode pid=$( $values['pid'] ) push=$( $values['playActionMs'] )ms shell=$( $values['shellReadyMs'] )ms keyboardReady=$( $values['interactiveMs'] )ms inputAccepted=$( $values['inputAcceptedMs'] )ms filter=$( $values['filterStartedMs'] )ms content=$( $values['contentReadyMs'] )ms"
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
    $env:EZ2OSU_SONG_SELECT_THREAD_CPU_SAMPLING = $oldThreadCpuSampling
    $env:EZ2OSU_SONG_SELECT_PERF_DIAGNOSTICS = $oldPerformanceDiagnostics
}

$samples | Export-Csv -LiteralPath (Join-Path $runDirectory 'samples.csv') -NoTypeInformation
$baseline = @($samples | Where-Object Mode -eq 'baseline')
$optimized = @($samples | Where-Object Mode -eq 'optimized')
$summary = [System.Collections.Generic.List[string]]::new()
$independentProcessCount = @($samples.ProcessId | Select-Object -Unique).Count
$summary.Add("runId=$runId path=$EntryPath charts=$Charts sets=$( $Charts / 8 ) difficultiesPerSet=8 pairs=$Pairs successfulSamples=$( $samples.Count ) independentProcesses=$independentProcessCount")

if ($samples.Count -gt 0)
{
    $cultures = @($samples.SortCulture | Select-Object -Unique) -join ','
    $summary.Add("verifiedWorkload charts=$( @($samples.Charts | Select-Object -Unique) -join ',' ) sets=$( @($samples.Sets | Select-Object -Unique) -join ',' ) carouselItems=$( @($samples.CarouselItems | Select-Object -Unique) -join ',' ) sortCultures=$cultures")
}

if ($baseline.Count -gt 0)
{
    $summary.Add("baseline median push=$((Get-Median ([double[]]$baseline.PlayActionMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms shell=$((Get-Median ([double[]]$baseline.ShellReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$baseline.InteractiveMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms content=$((Get-Median ([double[]]$baseline.ContentReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms allocated=$((Get-Median ([double[]]$baseline.AllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B entryAllocated=$((Get-Median ([double[]]$baseline.EntryAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B interactiveAllocated=$((Get-Median ([double[]]$baseline.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("baseline median inputAccepted=$((Get-Median ([double[]]$baseline.InputAcceptedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms responseAfterShell=$((Get-Median ([double[]]@($baseline | ForEach-Object { $_.InputAcceptedMs - $_.ShellReadyMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAfterKeyboardReady=$((Get-Median ([double[]]@($baseline | ForEach-Object { $_.InputAcceptedMs - $_.InteractiveMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("baseline median preloadReady=$((Get-Median ([double[]]$baseline.PreloadReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms preloadAllocated=$((Get-Median ([double[]]$baseline.PreloadAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B preloadGC=$((Get-Median ([double[]]$baseline.PreloadGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.PreloadGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$baseline.PreloadGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) preloadPause=$((Get-Median ([double[]]$baseline.PreloadGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
}

if ($optimized.Count -gt 0)
{
    $summary.Add("optimized median push=$((Get-Median ([double[]]$optimized.PlayActionMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms shell=$((Get-Median ([double[]]$optimized.ShellReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$optimized.InteractiveMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms content=$((Get-Median ([double[]]$optimized.ContentReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms allocated=$((Get-Median ([double[]]$optimized.AllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B entryAllocated=$((Get-Median ([double[]]$optimized.EntryAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B interactiveAllocated=$((Get-Median ([double[]]$optimized.InteractiveAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B")
    $summary.Add("optimized median inputAccepted=$((Get-Median ([double[]]$optimized.InputAcceptedMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms responseAfterShell=$((Get-Median ([double[]]@($optimized | ForEach-Object { $_.InputAcceptedMs - $_.ShellReadyMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAfterKeyboardReady=$((Get-Median ([double[]]@($optimized | ForEach-Object { $_.InputAcceptedMs - $_.InteractiveMs }))).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized median preloadReady=$((Get-Median ([double[]]$optimized.PreloadReadyMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms preloadAllocated=$((Get-Median ([double[]]$optimized.PreloadAllocatedBytes)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )B preloadGC=$((Get-Median ([double[]]$optimized.PreloadGen0)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.PreloadGen1)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )/$((Get-Median ([double[]]$optimized.PreloadGen2)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) preloadPause=$((Get-Median ([double[]]$optimized.PreloadGcPauseMs)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
}

if ($baseline.Count -eq $Pairs -and $optimized.Count -eq $Pairs)
{
    $pairedInteractiveDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).InteractiveMs - ($baseline | Where-Object Pair -eq $pair).InteractiveMs
    }
    $pairedContentDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).ContentReadyMs - ($baseline | Where-Object Pair -eq $pair).ContentReadyMs
    }
    $pairedInputAcceptedDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).InputAcceptedMs - ($baseline | Where-Object Pair -eq $pair).InputAcceptedMs
    }
    $pairedShellDeltas = for ($pair = 1; $pair -le $Pairs; $pair++) {
        ($optimized | Where-Object Pair -eq $pair).ShellReadyMs - ($baseline | Where-Object Pair -eq $pair).ShellReadyMs
    }
    $summary.Add("paired median delta shell=$((Get-Median ([double[]]$pairedShellDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms interactive=$((Get-Median ([double[]]$pairedInteractiveDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms content=$((Get-Median ([double[]]$pairedContentDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms fasterInteractivePairs=$( @($pairedInteractiveDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs fasterContentPairs=$( @($pairedContentDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs")
    $summary.Add("paired median delta inputAccepted=$((Get-Median ([double[]]$pairedInputAcceptedDeltas)).ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms fasterInputAcceptedPairs=$( @($pairedInputAcceptedDeltas | Where-Object { $_ -lt 0 }).Count )/$Pairs")
    $summary.Add("optimized preload maxima pauseInterval=$(([double[]]$optimized.PreloadMaxPauseIntervalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$(([double[]]$optimized.PreloadMaxGcEventMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$(([double[]]$optimized.PreloadMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms hostFrame=$(([double[]]$optimized.PreloadMaxHostFrameMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
    $summary.Add("optimized entry initial-state prePresented=$( @($optimized | Where-Object CarouselPresentedAtEntry).Count )/$Pairs preFiltering=$( @($optimized | Where-Object FilteringAtEntry).Count )/$Pairs medianFilterCountAtEntry=$((Get-Median ([double[]]$optimized.FilterCountAtEntry)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) ) medianFilterCountAtContentReady=$((Get-Median ([double[]]$optimized.FilterCountAtContentReady)).ToString('F0', [Globalization.CultureInfo]::InvariantCulture) )")
    $summary.Add("optimized maxima interactive=$(([double[]]$optimized.InteractiveMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms inputAccepted=$(([double[]]$optimized.InputAcceptedMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms content=$(([double[]]$optimized.ContentReadyMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms firstPanel=$(([double[]]$optimized.FirstPanelMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms pauseInterval=$(([double[]]$optimized.EntryMaxPauseIntervalMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$(([double[]]$optimized.EntryMaxGcEventMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$(([double[]]$optimized.EntryMaxUpdateGapMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms hostFrame=$(([double[]]$optimized.EntryMaxHostFrameMs | Measure-Object -Maximum).Maximum.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gen2=$( (@($optimized | Where-Object { $_.TotalGen2 -gt 0 -or $_.EntryGen2 -gt 0 }).Count) )")
    $worstPauseInterval = $optimized | Sort-Object EntryMaxPauseIntervalMs -Descending | Select-Object -First 1
    $worstGcEvent = $optimized | Sort-Object EntryMaxGcEventMs -Descending | Select-Object -First 1
    $worstUpdate = $optimized | Sort-Object EntryMaxUpdateGapMs -Descending | Select-Object -First 1
    $worstHostFrame = $optimized | Sort-Object EntryMaxHostFrameMs -Descending | Select-Object -First 1
    $summary.Add("optimized worst pauseInterval=$($worstPauseInterval.EntryMaxPauseIntervalMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$( $worstPauseInterval.EntryMaxPausePhase ):$($worstPauseInterval.EntryMaxPauseAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms gcEvent=$($worstGcEvent.EntryMaxGcEventMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$( $worstGcEvent.EntryMaxGcEventPhase ):$($worstGcEvent.EntryMaxGcEventAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms updateGap=$($worstUpdate.EntryMaxUpdateGapMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$( $worstUpdate.EntryMaxUpdatePhase ):$($worstUpdate.EntryMaxUpdateAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms hostFrame=$($worstHostFrame.EntryMaxHostFrameMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms@$( $worstHostFrame.EntryMaxHostFramePhase ):$($worstHostFrame.EntryMaxHostFrameAtMs.ToString('F1', [Globalization.CultureInfo]::InvariantCulture) )ms")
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
$pairedContentMedian = Get-Median ([double[]]$pairedContentDeltas)
$pairedInputAcceptedMedian = Get-Median ([double[]]$pairedInputAcceptedDeltas)
if ($pairedInteractiveMedian -ge 0 -or $pairedInputAcceptedMedian -ge 0 -or $pairedContentMedian -ge 0)
{
    throw "Optimized interactive/input/content did not beat baseline by paired median ($pairedInteractiveMedian / $pairedInputAcceptedMedian / $pairedContentMedian ms). See $summaryPath"
}

$gates = @(
    @{ Name = 'UI-interactive-median'; Value = Get-Median ([double[]]$optimized.InteractiveMs); Limit = 200 },
    @{ Name = 'input-accepted-median'; Value = Get-Median ([double[]]$optimized.InputAcceptedMs); Limit = 200 },
    @{ Name = 'input-accepted-maximum'; Value = ($optimized | Measure-Object InputAcceptedMs -Maximum).Maximum; Limit = 200 },
    @{ Name = 'complete-content-median'; Value = Get-Median ([double[]]$optimized.ContentReadyMs); Limit = 1000 },
    @{ Name = 'first-visible-panel-median'; Value = Get-Median ([double[]]$optimized.FirstPanelMs); Limit = 1000 },
    @{ Name = 'GC-pause-interval'; Value = ($optimized | Measure-Object EntryMaxPauseIntervalMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'GC-single-event'; Value = ($optimized | Measure-Object EntryMaxGcEventMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'Update-gap'; Value = ($optimized | Measure-Object EntryMaxUpdateGapMs -Maximum).Maximum; Limit = 50 },
    @{ Name = 'host-frame'; Value = ($optimized | Measure-Object EntryMaxHostFrameMs -Maximum).Maximum; Limit = 50 },
    @{ Name = 'preload-GC-pause-interval'; Value = ($optimized | Measure-Object PreloadMaxPauseIntervalMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'preload-GC-single-event'; Value = ($optimized | Measure-Object PreloadMaxGcEventMs -Maximum).Maximum; Limit = 20 },
    @{ Name = 'preload-Update-gap'; Value = ($optimized | Measure-Object PreloadMaxUpdateGapMs -Maximum).Maximum; Limit = 50 },
    @{ Name = 'preload-host-frame'; Value = ($optimized | Measure-Object PreloadMaxHostFrameMs -Maximum).Maximum; Limit = 50 }
)

$failedGates = @($gates | Where-Object { $_.Value -gt $_.Limit })
if (@($optimized | Where-Object { $_.TotalGen2 -gt 0 -or $_.EntryGen2 -gt 0 }).Count -gt 0)
{
    $failedGates += @{ Name = 'Gen2'; Value = 1; Limit = 0 }
}

if ($failedGates.Count -gt 0)
{
    throw "Performance gates failed: $( $failedGates.Name -join ', ' ). See $summaryPath"
}

Write-Host "All Song Select cold-entry performance gates passed. Reports: $runDirectory"
