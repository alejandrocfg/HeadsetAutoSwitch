$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist'
$names = @('HeadsetAutoSwitch-Setup-x64.exe', 'HeadsetAutoSwitch-win-x64.zip')
$lines = @(Get-Content (Join-Path $dist 'SHA256SUMS.txt'))
if ($lines.Count -ne $names.Count) { throw 'Release checksum file must list exactly the installer and portable ZIP.' }
foreach ($name in $names) {
    $path = Join-Path $dist $name
    if (-not (Test-Path $path) -or (Get-Item $path).Length -eq 0) { throw "Release asset is missing or empty: $name" }
    $expected = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $name
    if ($lines -cnotcontains $expected) { throw "Missing or incorrect SHA256 checksum for $name" }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $dist 'HeadsetAutoSwitch-win-x64.zip'))
try {
    $expectedFiles = @('HeadsetAutoSwitch.exe', 'HeadsetAutoSwitch.exe.config', 'README.md',
        'config/learned-profiles.json', 'docs/PUBLISHING.md',
        'docs/images/settings.png', 'docs/images/discovery.png')
    if (Test-Path (Join-Path $root 'LICENSE')) { $expectedFiles += 'LICENSE' }
    $entries = @($zip.Entries | Where-Object { $_.Name } | ForEach-Object { $_.FullName.Replace('\', '/') })
    if (@(Compare-Object $expectedFiles $entries).Count -ne 0) {
        throw "Portable ZIP contents differ from the expected runtime files: $($entries -join ', ')"
    }
    $entry = $zip.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq 'config/learned-profiles.json' }
    $stream = $entry.Open()
    $reader = New-Object IO.StreamReader($stream)
    try { $catalog = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    if ($catalog.Version -ne 1 -or $null -eq $catalog.Profiles) { throw 'Packaged default catalog is invalid.' }
    foreach ($profile in $catalog.Profiles) {
        if ($profile.ReceiverPath -or -not $profile.UsbInterface) {
            throw 'Portable catalog includes a computer-specific path or is missing its interface identifier.'
        }
    }
    if (Test-Path (Join-Path $root 'LICENSE')) {
        $license = $zip.Entries | Where-Object { $_.FullName -eq 'LICENSE' }
        $reader = New-Object IO.StreamReader($license.Open())
        try {
            if ($reader.ReadToEnd() -cne [IO.File]::ReadAllText((Join-Path $root 'LICENSE'))) {
                throw 'Packaged license differs from the source LICENSE.'
            }
        } finally { $reader.Dispose() }
    }
}
finally { $zip.Dispose() }
Write-Output 'PASS: installer and portable assets, SHA256 checksums, runtime-only ZIP contents, and separate portable profile JSON.'
