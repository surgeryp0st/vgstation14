# Playtest in one command: builds the server and client in the Tools configuration (optimized, and it loads
# Resources/ConfigPresets/Build/development.toml: no lobby, vg13's Box, you join as Captain, no SS14 arrivals or
# events), stops a game that's still running, starts the server in its own window and the client connected to it.
#
#   .\Tools\_VG\playtest.ps1            build and play
#   .\Tools\_VG\playtest.ps1 -NoBuild   play what's built
#   .\Tools\_VG\playtest.ps1 -Server    only the server (to join from the launcher or another client)
#   .\Tools\_VG\playtest.ps1 -Port 1300 serve on another port (game on UDP, status on TCP; default 1212)

param([switch]$NoBuild, [switch]$Server, [int]$Port = 1212)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root

$dotnetHome = Join-Path $HOME '.dotnet'
if (Test-Path (Join-Path $dotnetHome 'dotnet.exe')) {
    $env:DOTNET_ROOT = $dotnetHome
    $env:PATH = "$dotnetHome;$env:PATH"
}
$env:MSBUILDDISABLENODEREUSE = '1'

# A running game locks bin/.
Get-Process Content.Server, Content.Client -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

if (-not $NoBuild) {
    $projects = @('Content.Server')
    if (-not $Server) { $projects += 'Content.Client' }
    foreach ($project in $projects) {
        Write-Host "Building $project (Tools)..."
        dotnet build $project -c Tools -p:TreatWarningsAsErrors=false -v q -nologo -clp:ErrorsOnly
        if ($LASTEXITCODE -ne 0) { Write-Host "$project failed to build."; exit 1 }
    }
}

Write-Host 'Starting the server...'
# 60 ticks a second: the engine's example server_config.toml, which the build copies next to the server, says 30.
Start-Process dotnet -ArgumentList 'run', '--project', 'Content.Server', '-c', 'Tools', '--no-build', '--', '--cvar', 'net.tickrate=60',
    '--cvar', "net.port=$Port", '--cvar', "status.bind=*:$Port" -WorkingDirectory $root
if ($Server) { exit 0 }

# The client connects once the server answers on its status port, which it opens as the round starts loading.
$deadline = (Get-Date).AddMinutes(3)
while ((Get-Date) -lt $deadline) {
    try {
        Invoke-WebRequest -UseBasicParsing -TimeoutSec 2 "http://localhost:$Port/status" | Out-Null
        break
    } catch { Start-Sleep -Seconds 1 }
}

Write-Host 'Starting the client...'
Start-Process dotnet -ArgumentList 'run', '--project', 'Content.Client', '-c', 'Tools', '--no-build', '--',
    '--connect', '--connect-address', "127.0.0.1:$Port" -WorkingDirectory $root
