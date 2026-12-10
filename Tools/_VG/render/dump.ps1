# Saves machines' NanoUI windows as the server builds them (template, title, size, data) to <prototype>.json, for
# render.ps1 to draw with `data: <prototype>.json`. Runs the explicit integration test VgRenderDumpTest, which spawns
# each prototype and a viewer (MobHuman, or -Actor) on a test map. Takes a minute or two.
#
#   .\Tools\_VG\render\dump.ps1 -Entities VgSupplyConsole,VgMerchComputer -Out Tools\_VG\render\examples
#
# The build is the integration tests' own (Debug); -NoBuild skips it.

param(
    [Parameter(Mandatory = $true)][string[]]$Entities,
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Actor = 'MobHuman',
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$Entities = $Entities | ForEach-Object { $_ -split "," } | Where-Object { $_ }
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path

$dotnetHome = Join-Path $HOME '.dotnet'
if (Test-Path (Join-Path $dotnetHome 'dotnet.exe')) {
    $env:DOTNET_ROOT = $dotnetHome
    $env:PATH = "$dotnetHome;$env:PATH"
}
$env:MSBUILDDISABLENODEREUSE = '1'

Push-Location $root
try {
    if (-not $NoBuild) {
        dotnet build Content.IntegrationTests -v q -nologo -clp:ErrorsOnly
        if ($LASTEXITCODE -ne 0) { Write-Host 'Content.IntegrationTests failed to build.'; exit 1 }
    }
    $env:VG_RENDER_DUMP = ($Entities -join ',')
    $env:VG_RENDER_DUMP_DIR = $Out
    $env:VG_RENDER_ACTOR = $Actor
    dotnet test Content.IntegrationTests --no-build --filter 'FullyQualifiedName~VgRenderDumpTest' -- NUnit.NumberOfTestWorkers=1 |
        Select-String -Pattern 'Passed|Failed|error|Total' | ForEach-Object { $_.Line }
    $code = $LASTEXITCODE
} finally {
    Remove-Item Env:VG_RENDER_DUMP, Env:VG_RENDER_DUMP_DIR, Env:VG_RENDER_ACTOR -ErrorAction SilentlyContinue
    Pop-Location
}
foreach ($e in $Entities) {
    $file = Join-Path $Out "$e.json"
    if (Test-Path $file) { Write-Host "wrote $file" } else { Write-Host "no dump for $e" }
}
exit $code
