param([string]$InstallerPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $InstallerPath) { $InstallerPath = Join-Path $root 'dist\HeadsetAutoSwitch-Setup-x64.exe' }
$InstallerPath = (Resolve-Path $InstallerPath).Path
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{D8CE37A5-9815-4A9A-87DD-A1C173F2BA10}_is1'
if (Test-Path $uninstallKey) {
    throw 'An installed copy already exists. This test refuses to replace or uninstall it.'
}
if (Get-Process -Name HeadsetAutoSwitch -ErrorAction SilentlyContinue) {
    throw 'Exit Headset AutoSwitch before running the installer smoke test.'
}
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$run = Get-Item $runKey
$originalStartup = $run.GetValue('HeadsetAutoSwitch', $null)
$originalKind = if ($null -ne $originalStartup) { $run.GetValueKind('HeadsetAutoSwitch') } else { $null }
$data = Join-Path $env:LOCALAPPDATA 'HeadsetAutoSwitch\settings.json'
$beforeHash = if (Test-Path $data) { (Get-FileHash $data).Hash } else { '' }
$name = 'HeadsetAutoSwitch-installer-' + [Guid]::NewGuid().ToString('N')
$testRoot = Join-Path ([IO.Path]::GetTempPath()) $name
$target = Join-Path $testRoot 'app'
$group = 'Headset AutoSwitch Installer Test ' + [Guid]::NewGuid().ToString('N')
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) ($group + '\Headset AutoSwitch.lnk')
$uninstaller = Join-Path $target 'unins000.exe'
$exe = Join-Path $target 'HeadsetAutoSwitch.exe'
$json = Join-Path $target 'config\learned-profiles.json'
$complete = $false
New-Item -ItemType Directory -Path $testRoot | Out-Null

function Install-TestCopy {
    param([string]$LogName)
    $args = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART',
        ('/DIR="' + $target + '"'), ('/GROUP="' + $group + '"'), '/TASKS=""',
        ('/LOG="' + (Join-Path $testRoot $LogName) + '"'))
    $process = Start-Process $InstallerPath -ArgumentList $args -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Installer exited with $($process.ExitCode). Logs: $testRoot" }
}

function Uninstall-TestCopy {
    $args = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART',
        ('/LOG="' + (Join-Path $testRoot 'uninstall.log') + '"'))
    $process = Start-Process $uninstaller -ArgumentList $args -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Uninstaller exited with $($process.ExitCode). Logs: $testRoot" }
}

try {
    # This entry is restored exactly in finally; the application is never enabled.
    New-ItemProperty $runKey -Name 'HeadsetAutoSwitch' -Value ('"' + (Join-Path $root 'dist\HeadsetAutoSwitch.exe') + '" --tray') -PropertyType String -Force | Out-Null
    Install-TestCopy 'install.log'
    foreach ($path in @($exe, $json, ($exe + '.config'), $uninstaller, $shortcut)) {
        if (-not (Test-Path $path)) { throw "Installed file/shortcut missing: $path" }
    }
    if (-not (Test-Path $uninstallKey)) { throw 'Installed app is missing from Windows uninstall registration.' }
    if ((Get-Item $runKey).GetValue('HeadsetAutoSwitch') -ne ('"' + $exe + '" --tray')) {
        throw 'Existing startup preference was not migrated to the installed path.'
    }
    $catalog = Get-Content $json -Raw | ConvertFrom-Json
    $catalog.Profiles[0].DisplayName = 'Installer test: preserve edited default'
    $catalog | ConvertTo-Json -Depth 10 | Set-Content $json -Encoding UTF8
    $editedHash = (Get-FileHash $json).Hash
    Install-TestCopy 'reinstall.log'
    if ((Get-FileHash $json).Hash -ne $editedHash) { throw 'Reinstallation overwrote edited external defaults.' }
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'SmokeTest.ps1') -ExecutablePath $exe
    if ($LASTEXITCODE -ne 0) { throw 'Installed executable smoke test failed.' }
    Uninstall-TestCopy
    if ((Test-Path $exe) -or (Test-Path $json) -or (Test-Path $shortcut) -or (Test-Path $uninstallKey)) {
        throw 'Uninstall left application files, shortcut or uninstall registration.'
    }
    if ((Get-Item $runKey).GetValue('HeadsetAutoSwitch', $null)) { throw 'Uninstall left its startup entry.' }
    Install-TestCopy 'fresh-install.log'
    if ((Get-Item $runKey).GetValue('HeadsetAutoSwitch', $null)) { throw 'Fresh installation unexpectedly enabled login startup.' }
    $otherStartup = '"' + (Join-Path $root 'dist\HeadsetAutoSwitch.exe') + '" --tray'
    New-ItemProperty $runKey -Name 'HeadsetAutoSwitch' -Value $otherStartup -PropertyType String -Force | Out-Null
    Uninstall-TestCopy
    if ((Get-Item $runKey).GetValue('HeadsetAutoSwitch', $null) -ne $otherStartup) {
        throw 'Uninstall removed a startup entry belonging to another copy.'
    }
    $afterHash = if (Test-Path $data) { (Get-FileHash $data).Hash } else { '' }
    if ($afterHash -ne $beforeHash) { throw 'Installation/uninstallation modified user settings.' }
    $complete = $true
}
finally {
    try {
        if ((Test-Path $uninstallKey) -and (Test-Path $uninstaller)) { Uninstall-TestCopy }
    }
    finally {
        if ($null -eq $originalStartup) {
            Remove-ItemProperty $runKey -Name 'HeadsetAutoSwitch' -ErrorAction SilentlyContinue
        } else {
            New-ItemProperty $runKey -Name 'HeadsetAutoSwitch' -Value $originalStartup -PropertyType $originalKind -Force | Out-Null
        }
        $run.Dispose()
        if ($complete) { Remove-Item -LiteralPath $testRoot -Recurse -Force }
        else { Write-Warning "Installer smoke test did not complete. Diagnostic files remain at $testRoot" }
    }
}
Write-Output 'PASS: per-user install, shortcuts, startup migration, external JSON, reinstall preservation, installed UI, uninstall, and unchanged user settings.'
