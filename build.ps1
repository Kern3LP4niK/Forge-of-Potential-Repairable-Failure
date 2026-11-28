[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$projectPath = Join-Path $PSScriptRoot 'src/ForgeOfPotentialRepair/ForgeOfPotentialRepair.csproj'
$outputPath = Join-Path $PSScriptRoot "src/ForgeOfPotentialRepair/bin/$Configuration/net472/ForgeOfPotentialRepair.dll"
$distributionPath = Join-Path $PSScriptRoot 'dist/ForgeOfPotentialRepair'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'A .NET SDK and the .NET Framework 4.7.2 targeting pack are required to build this project.'
}

# Keep SDK caches inside this checkout and restore the caller's environment afterward.
$buildEnvironment = @{
    DOTNET_CLI_HOME = (Join-Path $PSScriptRoot '.dotnet')
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    NUGET_PACKAGES = (Join-Path $PSScriptRoot '.cache/nuget')
}
$previousEnvironment = @{}

try {
    foreach ($entry in $buildEnvironment.GetEnumerator()) {
        $previousEnvironment[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key, 'Process')
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }

    & dotnet build $projectPath --configuration $Configuration --nologo --disable-build-servers "-p:RestoreConfigFile=$(Join-Path $PSScriptRoot 'NuGet.Config')" -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed with exit code $LASTEXITCODE."
    }

    New-Item -ItemType Directory -Path $distributionPath -Force | Out-Null
    Copy-Item -LiteralPath $outputPath -Destination (Join-Path $distributionPath 'ForgeOfPotentialRepair.dll') -Force
    foreach ($document in @('README.md', 'CHANGELOG.md')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $document) -Destination (Join-Path $distributionPath $document) -Force
    }
    Write-Output "Built mod: $(Join-Path $distributionPath 'ForgeOfPotentialRepair.dll')"
}
finally {
    foreach ($entry in $previousEnvironment.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }
}
