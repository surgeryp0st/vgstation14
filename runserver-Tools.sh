#!/usr/bin/env bash
# VG: 60 ticks a second. The engine's example server_config.toml, copied next to the build, says 30.
dotnet run --project Content.Server --configuration Tools -- --cvar net.tickrate=60
read -p "Press enter to continue"
