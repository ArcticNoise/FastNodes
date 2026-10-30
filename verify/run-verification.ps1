<#
.SYNOPSIS
  Builds FastNodes, runs the tests, drives the demo through a scripted scenario with real mouse input,
  saves PNG screenshots, records an MP4 with ffmpeg gdigrab, and writes a perf log.

.DESCRIPTION
  Pass 1 (measure): runs the scenario without the recorder so ffmpeg does not steal CPU from the numbers.
  Pass 2 (video):   runs the same scenario again while ffmpeg records the desktop.
  Do not touch the mouse or keyboard while it runs. Takes a few minutes.
  A failing test project does not stop the run. Every stage runs, the summary at the end lists what failed,
  and the exit code is non-zero if anything failed. Only a failed build stops early, since nothing else can run.
  Works in Windows PowerShell 5.1 and PowerShell 7.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File verify/run-verification.ps1
  pwsh -File verify/run-verification.ps1
  pwsh -File verify/run-verification.ps1 -OutDir C:\temp\fastnodes -SkipVideo
#>
param(
    [string]$OutDir = "artifacts",
    [switch]$SkipVideo,
    [switch]$SkipTests,
    [switch]$Bench,
    [int]$TimeoutMinutes = 15
)

$ErrorActionPreference = "Stop"

# Everything this script formats or parses (numbers in -f, [double] casts, CSV) uses the invariant culture,
# so a comma-decimal Windows locale (ru-RU, de-DE, ...) reads and writes the same text as en-US.
# Child processes (tests, the demo) still run under the user's own locale on purpose.
$inv = [System.Globalization.CultureInfo]::InvariantCulture
[System.Threading.Thread]::CurrentThread.CurrentCulture = $inv
[System.Globalization.CultureInfo]::DefaultThreadCurrentCulture = $inv
# dotnet prints UTF-8. Without this, Windows PowerShell decodes it with the OEM code page and shows mojibake.
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8
# Keep tool messages in English so logs read the same on every machine. Does not change number formatting.
$env:DOTNET_CLI_UI_LANGUAGE = "en"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
# An absolute -OutDir (C:\temp\x) is used as given. Join-Path would turn it into <repo>\C:\temp\x.
if (-not [System.IO.Path]::IsPathRooted($OutDir)) { $OutDir = Join-Path $root $OutDir }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$measureDir = Join-Path $OutDir "measure"
$videoDir = Join-Path $OutDir "video-pass"

function Step($text) { Write-Host "`n=== $text ===" -ForegroundColor Cyan }

# One row per stage, printed at the end. A stage records its result and the run moves on.
$results = New-Object System.Collections.Generic.List[object]
function Record($stage, $ok, $detail) {
    $results.Add([pscustomobject]@{ Stage = $stage; Result = $(if ($ok) { "PASS" } else { "FAIL" }); Detail = $detail })
    if (-not $ok) { Write-Host "FAIL: $stage. $detail" -ForegroundColor Red }
}

Step "dotnet info"
dotnet --version

Step "build (Release)"
dotnet build FastNodes.sln -c Release | Tee-Object -FilePath (Join-Path $OutDir "build.log")
if ($LASTEXITCODE -ne 0) { throw "build failed (exit $LASTEXITCODE). See $(Join-Path $OutDir 'build.log')" }
Record "build" $true ""

if (-not $SkipTests) {
    Step "unit tests with coverage"
    foreach ($t in @("FastNodes.Core.Tests", "FastNodes.Wpf.Tests")) {
        dotnet test "tests/$t" -c Release --no-build --collect:"XPlat Code Coverage" --results-directory (Join-Path $OutDir "test-results/$t") --logger "trx;LogFileName=$t.trx" |
            Tee-Object -FilePath (Join-Path $OutDir "$t.log")
        $testExit = $LASTEXITCODE
        Record "tests $t" ($testExit -eq 0) "exit $testExit, log $(Join-Path $OutDir "$t.log")"
    }
}

if ($Bench) {
    Step "core micro benchmarks"
    dotnet run -c Release --project bench/FastNodes.Bench -- --filter * --artifacts (Join-Path $OutDir "bench") |
        Tee-Object -FilePath (Join-Path $OutDir "bench.log")
    Record "bench" ($LASTEXITCODE -eq 0) "exit $LASTEXITCODE"
}

$demo = Join-Path $root "samples/FastNodes.Demo/bin/Release/net8.0-windows/FastNodes.Demo.dll"
if (-not (Test-Path $demo)) { throw "demo not found at $demo" }

function Run-Scenario($dir) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $p = Start-Process -FilePath "dotnet" -ArgumentList @("`"$demo`"", "--scenario", "`"$dir`"") -PassThru `
        -RedirectStandardOutput (Join-Path $dir "stdout.txt") -RedirectStandardError (Join-Path $dir "stderr.txt")
    # Touch the handle now. Without it, Start-Process -PassThru can report ExitCode as $null after the
    # process ends, and a $null exit code would read as success.
    $null = $p.Handle
    if (-not $p.WaitForExit($TimeoutMinutes * 60 * 1000)) {
        $p.Kill()
        return -1
    }
    $p.WaitForExit()
    if ($null -eq $p.ExitCode) { return -2 }
    return [int]$p.ExitCode
}

function Show-Log($dir) {
    $log = Join-Path $dir "scenario.log"
    if (Test-Path $log) { Get-Content $log | Select-String "PASS|FAIL|RESULT|LOAD" | ForEach-Object { $_.Line } }
    else { Write-Host "no scenario.log in $dir" -ForegroundColor Red }
    $err = Join-Path $dir "stderr.txt"
    if ((Test-Path $err) -and (Get-Item $err).Length -gt 0) { Write-Host "stderr:"; Get-Content $err | Select-Object -First 40 }
}

function Scenario-Detail($code, $dir) {
    switch ($code) {
        -1 { "timed out after $TimeoutMinutes minutes" }
        -2 { "no exit code" }
        default { "exit $code, log $(Join-Path $dir 'scenario.log')" }
    }
}

Step "scenario pass 1 (measure, no recorder)"
$code = Run-Scenario $measureDir
Write-Host "scenario exit code $code"
Show-Log $measureDir
Record "scenario pass 1 (checks + perf)" ($code -eq 0) (Scenario-Detail $code $measureDir)

if (-not $SkipVideo) {
    Step "ffmpeg"
    $ffmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if (-not $ffmpeg) {
        if (Get-Command choco -ErrorAction SilentlyContinue) { choco install ffmpeg -y --no-progress | Out-Null }
        elseif (Get-Command winget -ErrorAction SilentlyContinue) { winget install --id Gyan.FFmpeg -e --accept-source-agreements --accept-package-agreements | Out-Null }
        $env:Path = [System.Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path", "User")
        $ffmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
    }
    if (-not $ffmpeg) {
        Write-Warning "ffmpeg not found and could not be installed. Skipping the video."
        Record "video" $false "ffmpeg not found and could not be installed"
    } else {
        Step "scenario pass 2 (recording)"
        $video = Join-Path $OutDir "fastnodes-demo.mp4"
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $ffmpeg.Source
        $psi.Arguments = "-y -loglevel error -f gdigrab -framerate 30 -draw_mouse 1 -i desktop -c:v libx264 -preset ultrafast -crf 26 -pix_fmt yuv420p `"$video`""
        $psi.UseShellExecute = $false
        $psi.RedirectStandardInput = $true
        $rec = [System.Diagnostics.Process]::Start($psi)
        Start-Sleep -Seconds 2
        if ($rec.HasExited) {
            # ffmpeg could not open the desktop (for example a locked screen or an RDP session that was minimized).
            Record "video" $false "ffmpeg exited at start with code $($rec.ExitCode); see its message above"
        } else {
            $code2 = Run-Scenario $videoDir
            Write-Host "recorded scenario exit code $code2"
            Record "scenario pass 2 (recorded)" ($code2 -eq 0) (Scenario-Detail $code2 $videoDir)
            try {
                $rec.StandardInput.Write("q")
                $rec.StandardInput.Flush()
            } catch { Write-Warning "could not stop ffmpeg cleanly: $($_.Exception.Message)" }
            if (-not $rec.WaitForExit(30000)) { $rec.Kill() }
            $haveVideo = (Test-Path $video) -and ((Get-Item $video).Length -gt 0)
            if ($haveVideo) { Write-Host ("video {0} ({1:N1} MB)" -f $video, ((Get-Item $video).Length / 1MB)) }
            Record "video" $haveVideo $video
        }
    }
}

Step "perf summary"
$csv = Join-Path $measureDir "perf.csv"
$md = Join-Path $OutDir "perf-summary.md"
$lines = @("# FastNodes Windows perf summary", "",
    "Machine: $env:COMPUTERNAME, $([System.Environment]::OSVersion), $([System.Environment]::ProcessorCount) logical CPUs.",
    "Frame interval is the time between presented WPF frames (CompositionTarget.Rendering). 16.7 ms means vsync-bound at 60 Hz.",
    "", "| preset | cull | phase | frames | mean ms | p95 ms | p99 ms | max ms | fps | conn layer ms (mean/p95) | drawn conns | visible nodes |",
    "|---|---|---|---|---|---|---|---|---|---|---|---|")
if (Test-Path $csv) {
    # perf.csv is comma-separated with invariant numbers. Import-Csv uses "," unless -UseCulture is given; do not add it.
    foreach ($r in Import-Csv -Path $csv -Delimiter ",") {
        $lines += "| $($r.preset) | $($r.cull) | $($r.phase) | $($r.frames) | $($r.mean_ms) | $($r.p95_ms) | $($r.p99_ms) | $($r.max_ms) | $($r.fps) | $($r.conn_layer_mean_ms) / $($r.conn_layer_p95_ms) | $($r.drawn_connections) | $($r.visible_nodes) |"
    }
    Record "perf summary" $true $md
} else {
    $lines += "No perf.csv. The measure pass did not finish; see $(Join-Path $measureDir 'scenario.log')."
    Record "perf summary" $false "no $csv"
}
$lines | Set-Content -Path $md -Encoding UTF8
Get-Content $md

Copy-Item (Join-Path $measureDir "*.png") $OutDir -ErrorAction SilentlyContinue
Write-Host "`nArtifacts in $OutDir"

Step "summary"
$results | Format-Table -AutoSize | Out-String -Width 4096 | Write-Host
$results | Export-Csv -Path (Join-Path $OutDir "summary.csv") -NoTypeInformation -Encoding UTF8
$failed = @($results | Where-Object { $_.Result -eq "FAIL" })
if ($failed.Count -gt 0) {
    Write-Host "$($failed.Count) stage(s) failed: $(($failed | ForEach-Object { $_.Stage }) -join '; ')" -ForegroundColor Red
    exit 1
}
Write-Host "All stages passed." -ForegroundColor Green
exit 0
