<#
Verification driver for RouterTaskbarMonitor (taskbar-monitor/Program.cs).

  powershell -NoProfile -ExecutionPolicy Bypass -File verify.ps1 <command> [options]

Commands:
  launch [-Router fake|real]   build a fresh exe into a run dir, back up the real config,
                               start the fake router (fake mode) and the app, wait until ready
  doctor                       read-only: is the running instance ours and worth driving?
  control -Mode <m>            fake router mode: ok | reject_login | logout_once
  capture -Name <n>            PNG of the bar window -> <run-dir>/<n>.png (+ <n>.json rect)
  log                          summary of fake router requests so far
  cleanup                      stop what launch started, restore the real config; evidence stays
#>
param(
    [Parameter(Position = 0, Mandatory = $true)]
    [ValidateSet('launch', 'doctor', 'control', 'capture', 'log', 'cleanup')]
    [string]$Command,
    [ValidateSet('fake', 'real')][string]$Router = 'fake',
    [string]$Mode = 'ok',
    [string]$Name = 'bar',
    [int]$Port = 18080
)
$ErrorActionPreference = 'Stop'

$RepoRoot   = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path
$RunsDir    = Join-Path $RepoRoot '.verify-runs'
$StatePath  = Join-Path $RunsDir 'current.json'
$Source     = Join-Path $RepoRoot 'taskbar-monitor\Program.cs'
$Csc        = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$CfgDir     = Join-Path $env:APPDATA 'RouterTaskbarMonitor'
$CfgPath    = Join-Path $CfgDir 'config.json'
$BackupPath = Join-Path $CfgDir 'config.json.verify-backup'
$NoneMarker = Join-Path $CfgDir 'config.json.verify-none'
$TestPassword = 'test-password'
$BarX = 100; $BarY = 100
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Write-Utf8([string]$path, [string]$text) { [IO.File]::WriteAllText($path, $text, $Utf8NoBom) }
function Get-State { if (Test-Path $StatePath) { Get-Content $StatePath -Raw | ConvertFrom-Json } else { $null } }
function Fail([string]$msg) { Write-Host "FAIL: $msg"; exit 1 }

function Get-OwnedProcess($procId, [string]$expectedName) {
    if (-not $procId) { return $null }
    $p = Get-Process -Id $procId -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -eq $expectedName) { return $p }
    return $null
}

function Get-LogEntries($state) {
    if (-not $state -or -not $state.log -or -not (Test-Path $state.log)) { return @() }
    @(Get-Content $state.log | Where-Object { $_ } | ForEach-Object { $_ | ConvertFrom-Json })
}

function Invoke-Stub([string]$method, [string]$path, $body) {
    $uri = "http://127.0.0.1:$Port$path"
    if ($method -eq 'GET') { return Invoke-RestMethod -Uri $uri -TimeoutSec 3 }
    Invoke-RestMethod -Uri $uri -Method Post -ContentType 'application/json' -Body ($body | ConvertTo-Json -Compress) -TimeoutSec 3
}

Add-Type -ReferencedAssemblies System.Drawing @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
public static class VerifyWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    public static int[] FindBar(int pid) {
        int[] best = null; long bestArea = long.MaxValue;
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p != pid || !IsWindowVisible(h)) return true;
            RECT r; GetWindowRect(h, out r);
            int w = r.Right - r.Left, ht = r.Bottom - r.Top;
            long a = (long)w * ht;
            if (w >= 100 && ht >= 30 && a < bestArea) { bestArea = a; best = new[] { r.Left, r.Top, w, ht }; }
            return true;
        }, IntPtr.Zero);
        return best;
    }
    public static void Capture(int[] r, string path) {
        using (var bmp = new Bitmap(r[2], r[3]))
        using (var g = Graphics.FromImage(bmp)) {
            g.CopyFromScreen(r[0], r[1], 0, 0, new Size(r[2], r[3]));
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
'@
[void][VerifyWin]::SetProcessDPIAware()

switch ($Command) {
'launch' {
    if (Get-State) { Fail "a run is already active ($StatePath). Run 'cleanup' first." }
    if ((Test-Path $BackupPath) -or (Test-Path $NoneMarker)) { Fail "a stale config backup exists in $CfgDir. Run 'cleanup' first; it restores the real config." }
    $running = @(Get-Process -Name RouterTaskbarMonitor -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) { Fail "RouterTaskbarMonitor is already running (PID $($running.Id -join ', ')). It shares the config file; exit it from its tray menu first. Not killing a process this script did not start." }

    $runDir = Join-Path $RunsDir (Get-Date -Format 'yyyyMMdd-HHmmss')
    New-Item -ItemType Directory -Force $runDir | Out-Null
    $exe = Join-Path $runDir 'RouterTaskbarMonitor.exe'
    $buildOut = & $Csc /nologo /target:winexe "/out:$exe" '/r:System.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Web.dll,System.Web.Extensions.dll' $Source 2>&1
    Write-Utf8 (Join-Path $runDir 'build.log') ($buildOut -join "`r`n")
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $exe)) { Fail "build failed, see $runDir\build.log" }

    New-Item -ItemType Directory -Force $CfgDir | Out-Null
    if (Test-Path $CfgPath) { Copy-Item $CfgPath $BackupPath } else { Write-Utf8 $NoneMarker 'no config before verification' }

    $state = [ordered]@{ router = $Router; runDir = $runDir; exe = $exe; appPid = $null; stubPid = $null; log = $null; port = $Port; started = (Get-Date).ToString('o') }
    if ($Router -eq 'fake') {
        $cfg = [ordered]@{ RouterUrl = "http://127.0.0.1:$Port"; RouterPassword = $TestPassword; RefreshIntervalSeconds = 1
                           Line1Metric = 2; Line2Metric = 5; ShowTaskbarBar = $true; WindowX = $BarX; WindowY = $BarY; StartWithWindows = $false }
        Write-Utf8 $CfgPath ($cfg | ConvertTo-Json -Compress)
        $state.log = Join-Path $runDir 'requests.jsonl'
        New-Item -ItemType File -Force $state.log | Out-Null
        $stub = Start-Process python -ArgumentList '-I', "`"$PSScriptRoot\fake_router.py`"", '--port', $Port, '--password', $TestPassword, '--log', "`"$($state.log)`"" -WindowStyle Hidden -PassThru
        $state.stubPid = $stub.Id
        $ok = $false
        for ($i = 0; $i -lt 20 -and -not $ok; $i++) { try { [void](Invoke-Stub GET '/__health'); $ok = $true } catch { Start-Sleep -Milliseconds 250 } }
        if (-not $ok) { Write-Utf8 $StatePath ($state | ConvertTo-Json); Fail "fake router did not answer on port $Port. Run 'cleanup'." }
    } else {
        if (-not (Test-Path $BackupPath)) { Fail "real mode needs your saved config ($CfgPath); set the password via the app's Settings first. Run 'cleanup'." }
        $cfg = Get-Content $BackupPath -Raw | ConvertFrom-Json
        $cfg.ShowTaskbarBar = $true; $cfg.WindowX = $BarX; $cfg.WindowY = $BarY
        Write-Utf8 $CfgPath ($cfg | ConvertTo-Json -Compress)
    }
    $app = Start-Process $exe -PassThru
    $state.appPid = $app.Id
    Write-Utf8 $StatePath ($state | ConvertTo-Json)

    $deadline = (Get-Date).AddSeconds(20); $ready = $false
    while ((Get-Date) -lt $deadline -and -not $ready) {
        Start-Sleep -Milliseconds 500
        $bar = [VerifyWin]::FindBar($app.Id)
        if ($Router -eq 'fake') {
            $e = Get-LogEntries ([pscustomobject]$state)
            $ready = $bar -and ($e | Where-Object { $_.kind -eq 'login' -and $_.accepted }) -and ($e | Where-Object { $_.kind -eq 'speed' -and $_.answer -eq 'data' })
        } else { $ready = [bool]$bar }
    }
    if (-not $ready) { Fail "app not ready within 20s (window or first poll missing). Run 'doctor', then 'cleanup'." }
    Start-Sleep -Milliseconds 1500   # let the first metrics paint
    Write-Host "READY router=$Router appPid=$($app.Id) runDir=$runDir"
}
'doctor' {
    $s = Get-State; $problems = @()
    if (-not $s) { Fail "no active run ($StatePath missing)." }
    if (-not (Get-OwnedProcess $s.appPid 'RouterTaskbarMonitor')) { $problems += "app PID $($s.appPid) is not a running RouterTaskbarMonitor" }
    elseif ((Get-Process -Id $s.appPid).Path -ne $s.exe) { $problems += "app PID $($s.appPid) runs a different exe than this run built" }
    $others = @(Get-Process -Name RouterTaskbarMonitor -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $s.appPid })
    if ($others.Count) { $problems += "another RouterTaskbarMonitor is running (PID $($others.Id -join ', ')); it shares the config" }
    if (-not ((Test-Path $BackupPath) -or (Test-Path $NoneMarker))) { $problems += "real config backup missing; cleanup could not restore it" }
    if ($s.router -eq 'fake') {
        if (-not (Get-OwnedProcess $s.stubPid 'python')) { $problems += "fake router PID $($s.stubPid) not running" }
        try { $h = Invoke-Stub GET '/__health'; Write-Host "fake router mode: $($h.mode)" } catch { $problems += "fake router not answering on $($s.port)" }
        $cfg = Get-Content $CfgPath -Raw | ConvertFrom-Json
        if ($cfg.RouterUrl -ne "http://127.0.0.1:$($s.port)") { $problems += "config RouterUrl is $($cfg.RouterUrl), not the fake router" }
        $e = Get-LogEntries $s
        if ($e.Count) {
            $age = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() / 1000 - $e[-1].t
            Write-Host ("requests: {0}, last {1:F1}s ago" -f $e.Count, $age)
            if ($age -gt 5 -and $cfg.ShowTaskbarBar) { $problems += "no request for $([int]$age)s although the bar is shown: polling stalled" }
        } else { $problems += "fake router has seen no requests" }
    }
    $bar = if ($s.appPid) { [VerifyWin]::FindBar([int]$s.appPid) } else { $null }
    Write-Host ("bar window: {0}" -f $(if ($bar) { $bar -join ',' } else { 'not visible' }))
    if ($problems.Count) { $problems | ForEach-Object { Write-Host "PROBLEM: $_" }; exit 1 }
    Write-Host "OK run=$($s.runDir)"
}
'control' {
    $s = Get-State; if (-not $s -or $s.router -ne 'fake') { Fail "control needs an active fake-router run." }
    $r = Invoke-Stub POST '/__control' @{ mode = $Mode }; Write-Host "mode=$($r.mode)"
}
'capture' {
    $s = Get-State; if (-not $s) { Fail "no active run." }
    $bar = [VerifyWin]::FindBar([int]$s.appPid)
    if (-not $bar) { Fail "bar window not visible (hidden via tray toggle?)." }
    $png = Join-Path $s.runDir "$Name.png"
    [VerifyWin]::Capture($bar, $png)
    Write-Utf8 (Join-Path $s.runDir "$Name.json") (@{ rect = $bar; at = (Get-Date).ToString('o') } | ConvertTo-Json -Compress)
    Write-Host "captured $png"
}
'log' {
    $s = Get-State; if (-not $s) { Fail "no active run." }
    $e = Get-LogEntries $s
    $e | Group-Object kind, answer, accepted, hash_ok | Sort-Object Name | ForEach-Object { "{0,5}  {1}" -f $_.Count, $_.Name }
}
'cleanup' {
    $s = Get-State
    if ($s) {
        $app = Get-OwnedProcess $s.appPid 'RouterTaskbarMonitor'; if ($app) { Stop-Process -Id $app.Id -Force; $app.WaitForExit(5000) | Out-Null }
        $stub = Get-OwnedProcess $s.stubPid 'python'; if ($stub) { Stop-Process -Id $stub.Id -Force }
    }
    if (Test-Path $BackupPath) { Move-Item $BackupPath $CfgPath -Force; Write-Host "restored real config" }
    elseif (Test-Path $NoneMarker) { Remove-Item $CfgPath -ErrorAction SilentlyContinue; Remove-Item $NoneMarker; Write-Host "removed test config (none existed before)" }
    if (Test-Path $StatePath) { Remove-Item $StatePath }
    if ($s) { Write-Host "evidence kept in $($s.runDir)" } else { Write-Host "no active run" }
}
}
