<#
.SYNOPSIS
  Read-only diagnostic. Finds which programs on this Windows PC act as UI Automation (UIA) clients.

.DESCRIPTION
  Collects, without changing anything on the system:
    1. Processes with UIA or MSAA modules loaded (UIAutomationCore, UIAutomationClient*, oleacc,
       UIAutomationProvider, Microsoft.UI.UIAutomation, FlaUI and similar). Access-denied processes are listed.
    2. Running programs known to be UIA or assistive clients, cross-checked with the module list.
    3. Accessibility settings (HKCU), the AT "Configuration" value and SPI_GETSCREENREADER.
    4. Tablet, touch keyboard and handwriting services, and registered assistive technologies (ATs).
    5. Application event log and WER reports from the last 14 days that mention UIA, AutomationPeer,
       .NET Runtime crashes, or wpfgfx.
    6. A live probe. A child powershell.exe -STA opens a small WPF window with 2000 TextBlocks, times
       Show -> Loaded -> ContentRendered, and reads AutomationPeer.ListenerExists for every AutomationEvents
       value. It registers no UIA handlers. A true flag means some other process subscribed to UIA events.
    7. With -Bisect: you close candidate programs yourself, one at a time, and press Enter to re-probe.
       The script records which closure turned the listener flags off or cut the load time.
       It never closes anything itself.

  Writes uia-diag-<machine>-<timestamp>\ (summary.md, modules.csv, known-clients.csv, events.csv,
  probe.json, and bisect.csv with -Bisect) plus a .zip of that folder. Your user name in paths is replaced with
  %USERNAME% so the output can be shared.
  Works in Windows PowerShell 5.1 and PowerShell 7. Admin rights are not needed. An elevated run can read
  modules of more processes and the machine-wide WER folder.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File uia-diagnose.ps1
  powershell -ExecutionPolicy Bypass -File uia-diagnose.ps1 -Bisect
  pwsh -File uia-diagnose.ps1 -OutDir C:\temp -Days 30
  powershell -ExecutionPolicy Bypass -File uia-diagnose.ps1 -SkipProbe -SkipSignatures
  powershell -ExecutionPolicy Bypass -File uia-diagnose.ps1 -SelfTest

  -SelfTest checks the row helpers (combine, count, CSV, Markdown, probe.json, probe views, bisect
  comparison) with zero, one and many rows, then exits. It reads nothing from the system and only writes
  and deletes its own temp files. It also runs on Linux or macOS pwsh. Exit code 0 means all checks passed.

  If the probe fails, the error text from the child process (its stderr, stdout and last stage) is in
  the console, in summary.md and in probe.json.
#>
[CmdletBinding()]
param(
    [string]$OutDir = (Get-Location).Path,
    [int]$Days = 14,
    [int]$ProbeElements = 2000,
    [switch]$Bisect,
    [switch]$SkipProbe,
    [switch]$SkipSignatures,
    [switch]$SelfTest,
    [switch]$ProbeOnly,
    [string]$ProbeOut
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Continue'
$Inv = [System.Globalization.CultureInfo]::InvariantCulture
[System.Threading.Thread]::CurrentThread.CurrentCulture = $Inv
[System.Threading.Thread]::CurrentThread.CurrentUICulture = $Inv

$KeyEvents = @('StructureChanged', 'PropertyChanged', 'AutomationFocusChanged')

function Format-Num([double]$Value) { $Value.ToString('0.0', $Inv) }

# ---------------------------------------------------------------- probe (runs in a child STA process)

function Get-ListenerFlag {
    $flags = [ordered]@{}
    foreach ($e in [Enum]::GetValues([System.Windows.Automation.Peers.AutomationEvents])) {
        $flags[$e.ToString()] = [System.Windows.Automation.Peers.AutomationPeer]::ListenerExists($e)
    }
    $flags
}

function Measure-ProbeWindow([int]$Count, [int]$SettleMs) {
    $st = @{
        Sw = New-Object System.Diagnostics.Stopwatch
        BuildMs = 0.0; LoadedMs = $null; RenderedMs = $null; TimedOut = $false
        FlagsLoaded = $null; FlagsRendered = $null; FlagsSettled = $null
        Frame = New-Object System.Windows.Threading.DispatcherFrame
        Window = $null; Settle = $null; Timeout = $null
    }
    $script:ProbeState = $st

    $build = [System.Diagnostics.Stopwatch]::StartNew()
    $w = New-Object System.Windows.Window
    $w.Title = 'uia-diagnose probe (closes itself)'
    $w.Width = 420; $w.Height = 640
    $panel = New-Object System.Windows.Controls.StackPanel
    for ($i = 0; $i -lt $Count; $i++) {
        $tb = New-Object System.Windows.Controls.TextBlock
        $tb.Text = 'Probe item ' + $i.ToString($Inv)
        [void]$panel.Children.Add($tb)
    }
    $scroll = New-Object System.Windows.Controls.ScrollViewer
    $scroll.Content = $panel
    $w.Content = $scroll
    $st.BuildMs = $build.Elapsed.TotalMilliseconds
    $st.Window = $w

    $st.Settle = New-Object System.Windows.Threading.DispatcherTimer
    $st.Settle.Interval = [TimeSpan]::FromMilliseconds($SettleMs)
    $st.Settle.add_Tick({
        $s = $script:ProbeState
        $s.Settle.Stop(); $s.Timeout.Stop()
        $s.FlagsSettled = Get-ListenerFlag
        $s.Window.Close()
        $s.Frame.Continue = $false
    })
    $st.Timeout = New-Object System.Windows.Threading.DispatcherTimer
    $st.Timeout.Interval = [TimeSpan]::FromSeconds(30)
    $st.Timeout.add_Tick({
        $s = $script:ProbeState
        $s.Timeout.Stop(); $s.Settle.Stop()
        $s.TimedOut = $true
        $s.FlagsSettled = Get-ListenerFlag
        $s.Window.Close()
        $s.Frame.Continue = $false
    })
    $w.add_Loaded({
        $s = $script:ProbeState
        $s.LoadedMs = $s.Sw.Elapsed.TotalMilliseconds
        $s.FlagsLoaded = Get-ListenerFlag
    })
    $w.add_ContentRendered({
        $s = $script:ProbeState
        $s.RenderedMs = $s.Sw.Elapsed.TotalMilliseconds
        $s.FlagsRendered = Get-ListenerFlag
        $s.Settle.Start()
    })

    $st.Timeout.Start()
    $st.Sw.Start()
    $w.Show()
    [System.Windows.Threading.Dispatcher]::PushFrame($st.Frame)

    [ordered]@{
        BuildMs        = [Math]::Round($st.BuildMs, 1)
        ShowToLoadedMs = if ($null -ne $st.LoadedMs) { [Math]::Round($st.LoadedMs, 1) } else { $null }
        ShowToRenderedMs = if ($null -ne $st.RenderedMs) { [Math]::Round($st.RenderedMs, 1) } else { $null }
        TimedOut       = $st.TimedOut
        FlagsAtLoaded  = $st.FlagsLoaded
        FlagsAtRendered = $st.FlagsRendered
        FlagsAfterSettle = $st.FlagsSettled
    }
}

function Invoke-ProbeInProcess([int]$Count, [string]$SaveTo) {
    $result = [ordered]@{
        Time = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss', $Inv)
        ProcessId = $PID
        PSVersion = $PSVersionTable.PSVersion.ToString()
        Clr = [Environment]::Version.ToString()
        Is64Bit = [Environment]::Is64BitProcess
        Apartment = [System.Threading.Thread]::CurrentThread.GetApartmentState().ToString()
        Elements = $Count
        UiaClientsAreListeningBeforeWpf = $null; UiaClientsAreListeningAfter = $null; UiaCoreError = $null
        ClientsAreListeningBefore = $null; ClientsAreListeningAfter = $null
        FlagsBeforeWindow = $null; Cold = $null; Warm = $null
        Stage = 'start'; Error = $null; ErrorDetail = $null
    }
    try {
        # Control without WPF: UIAutomationCore's own answer, read before any WPF assembly is loaded.
        Write-ProbeStage $result 'UiaClientsAreListening (no WPF)' $SaveTo
        try { $result.UiaClientsAreListeningBeforeWpf = Get-UiaCoreListening } catch { $result.UiaCoreError = $_.Exception.Message }
        foreach ($asm in @('WindowsBase', 'PresentationCore', 'PresentationFramework', 'UIAutomationProvider')) {
            Write-ProbeStage $result ('load ' + $asm) $SaveTo
            Add-Type -AssemblyName $asm
        }
        Write-ProbeStage $result 'flags before window' $SaveTo
        $result.ClientsAreListeningBefore = [System.Windows.Automation.Provider.AutomationInteropProvider]::ClientsAreListening
        $result.FlagsBeforeWindow = Get-ListenerFlag
        Write-ProbeStage $result 'cold window' $SaveTo
        $result.Cold = Measure-ProbeWindow -Count $Count -SettleMs 2000
        Write-ProbeStage $result 'warm window' $SaveTo
        $result.Warm = Measure-ProbeWindow -Count $Count -SettleMs 2000
        $result.ClientsAreListeningAfter = [System.Windows.Automation.Provider.AutomationInteropProvider]::ClientsAreListening
        if ($null -eq $result.UiaCoreError) { $result.UiaClientsAreListeningAfter = Get-UiaCoreListening }
        Write-ProbeStage $result 'done' $SaveTo
    } catch {
        $result.Error = 'at stage "' + $result.Stage + '": ' + $_.Exception.Message
        $result.ErrorDetail = Get-ErrorDetail $_
        Save-ProbeResult $result $SaveTo
    }
    $result
}

# Win32 UiaClientsAreListening() from UIAutomationCore.dll via P/Invoke. True when any UIA client has
# registered for events anywhere on the desktop.
function Get-UiaCoreListening {
    if (-not ('UiaDiagCore' -as [type])) {
        Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class UiaDiagCore { [DllImport("UIAutomationCore.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool UiaClientsAreListening(); }'
    }
    ('UiaDiagCore' -as [type])::UiaClientsAreListening()
}

# Full text of an error record: exception chain, script position and stack. Used for the probe report.
function Get-ErrorDetail($ErrorRecord) {
    $parts = @($ErrorRecord.Exception.ToString())
    if ($ErrorRecord.InvocationInfo) { $parts += $ErrorRecord.InvocationInfo.PositionMessage }
    if ($ErrorRecord.ScriptStackTrace) { $parts += $ErrorRecord.ScriptStackTrace }
    $parts -join "`n"
}

# The probe saves its JSON after every stage. If the child dies hard, the parent still sees the last stage.
function Save-ProbeResult($Result, [string]$Path) {
    if (-not $Path) { return }
    [System.IO.File]::WriteAllText($Path, (ConvertTo-Json -InputObject $Result -Depth 6), [System.Text.UTF8Encoding]::new($false))
}
function Write-ProbeStage($Result, [string]$Stage, [string]$Path) {
    $Result.Stage = $Stage
    [Console]::Out.WriteLine('probe-stage: ' + $Stage)
    Save-ProbeResult $Result $Path
}

# Body of the child probe process. Returns its exit code. Any error that escapes still ends up in the
# JSON and on stderr.
function Invoke-ProbeMain([int]$Count, [string]$OutPath) {
    $r = $null
    try {
        $r = Invoke-ProbeInProcess -Count $Count -SaveTo $OutPath
        if (-not $OutPath) { ConvertTo-Json -InputObject $r -Depth 6 }
    } catch {
        [Console]::Error.WriteLine('probe failed: ' + (Get-ErrorDetail $_))
        if ($OutPath) {
            $fail = [ordered]@{ Stage = 'probe wrapper'; Error = $_.Exception.Message; ErrorDetail = (Get-ErrorDetail $_) }
            try { Save-ProbeResult $fail $OutPath } catch { [Console]::Error.WriteLine('could not write ' + $OutPath + ': ' + $_.Exception.Message) }
        }
        return 3
    }
    if ($r.Error) { [Console]::Error.WriteLine('probe error: ' + $r.Error) }
    return 0
}

# Functions the child probe needs. Get-ProbeCommand copies their source into the child's command text.
$ProbeFunctions = @('Get-ListenerFlag', 'Measure-ProbeWindow', 'Get-UiaCoreListening', 'Invoke-ProbeInProcess', 'Get-ErrorDetail', 'Save-ProbeResult', 'Write-ProbeStage', 'Invoke-ProbeMain')
$MaxCommandLine = 32000   # CreateProcess allows 32767 characters in total

# The child probe as one -EncodedCommand (UTF-16LE base64). The child loads no script file, so the
# execution policy, Mark of the Web and the AuthorizationManager are not involved.
function Get-ProbeCommand([int]$Count, [string]$OutPath) {
    $body = [System.Collections.Generic.List[string]]::new()
    $body.Add('Set-StrictMode -Version 2')
    $body.Add('$Inv = [System.Globalization.CultureInfo]::InvariantCulture')
    $body.Add('[System.Threading.Thread]::CurrentThread.CurrentCulture = $Inv')
    $body.Add('[System.Threading.Thread]::CurrentThread.CurrentUICulture = $Inv')
    foreach ($name in $ProbeFunctions) {
        $src = (Get-Command $name -CommandType Function).ScriptBlock.Ast.Extent.Text
        foreach ($line in ($src -split "`r?`n")) {
            $t = $line.Trim()
            if ($t -and -not $t.StartsWith('#')) { $body.Add($t) }
        }
    }
    $body.Add('exit (Invoke-ProbeMain -Count ' + $Count.ToString($Inv) + ' -OutPath ''' + $OutPath.Replace("'", "''") + ''')')
    $text = $body.ToArray() -join "`n"
    $encoded = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($text))
    [pscustomobject]@{ Text = $text; Arguments = '-NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -EncodedCommand ' + $encoded }
}

if ($ProbeOnly) { exit (Invoke-ProbeMain -Count $ProbeElements -OutPath $ProbeOut) }

# ---------------------------------------------------------------- main run helpers

# Row collections. Build them with [List[object]]::new(), never New-Object: New-Object wraps the list in a
# PSObject, and @() over a wrapped list throws "Argument types do not match" (PowerShell issue #27558,
# seen in 5.1.26100). Read rows back only through ConvertTo-RowArray or Join-RowArray, which enumerate with
# foreach and always return a plain object[] (zero, one or many rows).
function ConvertTo-RowArray($InputObject) {
    $out = [System.Collections.Generic.List[object]]::new()
    if ($null -ne $InputObject) {
        if ($InputObject -is [System.Collections.IEnumerable] -and $InputObject -isnot [string] -and $InputObject -isnot [System.Collections.IDictionary]) {
            foreach ($item in $InputObject) { if ($null -ne $item) { $out.Add($item) } }
        } else { $out.Add($InputObject) }
    }
    return ,$out.ToArray()
}
# Join-RowArray $a $b $c: rows of all arguments in order, as one object[].
function Join-RowArray {
    $out = [System.Collections.Generic.List[object]]::new()
    foreach ($part in $args) { $out.AddRange((ConvertTo-RowArray $part)) }
    return ,$out.ToArray()
}

$Notes = [System.Collections.Generic.List[string]]::new()
function Add-Note([string]$Text) { $Notes.Add($Text); Write-Verbose $Text }

$UserName = $env:USERNAME
function Protect-Text([string]$Text) {
    if ([string]::IsNullOrEmpty($Text) -or [string]::IsNullOrEmpty($UserName)) { return $Text }
    $u = [regex]::Escape($UserName)
    $t = [regex]::Replace($Text, '(?i)(?<=[\\/])' + $u + '(?=[\\/"'';,\s]|$)', '%USERNAME%')
    if ($env:USERDOMAIN) { $t = [regex]::Replace($t, '(?i)' + [regex]::Escape($env:USERDOMAIN) + '\\' + $u + '\b', $env:USERDOMAIN + '\%USERNAME%') }
    if ($UserName.Length -ge 4) { $t = [regex]::Replace($t, '(?i)\b' + $u + '\b', '%USERNAME%') }
    $t
}

$Utf8Bom = New-Object System.Text.UTF8Encoding($true)
function Write-OutFile([string]$Path, [string[]]$Lines) {
    $text = (($Lines | ForEach-Object { Protect-Text $_ }) -join "`r`n") + "`r`n"
    [System.IO.File]::WriteAllText($Path, $text, $Utf8Bom)
}
function Write-Csv([string]$Path, $Rows) {
    $arr = ConvertTo-RowArray $Rows
    if ($arr.Count -eq 0) { Write-OutFile $Path @('(no rows)'); return }
    Write-OutFile $Path ([string[]]($arr | ConvertTo-Csv -NoTypeInformation))
}
function ConvertTo-MdCell($Value) {
    if ($null -eq $Value) { return '' }
    ([string]$Value -replace '\|', '\|' -replace '[\r\n]+', ' ')
}
function ConvertTo-MdTable($Rows, [string[]]$Columns) {
    $out = [System.Collections.Generic.List[string]]::new()
    $out.Add('| ' + ($Columns -join ' | ') + ' |')
    $out.Add('|' + (($Columns | ForEach-Object { '---' }) -join '|') + '|')
    foreach ($r in (ConvertTo-RowArray $Rows)) {
        $out.Add('| ' + (($Columns | ForEach-Object { ConvertTo-MdCell $r.$_ }) -join ' | ') + ' |')
    }
    return ,$out.ToArray()
}
function Get-Trimmed([string]$Text, [int]$Max) {
    if (-not $Text) { return '' }
    $t = ($Text -replace '\s+', ' ').Trim()
    if ($t.Length -gt $Max) { $t.Substring(0, $Max) + '...' } else { $t }
}
function Write-Section([string]$Title) { Write-Host ''; Write-Host ('== ' + $Title) -ForegroundColor Cyan }

function Get-ProbeView($Probe) {
    $childOut = $null
    if ($Probe.PSObject.Properties['ChildOutput']) { $childOut = $Probe.ChildOutput }
    $view = [ordered]@{ Label = $Probe.Label; Ok = $false; KeyOn = @(); AnyOn = @(); ColdMs = $null; WarmMs = $null; ClientsListening = $null; UiaCoreNoWpf = $null; Error = $Probe.Error; ChildOutput = $childOut }
    $d = $Probe.Data
    if (-not $d -or -not $d.PSObject.Properties['Warm'] -or -not $d.Warm) { return [pscustomobject]$view }
    $flags = $d.Warm.FlagsAfterSettle
    $on = @()
    if ($flags) { $on = ConvertTo-RowArray ($flags.PSObject.Properties | Where-Object { $_.Value -eq $true } | ForEach-Object { $_.Name }) }
    $view.Ok = $true
    $view.AnyOn = $on
    $view.KeyOn = ConvertTo-RowArray ($on | Where-Object { $KeyEvents -contains $_ })
    if ($d.PSObject.Properties['Cold'] -and $d.Cold) { $view.ColdMs = $d.Cold.ShowToRenderedMs }
    $view.WarmMs = $d.Warm.ShowToRenderedMs
    if ($d.PSObject.Properties['ClientsAreListeningAfter']) { $view.ClientsListening = $d.ClientsAreListeningAfter }
    if ($d.PSObject.Properties['UiaClientsAreListeningBeforeWpf']) {
        $view.UiaCoreNoWpf = $d.UiaClientsAreListeningBeforeWpf
        if ($null -eq $view.UiaCoreNoWpf -and $d.PSObject.Properties['UiaCoreError'] -and $d.UiaCoreError) { $view.UiaCoreNoWpf = 'error: ' + $d.UiaCoreError }
    }
    [pscustomobject]$view
}
function Format-ProbeView($v) {
    if (-not $v.Ok) { return 'probe failed: ' + $v.Error + $(if ($v.ChildOutput) { ' | ' + $v.ChildOutput } else { '' }) }
    'listener flags on: ' + $(if ($v.AnyOn.Count) { $v.AnyOn -join ', ' } else { 'none' }) +
    '. ClientsAreListening: ' + $v.ClientsListening +
    $(if ($null -ne $v.UiaCoreNoWpf) { '. UiaClientsAreListening() before WPF: ' + $v.UiaCoreNoWpf } else { '' }) +
    '. Show->ContentRendered cold ' + (Format-Num $v.ColdMs) + ' ms, warm ' + (Format-Num $v.WarmMs) + ' ms.'
}
# Compare two probe views: did the listener flags turn off, or did the warm load time drop clearly?
function Compare-ProbeView($Prev, $Cur) {
    $prevKey = (ConvertTo-RowArray $Prev.KeyOn).Count; $curKey = (ConvertTo-RowArray $Cur.KeyOn).Count
    $prevAny = (ConvertTo-RowArray $Prev.AnyOn).Count; $curAny = (ConvertTo-RowArray $Cur.AnyOn).Count
    $flagOff = [bool]($Cur.Ok -and $prevKey -gt 0 -and $curKey -lt $prevKey)
    $anyOff = [bool]($Cur.Ok -and $prevAny -gt 0 -and $curAny -eq 0)
    $faster = [bool]($Cur.Ok -and $Prev.WarmMs -and $Cur.WarmMs -and ($Cur.WarmMs -lt 0.8 * $Prev.WarmMs) -and (($Prev.WarmMs - $Cur.WarmMs) -gt 30))
    [pscustomobject]@{ FlagsTurnedOff = ($flagOff -or $anyOff); LoadTimeCut = $faster }
}

# Event rows -> all rows, UIA-related rows, per-provider totals and top crashing apps. Every field is an object[].
function Get-EventDigest($Rows) {
    $all = ConvertTo-RowArray $Rows
    $uia = ConvertTo-RowArray ($all | Where-Object { $_.UiaRelated })
    $byProvider = ConvertTo-RowArray ($all | Group-Object Provider | Sort-Object Count -Descending | ForEach-Object {
        [pscustomobject]@{ Provider = $_.Name; Total = $_.Count; UiaRelated = (ConvertTo-RowArray ($_.Group | Where-Object { $_.UiaRelated })).Count }
    })
    $top = ConvertTo-RowArray ($uia | Where-Object { $_.App } | Group-Object App | Sort-Object Count -Descending | Select-Object -First 10 | ForEach-Object {
        $latest = ConvertTo-RowArray ($_.Group | Sort-Object Time -Descending)
        [pscustomobject]@{ App = $_.Name; Count = $_.Count; Modules = ((ConvertTo-RowArray ($_.Group | ForEach-Object { $_.Module } | Where-Object { $_ })) | Select-Object -Unique) -join ', '; Last = $latest[0].Time }
    })
    [pscustomobject]@{ All = $all; Uia = $uia; ByProvider = $byProvider; TopApps = $top }
}

# Rows of the accessibility.csv: settings rows plus one row per registered AT.
function Get-AccessibilityRow($AccRows, $AtRows) {
    $at = [System.Collections.Generic.List[object]]::new()
    foreach ($a in (ConvertTo-RowArray $AtRows)) { $at.Add([pscustomobject]@{ Area = 'Registered AT'; Name = $a.Id; Value = [string]$a.ATExe + ' running=' + $a.Running }) }
    Join-RowArray $AccRows $at
}

# Text of probe.json: always a JSON array, also for zero or one probe.
function ConvertTo-ProbeJson($Probes) {
    $arr = ConvertTo-RowArray $Probes
    if ($arr.Count -eq 0) { return '[]' }
    $json = ConvertTo-Json -InputObject $arr -Depth 8
    if ($arr.Count -eq 1 -and $json.TrimStart()[0] -ne '[') { $json = '[' + $json + ']' }
    $json
}

# Probe launch. Called from section 6 and section 7.

function Get-FileTail([string]$Path, [int]$Max) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $t = ([System.IO.File]::ReadAllText($Path)).Trim()
    if ($t.Length -gt $Max) { $t = '...' + $t.Substring($t.Length - $Max) }
    $t
}

function Invoke-Probe([string]$Label) {
    $base = Join-Path ([System.IO.Path]::GetTempPath()) ('uia-probe-' + [guid]::NewGuid().ToString('N'))
    $tmp = $base + '.json'; $outLog = $base + '.out.txt'; $errLog = $base + '.err.txt'
    $winPs = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $exe = if (Test-Path -LiteralPath $winPs) { $winPs } else { (Get-Process -Id $PID).Path }
    $argLine = (Get-ProbeCommand -Count $ProbeElements -OutPath $tmp).Arguments
    $result = [ordered]@{ Label = $Label; Host = $exe; ChildPid = $null; ExitCode = $null; Data = $null; Error = $null; ChildOutput = $null }
    try {
        if (($exe.Length + 3 + $argLine.Length) -gt $MaxCommandLine) { throw ('probe command line is ' + $argLine.Length + ' characters, over the Windows limit') }
        # -NoNewWindow: the child shares this console, so its stdout and stderr can be redirected to files,
        # and no minimized console start-up state is passed on to the probe window.
        $proc = Start-Process -FilePath $exe -ArgumentList $argLine -PassThru -NoNewWindow -RedirectStandardOutput $outLog -RedirectStandardError $errLog
        $null = $proc.Handle   # keeps the process handle so ExitCode is readable after exit
        [void]$SelfPids.Add($proc.Id)
        $result.ChildPid = $proc.Id
        if (-not $proc.WaitForExit(120000)) {
            $result.Error = 'probe did not finish in 120 s (left running, not killed)'
        } else {
            $proc.WaitForExit()
            $result.ExitCode = $proc.ExitCode
        }
        if (Test-Path -LiteralPath $tmp) {
            $result.Data = Get-Content -LiteralPath $tmp -Raw | ConvertFrom-Json
            if (-not $result.Error -and $result.Data.PSObject.Properties['Error'] -and $result.Data.Error) { $result.Error = [string]$result.Data.Error }
            if (-not $result.Error -and $result.Data.PSObject.Properties['Stage'] -and $result.Data.Stage -ne 'done') { $result.Error = 'probe stopped at stage "' + $result.Data.Stage + '" (exit code ' + $result.ExitCode + ')' }
        } elseif (-not $result.Error) {
            $result.Error = 'probe wrote no output (exit code ' + $result.ExitCode + ')'
        }
        if ($result.Error) {
            $parts = @()
            $e = Get-FileTail $errLog 1500
            $o = Get-FileTail $outLog 600
            if ($e) { $parts += 'stderr: ' + $e }
            if ($o) { $parts += 'stdout: ' + $o }
            if ($result.Data -and $result.Data.PSObject.Properties['ErrorDetail'] -and $result.Data.ErrorDetail) { $parts += 'detail: ' + (Get-Trimmed ([string]$result.Data.ErrorDetail) 1500) }
            if (-not $parts.Count) { $parts += 'the child printed nothing' }
            $result.ChildOutput = Get-Trimmed ($parts -join ' | ') 3000
        }
    } catch {
        $result.Error = 'could not start the probe: ' + $_.Exception.Message
    } finally {
        foreach ($f in @($tmp, $outLog, $errLog)) { Remove-Item -LiteralPath $f -ErrorAction SilentlyContinue }
    }
    [pscustomobject]$result
}

# Runs the probe in a child process. If the child never got as far as its first stage (no JSON at all, so
# powershell.exe could not start the script), and this thread is STA, run the same probe in this process.
# Bisect steps pass -NoFallback: once WPF in a process has seen UIA listeners its flags can stay on, so an
# in-process probe cannot show a closure turning them off.
function Invoke-ProbeWithFallback([string]$Label, [switch]$NoFallback) {
    $p = Invoke-Probe $Label
    if ($p.Data -or -not $p.Error) { return $p }
    if ($NoFallback) {
        Write-Host ('The child probe failed for ' + $Label + '. No in-process fallback during bisect: WPF listener flags can stay on inside one process, so the result would be wrong. This step does not count.') -ForegroundColor Yellow
        return $p
    }
    $Probes.Add($p)
    Write-Host (Format-ProbeView (Get-ProbeView $p)) -ForegroundColor Yellow
    if ([System.Threading.Thread]::CurrentThread.GetApartmentState() -ne [System.Threading.ApartmentState]::STA) {
        Add-Note 'Probe fallback skipped: this PowerShell thread is not STA.'
        return $p
    }
    Write-Host 'The child probe never started. Running the probe inside this PowerShell process instead.'
    $data = Invoke-ProbeInProcess -Count $ProbeElements
    $err = $data.Error
    if (-not $err -and $data.Stage -ne 'done') { $err = 'in-process probe stopped at stage "' + $data.Stage + '"' }
    $detail = $null
    if ($data.ErrorDetail) { $detail = 'detail: ' + (Get-Trimmed ([string]$data.ErrorDetail) 1500) }
    [pscustomobject]@{ Label = $Label + ' (in-process fallback)'; Host = 'this process'; ChildPid = $PID; ExitCode = $null; Data = (ConvertTo-Json -InputObject $data -Depth 6 | ConvertFrom-Json); Error = $err; ChildOutput = $detail }
}

# ---------------------------------------------------------------- self-test (no system reads)

function Invoke-SelfTest {
    $script:StPass = 0; $script:StFail = 0
    function Test-That([string]$Name, [bool]$Ok, [string]$Got) {
        if ($Ok) { $script:StPass++; Write-Host ('PASS ' + $Name) }
        else { $script:StFail++; Write-Host ('FAIL ' + $Name + '  got: ' + $Got) -ForegroundColor Red }
    }
    # Any error inside a check stops that group and counts as a failure; nothing is skipped silently.
    $ErrorActionPreference = 'Stop'
    $tmpDir = Join-Path ([System.IO.Path]::GetTempPath()) ('uia-selftest-' + [guid]::NewGuid().ToString('N'))
    [void][System.IO.Directory]::CreateDirectory($tmpDir)
    try {
        foreach ($n in @(0, 1, 3)) {
          $tag = '[' + $n + ' rows] '
          try {
            $plain = [System.Collections.Generic.List[object]]::new()
            $wrapped = New-Object System.Collections.Generic.List[object]
            $ev = [System.Collections.Generic.List[object]]::new()
            $wer = [System.Collections.Generic.List[object]]::new()
            $acc = [System.Collections.Generic.List[object]]::new()
            $ats = [System.Collections.Generic.List[object]]::new()
            $probes = [System.Collections.Generic.List[object]]::new()
            for ($i = 0; $i -lt $n; $i++) {
                $row = [pscustomobject]@{ A = $i; B = 'x|y' }
                $plain.Add($row); $wrapped.Add($row)
                $ev.Add([pscustomobject]@{ Time = '2026-10-0' + ($i + 1); Provider = 'Application Error'; Id = 1000; App = 'app' + $i + '.exe'; Module = 'UIAutomationCore.dll'; UiaRelated = ($i -ne 1); Message = 'm' })
                $wer.Add([pscustomobject]@{ Time = '2026-10-1' + $i; Provider = 'WER file'; Id = 0; App = 'wer.exe'; Module = ''; UiaRelated = $false; Message = 'w' })
                $acc.Add([pscustomobject]@{ Area = 'HKCU'; Name = 'k' + $i; Value = 'v' })
                $ats.Add([pscustomobject]@{ Id = 'at' + $i; ATExe = 'at.exe'; Running = $false; Description = 'd' })
                $probes.Add([pscustomobject]@{ Label = 'p' + $i; Host = 'x'; ChildPid = 1; Data = $null; Error = 'e'; ChildOutput = $null })
            }
            Test-That ($tag + 'ConvertTo-RowArray plain list') ((ConvertTo-RowArray $plain).Count -eq $n) ((ConvertTo-RowArray $plain).Count)
            Test-That ($tag + 'ConvertTo-RowArray New-Object (PSObject-wrapped) list') ((ConvertTo-RowArray $wrapped).Count -eq $n) ((ConvertTo-RowArray $wrapped).Count)
            Test-That ($tag + 'ConvertTo-RowArray returns object[]') ((ConvertTo-RowArray $plain) -is [object[]]) ((ConvertTo-RowArray $plain).GetType().Name)
            Test-That ($tag + 'ConvertTo-RowArray of a pipeline') ((ConvertTo-RowArray ($plain | Where-Object { $true })).Count -eq $n) ''
            Test-That ($tag + 'Join-RowArray events + WER') ((Join-RowArray $ev $wer).Count -eq 2 * $n) ((Join-RowArray $ev $wer).Count)
            Test-That ($tag + 'Join-RowArray wrapped + plain + null') ((Join-RowArray $wrapped $plain $null).Count -eq 2 * $n) ''
            $d = Get-EventDigest (Join-RowArray $ev $wer)
            $uiaWant = @(0..($n - 1) | Where-Object { $n -gt 0 -and $_ -ne 1 }).Count
            Test-That ($tag + 'event digest all') ($d.All.Count -eq 2 * $n) ($d.All.Count)
            Test-That ($tag + 'event digest UIA-related') ($d.Uia.Count -eq $uiaWant) ($d.Uia.Count)
            Test-That ($tag + 'event digest providers') ($d.ByProvider.Count -eq [Math]::Min($n, 1) * 2) ($d.ByProvider.Count)
            Test-That ($tag + 'event digest top apps') ($d.TopApps.Count -eq $uiaWant) ($d.TopApps.Count)
            $accRows = Get-AccessibilityRow $acc $ats
            Test-That ($tag + 'accessibility + ATs') ((ConvertTo-RowArray $accRows).Count -eq 2 * $n) ((ConvertTo-RowArray $accRows).Count)
            $csv = Join-Path $tmpDir ('t' + $n + '.csv')
            Write-Csv $csv $wrapped
            $lines = [System.IO.File]::ReadAllLines($csv)
            $want = if ($n -eq 0) { 1 } else { $n + 1 }
            Test-That ($tag + 'Write-Csv line count') ($lines.Count -eq $want) ($lines.Count)
            $md = ConvertTo-MdTable $wrapped @('A', 'B')
            Test-That ($tag + 'ConvertTo-MdTable line count') ($md.Count -eq $n + 2) ($md.Count)
            $json = ConvertTo-ProbeJson $probes
            $back = ConvertTo-RowArray ($json | ConvertFrom-Json)
            Test-That ($tag + 'probe.json is an array') ($json.TrimStart().StartsWith('[')) ($json.Substring(0, [Math]::Min(20, $json.Length)))
            Test-That ($tag + 'probe.json round trip') ($back.Count -eq $n) ($back.Count)
            $views = ConvertTo-RowArray ($probes | ForEach-Object { Get-ProbeView $_ })
            Test-That ($tag + 'probe views') ($views.Count -eq $n) ($views.Count)
          } catch { Test-That ($tag + 'no error in this group') $false ($_.Exception.Message + ' ' + $_.InvocationInfo.PositionMessage) }
        }
        $okProbe = [pscustomobject]@{ Label = 'ok'; Error = $null; ChildOutput = $null; Data = ('{"ClientsAreListeningAfter":true,"Cold":{"ShowToRenderedMs":900},"Warm":{"ShowToRenderedMs":800,"FlagsAfterSettle":{"StructureChanged":true,"PropertyChanged":true,"ToolTipOpened":false}}}' | ConvertFrom-Json) }
        $offProbe = [pscustomobject]@{ Label = 'off'; Error = $null; ChildOutput = $null; Data = ('{"ClientsAreListeningAfter":false,"Cold":{"ShowToRenderedMs":300},"Warm":{"ShowToRenderedMs":200,"FlagsAfterSettle":{"StructureChanged":false}}}' | ConvertFrom-Json) }
        $badProbe = [pscustomobject]@{ Label = 'bad'; Error = 'probe exited with code 1'; ChildOutput = 'stderr: boom'; Data = $null }
        $vOk = Get-ProbeView $okProbe; $vOff = Get-ProbeView $offProbe; $vBad = Get-ProbeView $badProbe
        Test-That 'probe view: two key flags on' ($vOk.Ok -and $vOk.KeyOn.Count -eq 2 -and $vOk.AnyOn.Count -eq 2) ($vOk.KeyOn -join ',')
        Test-That 'probe view: one flag on still an array' ((Get-ProbeView ([pscustomobject]@{ Label = 'one'; Error = $null; Data = ('{"Warm":{"ShowToRenderedMs":1,"FlagsAfterSettle":{"StructureChanged":true}}}' | ConvertFrom-Json) })).AnyOn.Count -eq 1) ''
        Test-That 'probe view: no flags on' ($vOff.Ok -and $vOff.AnyOn.Count -eq 0) ($vOff.AnyOn -join ',')
        Test-That 'probe view: failure keeps child output' (-not $vBad.Ok -and (Format-ProbeView $vBad) -match 'boom') (Format-ProbeView $vBad)
        $c1 = Compare-ProbeView $vOk $vOff
        Test-That 'bisect: flags turned off and load time cut' ($c1.FlagsTurnedOff -and $c1.LoadTimeCut) ($c1 | Out-String)
        $c2 = Compare-ProbeView $vOk $vOk
        Test-That 'bisect: no change' (-not $c2.FlagsTurnedOff -and -not $c2.LoadTimeCut) ($c2 | Out-String)
        $c3 = Compare-ProbeView $vOk $vBad
        Test-That 'bisect: failed probe is not a change' (-not $c3.FlagsTurnedOff -and -not $c3.LoadTimeCut) ($c3 | Out-String)
        $bisect = [System.Collections.Generic.List[object]]::new()
        Test-That 'bisect rows: zero confirmed' ((ConvertTo-RowArray ($bisect | Where-Object { $_.FlagsTurnedOff })).Count -eq 0) ''
        $bisect.Add([pscustomobject]@{ Step = 1; FlagsTurnedOff = $true })
        Test-That 'bisect rows: one confirmed' ((ConvertTo-RowArray ($bisect | Where-Object { $_.FlagsTurnedOff })).Count -eq 1) ''
        Test-That 'probe view: shows UiaClientsAreListening control' ((Format-ProbeView (Get-ProbeView ([pscustomobject]@{ Label = 'u'; Error = $null; Data = ('{"UiaClientsAreListeningBeforeWpf":true,"Warm":{"ShowToRenderedMs":1,"FlagsAfterSettle":{}}}' | ConvertFrom-Json) }))) -match 'before WPF: True') ''

        # Child probe command: fits the Windows command line, decodes to the same text, parses, and
        # carries every function the child calls. No script file is involved.
        $odd = 'C:\Users\O''Brien\AppData\Local\Temp\' + ('x' * 180) + '\uia-probe.json'
        $cmd = Get-ProbeCommand -Count 2000 -OutPath $odd
        $decoded = [System.Text.Encoding]::Unicode.GetString([Convert]::FromBase64String(($cmd.Arguments -split ' ')[-1]))
        $perr = $null
        $cast = [System.Management.Automation.Language.Parser]::ParseInput($decoded, [ref]$null, [ref]$perr)
        $defined = ConvertTo-RowArray ($cast.FindAll({ param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true) | ForEach-Object { $_.Name })
        $missing = ConvertTo-RowArray ($ProbeFunctions | Where-Object { $defined -notcontains $_ })
        $strs = ConvertTo-RowArray ($cast.FindAll({ param($a) $a -is [System.Management.Automation.Language.StringConstantExpressionAst] -and $a.Value -eq $odd }, $true))
        Test-That 'probe command: under the command-line limit' ((260 + $cmd.Arguments.Length) -lt $MaxCommandLine) ($cmd.Arguments.Length)
        Test-That 'probe command: -EncodedCommand round trip' ($decoded -eq $cmd.Text) ''
        Test-That 'probe command: parses' ($perr.Count -eq 0) (($perr | ForEach-Object { $_.Message }) -join '; ')
        Test-That 'probe command: has every probe function' ($missing.Count -eq 0) ($missing -join ', ')
        Test-That 'probe command: output path quoted' ($strs.Count -eq 1) ''
        Test-That 'probe command: no script file' ($cmd.Arguments -notmatch '-File' -and $decoded -notmatch 'PSCommandPath') ''

        # Bisect never falls back to an in-process probe. Fake probes shadow the real ones in this scope.
        $Probes = [System.Collections.Generic.List[object]]::new()
        $script:StInProc = 0
        function Invoke-Probe([string]$Label) { [pscustomobject]@{ Label = $Label; Host = 'x'; ChildPid = 1; ExitCode = 1; Data = $null; Error = 'probe wrote no output (exit code 1)'; ChildOutput = 'stderr: AuthorizationManager check failed.' } }
        function Invoke-ProbeInProcess { $script:StInProc++; [ordered]@{ Stage = 'done'; Error = $null; ErrorDetail = $null } }
        $stepOut = ConvertTo-RowArray (Invoke-ProbeWithFallback 'step 1' -NoFallback 6>&1)
        $stepProbe = ConvertTo-RowArray ($stepOut | Where-Object { $_ -is [System.Management.Automation.PSCustomObject] })
        $refusal = ConvertTo-RowArray ($stepOut | Where-Object { [string]$_ -match 'No in-process fallback during bisect' })
        Test-That 'bisect step: no in-process fallback' ($script:StInProc -eq 0 -and $stepProbe.Count -eq 1 -and $stepProbe[0].Label -eq 'step 1' -and $refusal.Count -eq 1) (($stepOut | ForEach-Object { [string]$_ }) -join ' / ')

        $saved = $script:UserName; $script:UserName = 'vasya'
        Test-That 'redaction' ((Protect-Text 'C:\Users\vasya\AppData') -eq 'C:\Users\%USERNAME%\AppData') (Protect-Text 'C:\Users\vasya\AppData')
        $script:UserName = $saved
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($PSCommandPath, [ref]$null, [ref]$null)
        $selfFn = $ast.Find({ param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $a.Name -eq 'Invoke-SelfTest' }, $true)
        $bad = ConvertTo-RowArray ($ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.CommandAst] -and $a.GetCommandName() -eq 'New-Object' -and $a.Extent.Text -match 'Collections\.Generic' }, $true) |
            Where-Object { $_.Extent.StartOffset -lt $selfFn.Extent.StartOffset -or $_.Extent.StartOffset -gt $selfFn.Extent.EndOffset })
        Test-That 'no New-Object generic collections in the script' ($bad.Count -eq 0) (($bad | ForEach-Object { 'line ' + $_.Extent.StartLineNumber }) -join ', ')
    } catch {
        Test-That 'no error in the single-case checks' $false ($_.Exception.Message + ' ' + $_.InvocationInfo.PositionMessage)
    } finally {
        Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host ('Self-test: ' + $script:StPass + ' passed, ' + $script:StFail + ' failed. PowerShell ' + $PSVersionTable.PSVersion + ' ' + $PSVersionTable.PSEdition + '.')
    $script:StFail -eq 0
}

if ($SelfTest) { if (Invoke-SelfTest) { exit 0 } else { exit 1 } }

$IsWin = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT
if (-not $IsWin) { Write-Error 'This script needs Windows.'; exit 2 }


$LanguageMode = $ExecutionContext.SessionState.LanguageMode.ToString()
$IsAdmin = $false
try {
    $IsAdmin = (New-Object System.Security.Principal.WindowsPrincipal([System.Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([System.Security.Principal.WindowsBuiltInRole]::Administrator)
} catch { Add-Note ('Elevation check failed: ' + $_.Exception.Message) }

$Native = $false
if ($LanguageMode -eq 'FullLanguage' -and ('UiaDiagNative' -as [type])) {
    $Native = $true
} elseif ($LanguageMode -eq 'FullLanguage') {
    try {
        Add-Type -ErrorAction Stop -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class UiaDiagNative {
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("psapi.dll", SetLastError = true)]
    static extern bool EnumProcessModulesEx(IntPtr h, [Out] IntPtr[] mods, int cb, out int needed, uint filter);
    [DllImport("psapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetModuleFileNameExW(IntPtr h, IntPtr mod, StringBuilder sb, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder sb, ref int size);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, ref int pv, uint winini);

    public static string ImagePath(int pid) {
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return null;
        try {
            StringBuilder sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        } finally { CloseHandle(h); }
    }

    public static string[] Modules(int pid, out int error) {
        error = 0;
        IntPtr h = OpenProcess(0x0400 | 0x0010, false, pid);
        if (h == IntPtr.Zero) h = OpenProcess(0x1000 | 0x0010, false, pid);
        if (h == IntPtr.Zero) { error = Marshal.GetLastWin32Error(); return null; }
        try {
            IntPtr[] mods = new IntPtr[1024];
            for (int attempt = 0; attempt < 3; attempt++) {
                int needed;
                if (!EnumProcessModulesEx(h, mods, mods.Length * IntPtr.Size, out needed, 3)) {
                    error = Marshal.GetLastWin32Error();
                    return null;
                }
                int n = needed / IntPtr.Size;
                if (n <= mods.Length) {
                    List<string> list = new List<string>(n);
                    StringBuilder sb = new StringBuilder(1024);
                    for (int i = 0; i < n; i++) {
                        sb.Length = 0;
                        if (GetModuleFileNameExW(h, mods[i], sb, sb.Capacity) > 0) list.Add(sb.ToString());
                    }
                    return list.ToArray();
                }
                mods = new IntPtr[n + 64];
            }
            error = 299;
            return null;
        } finally { CloseHandle(h); }
    }

    public static int ScreenReaderFlag() {
        int v = 0;
        return SystemParametersInfoW(0x0046, 0, ref v, 0) ? v : -1;
    }
}
'@
        $Native = $true
    } catch { Add-Note ('Add-Type for native helpers failed, falling back to Process.Modules: ' + $_.Exception.Message) }
} else {
    Add-Note ('PowerShell runs in ' + $LanguageMode + ' (AppLocker/WDAC policy?). Native helpers and the WPF probe are unavailable.')
}

# ---------------------------------------------------------------- domain tables

# Module file name -> how strongly it suggests a UIA client (providers load UIAutomationCore too).
$ModuleSignals = @(
    [pscustomobject]@{ Regex = '^(Interop\.)?UIAutomationClient(SideProviders)?\.dll$'; Weight = 4; Meaning = 'managed UIA client (System.Windows.Automation or COM interop)' }
    [pscustomobject]@{ Regex = '^Microsoft\.UI\.UIAutomation\.dll$'; Weight = 4; Meaning = 'Microsoft.UI.UIAutomation client library' }
    [pscustomobject]@{ Regex = '^(FlaUI\..*|UIAComWrapper|TestStack\.White|Interop\.UIAutomationCore)\.dll$'; Weight = 4; Meaning = 'UIA automation framework' }
    [pscustomobject]@{ Regex = '^UIAutomationCore\.dll$'; Weight = 1; Meaning = 'UIA core (clients and providers both load it)' }
    [pscustomobject]@{ Regex = '^oleacc\.dll$'; Weight = 0.5; Meaning = 'MSAA (very common)' }
    [pscustomobject]@{ Regex = '^UIAutomation(Provider|Types)\.dll$'; Weight = 0; Meaning = 'WPF/WinForms provider side' }
)

$KnownClients = @(
    @('Assistive', 4, 'Narrator', '^Narrator\.exe'),
    @('Assistive', 4, 'Magnifier', '^Magnify\.exe'),
    @('Assistive', 4, 'NVDA', '^nvda'),
    @('Assistive', 4, 'JAWS', '^jfw\.exe|Freedom Scientific'),
    @('Assistive', 4, 'ZoomText', 'ZoomText|^zt\.exe|AiSquared'),
    @('Assistive', 4, 'Voice Access', 'VoiceAccess'),
    @('Assistive', 4, 'Dragon', '^natspeak|Dragon'),
    @('Assistive', 2, 'Speech', '^sapisvr\.exe|SpeechRuntime|Speech Recognition'),
    @('Text input', 2, 'TextInputHost', '^TextInputHost\.exe'),
    @('Text input', 2, 'Touch keyboard / OSK', '^(TabTip|osk)\.exe'),
    @('Text input', 1, 'Keyboard layout switcher', '^(punto|ps64ldr|caramba|keyswitcher)'),
    @('Communication', 2, 'Teams', '^(ms-teams|Teams)\.exe|Microsoft Teams'),
    @('Communication', 2, 'Slack', '^slack\.exe'),
    @('Communication', 2, 'Zoom', '^Zoom\.exe|Zoom Video'),
    @('Communication', 1, 'Discord', '^Discord\.exe'),
    @('Writing aid', 3, 'Grammarly', 'Grammarly'),
    @('Writing aid', 3, 'Text expander', '^(PhraseExpress|espanso|Beeftext|TextExpander)'),
    @('Password manager', 3, '1Password', '1Password'),
    @('Password manager', 3, 'Bitwarden', 'Bitwarden'),
    @('Password manager', 3, 'LastPass', 'LastPass'),
    @('Password manager', 3, 'KeePass', 'KeePass'),
    @('Password manager', 3, 'Dashlane', 'Dashlane'),
    @('Password manager', 3, 'RoboForm/NordPass/Keeper', '^(RoboForm|NordPass|KeeperPasswordManager)'),
    @('Peripheral software', 2, 'Logitech', '^(lghub|logioptions|LogiOverlay|LogiBolt)|Logitech'),
    @('Peripheral software', 2, 'Razer', 'Razer'),
    @('Peripheral software', 2, 'Corsair', '^iCUE|Corsair'),
    @('Peripheral software', 2, 'SteelSeries', 'SteelSeries'),
    @('Peripheral software', 2, 'Wacom', 'Wacom|^WTablet'),
    @('Productivity', 3, 'PowerToys', 'PowerToys'),
    @('Productivity', 3, 'AutoHotkey', 'AutoHotkey|^AHK'),
    @('Productivity', 3, 'Clipboard manager', '^Ditto\.exe|ClipboardFusion|ClipClip|CopyQ|Clipdiary|Clibor|ArsClip'),
    @('Productivity', 3, 'DisplayFusion', 'DisplayFusion'),
    @('Screen recorder', 2, 'OBS', '^obs(64|32)?\.exe|OBS Studio'),
    @('Screen recorder', 2, 'ShareX', 'ShareX'),
    @('Screen recorder', 2, 'Snagit', 'Snagit'),
    @('Screen recorder', 2, 'Bandicam', 'Bandicam|^bdcam'),
    @('Screen recorder', 2, 'Camtasia/Greenshot/Lightshot', 'Camtasia|Greenshot|Lightshot'),
    @('Remote access', 2, 'TeamViewer', 'TeamViewer'),
    @('Remote access', 2, 'AnyDesk', 'AnyDesk'),
    @('Remote access', 2, 'RustDesk', 'RustDesk'),
    @('Remote access', 2, 'Parsec', '^parsec'),
    @('Remote access', 2, 'Splashtop/Chrome Remote Desktop', 'Splashtop|^SRServer|^remoting_host'),
    @('Translator', 3, 'DeepL', 'DeepL'),
    @('Translator', 3, 'QTranslate', 'QTranslate'),
    @('Translator', 3, 'Lingvo/Lingoes', 'Lingvo|Lingoes'),
    @('Windows AI and ink', 2, 'Copilot', 'Copilot'),
    @('Windows AI and ink', 2, 'Windows Ink / pen', '^(WindowsInk|InkWorkspace|PenWorkspace|wisptis)'),
    @('Windows AI and ink', 1, 'Click to Do / Recall', '^(ClickToDo|AIXHost)'),
    @('Automation and testing', 5, 'UiPath', 'UiPath|^UiRobot'),
    @('Automation and testing', 5, 'Power Automate', '^PAD\.|PowerAutomate|Power Automate'),
    @('Automation and testing', 5, 'WinAppDriver', 'WinAppDriver'),
    @('Automation and testing', 5, 'Inspect / AccEvent', '^(inspect|AccEvent)\.exe'),
    @('Automation and testing', 5, 'Accessibility Insights', 'AccessibilityInsights|Accessibility Insights'),
    @('Automation and testing', 5, 'FlaUInspect / Appium / TestComplete / Ranorex', 'FlaUInspect|Appium|^TestComplete|^TestExecute|Ranorex'),
    @('Automation and testing', 2, 'Snoop / Spy++', '^Snoop|^spyxx'),
    @('IDE', 2, 'Visual Studio', '^devenv\.exe'),
    @('IDE', 2, 'VS XAML designer', '^(XDesProc|WpfSurface)'),
    @('IDE', 1, 'VS ServiceHub', '^ServiceHub'),
    @('IDE', 2, 'JetBrains / ReSharper / Rider', 'JetBrains|ReSharper|^rider64'),
    @('IDE', 1, 'dotTrace / dotMemory', 'dotTrace|dotMemory')
) | ForEach-Object { [pscustomobject]@{ Category = $_[0]; Weight = $_[1]; Label = $_[2]; Regex = $_[3] } }

# Shell and browser processes load UIAutomationCore mainly as providers.
$LikelyProviderRegex = '^(explorer|ShellExperienceHost|StartMenuExperienceHost|SearchHost|SearchApp|dwm|ApplicationFrameHost|SystemSettings|LockApp|ShellHost|Widgets|WidgetBoard|msedgewebview2|msedge|chrome|firefox|ctfmon|sihost|taskhostw|RuntimeBroker)$'

# ---------------------------------------------------------------- 1. processes and modules

Write-Section '1. Processes with UIA / MSAA modules'
$MySession = (Get-Process -Id $PID).SessionId
$SelfPids = [System.Collections.Generic.HashSet[int]]::new()
[void]$SelfPids.Add($PID)
$Stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

$SigCache = @{}
function Get-SignatureInfo([string]$Path) {
    if (-not $Path) { return 'unknown (no path)' }
    if ($SkipSignatures) { return 'not checked' }
    if ($SigCache.ContainsKey($Path)) { return $SigCache[$Path] }
    $v = 'unknown'
    try {
        $sig = Get-AuthenticodeSignature -FilePath $Path -ErrorAction Stop
        if ($sig.Status -eq 'Valid') {
            $cn = if ($sig.SignerCertificate) { ($sig.SignerCertificate.Subject -replace '^CN="?([^",]+).*$', '$1') } else { '' }
            $v = 'signed: ' + $cn
        } else { $v = 'NOT signed/valid (' + $sig.Status + ')' }
    } catch { $v = 'unknown (' + $_.Exception.GetType().Name + ')' }
    $SigCache[$Path] = $v
    $v
}

$ProcInfos = [System.Collections.Generic.List[object]]::new()
$ModuleRows = [System.Collections.Generic.List[object]]::new()
foreach ($p in (Get-Process | Sort-Object Id)) {
    if ($p.Id -eq 0 -or $p.Id -eq 4) { continue }
    $path = $null
    if ($Native) { try { $path = [UiaDiagNative]::ImagePath($p.Id) } catch { $path = $null } }
    if (-not $path) { try { $path = $p.Path } catch { $path = $null } }

    $mods = $null; $err = 0; $access = 'ok'
    if ($Native) {
        try { $mods = [UiaDiagNative]::Modules($p.Id, [ref]$err) } catch { $err = -1 }
    } else {
        try { $mods = @($p.Modules | ForEach-Object { $_.FileName }) } catch { $err = 5 }
    }
    if ($null -eq $mods) {
        $access = switch ($err) { 5 { 'access denied' } 299 { 'partial read (bitness or process starting)' } 87 { 'exited' } default { 'error ' + $err } }
    }

    $hits = @()
    if ($mods) {
        foreach ($m in $mods) {
            $leaf = [System.IO.Path]::GetFileName($m)
            foreach ($sigRule in $ModuleSignals) {
                if ($leaf -match $sigRule.Regex) { $hits += [pscustomobject]@{ Module = $leaf; Path = $m; Weight = $sigRule.Weight; Meaning = $sigRule.Meaning }; break }
            }
        }
    }
    $company = ''; $product = ''; $description = ''
    if ($path) {
        try {
            $fvi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($path)
            $company = [string]$fvi.CompanyName; $product = [string]$fvi.ProductName; $description = [string]$fvi.FileDescription
        } catch { $company = '' }
    }
    $title = ''
    try { $title = [string]$p.MainWindowTitle } catch { $title = '' }
    $ProcInfos.Add([pscustomobject]@{
        Pid = $p.Id; Name = $p.ProcessName; Path = $path; Session = $p.SessionId
        Company = $company; Product = $product; Description = $description; Title = $title
        Access = $access; Hits = $hits; Known = @(); Signed = ''; Score = 0.0; Reasons = ''
    })
    foreach ($h in $hits) {
        $ModuleRows.Add([pscustomobject]@{ Pid = $p.Id; Process = $p.ProcessName; Session = $p.SessionId; Status = 'loaded'; Module = $h.Module; ModulePath = $h.Path; Meaning = $h.Meaning; ProcessPath = $path; Company = $company; Product = $product; Signed = '' })
    }
    if ($access -ne 'ok') {
        $ModuleRows.Add([pscustomobject]@{ Pid = $p.Id; Process = $p.ProcessName; Session = $p.SessionId; Status = $access; Module = ''; ModulePath = ''; Meaning = ''; ProcessPath = $path; Company = $company; Product = $product; Signed = '' })
    }
}
$denied = @($ProcInfos | Where-Object { $_.Access -ne 'ok' })
$withHits = @($ProcInfos | Where-Object { @($_.Hits).Count -gt 0 })
Write-Host ('Scanned ' + $ProcInfos.Count + ' processes in ' + (Format-Num $Stopwatch.Elapsed.TotalSeconds) + ' s. ' + $withHits.Count + ' have UIA/MSAA modules. ' + $denied.Count + ' could not be read' + $(if ($IsAdmin) { '.' } else { ' (run elevated to read more).' }))

# ---------------------------------------------------------------- 2. known clients

Write-Section '2. Known UIA / assistive clients running'
foreach ($pi in $ProcInfos) {
    $hay = $pi.Name + '.exe|' + $pi.Product + '|' + $pi.Company + '|' + $pi.Description
    $pi.Known = @($KnownClients | Where-Object { $hay -match $_.Regex })
}
$KnownRows = @($ProcInfos | Where-Object { @($_.Known).Count -gt 0 } | ForEach-Object {
    $pi = $_
    [pscustomobject]@{
        Pid = $pi.Pid; Process = $pi.Name; Session = $pi.Session
        Category = (@($pi.Known | ForEach-Object { $_.Category }) | Select-Object -Unique) -join ', '
        Match = (@($pi.Known | ForEach-Object { $_.Label }) | Select-Object -Unique) -join ', '
        UiaModules = if ($pi.Access -ne 'ok') { 'unknown (' + $pi.Access + ')' } elseif (@($pi.Hits).Count) { (@($pi.Hits | ForEach-Object { $_.Module }) | Select-Object -Unique) -join ', ' } else { 'none' }
        Path = $pi.Path; Company = $pi.Company; Product = $pi.Product
    }
})
if ($KnownRows.Count) { $KnownRows | Format-Table Pid, Process, Session, Category, Match, UiaModules -AutoSize | Out-String -Width 220 | ForEach-Object { Write-Host (Protect-Text $_) } }
else { Write-Host 'None of the known programs is running.' }

# ---------------------------------------------------------------- ranking

function Invoke-Scoring {
foreach ($pi in $ProcInfos) {
    $score = 0.0
    $reasons = [System.Collections.Generic.List[string]]::new()
    foreach ($h in @($pi.Hits | Sort-Object Weight -Descending | Group-Object Module | ForEach-Object { $_.Group[0] })) {
        $score += $h.Weight
        if ($h.Weight -gt 0) { $reasons.Add('loads ' + $h.Module) }
    }
    if (@($pi.Known).Count) {
        $best = @($pi.Known | Sort-Object Weight -Descending)[0]
        $score += $best.Weight
        $reasons.Add('known ' + $best.Category.ToLowerInvariant() + ' (' + $best.Label + ')')
    }
    if ($pi.Name -match $LikelyProviderRegex -and @($pi.Known).Count -eq 0) { $score -= 1; $reasons.Add('shell/browser, mostly a UIA provider') }
    if ($pi.Session -ne $MySession) { $score -= 3; $reasons.Add('session ' + $pi.Session + ', not your desktop') }
    if ($pi.Access -ne 'ok' -and $pi.Session -eq $MySession) { $reasons.Add('modules unreadable (' + $pi.Access + ')') }
    if ($SelfPids.Contains($pi.Pid)) { $score = -99; $reasons.Add('this diagnostic') }
    $pi.Score = $score
    $pi.Reasons = $reasons -join '; '
}
}
function Get-Candidate {
    @($ProcInfos | Where-Object { $_.Score -gt 0.5 -and (@($_.Hits | Where-Object { $_.Weight -ge 1 }).Count -or @($_.Known).Count) } | Sort-Object @{ Expression = 'Score'; Descending = $true }, Name)
}
Invoke-Scoring

# ---------------------------------------------------------------- 3. accessibility settings

Write-Section '3. Accessibility settings'
$AccRows = [System.Collections.Generic.List[object]]::new()
function Add-RegValue([string]$Key, [string]$Label) {
    if (-not (Test-Path -LiteralPath $Key)) { $AccRows.Add([pscustomobject]@{ Area = $Label; Name = '(key absent)'; Value = '' }); return }
    try {
        $item = Get-Item -LiteralPath $Key -ErrorAction Stop
        foreach ($n in $item.GetValueNames()) {
            $v = $item.GetValue($n)
            if ($v -is [array]) { $v = ($v | ForEach-Object { [string]$_ }) -join ',' }
            $AccRows.Add([pscustomobject]@{ Area = $Label; Name = $(if ($n) { $n } else { '(default)' }); Value = [string]$v })
        }
    } catch { $AccRows.Add([pscustomobject]@{ Area = $Label; Name = '(read error)'; Value = $_.Exception.Message }) }
}
$acc = 'HKCU:\Control Panel\Accessibility'
Add-RegValue $acc 'Control Panel\Accessibility'
foreach ($sub in @('StickyKeys', 'ToggleKeys', 'Keyboard Response', 'HighContrast', 'MouseKeys', 'SoundSentry', 'ShowSounds', 'On', 'Blind Access', 'Keyboard Preference', 'AudioDescription')) {
    if (Test-Path -LiteralPath (Join-Path $acc $sub)) { Add-RegValue (Join-Path $acc $sub) ('Accessibility\' + $sub) }
}
Add-RegValue 'HKCU:\Software\Microsoft\Narrator' 'Narrator (HKCU)'
Add-RegValue 'HKCU:\Software\Microsoft\Narrator\NoRoam' 'Narrator NoRoam'
Add-RegValue 'HKCU:\Software\Microsoft\ScreenMagnifier' 'Magnifier (HKCU)'
Add-RegValue 'HKCU:\Software\Microsoft\Osk' 'On-screen keyboard (HKCU)'
Add-RegValue 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Accessibility' 'HKCU NT Accessibility (Configuration = ATs set to run)'
$ScreenReader = 'unknown'
if ($Native) {
    try { $sr = [UiaDiagNative]::ScreenReaderFlag(); $ScreenReader = if ($sr -lt 0) { 'call failed' } elseif ($sr) { 'ON' } else { 'off' } } catch { $ScreenReader = 'error' }
}
$AccRows.Add([pscustomobject]@{ Area = 'SystemParametersInfo'; Name = 'SPI_GETSCREENREADER'; Value = $ScreenReader })
$Configuration = @($AccRows | Where-Object { $_.Area -like 'HKCU NT Accessibility*' -and $_.Name -eq 'Configuration' } | ForEach-Object { $_.Value }) -join ''
Write-Host ('SPI_GETSCREENREADER: ' + $ScreenReader + '. AT Configuration: ' + $(if ($Configuration) { $Configuration } else { '(empty)' }) + '.')
$AccRows | Where-Object { $_.Name -in @('Flags', 'On', 'Configuration', 'Last High Contrast Scheme') } | Format-Table Area, Name, Value -AutoSize | Out-String -Width 220 | ForEach-Object { Write-Host $_ }

# ---------------------------------------------------------------- 4. services and registered ATs

Write-Section '4. Input services and registered assistive technologies'
$SvcRows = @()
try {
    $SvcRows = @(Get-CimInstance -ClassName Win32_Service -ErrorAction Stop |
        Where-Object { $_.Name -match '^(TabletInputService|TextInputManagementService|TouchKeyboard|WbioSrvc)$' -or ($_.Name + ' ' + $_.DisplayName) -match '(?i)tablet|touch|pen |handwrit|\bink\b|wacom|accessib|narrator|magnif|screen ?reader|uipath|teamviewer|anydesk|rustdesk|parsec|logi|razer|corsair|icue' } |
        ForEach-Object { [pscustomobject]@{ Name = $_.Name; DisplayName = $_.DisplayName; State = $_.State; StartMode = $_.StartMode; ProcessId = $_.ProcessId; Path = $_.PathName } })
} catch {
    Add-Note ('Win32_Service query failed, using Get-Service: ' + $_.Exception.Message)
    $SvcRows = @(Get-Service -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(TabletInputService|TextInputManagementService)$' -or $_.DisplayName -match '(?i)tablet|touch|handwrit|accessib' } |
        ForEach-Object { [pscustomobject]@{ Name = $_.Name; DisplayName = $_.DisplayName; State = [string]$_.Status; StartMode = ''; ProcessId = ''; Path = '' } })
}
$SvcRows | Format-Table Name, DisplayName, State, StartMode -AutoSize | Out-String -Width 220 | ForEach-Object { Write-Host $_ }

$AtRows = [System.Collections.Generic.List[object]]::new()
$atKey = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Accessibility\ATs'
if (Test-Path -LiteralPath $atKey) {
    foreach ($k in (Get-ChildItem -LiteralPath $atKey -ErrorAction SilentlyContinue)) {
        $exe = [string]$k.GetValue('ATExe')
        $running = $false
        if ($exe) { $base = [System.IO.Path]::GetFileNameWithoutExtension($exe); $running = [bool]($ProcInfos | Where-Object { $_.Name -eq $base }) }
        $AtRows.Add([pscustomobject]@{ Id = $k.PSChildName; ATExe = $exe; Running = $running; Description = [string]$k.GetValue('Description'); Profile = [string]$k.GetValue('Profile') })
    }
}
$AtRows | Format-Table Id, ATExe, Running -AutoSize | Out-String -Width 220 | ForEach-Object { Write-Host $_ }
foreach ($at in @($AtRows | Where-Object { $_.Running })) {
    foreach ($pi in @($ProcInfos | Where-Object { $_.Name -eq [System.IO.Path]::GetFileNameWithoutExtension($at.ATExe) })) { $pi.Score += 2; $pi.Reasons = ($pi.Reasons + '; registered AT running').Trim('; ') }
}

$Candidates = ConvertTo-RowArray (Get-Candidate)
$ByPid = @{}
foreach ($pi in $ProcInfos) { $ByPid[$pi.Pid] = $pi }
foreach ($pi in $Candidates) { $pi.Signed = Get-SignatureInfo $pi.Path }
foreach ($row in $ModuleRows) {
    $match = $ByPid[$row.Pid]
    if ($match -and $match.Signed) { $row.Signed = $match.Signed } elseif ($row.Status -eq 'loaded') { $row.Signed = Get-SignatureInfo $row.ProcessPath }
}
Write-Section 'Most likely UIA client processes (module and name evidence)'
$Candidates | Select-Object -First 15 | Format-Table @{ n = 'Score'; e = { $_.Score.ToString('0.0', $Inv) } }, Pid, Name, Session, Reasons -AutoSize -Wrap | Out-String -Width 220 | ForEach-Object { Write-Host (Protect-Text $_) }

# ---------------------------------------------------------------- 5. event logs and WER

Write-Section ('5. Event log, last ' + $Days + ' days')
$Since = (Get-Date).AddDays(-$Days)
$UiaRegex = '(?i)UIAutomation|AutomationPeer|ElementNotAvailable|ElementNotEnabled|System\.Windows\.Automation|wpfgfx'
$raw = @{}
foreach ($filter in @(
        @{ LogName = 'Application'; StartTime = $Since; Level = @(1, 2) },
        @{ LogName = 'Application'; StartTime = $Since; ProviderName = 'Windows Error Reporting' })) {
    try {
        $got = @(Get-WinEvent -FilterHashtable $filter -MaxEvents 5000 -ErrorAction Stop)
        if ($got.Count -ge 5000) { Add-Note ('Event query hit the 5000-record cap; older records in the ' + $Days + '-day window were not read.') }
        foreach ($e in $got) { $raw[$e.RecordId] = $e }
    } catch {
        if ($_.FullyQualifiedErrorId -notmatch 'NoMatchingEventsFound') { Add-Note ('Get-WinEvent ' + ($filter.Keys -join ',') + ': ' + $_.Exception.Message) }
    }
}
$EventRows = [System.Collections.Generic.List[object]]::new()
foreach ($e in ($raw.Values | Sort-Object TimeCreated -Descending)) {
    $msg = ''
    try { $msg = [string]$e.Message } catch { $msg = '' }
    $props = @()
    try { $props = @($e.Properties | ForEach-Object { [string]$_.Value }) } catch { $props = @() }
    if (-not $msg) { $msg = $props -join ' | ' }
    $provider = [string]$e.ProviderName
    $uia = ($provider + ' ' + $msg + ' ' + ($props -join ' ')) -match $UiaRegex
    $interesting = $uia -or $provider -in @('.NET Runtime', 'Application Error', 'Application Hang', 'Windows Error Reporting')
    if (-not $interesting) { continue }
    if ($provider -eq 'Windows Error Reporting' -and -not $uia -and ($props -join ' ') -notmatch '(?i)APPCRASH|CLR20r3|BEX|AppHang') { continue }
    $app = ''; $module = ''
    if ($provider -eq 'Application Error' -and $props.Count -gt 3) { $app = $props[0]; $module = $props[3] }
    elseif ($provider -eq 'Application Hang' -and $props.Count -gt 0) { $app = $props[0] }
    elseif ($provider -eq 'Windows Error Reporting' -and $props.Count -gt 5) { $app = $props[5]; if ($props.Count -gt 8) { $module = $props[8] } }
    if (-not $app -and $msg -match '(?i)Application:\s*(\S+\.exe)') { $app = $Matches[1] }
    if (-not $app -and $msg -match '(?i)\b([\w\.\-]+\.exe)\b') { $app = $Matches[1] }
    $EventRows.Add([pscustomobject]@{
        Time = $e.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss', $Inv); Id = $e.Id; Provider = $provider; Level = $e.Level
        App = $app; Module = $module; UiaRelated = $uia; Message = Get-Trimmed $msg 600
    })
}

$WerRows = [System.Collections.Generic.List[object]]::new()
foreach ($root in @((Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\WER'), (Join-Path $env:ProgramData 'Microsoft\Windows\WER'))) {
    foreach ($sub in @('ReportArchive', 'ReportQueue')) {
        $dir = Join-Path $root $sub
        if (-not (Test-Path -LiteralPath $dir)) { continue }
        try {
            foreach ($f in @(Get-ChildItem -LiteralPath $dir -Recurse -Filter 'Report.wer' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $Since })) {
                $text = ''
                try { $text = [System.IO.File]::ReadAllText($f.FullName) } catch { continue }
                if ($text -notmatch $UiaRegex) { continue }
                $app = if ($text -match '(?m)^AppName=(.*)$') { $Matches[1].Trim() } elseif ($text -match '(?m)^Sig\[0\]\.Value=(.*)$') { $Matches[1].Trim() } else { '' }
                $mod = if ($text -match '(?m)^Sig\[3\]\.Value=(.*)$') { $Matches[1].Trim() } else { '' }
                $evt = if ($text -match '(?m)^EventType=(.*)$') { $Matches[1].Trim() } else { '' }
                $WerRows.Add([pscustomobject]@{ Time = $f.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss', $Inv); Id = 0; Provider = 'WER file ' + $sub; Level = 0; App = $app; Module = $mod; UiaRelated = $true; Message = $evt + ' ' + $f.Directory.Name })
            }
        } catch { Add-Note ('WER scan ' + $dir + ': ' + $_.Exception.Message) }
    }
}
$Digest = Get-EventDigest (Join-RowArray $EventRows $WerRows)
$AllEvents = $Digest.All
$UiaEvents = $Digest.Uia
$EventSummary = $Digest.ByProvider
$TopApps = $Digest.TopApps
Write-Host ('Crash/error events kept: ' + $AllEvents.Count + '. UIA-related: ' + $UiaEvents.Count + '.')
if ($TopApps.Count) { $TopApps | Format-Table -AutoSize | Out-String -Width 220 | ForEach-Object { Write-Host (Protect-Text $_) } }

# ---------------------------------------------------------------- 6. probe

$Probes = [System.Collections.Generic.List[object]]::new()
$BisectRows = [System.Collections.Generic.List[object]]::new()
$ProbeView = $null
if ($SkipProbe) { Add-Note 'Probe skipped (-SkipProbe).' }
elseif ($LanguageMode -ne 'FullLanguage') { Add-Note 'Probe skipped: constrained language mode.' }
else {
    Write-Section '6. Live probe (a WPF window opens for a few seconds; do not close it)'
    $first = Invoke-ProbeWithFallback 'baseline'
    $Probes.Add($first)
    $ProbeView = Get-ProbeView $first
    Write-Host (Format-ProbeView $ProbeView)
}

# ---------------------------------------------------------------- 7. bisect

$BaselineInProcess = [bool]($Probes.Count -and $Probes[$Probes.Count - 1].Label -like '*in-process fallback*')
if ($Bisect -and $BaselineInProcess) {
    $msg = 'Bisect skipped: the baseline only worked in-process. Bisect needs a fresh child process for every step, because WPF listener flags can stay on inside one process. Send the probe error from summary.md.'
    Write-Host $msg -ForegroundColor Yellow
    Add-Note $msg
} elseif ($Bisect -and $ProbeView -and $ProbeView.Ok) {
    Write-Section '7. Bisect (you close programs; this script never does)'
    Write-Host 'First press Enter once WITHOUT closing anything. That repeat shows the normal noise in load time.'
    Write-Host 'Then close ONE program from the list (exit it from its tray icon or window), wait a few seconds, press Enter.'
    Write-Host 'Type q and Enter to finish. Save your work first in anything you close.'
    $prev = $ProbeView
    $step = 0
    while ($true) {
        $alive = @($Candidates | Where-Object { Get-Process -Id $_.Pid -ErrorAction SilentlyContinue } | Select-Object -First 25)
        Write-Host ''
        $i = 0
        foreach ($c in $alive) { $i++; Write-Host ('  [' + $i + '] ' + $c.Name + ' (PID ' + $c.Pid + ', score ' + $c.Score.ToString('0.0', $Inv) + ')  ' + (Protect-Text $c.Reasons)) }
        $answer = Read-Host 'Close one program, then press Enter (or type what you closed). q = finish'
        if ($answer -match '^\s*q\s*$') { break }
        $step++
        $closed = @($alive | Where-Object { -not (Get-Process -Id $_.Pid -ErrorAction SilentlyContinue) })
        $closedNames = (@($closed | ForEach-Object { $_.Name + ' (' + $_.Pid + ')' })) -join ', '
        $probe = Invoke-ProbeWithFallback ('step ' + $step) -NoFallback
        $Probes.Add($probe)
        $v = Get-ProbeView $probe
        $cmp = Compare-ProbeView $prev $v
        $flagsOff = $cmp.FlagsTurnedOff
        $faster = $cmp.LoadTimeCut
        $BisectRows.Add([pscustomobject]@{
            Step = $step; UserNote = $answer; ClosedDetected = $closedNames
            KeyFlagsBefore = $prev.KeyOn -join ' '; KeyFlagsAfter = $v.KeyOn -join ' '
            AnyFlagsAfter = $v.AnyOn -join ' '
            WarmMsBefore = $prev.WarmMs; WarmMsAfter = $v.WarmMs
            FlagsTurnedOff = $flagsOff; LoadTimeCut = $faster; Error = $v.Error
        })
        Write-Host ('Closed (detected): ' + $(if ($closedNames) { $closedNames } else { 'nothing from the list' }) + '. ' + (Format-ProbeView $v))
        if ($flagsOff) {
            Write-Host '>>> Listener flags turned off after this closure. This is the strongest evidence.' -ForegroundColor Yellow
            foreach ($c in $closed) { $c.Score += 10; $c.Reasons = 'BISECT: closing it turned UIA listener flags off; ' + $c.Reasons }
        } elseif ($faster) {
            Write-Host '>>> Load time dropped by more than 20%. Compare with the no-change step before trusting it.' -ForegroundColor Yellow
            foreach ($c in $closed) { $c.Score += 3; $c.Reasons = 'BISECT: load time dropped after closing it; ' + $c.Reasons }
        }
        if ($v.Ok) { $prev = $v }
        if ($v.Ok -and $v.AnyOn.Count -eq 0) { Write-Host 'No listener flags are on now. You can stop (q).' }
    }
    $Candidates = ConvertTo-RowArray ($Candidates | Sort-Object @{ Expression = 'Score'; Descending = $true }, Name)
} elseif ($Bisect) {
    Add-Note 'Bisect skipped: the baseline probe did not run or failed.'
}

# ---------------------------------------------------------------- output

$Stamp = (Get-Date).ToString('yyyyMMdd-HHmmss', $Inv)
$Folder = Join-Path $OutDir ('uia-diag-' + $env:COMPUTERNAME + '-' + $Stamp)
New-Item -ItemType Directory -Path $Folder -Force | Out-Null

Write-Csv (Join-Path $Folder 'modules.csv') $ModuleRows
Write-Csv (Join-Path $Folder 'known-clients.csv') $KnownRows
Write-Csv (Join-Path $Folder 'events.csv') $AllEvents
Write-Csv (Join-Path $Folder 'accessibility.csv') (Get-AccessibilityRow $AccRows $AtRows)
Write-Csv (Join-Path $Folder 'services.csv') $SvcRows
if ($BisectRows.Count) { Write-Csv (Join-Path $Folder 'bisect.csv') $BisectRows }
Write-OutFile (Join-Path $Folder 'probe.json') @(ConvertTo-ProbeJson $Probes)

$os = ''
try { $o = Get-CimInstance Win32_OperatingSystem -ErrorAction Stop; $os = $o.Caption + ' ' + $o.Version + ' build ' + $o.BuildNumber } catch { $os = [Environment]::OSVersion.VersionString }

$md = [System.Collections.Generic.List[string]]::new()
$md.Add('# UIA client diagnostic')
$md.Add('')
$md.Add('Machine ' + $env:COMPUTERNAME + ', ' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz', $Inv) + '. ' + $os + '.')
$md.Add('PowerShell ' + $PSVersionTable.PSVersion.ToString() + ' (' + $(if ([Environment]::Is64BitProcess) { '64' } else { '32' }) + '-bit), elevated: ' + $IsAdmin + ', language mode: ' + $LanguageMode + '.')
$md.Add('')
$md.Add('## Verdict')
$md.Add('')
$confirmed = ConvertTo-RowArray ($BisectRows | Where-Object { $_.FlagsTurnedOff })
if ($confirmed.Count) {
    foreach ($b in $confirmed) { $md.Add('- **Confirmed by bisect.** Closing ' + $(if ($b.ClosedDetected) { $b.ClosedDetected } else { '"' + $b.UserNote + '"' }) + ' turned the UIA listener flags off (step ' + $b.Step + ').') }
} elseif ($BisectRows.Count) {
    $md.Add('- Bisect ran ' + $BisectRows.Count + ' steps. No single closure turned the listener flags off.')
}
if ($ProbeView) {
    if ($ProbeView.Ok -and $ProbeView.AnyOn.Count) { $md.Add('- Probe: a fresh WPF window saw UIA listeners (' + ($ProbeView.AnyOn -join ', ') + '). Some running process subscribes to UIA events for every window, not only for your app.') }
    elseif ($ProbeView.Ok) { $md.Add('- Probe: no UIA listeners on a fresh WPF window. If your app still sees listeners, the client targets your app specifically (debugger tooling, a test or automation tool, or software that hooks that app).') }
    else { $md.Add('- Probe ' + (Format-ProbeView $ProbeView) + ' Run with -SelfTest to check the script itself, and send probe.json.') }
}
$md.Add('- Ranked by evidence below. Loaded modules show a process *can* talk UIA, not that it subscribes. The bisect is the proof.')
$md.Add('')
$md.Add((ConvertTo-MdTable @($Candidates | Select-Object -First 12 | ForEach-Object { [pscustomobject]@{ Process = $_.Name; PID = $_.Pid; Score = $_.Score.ToString('0.0', $Inv); Reasons = $_.Reasons; Signed = $_.Signed; Product = $_.Product } }) @('Process', 'PID', 'Score', 'Reasons', 'Signed', 'Product')) -join "`r`n")
$md.Add('')
if ($UiaEvents.Count) { $md.Add('- Event log: ' + $UiaEvents.Count + ' UIA-related error or crash records in ' + $Days + ' days. Top: ' + ((@($TopApps | Select-Object -First 3 | ForEach-Object { $_.App + ' x' + $_.Count })) -join ', ') + '.') }
else { $md.Add('- Event log: no UIA-related errors in ' + $Days + ' days.') }
$md.Add('- SPI_GETSCREENREADER: ' + $ScreenReader + '. AT Configuration: ' + $(if ($Configuration) { $Configuration } else { '(empty)' }) + '. A screen-reader flag that is ON with no screen reader running means some program set it and left it on; apps then enable accessibility paths.')
$md.Add('')
$md.Add('## 1. Processes with UIA / MSAA modules')
$md.Add('')
$md.Add('' + $withHits.Count + ' of ' + $ProcInfos.Count + ' processes. ' + $denied.Count + ' unreadable (listed in modules.csv). Full list in modules.csv.')
$md.Add('')
$md.Add((ConvertTo-MdTable @($withHits | Where-Object { @($_.Hits | Where-Object { $_.Weight -ge 1 }).Count } | Sort-Object Name | ForEach-Object { [pscustomobject]@{ Process = $_.Name; PID = $_.Pid; Session = $_.Session; Modules = (@($_.Hits | ForEach-Object { $_.Module }) | Select-Object -Unique) -join ', '; Company = $_.Company; Path = $_.Path } }) @('Process', 'PID', 'Session', 'Modules', 'Company', 'Path')) -join "`r`n")
$md.Add('')
$md.Add('Unreadable processes in your session: ' + ((@($denied | Where-Object { $_.Session -eq $MySession } | ForEach-Object { $_.Name + ' (' + $_.Access + ')' }) | Select-Object -Unique) -join ', '))
$md.Add('')
$md.Add('## 2. Known UIA / assistive clients running')
$md.Add('')
$md.Add($(if ($KnownRows.Count) { (ConvertTo-MdTable $KnownRows @('Process', 'PID', 'Session', 'Category', 'Match', 'UiaModules')) -join "`r`n" } else { 'None.' }))
$md.Add('')
$md.Add('## 3. Accessibility settings')
$md.Add('')
$md.Add((ConvertTo-MdTable $AccRows @('Area', 'Name', 'Value')) -join "`r`n")
$md.Add('')
$md.Add('## 4. Services and registered ATs')
$md.Add('')
$md.Add((ConvertTo-MdTable $SvcRows @('Name', 'DisplayName', 'State', 'StartMode')) -join "`r`n")
$md.Add('')
$md.Add((ConvertTo-MdTable $AtRows @('Id', 'ATExe', 'Running', 'Description')) -join "`r`n")
$md.Add('')
$md.Add('## 5. Event log and WER, last ' + $Days + ' days')
$md.Add('')
$md.Add((ConvertTo-MdTable $EventSummary @('Provider', 'Total', 'UiaRelated')) -join "`r`n")
$md.Add('')
$md.Add('Top processes in UIA-related records:')
$md.Add('')
$md.Add($(if ($TopApps.Count) { (ConvertTo-MdTable $TopApps @('App', 'Count', 'Modules', 'Last')) -join "`r`n" } else { 'None.' }))
$md.Add('')
$md.Add('Samples:')
$md.Add('')
foreach ($s in @($UiaEvents | Select-Object -First 5)) { $md.Add('- ' + $s.Time + ' ' + $s.Provider + ' ' + $s.Id + ' ' + $s.App + ': ' + (Get-Trimmed $s.Message 300)) }
$md.Add('')
$md.Add('## 6. Live probe')
$md.Add('')
if ($Probes.Count) {
    foreach ($p in $Probes) { $md.Add('- ' + $p.Label + ': ' + (Format-ProbeView (Get-ProbeView $p))) }
    $md.Add('')
    $md.Add('Flags are AutomationPeer.ListenerExists after the warm window settled for 2 s. Full flags at Loaded, ContentRendered and after settle are in probe.json. The probe registers no UIA handlers itself. Times exclude building the 2000 TextBlocks in PowerShell.')
} else { $md.Add('Not run.') }
$md.Add('')
if ($BisectRows.Count) {
    $md.Add('## 7. Bisect')
    $md.Add('')
    $md.Add((ConvertTo-MdTable $BisectRows @('Step', 'UserNote', 'ClosedDetected', 'KeyFlagsBefore', 'KeyFlagsAfter', 'WarmMsBefore', 'WarmMsAfter', 'FlagsTurnedOff', 'LoadTimeCut')) -join "`r`n")
    $md.Add('')
}
if ($Notes.Count) {
    $md.Add('## Notes')
    $md.Add('')
    foreach ($n in $Notes) { $md.Add('- ' + $n) }
}
Write-OutFile (Join-Path $Folder 'summary.md') $md

$Zip = $Folder + '.zip'
try { Compress-Archive -Path (Join-Path $Folder '*') -DestinationPath $Zip -Force -ErrorAction Stop } catch { Add-Note ('Zip failed: ' + $_.Exception.Message); $Zip = '(zip failed)' }

Write-Section 'Verdict'
if ($confirmed.Count) { foreach ($b in $confirmed) { Write-Host ('Confirmed by bisect: ' + $b.ClosedDetected + ' ' + $b.UserNote) -ForegroundColor Yellow } }
if ($ProbeView) { Write-Host ('Probe: ' + (Format-ProbeView $ProbeView)) }
$Candidates | Select-Object -First 5 | ForEach-Object { Write-Host (Protect-Text ('  ' + $_.Score.ToString('0.0', $Inv) + '  ' + $_.Name + ' (PID ' + $_.Pid + '): ' + $_.Reasons)) }
foreach ($n in $Notes) { Write-Host ('Note: ' + (Protect-Text $n)) -ForegroundColor DarkGray }
Write-Host ''
Write-Host ('Report: ' + (Protect-Text $Folder))
Write-Host ('Zip:    ' + (Protect-Text $Zip))
if (-not $Bisect) { Write-Host 'To find the program by elimination, run again with -Bisect.' }
