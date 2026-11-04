<#
.SYNOPSIS
  Single-instance perf bench runner for FastNodes LoadProbe builds.

.DESCRIPTION
  Runs LoadProbe interaction probes for several commits strictly one at a time.
  - Only one runner can exist: it holds the named mutex Global\FastNodesBench for the whole run.
  - State lives in <Root>\status.json (written atomically): runner PID, start, commits, current step, child PID,
    completed steps, heartbeat. -Status checks those PIDs are really alive.
  - Each step writes <Root>\runs\<step>\result.txt last, atomically. A step with result.txt is done and is skipped,
    so a rerun resumes where the previous run stopped. Delete a step folder to rerun it.
  - The child probe is placed in a kill-on-close job object: when the runner dies, so does the child.
  - Probes are expected prebuilt at <Root>\lp-<commit>\bin\Release\net8.0-windows\LoadProbe.exe.
  - The scenario ops ($ScenarioOps) run bench\FastNodes.LoadProbe from this repo instead; -Build exports each commit to
    <Root>\src-<commit> and builds that probe against it into <Root>\sp-<commit>. A commit without an API the scenario
    needs fails its step with "UNSUPPORTED missing <member>".

.EXAMPLE
  scripts\bench.ps1 -Start     # preflight, then launch the runner detached; refuses if one is running
  scripts\bench.ps1 -Status    # print state and verify PIDs
  scripts\bench.ps1 -Stop      # kill the runner and its child tree only
  scripts\bench.ps1 -Summary   # rebuild summary.md from finished steps
  scripts\bench.ps1 -Build -Root C:\b -Commits b7a3638,HEAD   # build the scenario probe per commit
  scripts\bench.ps1 -Start -Root C:\b -Commits b7a3638,78f2cd4 -Repeats 0 -BigExtra layout,layoutrt,tie,cut,gridzoom,tiedrag -Only layout,layoutrt,tie,cut,gridzoom,tiedrag
#>
[CmdletBinding(DefaultParameterSetName = 'Status')]
param(
    [Parameter(ParameterSetName = 'Start')][switch]$Start,
    [Parameter(ParameterSetName = 'Run')][switch]$Run,
    [Parameter(ParameterSetName = 'Status')][switch]$Status,
    [Parameter(ParameterSetName = 'Stop')][switch]$Stop,
    [Parameter(ParameterSetName = 'Summary')][switch]$Summary,
    [Parameter(ParameterSetName = 'Build')][switch]$Build,
    [string]$Root = 'C:\Users\ArcticNoise\FastNodes\bench',
    [string[]]$Commits = @('2b74af9', '5d0c3bf', 'b67ac2e', 'a89cadf', 'a8fffe5'),
    [int]$Repeats = 5,
    [int]$BigRepeats = 3,
    # Extra 10k ops, e.g. 'pan@0.2' pans after zooming to 0.2 about the center; 'zrt' zooms 0.1 -> max -> 0.1 and reports
    # the return's frames, time-to-settled and private memory.
    [string[]]$BigExtra = @(),
    # When set, run only these ops (from either plan), e.g. -Only band,pan@0.2.
    [string[]]$Only = @()
)

$ErrorActionPreference = 'Stop'
# powershell -File passes "a,b,c" as one string.
$Commits = @($Commits | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$MutexName = 'Global\FastNodesBench'
$StatusFile = Join-Path $Root 'status.json'
$RunsDir = Join-Path $Root 'runs'
$SummaryFile = Join-Path $Root 'summary.md'

# Probe plan: scene size, probe op, timeout. 'drag1' = drag one node, 'drag' = rubber-band select all then drag,
# 'offdrag' = select all then drag off screen, 'band' = rubber-band, 'rdrag' = drag right part past the edge.
# Scenario ops of bench\FastNodes.LoadProbe (10k nodes, 100k wires, except tiedrag: 1k nodes, 10k wires, still listed
# under 10000): layout = AutoLayout, layoutrt = AutoLayout with reroutes and zip ties, tie = 8 zip-tie strokes across
# the graph, cut = a cut line across the middle, gridzoom = Lines grid while wheel-zooming, gridzoomdots = the same with
# the Dots grid, tiedrag = select all and drag with ties. op ms = the operation's own time, frame ms = the frames after
# it (during it for gridzoom, gridzoomdots and tiedrag).
$ScenarioOps = @('layout', 'layoutrt', 'tie', 'cut', 'gridzoom', 'gridzoomdots', 'tiedrag')
$SmallOps = @('drag1', 'drag', 'offdrag', 'band', 'zoomin', 'zoomout', 'rdrag', 'pan')
$BigOps = @('drag1', 'pan')
$BigExtra = @($BigExtra | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$BigOps = @($BigOps + $BigExtra)
if ($Only.Count -gt 0)
{
    $SmallOps = @($SmallOps | Where-Object { $Only -contains $_ })
    $BigOps = @($BigOps | Where-Object { $Only -contains $_ })
}

function Write-Atomic([string]$Path, [string]$Text)
{
    $tmp = "$Path.tmp$PID"
    [IO.File]::WriteAllText($tmp, $Text)
    if (Test-Path $Path)
    {
        [IO.File]::Replace($tmp, $Path, [NullString]::Value)
    }
    else
    {
        [IO.File]::Move($tmp, $Path)
    }
}

function Read-State
{
    if (-not (Test-Path $StatusFile))
    {
        return $null
    }
    try
    {
        return Get-Content $StatusFile -Raw | ConvertFrom-Json
    }
    catch
    {
        return $null
    }
}

# A PID is "ours" only if it is alive and its start time matches the one recorded (guards against PID reuse).
function Test-Alive([int]$ProcessId, [string]$StartTime)
{
    if ($ProcessId -le 0)
    {
        return $false
    }
    $p = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if ($null -eq $p)
    {
        return $false
    }
    if ($StartTime)
    {
        return $p.StartTime.ToString('o') -eq $StartTime
    }
    return $true
}

function Test-MutexFree
{
    $m = New-Object System.Threading.Mutex($false, $MutexName)
    try
    {
        try
        {
            $got = $m.WaitOne(0)
        }
        catch [System.Threading.AbandonedMutexException]
        {
            $got = $true
        }
        if ($got)
        {
            $m.ReleaseMutex()
        }
        return $got
    }
    finally
    {
        $m.Dispose()
    }
}

function Get-Blockers
{
    $mine = '(?i)FastNodes'
    Get-CimInstance Win32_Process | Where-Object {
        $_.Name -in @('LoadProbe.exe', 'testhost.exe', 'FastNodes.Playground.exe') -or
        ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match $mine)
    } | Select-Object ProcessId, Name, CreationDate, CommandLine
}

function Show-Holder
{
    $s = Read-State
    if ($null -eq $s)
    {
        Write-Host "Mutex $MutexName is held, but $StatusFile is missing or unreadable."
        return
    }
    Write-Host ("Held by runner PID {0}, started {1}, step {2} (child PID {3}), heartbeat {4}." -f $s.runnerPid, $s.startTime, $s.currentStep, $s.childPid, $s.heartbeat)
}

function Invoke-Status
{
    $s = Read-State
    $free = Test-MutexFree
    if ($null -eq $s)
    {
        Write-Host "No status file. Mutex free: $free."
        return
    }
    $runnerAlive = Test-Alive $s.runnerPid $s.runnerStart
    $childAlive = Test-Alive $s.childPid $s.childStart
    $verdict = if ($runnerAlive -and -not $free) { 'RUNNING' } elseif ($s.state -eq 'running') { 'STALE (runner died; state left behind)' } else { $s.state.ToUpper() }
    Write-Host "State:     $verdict"
    Write-Host "Runner:    PID $($s.runnerPid) alive=$runnerAlive started $($s.startTime)"
    Write-Host "Child:     PID $($s.childPid) alive=$childAlive"
    Write-Host "Step:      $($s.currentStep)  ($($s.completed.Count) of $($s.total) done)"
    Write-Host "Commits:   $($s.commits -join ', ')"
    Write-Host "Heartbeat: $($s.heartbeat)"
    Write-Host "Mutex free: $free"
    $probes = @(Get-Process LoadProbe -ErrorAction SilentlyContinue)
    Write-Host "LoadProbe processes: $($probes.Count) $(($probes | ForEach-Object { $_.Id }) -join ',')"
}

function Invoke-Stop
{
    $s = Read-State
    if ($null -eq $s)
    {
        Write-Host 'Nothing to stop: no status file.'
        return
    }
    if (Test-Alive $s.childPid $s.childStart)
    {
        & taskkill.exe /T /F /PID $s.childPid | Out-Null
    }
    if (Test-Alive $s.runnerPid $s.runnerStart)
    {
        & taskkill.exe /T /F /PID $s.runnerPid | Out-Null
    }
    $s.state = 'stopped'
    $s.childPid = 0
    $s.heartbeat = (Get-Date).ToString('o')
    Write-Atomic $StatusFile ($s | ConvertTo-Json -Depth 4)
    Write-Host "Stopped runner $($s.runnerPid). Mutex free: $(Test-MutexFree)."
}

function Get-Steps
{
    $steps = @()
    $plans = @(@{ N = 500; Ops = $SmallOps; Reps = $Repeats; Timeout = 120 }, @{ N = 10000; Ops = $BigOps; Reps = $BigRepeats; Timeout = 400 })
    foreach ($pl in $plans)
    {
        for ($r = 1; $r -le $pl.Reps; $r++)
        {
            for ($o = 0; $o -lt $pl.Ops.Count; $o++)
            {
                # Rotate commit order per step so warm-up and drift favour no commit.
                $k = ($r + $o) % $Commits.Count
                for ($i = 0; $i -lt $Commits.Count; $i++)
                {
                    $c = $Commits[($k + $i) % $Commits.Count]
                    $steps += [pscustomobject]@{ Key = "$c-$($pl.N)-$($pl.Ops[$o])-$r"; Commit = $c; N = $pl.N; Op = $pl.Ops[$o]; Rep = $r; Timeout = $pl.Timeout }
                }
            }
        }
    }
    return $steps
}

function Get-Median([double[]]$a)
{
    $s = $a | Sort-Object
    $n = $s.Count
    if ($n % 2)
    {
        return $s[($n - 1) / 2]
    }
    return ($s[$n / 2 - 1] + $s[$n / 2]) / 2
}

function Invoke-Summary
{
    $rows = foreach ($f in Get-ChildItem $RunsDir -Filter result.txt -Recurse -ErrorAction SilentlyContinue)
    {
        $t = Get-Content $f.FullName -Raw
        if ($t -match '^OK (\S+) (\d+) (\S+) (\d+) median=([\d.]+) p95=([\d.]+) max=([\d.]+)')
        {
            $row = [pscustomobject]@{ C = $Matches[1]; N = [int]$Matches[2]; Op = $Matches[3]; Med = [double]$Matches[5]; P95 = [double]$Matches[6]; Max = [double]$Matches[7]; Settle = $null; Mem = $null; OpMs = $null }
            # Scenario ops report their operation's time and private memory.
            if ($t -match 'op_ms=([\d.]+)')
            {
                $row.OpMs = [double]$Matches[1]
            }
            if ($t -match 'private_mb=([\d.]+)')
            {
                $row.Mem = [double]$Matches[1]
            }
            # zrt also reports time-to-settled and process private memory after the round trip.
            if ($t -match 'settle_ms=([\d.]+) private_mb=([\d.]+)')
            {
                $row.Settle = [double]$Matches[1]
                $row.Mem = [double]$Matches[2]
            }
            $row
        }
    }
    $fails = @(Get-ChildItem $RunsDir -Filter result.txt -Recurse -ErrorAction SilentlyContinue | Where-Object { (Get-Content $_.FullName -Raw) -notmatch '^OK' })
    $sb = New-Object Text.StringBuilder
    [void]$sb.AppendLine("# FastNodes bench summary ($(Get-Date -Format 'yyyy-MM-dd HH:mm'))")
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('Frame interval ms, medians across repeats of each run''s median / p95 / max. Range is p95 min-max across repeats.')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| scene | probe | commit | runs | median | p95 | max | p95 range | settle ms | private MB | op ms |')
    [void]$sb.AppendLine('|---|---|---|---|---|---|---|---|---|---|---|')
    # Every label found in runs\, not just -Commits (which defaults to the old commit list): -Commits order first, others after.
    $labels = @($rows | ForEach-Object { $_.C } | Select-Object -Unique | Sort-Object { $i = [array]::IndexOf($Commits, $_); if ($i -lt 0) { [int]::MaxValue } else { $i } }, { $_ })
    foreach ($g in $rows | Group-Object N, Op | Sort-Object { $_.Group[0].N }, { $_.Group[0].Op })
    {
        foreach ($c in $labels)
        {
            $x = @($g.Group | Where-Object { $_.C -eq $c })
            if ($x.Count -eq 0)
            {
                continue
            }
            $p = $x | ForEach-Object { $_.P95 }
            $settle = @($x | Where-Object { $null -ne $_.Settle } | ForEach-Object { $_.Settle })
            $mem = @($x | Where-Object { $null -ne $_.Mem } | ForEach-Object { $_.Mem })
            $settleText = if ($settle.Count -gt 0) { '{0:F0} ({1:F0}-{2:F0})' -f (Get-Median $settle), ($settle | Measure-Object -Minimum).Minimum, ($settle | Measure-Object -Maximum).Maximum } else { '' }
            $opMs = @($x | Where-Object { $null -ne $_.OpMs } | ForEach-Object { $_.OpMs })
            $opText = if ($opMs.Count -gt 0) { '{0:F0} ({1:F0}-{2:F0})' -f (Get-Median $opMs), ($opMs | Measure-Object -Minimum).Minimum, ($opMs | Measure-Object -Maximum).Maximum } else { '' }
            $memText = if ($mem.Count -gt 0) { '{0:F0}' -f (Get-Median $mem) } else { '' }
            [void]$sb.AppendLine(('| {0} | {1} | {2} | {3} | {4:F1} | {5:F1} | {6:F1} | {7:F1}-{8:F1} | {9} | {10} | {11} |' -f $x[0].N, $x[0].Op, $c, $x.Count, (Get-Median ($x | ForEach-Object { $_.Med })), (Get-Median $p), (Get-Median ($x | ForEach-Object { $_.Max })), ($p | Measure-Object -Minimum).Minimum, ($p | Measure-Object -Maximum).Maximum, $settleText, $memText, $opText))
        }
    }
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine("Failed steps: $($fails.Count)")
    foreach ($f in $fails)
    {
        [void]$sb.AppendLine("- $($f.Directory.Name): $((Get-Content $f.FullName -Raw).Trim())")
    }
    Write-Atomic $SummaryFile $sb.ToString()
}

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class BenchJob
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr j, int c, IntPtr i, uint l);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    [StructLayout(LayoutKind.Sequential)] struct Basic { public long a, b; public uint Flags; public UIntPtr c, d; public uint e; public UIntPtr f; public uint g, h; }
    [StructLayout(LayoutKind.Sequential)] struct Io { public ulong a, b, c, d, e, f; }
    [StructLayout(LayoutKind.Sequential)] struct Ext { public Basic B; public Io I; public UIntPtr p, q, r, s; }
    static IntPtr _job;
    public static void Assign(IntPtr process)
    {
        if (_job == IntPtr.Zero)
        {
            _job = CreateJobObject(IntPtr.Zero, null);
            var e = new Ext();
            e.B.Flags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            int len = Marshal.SizeOf(typeof(Ext));
            IntPtr m = Marshal.AllocHGlobal(len);
            Marshal.StructureToPtr(e, m, false);
            SetInformationJobObject(_job, 9, m, (uint)len);
            Marshal.FreeHGlobal(m);
        }
        AssignProcessToJobObject(_job, process);
    }
}
'@

function Invoke-Run
{
    $mutex = New-Object System.Threading.Mutex($false, $MutexName)
    try
    {
        $got = $mutex.WaitOne(0)
    }
    catch [System.Threading.AbandonedMutexException]
    {
        $got = $true
    }
    if (-not $got)
    {
        Write-Host 'Refusing to start: another bench runner holds the mutex.'
        Show-Holder
        exit 2
    }
    $child = $null
    try
    {
        Start-Transcript (Join-Path $Root 'runner.log') -Force | Out-Null
        New-Item -ItemType Directory $RunsDir -Force | Out-Null
        $me = Get-Process -Id $PID
        $steps = Get-Steps
        $state = [ordered]@{
            state = 'running'; runnerPid = $PID; runnerStart = $me.StartTime.ToString('o'); startTime = (Get-Date).ToString('o')
            commits = $Commits; total = $steps.Count; currentStep = ''; childPid = 0; childStart = ''; completed = @(); heartbeat = (Get-Date).ToString('o')
        }
        $save = { $state.heartbeat = (Get-Date).ToString('o'); Write-Atomic $StatusFile ($state | ConvertTo-Json -Depth 4) }
        & $save
        $env:FN_NOGRAB = '1'
        $env:FN_OFFSTEPS = '40'
        foreach ($s in $steps)
        {
            $dir = Join-Path $RunsDir $s.Key
            $result = Join-Path $dir 'result.txt'
            if (Test-Path $result)
            {
                $state.completed += $s.Key
                continue
            }
            while (Get-Process FastNodes.Playground -ErrorAction SilentlyContinue)
            {
                $state.currentStep = "$($s.Key) (waiting: V is using Playground)"
                & $save
                Start-Sleep 30
            }
            # Fresh folder: a step without result.txt may hold a half-written log from a killed run.
            if (Test-Path $dir)
            {
                Remove-Item $dir -Recurse -Force
            }
            New-Item -ItemType Directory $dir -Force | Out-Null
            # LoadProbe waits on these gate files (written by a profiler driver in profiled runs).
            [IO.File]::WriteAllText((Join-Path $dir 'go'), '')
            [IO.File]::WriteAllText((Join-Path $dir 'done'), '')
            $exe = if ($ScenarioOps -contains $s.Op) { Join-Path $Root "sp-$($s.Commit)\bin\Release\net8.0-windows\FastNodes.LoadProbe.exe" } else { Join-Path $Root "lp-$($s.Commit)\bin\Release\net8.0-windows\LoadProbe.exe" }
            $state.currentStep = $s.Key
            $child = Start-Process $exe -ArgumentList "`"$dir`" 0 pace - $($s.N) 4 $($s.Op)" -PassThru
            [BenchJob]::Assign($child.Handle)
            $state.childPid = $child.Id
            $state.childStart = $child.StartTime.ToString('o')
            & $save
            $sw = [Diagnostics.Stopwatch]::StartNew()
            while (-not $child.WaitForExit(2000))
            {
                if ($sw.Elapsed.TotalSeconds -gt $s.Timeout)
                {
                    & taskkill.exe /T /F /PID $child.Id | Out-Null
                    break
                }
                & $save
            }
            $log = Join-Path $dir 'interact.log'
            $line = if (Test-Path $log) { Get-Content $log | Select-String 'PROF op=' | Select-Object -Last 1 } else { $null }
            if ($sw.Elapsed.TotalSeconds -gt $s.Timeout)
            {
                $text = "FAIL timeout after $($s.Timeout) s"
            }
            elseif ($line -and "$line" -match 'median=([\d.]+) p95=([\d.]+) max=([\d.]+)')
            {
                $text = "OK $($s.Commit) $($s.N) $($s.Op) $($s.Rep) median=$($Matches[1]) p95=$($Matches[2]) max=$($Matches[3]) wall_s=$([int]$sw.Elapsed.TotalSeconds)`n$line"
            }
            else
            {
                $err = if (Test-Path $log) { (Get-Content $log | Select-String 'ERROR|UNSUPPORTED' | Select-Object -First 1) } else { 'no interact.log' }
                $text = "FAIL exit=$($child.ExitCode) $err"
            }
            Write-Atomic $result $text
            $state.completed += $s.Key
            $state.childPid = 0
            $state.childStart = ''
            & $save
            $child = $null
            Invoke-Summary
        }
        Invoke-Summary
        $state.state = 'idle'
        $state.currentStep = 'finished'
        & $save
    }
    finally
    {
        if ($null -ne $child -and -not $child.HasExited)
        {
            & taskkill.exe /T /F /PID $child.Id | Out-Null
        }
        $s2 = Read-State
        if ($null -ne $s2 -and $s2.state -eq 'running' -and $s2.runnerPid -eq $PID)
        {
            $s2.state = 'stopped'
            $s2.childPid = 0
            Write-Atomic $StatusFile ($s2 | ConvertTo-Json -Depth 4)
        }
        $mutex.ReleaseMutex()
        $mutex.Dispose()
        Stop-Transcript | Out-Null
    }
}

function Invoke-Build
{
    $repo = Split-Path $PSScriptRoot -Parent
    $probe = Join-Path $repo 'bench\FastNodes.LoadProbe'
    New-Item -ItemType Directory $Root -Force | Out-Null
    foreach ($c in $Commits)
    {
        $src = Join-Path $Root "src-$c"
        $out = Join-Path $Root "sp-$c"
        if (-not (Test-Path (Join-Path $src 'src')))
        {
            # git archive to a file: piping its binary output through PowerShell corrupts it.
            $tar = Join-Path $Root "src-$c.tar"
            & git -C $repo archive -o $tar $c
            if ($LASTEXITCODE -ne 0)
            {
                throw "git archive failed for $c"
            }
            New-Item -ItemType Directory $src -Force | Out-Null
            & tar.exe -xf $tar -C $src
            if ($LASTEXITCODE -ne 0)
            {
                throw "tar failed for $c"
            }
            Remove-Item $tar
        }
        New-Item -ItemType Directory $out -Force | Out-Null
        Copy-Item (Join-Path $probe '*.cs'), (Join-Path $probe '*.csproj') $out -Force
        & dotnet build (Join-Path $out 'FastNodes.LoadProbe.csproj') -c Release -nologo -v q "/p:Tree=$src"
        if ($LASTEXITCODE -ne 0)
        {
            throw "probe build failed for $c"
        }
    }
}

switch ($PSCmdlet.ParameterSetName)
{
    'Build'
    {
        Invoke-Build
    }
    'Status'
    {
        Invoke-Status
    }
    'Stop'
    {
        Invoke-Stop
    }
    'Summary'
    {
        Invoke-Summary
        Get-Content $SummaryFile
    }
    'Run'
    {
        Invoke-Run
    }
    'Start'
    {
        if (-not (Test-MutexFree))
        {
            Write-Host 'Refusing to start: a bench runner is already running.'
            Show-Holder
            exit 2
        }
        $blockers = @(Get-Blockers)
        if ($blockers.Count -gt 0)
        {
            Write-Host 'Refusing to start: these processes are running (Playground is never killed; wait for V):'
            $blockers | Format-Table -AutoSize | Out-String | Write-Host
            exit 3
        }
        New-Item -ItemType Directory $Root -Force | Out-Null
        $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Run -Root `"$Root`" -Commits $($Commits -join ',') -Repeats $Repeats -BigRepeats $BigRepeats"
        # powershell -File keeps single quotes, so pass these bare (they hold no spaces) and only when set.
        if ($BigExtra.Count -gt 0)
        {
            $argList += " -BigExtra $($BigExtra -join ',')"
        }
        if ($Only.Count -gt 0)
        {
            $argList += " -Only $($Only -join ',')"
        }
        # Created through WMI so the runner is not a child of this shell and survives its exit.
        $r = Invoke-CimMethod Win32_Process -MethodName Create -Arguments @{ CommandLine = "powershell.exe -WindowStyle Hidden $argList" }
        Write-Host "Started runner PID $($r.ProcessId) (rc $($r.ReturnValue)). Poll with: scripts\bench.ps1 -Status"
    }
}
