<#
.SYNOPSIS
  Builds FastNodes, runs the tests, drives the demo through a scripted scenario with real mouse input,
  saves PNG screenshots, records an MP4 with ffmpeg gdigrab, and writes a perf log.

.DESCRIPTION
  Pass 1 (measure): runs the scenario without the recorder so ffmpeg does not steal CPU from the numbers.
  Pass 2 (video):   runs a short scenario (--video) while ffmpeg records only the demo's monitor, capped under 25 MB.
  Then writes perf-summary.md and artifacts-small.zip (everything except the MP4, under 25 MB).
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
    [int]$TimeoutMinutes = 15,
    # Diagnostics only, defaults unchanged: a normal measure window of this size in device-independent pixels (e.g. 1920x1080), and nodes drawn live.
    [string]$WindowSize = "",
    [switch]$NoNodeCache,
    [int]$NodeCacheMinVisible = -1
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

function Start-Demo($dir, [string[]]$extra) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $argList = @("`"$demo`"", "--scenario", "`"$dir`"") + $extra
    $p = Start-Process -FilePath "dotnet" -ArgumentList $argList -PassThru `
        -RedirectStandardOutput (Join-Path $dir "stdout.txt") -RedirectStandardError (Join-Path $dir "stderr.txt")
    # Touch the handle now. Without it, Start-Process -PassThru can report ExitCode as $null after the
    # process ends, and a $null exit code would read as success.
    $null = $p.Handle
    return $p
}

function Wait-Demo($p) {
    if (-not $p.WaitForExit($TimeoutMinutes * 60 * 1000)) {
        $p.Kill()
        return -1
    }
    $p.WaitForExit()
    if ($null -eq $p.ExitCode) { return -2 }
    return [int]$p.ExitCode
}

function Run-Scenario($dir) {
    $extra = @()
    if ($WindowSize -ne "") { $extra += @("--window", $WindowSize) }
    if ($NoNodeCache) { $extra += "--no-node-cache" }
    if ($NodeCacheMinVisible -ge 0) { $extra += @("--node-cache-min", "$NodeCacheMinVisible") }
    return Wait-Demo (Start-Demo $dir $extra)
}

function Show-Log($dir) {
    $log = Join-Path $dir "scenario.log"
    if (Test-Path $log) { Get-Content $log | Select-String "PASS|FAIL|RESULT|LOAD |RENDER|WARN|BUDGETS" | ForEach-Object { $_.Line } }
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

# The scenario's last line is "RESULT PASS" or "RESULT FAIL (x failed checks, y failed budgets)".
# Functional checks and perf budgets are separate stages, so a slow machine does not hide a broken feature.
function Scenario-Counts($dir) {
    $log = Join-Path $dir "scenario.log"
    if (-not (Test-Path $log)) { return $null }
    $text = Get-Content $log -Raw
    if ($text -match "RESULT PASS") { return @{ Checks = 0; Budgets = 0 } }
    if ($text -match "RESULT FAIL \((\d+) failed checks, (\d+) failed budgets\)") { return @{ Checks = [int]$Matches[1]; Budgets = [int]$Matches[2] } }
    return $null
}

Step "scenario pass 1 (measure, no recorder)"
$code = Run-Scenario $measureDir
Write-Host "scenario exit code $code"
Show-Log $measureDir
$counts = Scenario-Counts $measureDir
if ($null -eq $counts) {
    Record "scenario pass 1 checks" $false (Scenario-Detail $code $measureDir)
} else {
    Record "scenario pass 1 checks" ($counts.Checks -eq 0) "$($counts.Checks) failed checks; $(Scenario-Detail $code $measureDir)"
    Record "perf budgets" ($counts.Budgets -eq 0) "$($counts.Budgets) over budget; BUDGET lines in $(Join-Path $measureDir 'scenario.log')"
}

$video = Join-Path $OutDir "fastnodes-demo.mp4"
$videoCapMB = 24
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
        Step "scenario pass 2 (recording the demo's monitor)"
        # The demo runs a short scenario (--video), writes its monitor's physical pixel rectangle to capture-rect.txt,
        # and waits for a file named go before it starts. We record only that rectangle.
        # Why the monitor rectangle and not gdigrab title=: title capture sizes the window with the system DPI and is wrong
        # on mixed-DPI setups, it can capture black for hardware-rendered windows, and it depends on the window title.
        # The demo is maximized and topmost, so its monitor rectangle shows exactly the demo.
        $capDir = $videoDir
        if (Test-Path $capDir) { Remove-Item -Recurse -Force $capDir }
        $demoProc = Start-Demo $capDir @("--video")
        $rectFile = Join-Path $capDir "capture-rect.txt"
        $deadline = (Get-Date).AddSeconds(60)
        while (-not (Test-Path $rectFile) -and -not $demoProc.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
        Start-Sleep -Milliseconds 200

        # 20 fps, scaled down to at most 1080 lines, CRF 30 with a 1.5 Mbit/s ceiling: about 11 MB per minute at worst.
        $encode = "-vf `"scale=-2:'min(1080,ih)':flags=bicubic,format=yuv420p`" -c:v libx264 -preset veryfast -crf 30 -maxrate 1500k -bufsize 3000k -movflags +faststart"
        $inputs = @()
        if (Test-Path $rectFile) {
            $r = (Get-Content $rectFile -Raw).Trim() -split "\s+" | ForEach-Object { [int]::Parse($_, $inv) }
            # libx264 needs even sizes.
            $w = $r[2] - ($r[2] % 2); $h = $r[3] - ($r[3] % 2)
            $inputs += [pscustomobject]@{ Method = "monitor-rect $($r[0]),$($r[1]) ${w}x$h"; Args = "-offset_x $($r[0]) -offset_y $($r[1]) -video_size ${w}x$h -i desktop" }
        }
        $inputs += [pscustomobject]@{ Method = "window-title"; Args = "-i `"title=FastNodes demo`"" }
        $inputs += [pscustomobject]@{ Method = "full-desktop"; Args = "-i desktop" }

        $rec = $null; $method = "none"
        foreach ($in in $inputs) {
            $psi = New-Object System.Diagnostics.ProcessStartInfo
            $psi.FileName = $ffmpeg.Source
            $psi.Arguments = "-y -loglevel error -f gdigrab -framerate 20 -draw_mouse 1 $($in.Args) $encode `"$video`""
            $psi.UseShellExecute = $false
            $psi.RedirectStandardInput = $true
            Write-Host "ffmpeg $($psi.Arguments)"
            $try = [System.Diagnostics.Process]::Start($psi)
            Start-Sleep -Seconds 2
            if (-not $try.HasExited) { $rec = $try; $method = $in.Method; break }
            Write-Warning "gdigrab $($in.Method) failed with code $($try.ExitCode); trying the next capture method"
        }
        New-Item -ItemType File -Force -Path (Join-Path $capDir "go") | Out-Null
        $code2 = Wait-Demo $demoProc
        Write-Host "recorded scenario exit code $code2"
        $counts2 = Scenario-Counts $capDir
        # While ffmpeg records, frame times are not representative, so only the functional checks count here.
        Record "scenario pass 2 checks (recorded)" ($null -ne $counts2 -and $counts2.Checks -eq 0) (Scenario-Detail $code2 $capDir)
        if ($null -eq $rec) {
            Record "video" $false "every gdigrab capture method failed to start; see the warnings above"
        } else {
            try {
                $rec.StandardInput.Write("q")
                $rec.StandardInput.Flush()
            } catch { Write-Warning "could not stop ffmpeg cleanly: $($_.Exception.Message)" }
            if (-not $rec.WaitForExit(30000)) { $rec.Kill() }
            $haveVideo = (Test-Path $video) -and ((Get-Item $video).Length -gt 0)
            if ($haveVideo -and (Get-Item $video).Length -gt $videoCapMB * 1MB) {
                # Two-pass re-encode to a bitrate that fits the cap, from the measured duration.
                $ffprobe = Join-Path (Split-Path $ffmpeg.Source) "ffprobe.exe"
                $dur = 0.0
                if (Test-Path $ffprobe) { $dur = [double]::Parse((& $ffprobe -v error -show_entries format=duration -of csv=p=0 $video).Trim(), $inv) }
                $big = Join-Path $OutDir "fastnodes-demo-full.mp4"
                Move-Item -Force $video $big
                if ($dur -gt 0) {
                    $kbps = [int](($videoCapMB - 2) * 8192 / $dur)
                    Push-Location $OutDir
                    & $ffmpeg.Source -y -loglevel error -i $big -c:v libx264 -preset medium -b:v "${kbps}k" -pass 1 -an -f null NUL
                    & $ffmpeg.Source -y -loglevel error -i $big -c:v libx264 -preset medium -b:v "${kbps}k" -pass 2 -an -movflags +faststart $video
                    Pop-Location
                } else {
                    & $ffmpeg.Source -y -loglevel error -i $big -vf "scale=-2:720" -c:v libx264 -preset medium -crf 36 -an -movflags +faststart $video
                }
                if (Test-Path $video) { Remove-Item -Force $big } else { Move-Item -Force $big $video }
            }
            $haveVideo = (Test-Path $video) -and ((Get-Item $video).Length -gt 0)
            $mb = 0.0
            if ($haveVideo) { $mb = (Get-Item $video).Length / 1MB; Write-Host ("video {0} ({1:N1} MB, {2})" -f $video, $mb, $method) }
            Record "video" ($haveVideo -and $mb -lt 25) ("{0} ({1:N1} MB, capture {2})" -f $video, $mb, $method)
        }
    }
}

Step "perf summary"
$csv = Join-Path $measureDir "perf.csv"
$md = Join-Path $OutDir "perf-summary.md"
$lines = @("# FastNodes Windows perf summary", "",
    "Machine: $env:COMPUTERNAME, $([System.Environment]::OSVersion), $([System.Environment]::ProcessorCount) logical CPUs.",
    "Frame interval is the time between presented WPF frames (CompositionTarget.Rendering). 16.7 ms means vsync-bound at 60 Hz.",
    "Per frame: UI cpu is the UI thread; other cpu is the rest of the process, mostly the WPF render thread.",
    "Render op p95 is the Render-priority dispatcher operation (layout plus Rendering handlers plus the UI side of rendering).",
    "Layout/frame counts LayoutUpdated passes. Canvas m+a counts node-panel Measure and Arrange calls in the phase; container arr counts node arranges.",
    "", "| preset | cull | phase | frames | p50 ms | p95 ms | max ms | fps | UI cpu/frame | other cpu/frame | render op p95 | layout/frame | canvas m+a | container arr | editor ms/frame | conn draws | visible nodes |",
    "|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|")
function PerFrame($v, $n) { if ([double]$n -gt 0 -and "$v" -ne "") { return ([double]::Parse("$v", $inv) / [double]$n).ToString("F2", $inv) } return "" }
if (Test-Path $csv) {
    # perf.csv is comma-separated with invariant numbers. Import-Csv uses "," unless -UseCulture is given; do not add it.
    foreach ($r in Import-Csv -Path $csv -Delimiter ",") {
        $n = $r.frames
        $canvas = ""
        if ("$($r.canvas_measures)" -ne "") { $canvas = [string]([long]$r.canvas_measures + [long]$r.canvas_arranges) }
        $lines += "| $($r.preset) | $($r.cull) | $($r.phase) | $n | $($r.p50_ms) | $($r.p95_ms) | $($r.max_ms) | $($r.fps) | $(PerFrame $r.ui_cpu_ms $n) | $(PerFrame $r.other_cpu_ms $n) | $($r.render_op_p95_ms) | $(PerFrame $r.layout_passes $n) | $canvas | $($r.container_arranges) | $(PerFrame $r.editor_frame_ms $n) | $([long]("0" + $r.static_renders) + [long]("0" + $r.live_renders) + [long]("0" + $r.rigid_renders)) | $($r.visible_nodes) |"
    }
    $log = Join-Path $measureDir "scenario.log"
    if (Test-Path $log) {
        $lines += "", "## Environment", ""
        $lines += Get-Content $log | Select-String "RENDER|WARN|Editor size" | ForEach-Object { "    " + $_.Line }
        $lines += "", "## Dominant cost per preset", ""
        $lines += Get-Content $log | Select-String -CaseSensitive "DOMINANT" | ForEach-Object { "    " + $_.Line }
        $lines += "", "## Budgets", ""
        $lines += Get-Content $log | Select-String -CaseSensitive " BUDGET" | ForEach-Object { "    " + $_.Line }
        $lines += "", "## Load stages", ""
        $lines += Get-Content $log | Select-String "LOADSTAGE" | ForEach-Object { "    " + $_.Line }
    }
    Record "perf summary" $true $md
} else {
    $lines += "No perf.csv. The measure pass did not finish; see $(Join-Path $measureDir 'scenario.log')."
    Record "perf summary" $false "no $csv"
}
$lines | Set-Content -Path $md -Encoding UTF8
Get-Content $md

Copy-Item (Join-Path $measureDir "*.png") $OutDir -ErrorAction SilentlyContinue

Step "artifacts-small.zip (everything except video)"
# Small enough to send anywhere: no MP4, and screenshots only once (from measure/), not the top-level copies or the recorded pass. The MP4 stays a separate file.
$small = Join-Path $OutDir "artifacts-small.zip"
if (Test-Path $small) { Remove-Item -Force $small }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.Drawing
$files = Get-ChildItem -Path $OutDir -Recurse -File | Where-Object {
    $_.Extension -ne ".mp4" -and $_.FullName -ne $small -and $_.Name -notlike "ffmpeg2pass*" -and
    -not ($_.Extension -eq ".png" -and ($_.DirectoryName -eq $OutDir -or $_.FullName.StartsWith($videoDir, [System.StringComparison]::OrdinalIgnoreCase))) }
$zip = [System.IO.Compression.ZipFile]::Open($small, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($OutDir.Length).TrimStart('\', '/').Replace('\', '/')
        if ($f.Extension -eq ".png" -and $f.Length -gt 3MB) {
            # Full 4K screenshots are 4 to 7 MB of PNG that do not compress and pushed run F to 26.3 MB. In the small zip they
            # go as JPEG quality 92; the lossless PNG stays in the output folder for pixel checks such as tile seams.
            $img = [System.Drawing.Image]::FromFile($f.FullName)
            try {
                $ms = New-Object System.IO.MemoryStream
                $enc = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" }
                $ep = New-Object System.Drawing.Imaging.EncoderParameters 1
                $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality, [long]92)
                $img.Save($ms, $enc, $ep)
            } finally { $img.Dispose() }
            $entry = $zip.CreateEntry([System.IO.Path]::ChangeExtension($rel, ".jpg"), [System.IO.Compression.CompressionLevel]::NoCompression)
            $es = $entry.Open(); try { $ms.WriteTo($es) } finally { $es.Dispose(); $ms.Dispose() }
            continue
        }
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $rel, [System.IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $zip.Dispose() }
$smallMB = (Get-Item $small).Length / 1MB
Record "artifacts-small.zip" ($smallMB -lt 25) ("{0} ({1:N1} MB, {2} files)" -f $small, $smallMB, @($files).Count)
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
