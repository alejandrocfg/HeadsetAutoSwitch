param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $compiler)) { throw 'The Windows .NET Framework 4.x C# compiler is required (64-bit Windows).' }
New-Item -ItemType Directory -Force -Path '.\dist' | Out-Null
$sources = @(Get-ChildItem '.\src\*.cs' | ForEach-Object { $_.FullName })
$references = @('/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Runtime.Serialization.dll')
$branding = @('/resource:assets\HeadsetAutoSwitch.ico,HeadsetAutoSwitch.Icon',
    '/resource:assets\HeadsetAutoSwitch.Disabled.ico,HeadsetAutoSwitch.DisabledIcon',
    '/resource:assets\HeadsetAutoSwitch.png,HeadsetAutoSwitch.Mark')
& $compiler /nologo /warnaserror+ /optimize+ /platform:x64 /target:winexe /win32manifest:app.manifest /win32icon:assets\HeadsetAutoSwitch.ico /out:dist\HeadsetAutoSwitch.exe $references $branding $sources
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
Copy-Item '.\App.config' '.\dist\HeadsetAutoSwitch.exe.config' -Force
New-Item -ItemType Directory -Force -Path '.\dist\config' | Out-Null
Copy-Item '.\config\learned-profiles.json' '.\dist\config\learned-profiles.json' -Force
Write-Output 'Built dist\HeadsetAutoSwitch.exe'
if ($Test) {
    & $compiler /nologo /warnaserror+ /optimize+ /platform:x64 /target:exe /main:HeadsetAutoSwitch.Tests /out:dist\HeadsetAutoSwitch.Tests.exe $references $branding $sources '.\tests\Tests.cs'
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & '.\dist\HeadsetAutoSwitch.Tests.exe'
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}
