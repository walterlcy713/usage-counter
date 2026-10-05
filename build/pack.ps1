<#
.SYNOPSIS
  Publishes QuotaBot self-contained for win-x64 and packs a Velopack release into releases/.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File build/pack.ps1 -Version 0.1.0
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$RepoUrl = '',
    [string]$Configuration = 'Release',
    # Skips vpk's check that Program.Main calls VelopackApp.Build().Run().
    # Only for local builds of an App that does not integrate Velopack yet; releases must not use it.
    [switch]$SkipVeloAppCheck
)

$ErrorActionPreference = 'Stop'

function Invoke-Step([string]$Name, [scriptblock]$Command) {
    Write-Host "==> $Name"
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Name failed with exit code $LASTEXITCODE" }
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src\QuotaBot.App\QuotaBot.App.csproj'
$publishDir = Join-Path $repoRoot 'publish'
$releasesDir = Join-Path $repoRoot 'releases'

Push-Location $repoRoot
try {
    if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }

    Invoke-Step 'dotnet tool restore' { dotnet tool restore }

    Invoke-Step 'dotnet publish' {
        dotnet publish $project -c $Configuration -r win-x64 --self-contained true `
            "-p:Version=$Version" "-p:QuotaBotRepoUrl=$RepoUrl" -o $publishDir
    }

    $extraPackArgs = @()
    if ($SkipVeloAppCheck) { $extraPackArgs += '--skipVeloAppCheck' }

    Invoke-Step 'vpk pack' {
        dotnet vpk pack --packId QuotaBot --packTitle QuotaBot --packVersion $Version `
            --packDir $publishDir --mainExe QuotaBot.exe --shortcuts 'StartMenuRoot,Startup' `
            --outputDir $releasesDir @extraPackArgs
    }

    Write-Host '==> Produced files'
    Get-ChildItem $releasesDir | Format-Table Name, Length -AutoSize | Out-String | Write-Host
}
finally {
    Pop-Location
}
