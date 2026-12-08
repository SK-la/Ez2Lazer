param(
    [ValidateRange(5, 20)]
    [int]$Pairs = 5,
    [ValidateSet(640, 14752)]
    [int[]]$Charts = @(640, 14752),
    [ValidateRange(1, 60)]
    [int]$TimeoutMinutes = 20,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repoRoot 'osu.Game.Tests\osu.Game.Tests.csproj'
$runId = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff', [Globalization.CultureInfo]::InvariantCulture)
$runDirectory = Join-Path $repoRoot "TestResults\SongSelectColdEntryCurrent-$runId"
$null = New-Item -ItemType Directory -Path $runDirectory -Force
$activeProcess = $null
$environmentNames = @(
    'EZ_SONG_SELECT_COLD_REPORT',
    'EZ_SONG_SELECT_COLD_PAIR',
    'EZ_SONG_SELECT_COLD_REPEAT'
)
$savedEnvironment = @{ }
$samples = [System.Collections.Generic.List[object]]::new()

foreach ($name in $environmentNames)
{
    $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}

function Get-Median([double[]]$Values)
{
    $ordered = @($Values | Sort-Object)

    if ($ordered.Count -eq 0)
    {
        return [double]::NaN
    }

    if ($ordered.Count % 2 -eq 1)
    {
        return [double]$ordered[[int]($ordered.Count / 2)]
    }

    return ([double]$ordered[$ordered.Count / 2 - 1] + [double]$ordered[$ordered.Count / 2]) / 2
}

function Get-DoubleValue([hashtable]$Values, [string]$Name)
{
    if ($Values[$Name] -eq '-')
    {
        return [double]::NaN
    }

    return [double]::Parse($Values[$Name], [Globalization.CultureInfo]::InvariantCulture)
}

function Convert-ReportLine([string]$Line)
{
    $values = @{ }

    foreach ($match in [regex]::Matches($Line, '(?<key>[A-Za-z][A-Za-z0-9_]*)=(?<value>[^ ]+)'))
    {
        $values[$match.Groups['key'].Value] = $match.Groups['value'].Value
    }

    return $values
}

function Stop-ActiveTestProcess
{
    if ($null -eq $script:activeProcess)
    {
        return
    }

    try
    {
        if (-not $script:activeProcess.HasExited)
        {
            & taskkill.exe /PID $script:activeProcess.Id /T /F *> $null
            $script:activeProcess.WaitForExit()
        }
    }
    finally
    {
        $script:activeProcess.Dispose()
        $script:activeProcess = $null
    }
}

try
{
    if (-not $SkipBuild)
    {
        & dotnet restore $project -p:UseEz2LazerLocalFrameworkProject=false --disable-parallel --verbosity minimal

        if ($LASTEXITCODE -ne 0)
        {
            throw "NuGet restore failed with exit code $LASTEXITCODE."
        }

        & dotnet build $project -c Release -m:1 -p:UseEz2LazerLocalFrameworkProject=false --no-restore --verbosity minimal

        if ($LASTEXITCODE -ne 0)
        {
            throw "Release build failed with exit code $LASTEXITCODE."
        }
    }

    $assetsPath = Join-Path $repoRoot 'osu.Game.Tests\obj\project.assets.json'
    $assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json
    $frameworkLibrary = $assets.libraries.PSObject.Properties |
            Where-Object { $_.Name -match '^ez2lazer\.Framework/' } |
            Select-Object -First 1

    if ($null -eq $frameworkLibrary -or $frameworkLibrary.Value.type -ne 'package')
    {
        throw "Test assets do not resolve ez2lazer.Framework from NuGet: $assetsPath"
    }

    $sourceFiles = @(
        'osu.Game.Tests\Visual\SongSelect\TestSceneSongSelectEnterSettle.cs',
        'osu.Game.Tests\Visual\SongSelect\TestSceneSongSelectColdEntryBenchmark.cs',
        'osu.Game.Tests\Testing\RunSongSelectColdEntryBenchmark.ps1'
    )
    $sourceFingerprintInput = foreach ($relativePath in $sourceFiles)
    {
        $path = Join-Path $repoRoot $relativePath
        "$relativePath=$( (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash )"
    }

    $sha256 = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($sourceFingerprintInput -join "`n")))
    $sourceFingerprint = [Convert]::ToHexString($sha256)
    $sourceRevision = (& git -C $repoRoot rev-parse HEAD).Trim()
    $manifest = [pscustomobject]@{
        RunId = $runId
        SourceRevision = $sourceRevision
        SourceFingerprint = $sourceFingerprint
        FrameworkPackage = $frameworkLibrary.Name
        FrameworkType = $frameworkLibrary.Value.type
        Pairs = $Pairs
        Charts = $Charts
        Comparison = 'same-build repeat control; A/B order alternates and does not represent an optimization'
    }
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $runDirectory 'manifest.json')

    foreach ($chartCount in $Charts)
    {
        $methodFilter = if ($chartCount -eq 640)
        {
            'FullyQualifiedName~TestColdEntry640'
        }
        else
        {
            'FullyQualifiedName~TestColdEntry14752'
        }

        for ($pair = 1; $pair -le $Pairs; $pair++)
        {
            $repeatOrder = if ($pair % 2 -eq 1)
            {
                @('A', 'B')
            }
            else
            {
                @('B', 'A')
            }

            foreach ($repeat in $repeatOrder)
            {
                $sampleName = "charts$chartCount-pair$pair-$repeat"
                $reportPath = Join-Path $runDirectory "$sampleName.txt"
                $stdoutPath = Join-Path $runDirectory "$sampleName.stdout.log"
                $stderrPath = Join-Path $runDirectory "$sampleName.stderr.log"
                [Environment]::SetEnvironmentVariable('EZ_SONG_SELECT_COLD_REPORT', $reportPath, 'Process')
                [Environment]::SetEnvironmentVariable('EZ_SONG_SELECT_COLD_PAIR', [string]$pair, 'Process')
                [Environment]::SetEnvironmentVariable('EZ_SONG_SELECT_COLD_REPEAT', $repeat, 'Process')

                $quotedProject = '"' + $project + '"'
                $arguments = "test $quotedProject -c Release --no-build --no-restore -p:UseEz2LazerLocalFrameworkProject=false --filter $methodFilter --logger console;verbosity=minimal -- NUnit.ExplicitMode=Relaxed"
                Write-Host "Starting $sampleName ($methodFilter)"

                $activeProcess = Start-Process -FilePath 'dotnet.exe' `
                    -ArgumentList $arguments `
                    -WorkingDirectory $repoRoot `
                    -RedirectStandardOutput $stdoutPath `
                    -RedirectStandardError $stderrPath `
                    -PassThru `
                    -NoNewWindow

                $timeoutMilliseconds = $TimeoutMinutes * 60 * 1000

                if (-not $activeProcess.WaitForExit($timeoutMilliseconds))
                {
                    Stop-ActiveTestProcess
                    throw "$sampleName exceeded the $TimeoutMinutes minute limit. Its test process tree was stopped."
                }

                $exitCode = $activeProcess.ExitCode
                $activeProcess.Dispose()
                $activeProcess = $null

                if ($exitCode -ne 0)
                {
                    throw "$sampleName failed with exit code $exitCode. See $stdoutPath and $stderrPath."
                }

                if (-not (Test-Path -LiteralPath $reportPath))
                {
                    throw "$sampleName finished without a report. See $stdoutPath and $stderrPath."
                }

                $reportLine = (Get-Content -LiteralPath $reportPath -Raw).Trim()
                $values = Convert-ReportLine $reportLine

                if ($values['charts'] -ne [string]$chartCount -or
                        $values['pair'] -ne [string]$pair -or
                        $values['repeat'] -ne $repeat -or
                        $values['contentIntegrity'] -ne 'True' -or
                        $values['visiblePanelsReady'] -ne 'True' -or
                        [int]$values['filteredIds'] -ne $chartCount -or
                        [int]$values['matched'] -ne $chartCount)
                {
                    throw "$sampleName report failed workload/content validation: $reportPath"
                }

                $samples.Add([pscustomobject]@{
                    Charts = $chartCount
                    Pair = $pair
                    Repeat = $repeat
                    TestHostPid = [int]$values['pid']
                    ProcessStartUtcTicks = [long]$values['processStartUtcTicks']
                    ScreenLoadedMs = Get-DoubleValue $values 'screenLoadedMs'
                    FirstPanelMs = Get-DoubleValue $values 'firstPanelMs'
                    ListReadyMs = Get-DoubleValue $values 'listReadyMs'
                    VisiblePanelsReadyMs = Get-DoubleValue $values 'visiblePanelsReadyMs'
                    LaidOutTextMs = Get-DoubleValue $values 'laidOutTextMs'
                    GlyphContentReadyMs = Get-DoubleValue $values 'glyphContentReadyMs'
                    SampleDurationMs = Get-DoubleValue $values 'sampleDurationMs'
                    AllocatedBytes = [long]$values['allocatedBytes']
                    Gen0 = [int]$values['gen0']
                    Gen1 = [int]$values['gen1']
                    Gen2 = [int]$values['gen2']
                    GcPauseMs = Get-DoubleValue $values 'gcPauseMs'
                    MaxGcPauseBetweenUpdatesMs = Get-DoubleValue $values 'maxGcPauseBetweenUpdatesMs'
                    UpdateP95Ms = Get-DoubleValue $values 'updP95'
                    UpdateMaxMs = Get-DoubleValue $values 'updMax'
                    DrawProbe = $values['drawProbe']
                    GpuPresentationProbe = $values['gpuPresentationProbe']
                    FramesOver32 = [int]$values['framesOver32']
                    FramesOver50 = [int]$values['framesOver50']
                    VisiblePanels = [int]$values['visiblePanels']
                    VisibleSetPanels = [int]$values['visibleSetPanels']
                    VisibleSpreadDots = [int]$values['visibleSpreadDots']
                    SourceRevision = $sourceRevision
                    SourceFingerprint = $sourceFingerprint
                    FrameworkPackage = $frameworkLibrary.Name
                    ReportPath = $reportPath
                })

                Write-Host ('Finished {0}: listReady={1}ms, gen0/1/2={2}/{3}/{4}, updateMax={5}ms' -f `
                        $sampleName, $values['listReadyMs'], $values['gen0'], $values['gen1'], $values['gen2'], $values['updMax'])
            }
        }
    }

    $samples | Export-Csv -LiteralPath (Join-Path $runDirectory 'samples.csv') -Encoding utf8
    $samples | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $runDirectory 'samples.json')

    $summary = [System.Collections.Generic.List[object]]::new()

    foreach ($chartCount in $Charts)
    {
        $workloadSamples = @($samples | Where-Object Charts -eq $chartCount)
        $repeatA = @($workloadSamples | Where-Object Repeat -eq 'A')
        $repeatB = @($workloadSamples | Where-Object Repeat -eq 'B')
        $pairDeltas = foreach ($pairGroup in ($workloadSamples | Group-Object Pair))
        {
            $a = $pairGroup.Group | Where-Object Repeat -eq 'A' | Select-Object -First 1
            $b = $pairGroup.Group | Where-Object Repeat -eq 'B' | Select-Object -First 1

            if ($null -ne $a -and $null -ne $b)
            {
                [pscustomobject]@{
                    Pair = [int]$pairGroup.Name
                    ListReadyMsDeltaBMinusA = $b.ListReadyMs - $a.ListReadyMs
                    SampleDurationMsDeltaBMinusA = $b.SampleDurationMs - $a.SampleDurationMs
                }
            }
        }

        $row = [pscustomobject]@{
            Charts = $chartCount
            IndependentHosts = $workloadSamples.Count
            PairCount = ($pairDeltas | Measure-Object).Count
            RepeatAMedianListReadyMs = Get-Median ([double[]]$repeatA.ListReadyMs)
            RepeatBMedianListReadyMs = Get-Median ([double[]]$repeatB.ListReadyMs)
            MedianPairedListReadyDeltaBMinusAMs = Get-Median ([double[]]$pairDeltas.ListReadyMsDeltaBMinusA)
            MedianSampleDurationMs = Get-Median ([double[]]$workloadSamples.SampleDurationMs)
            MaximumGen0 = ($workloadSamples | Measure-Object Gen0 -Maximum).Maximum
            MaximumGen1 = ($workloadSamples | Measure-Object Gen1 -Maximum).Maximum
            MaximumGen2 = ($workloadSamples | Measure-Object Gen2 -Maximum).Maximum
            MaximumGcPauseMs = ($workloadSamples | Measure-Object GcPauseMs -Maximum).Maximum
            MaximumGcPauseBetweenUpdatesMs = ($workloadSamples | Measure-Object MaxGcPauseBetweenUpdatesMs -Maximum).Maximum
            MaximumUpdateMs = ($workloadSamples | Measure-Object UpdateMaxMs -Maximum).Maximum
            MaximumFramesOver32 = ($workloadSamples | Measure-Object FramesOver32 -Maximum).Maximum
            MaximumFramesOver50 = ($workloadSamples | Measure-Object FramesOver50 -Maximum).Maximum
            DrawProbeAvailableCount = @($workloadSamples | Where-Object DrawProbe -eq 'available').Count
            GpuPresentationProbeAvailableCount = @($workloadSamples | Where-Object GpuPresentationProbe -ne 'unavailable').Count
            PairDeltas = @($pairDeltas)
        }

        $summary.Add($row)
        Write-Host ("{0} charts: A/B same-build repeat control; list-ready median A/B={1:F1}/{2:F1}ms; paired B-A median={3:F1}ms; max Gen2/pause/update={4}/{5:F1}/{6:F1}" -f `
                $chartCount, $row.RepeatAMedianListReadyMs, $row.RepeatBMedianListReadyMs, $row.MedianPairedListReadyDeltaBMinusAMs,     `
                    $row.MaximumGen2, $row.MaximumGcPauseMs, $row.MaximumUpdateMs)
    }

    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $runDirectory 'summary.json')
    Write-Host "Completed same-build paired repeat-control benchmark: $runDirectory"
}
finally
{
    Stop-ActiveTestProcess

    foreach ($name in $environmentNames)
    {
        [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name], 'Process')
    }
}
