param([string]$ScreenshotPath, [switch]$Discovery, [string]$ExecutablePath)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') {
    throw 'Run this UI check with Windows PowerShell (powershell.exe), not pwsh.exe.'
}
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
public static class SmokeWindow {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool Visitor(IntPtr window, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, Visitor visitor, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor visitor, IntPtr param);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr context, uint flags);
    public static IntPtr FindForm(int process, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr window, IntPtr param) {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != process || !IsWindowVisible(window)) return true;
            var text = new StringBuilder(2048);
            GetWindowText(window, text, text.Capacity);
            if (text.ToString() != title) return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }
    public static string[] Names(IntPtr window) {
        var names = new List<string>();
        EnumChildWindows(window, delegate(IntPtr child, IntPtr param) {
            var text = new StringBuilder(2048);
            GetWindowText(child, text, text.Capacity);
            if (text.Length > 0) names.Add(text.ToString());
            return true;
        }, IntPtr.Zero);
        return names.ToArray();
    }
}
'@
$exe = if ($ExecutablePath) { $ExecutablePath } elseif ($Discovery) {
    Join-Path (Split-Path $PSScriptRoot -Parent) 'dist\HeadsetAutoSwitch.Tests.exe'
} else { Join-Path (Split-Path $PSScriptRoot -Parent) 'dist\HeadsetAutoSwitch.exe' }
$settings = Join-Path $env:LOCALAPPDATA 'HeadsetAutoSwitch\settings.json'
function Get-SettingsHash {
    if (-not (Test-Path $settings)) { return '' }
    $stream = [System.IO.File]::OpenRead($settings)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)) }
    finally { $sha.Dispose(); $stream.Dispose() }
}
$beforeHash = Get-SettingsHash
$run = Get-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$beforeRun = $run.GetValue('HeadsetAutoSwitch')
$argument = if ($Discovery) { '--discovery-smoke-test' } else { '--smoke-test' }
$process = Start-Process $exe -ArgumentList $argument -PassThru
try {
    $title = if ($Discovery) { 'Headset AutoSwitch - Discover a headset' } else { 'Headset AutoSwitch - Settings' }
    $deadline = (Get-Date).AddSeconds(10)
    do {
        Start-Sleep -Milliseconds 100
        $process.Refresh()
        $window = [SmokeWindow]::FindForm($process.Id, $title)
    } while ($window -eq [IntPtr]::Zero -and -not $process.HasExited -and (Get-Date) -lt $deadline)
    if ($window -eq [IntPtr]::Zero) { throw 'Expected application window did not appear.' }
    Start-Sleep -Milliseconds 200
    $names = [SmokeWindow]::Names($window)
    $requiredNames = if ($Discovery) {
        @('Discover a headset', 'Scan with receiver unplugged', 'Refresh audio receivers',
            'Advanced: include devices not linked to audio', 'Begin setup', 'Cancel')
    } else { @('Enable automatic switching', 'Start at Windows login (current user)', 'Changes are saved automatically.', 'Close to tray', 'Discover / add a headset...') }
    if (-not $Discovery -and $names -contains 'Save settings') { throw 'Obsolete Save settings button is still present.' }
    foreach ($required in $requiredNames) {
        if ($names -notcontains $required) { throw "Required control missing: $required. Found: $($names -join '; ')" }
    }
    $safeText = if ($Discovery) { 'Discovery preview - no input capture or settings writes.' } else {
        'UI smoke test - monitoring, switching and settings writes disabled.'
    }
    if ($names -notcontains $safeText) {
        throw 'Safe smoke-test mode is not active.'
    }
    if ($ScreenshotPath) {
        $rect = New-Object SmokeWindow+Rect
        if (-not [SmokeWindow]::GetWindowRect($window, [ref]$rect)) { throw 'Cannot get window bounds.' }
        $bitmap = New-Object System.Drawing.Bitmap(($rect.Right - $rect.Left), ($rect.Bottom - $rect.Top))
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $dc = $graphics.GetHdc()
        try {
            if (-not [SmokeWindow]::PrintWindow($window, $dc, 2)) { throw 'Window screenshot failed.' }
        } finally { $graphics.ReleaseHdc($dc) }
        try { $bitmap.Save($ScreenshotPath) } finally { $graphics.Dispose(); $bitmap.Dispose() }
    }
    if (-not $process.WaitForExit(10000)) { throw 'Smoke test did not exit.' }
    $process.Refresh()
    if ($process.ExitCode -ne 0) { throw "Smoke test failed: $($process.ExitCode)" }
} finally {
    $process.Refresh()
    if (-not $process.HasExited) { Stop-Process -Id $process.Id }
}
$afterHash = Get-SettingsHash
if ($beforeHash -ne $afterHash) { throw 'Smoke test modified app settings.' }
if ($beforeRun -ne $run.GetValue('HeadsetAutoSwitch')) { throw 'Smoke test modified login startup.' }
Write-Output 'PASS: required UI controls, safe smoke mode, clean exit, no settings/startup changes.'
