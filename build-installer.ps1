param([string]$CompilerPath, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not $CompilerPath) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $CompilerPath = $command.Source }
    else {
        $candidates = @(
            (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
            (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
        )
        $CompilerPath = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    }
}
if (-not $CompilerPath -or -not (Test-Path $CompilerPath)) {
    throw 'Inno Setup 6 is required to build the installer. Install it with: winget install --id JRSoftware.InnoSetup --exact --scope user'
}
if (-not $SkipBuild) { & (Join-Path $PSScriptRoot 'build.ps1') }
& $CompilerPath /Qp (Join-Path $PSScriptRoot 'installer\HeadsetAutoSwitch.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
Write-Output 'Built dist\HeadsetAutoSwitch-Setup-x64.exe'
