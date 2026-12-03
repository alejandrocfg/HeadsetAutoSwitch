$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$generator = Join-Path $env:TEMP ('HeadsetAutoSwitch-Artwork-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /warnaserror+ /target:exe "/out:$generator" /r:System.Drawing.dll (Join-Path $PSScriptRoot 'BrandingArtwork.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Artwork generator build failed.' }
    & $generator (Join-Path $root 'assets')
    if ($LASTEXITCODE -ne 0) { throw 'Artwork generation failed.' }
} finally {
    if (Test-Path -LiteralPath $generator) { Remove-Item -LiteralPath $generator }
}
