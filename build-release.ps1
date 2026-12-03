param([string]$ExpectedTag, [string]$CompilerPath)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$metadata = Get-Content '.\src\AssemblyInfo.cs' -Raw
$match = [regex]::Match($metadata, 'AssemblyFileVersion\("(\d+\.\d+\.\d+\.0)"\)')
if (-not $match.Success) { throw 'AssemblyFileVersion must have the form major.minor.patch.0.' }
$version = [Version]$match.Groups[1].Value
$tag = "v$($version.Major).$($version.Minor).$($version.Build)"
if ($ExpectedTag -and $ExpectedTag -cne $tag) {
    throw "Release tag '$ExpectedTag' does not match AssemblyFileVersion. Expected '$tag'."
}

& '.\build.ps1' -Test
& '.\build-installer.ps1' -SkipBuild -CompilerPath $CompilerPath
$portable = Join-Path $PSScriptRoot 'dist\HeadsetAutoSwitch-win-x64.zip'
$files = @('dist\HeadsetAutoSwitch.exe', 'dist\HeadsetAutoSwitch.exe.config', 'dist\config', 'README.md', 'docs')
if (Test-Path '.\LICENSE') { $files += 'LICENSE' }
Compress-Archive -Path $files -DestinationPath $portable -Force
$names = @('HeadsetAutoSwitch-Setup-x64.exe', 'HeadsetAutoSwitch-win-x64.zip')
$sums = foreach ($name in $names) {
    $hash = (Get-FileHash (Join-Path $PSScriptRoot ('dist\' + $name)) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
$sums | Set-Content '.\dist\SHA256SUMS.txt' -Encoding ASCII
& '.\tests\ReleaseSmokeTest.ps1'
Write-Output "Release assets for $tag are ready in dist."
