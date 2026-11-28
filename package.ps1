[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'packaging/manifest.json') -Raw | ConvertFrom-Json
if ($manifest.name -cnotmatch '^[A-Za-z0-9_]{1,128}$' -or $manifest.version_number -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') {
    throw 'The package name or release version does not meet the manifest rules for both stores.'
}
if ([string]::IsNullOrWhiteSpace($manifest.description) -or $manifest.description.Length -gt 250 -or $manifest.website_url -isnot [string]) {
    throw 'Set a description of up to 250 characters and a website_url string (which can be empty).'
}
if ($manifest.dependencies -isnot [array] -or $manifest.dependencies.Count -ne 1 -or
    $manifest.dependencies[0] -cnotmatch '^denikson-BepInExPack_Valheim-\d+\.\d+\.\d+$') {
    throw 'Declare the tested BepInExPack Valheim version as the sole Thunderstore dependency.'
}

$iconPath = Join-Path $PSScriptRoot 'packaging/icon.png'
$icon = [System.IO.File]::ReadAllBytes($iconPath)
# Check the PNG signature followed by the IHDR width and height (big endian).
if ($icon.Length -lt 24 -or [BitConverter]::ToString($icon[0..7]) -ne '89-50-4E-47-0D-0A-1A-0A' -or
    [BitConverter]::ToString($icon[12..23]) -ne '49-48-44-52-00-00-01-00-00-00-01-00') {
    throw 'The marketplace icon must be a 256 by 256 PNG.'
}

& (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release
$dist = Join-Path $PSScriptRoot 'dist'
$folder = Join-Path $dist 'ForgeOfPotentialRepair'
$plugin = Join-Path $folder 'ForgeOfPotentialRepair.dll'
$dll = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($plugin)
# Store identifiers allow underscores but cannot contain the punctuation in the display name.
$productSlug = $dll.ProductName -creplace '[^A-Za-z0-9]+', '_'
if ($dll.FileVersion -ne "$($manifest.version_number).0" -or $productSlug -cne $manifest.name) {
    throw 'The manifest name and version must match the compiled DLL product name and version.'
}

# Explicit file list keeps local config, logs, game assemblies and build references out of the ZIPs.
$payload = [ordered]@{
    'icon.png' = $iconPath
    'README.md' = (Join-Path $PSScriptRoot 'packaging/README.md')
    'CHANGELOG.md' = (Join-Path $folder 'CHANGELOG.md')
    'ForgeOfPotentialRepair.dll' = $plugin
}
$scratch = Join-Path $PSScriptRoot '.build'
New-Item -ItemType Directory -Path $scratch -Force | Out-Null
$encoding = [System.Text.UTF8Encoding]::new($false)
$stem = "$($manifest.name)-$($manifest.version_number)"

$archives = foreach ($store in 'thunderstore', 'hexium') {
    $metadata = [ordered]@{
        name = $manifest.name
        version_number = $manifest.version_number
        website_url = $manifest.website_url
        description = $manifest.description
        dependencies = @()
    }
    # Hexium supplies BepInEx as the game's loader rather than a package dependency.
    if ($store -eq 'thunderstore') { $metadata.dependencies = $manifest.dependencies }
    $expectedJson = $metadata | ConvertTo-Json -Depth 4
    $temporaryZip = Join-Path $scratch ("package-{0}.zip" -f [Guid]::NewGuid().ToString('N'))
    $zip = [System.IO.Compression.ZipFile]::Open($temporaryZip, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $writer = [System.IO.StreamWriter]::new($zip.CreateEntry('manifest.json').Open(), $encoding)
        try { $writer.WriteLine($expectedJson) } finally { $writer.Dispose() }
        foreach ($entry in $payload.GetEnumerator()) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $entry.Value, $entry.Key) | Out-Null
        }
    }
    finally { $zip.Dispose() }

    $zip = [System.IO.Compression.ZipFile]::OpenRead($temporaryZip)
    try {
        $expected = @('manifest.json') + @($payload.Keys)
        if (Compare-Object -CaseSensitive -ReferenceObject $expected -DifferenceObject @($zip.Entries.FullName)) {
            throw "Unexpected files in the $store archive."
        }
        $reader = [System.IO.StreamReader]::new($zip.GetEntry('manifest.json').Open(), $encoding)
        try {
            if ($reader.ReadToEnd().Trim() -cne $expectedJson) { throw "Unexpected $store manifest." }
        }
        finally { $reader.Dispose() }
        foreach ($entry in $payload.GetEnumerator()) {
            $stream = $zip.GetEntry($entry.Key).Open()
            try {
                if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $entry.Value).Hash) {
                    throw "$store entry '$($entry.Key)' does not match the build output."
                }
            }
            finally { $stream.Dispose() }
        }
    }
    finally { $zip.Dispose() }

    $destination = Join-Path $dist "$stem-$store.zip"
    Move-Item -LiteralPath $temporaryZip -Destination $destination -Force
    $destination
}

$checksums = foreach ($archive in $archives) {
    $hash = Get-FileHash -Algorithm SHA256 -LiteralPath $archive
    '{0}  {1}' -f $hash.Hash.ToLowerInvariant(), [System.IO.Path]::GetFileName($archive)
}
[System.IO.File]::WriteAllLines((Join-Path $dist "$stem-SHA256SUMS.txt"), [string[]]$checksums, $encoding)
$archives | ForEach-Object { Write-Output "Validated package: $_" }
