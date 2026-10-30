<#
.SYNOPSIS
  Builds FastNodes, runs the tests, drives the demo through a scripted scenario with real mouse input,
  saves PNG screenshots, records an MP4 with ffmpeg gdigrab, and writes a perf log.

.DESCRIPTION
  Pass 1 (measure): runs the scenario without the recorder so ffmpeg does not steal CPU from the numbers.
  Pass 2 (video):   runs the same scenario again while ffmpeg records the desktop.
  Do not touch the mouse or keyboard while it runs. Takes a few minutes.

.EXAMPLE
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
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$OutDir = [System.IO.Path]::GetFullPath((Join-Path $root $OutDir))
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$measureDir = Join-Path $OutDir "measure"
$videoDir = Join-Path $OutDir "video-pass"

function Step($text) { Write-Host "`n=== $text ===" -ForegroundColor Cyan }

Step "dotnet info"
dotnet --version

Step "build (Release)"
dotnet build FastNodes.sln -c Release | Tee-Object -FilePath (Join-Path $OutDir "build.log")
if ($LASTEXITCODE -ne 0) { throw "build failed" }

if (-not $SkipTests) {
    Step "unit tests with coverage"
    foreach ($t in @("FastNodes.Core.Tests", "FastNodes.Wpf.Tests")) {
        dotnet test "tests/$t" -c Release --no-build --collect:"XPlat Code Coverage" --results-directory (Join-Path $OutDir "test-results/$t") --logger "trx;LogFileName=$t.trx" |
            Tee-Object -FilePath (Join-Path $OutDir "$t.log")
        if ($LASTEXITCODE -ne 0) { throw "$t failed" }
    }
}

if ($Bench) {
    Step "core micro benchmarks"
    dotnet run -c Release --project bench/FastNodes.Bench -- --filter * --artifacts (Join-Path $OutDir "bench") |
        Tee-Object -FilePath (Join-Path $OutDir "bench.log")
}

$demo = Join-Path $root "samples/FastNodes.Demo/bin/Release/net8.0-windows/FastNodes.Demo.dll"
if (-not (Test-Path $demo)) { throw "demo not found at $demo" }

function Run-Scenario($dir) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $p = Start-Process -FilePath "dotnet" -ArgumentList @("`"$demo`"", "--scenario", "`"$dir`"") -PassThru `
        -RedirectStandardOutput (Join-Path $dir "stdout.txt") -RedirectStandardError (Join-Path $dir "stderr.txt")
    if (-not $p.WaitForExit($TimeoutMinutes * 60 * 1000)) {
        $p.Kill()
        throw "scenario timed out after $TimeoutMinutes minutes"
    }
    return $p.ExitCode
}

Step "scenario pass 1 (measure, no recorder)"
$code = Run-Scenario $measureDir
Write-Host "scenario exit code $code"
Get-Content (Join-Path $measureDir "scenario.log") | Select-String "PASS|FAIL|RESULT|LOAD" | ForEach-Object { $_.Line }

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
        $code2 = Run-Scenario $videoDir
        Write-Host "recorded scenario exit code $code2"
        $rec.StandardInput.Write("q")
        $rec.StandardInput.Flush()
        if (-not $rec.WaitForExit(30000)) { $rec.Kill() }
        if (Test-Path $video) { Write-Host ("video {0} ({1:N1} MB)" -f $video, ((Get-Item $video).Length / 1MB)) }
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
foreach ($r in Import-Csv $csv) {
    $lines += "| $($r.preset) | $($r.cull) | $($r.phase) | $($r.frames) | $($r.mean_ms) | $($r.p95_ms) | $($r.p99_ms) | $($r.max_ms) | $($r.fps) | $($r.conn_layer_mean_ms) / $($r.conn_layer_p95_ms) | $($r.drawn_connections) | $($r.visible_nodes) |"
}
$lines | Set-Content $md
Get-Content $md

Copy-Item (Join-Path $measureDir "*.png") $OutDir -ErrorAction SilentlyContinue
Write-Host "`nArtifacts in $OutDir"
exit $code
