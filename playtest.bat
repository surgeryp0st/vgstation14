@echo off
rem VG: playtest in one double-click. Builds the server and client in the Tools configuration (no lobby, vg13's Box,
rem you join as Captain), stops a game that's still running, starts the server in its own window, waits for it to
rem answer, then starts the client connected to it.
rem
rem   playtest.bat           build and play
rem   playtest.bat nobuild   play what's already built
rem   playtest.bat server    build and start only the server
setlocal
cd /d "%~dp0"

rem The .NET 10 SDK this repo needs lives in %USERPROFILE%\.dotnet, which isn't on PATH by default.
if exist "%USERPROFILE%\.dotnet\dotnet.exe" (
    set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
    set "PATH=%USERPROFILE%\.dotnet;%PATH%"
)
set MSBUILDDISABLENODEREUSE=1
set DOTNET_CLI_TELEMETRY_OPTOUT=1

where dotnet >nul 2>&1 || goto nodotnet
dotnet --list-sdks | findstr /b "10." >nul || goto nodotnet

rem The engine and its libraries are git submodules; a stale one (an old Lidgren, say) breaks the build.
echo Updating the engine submodules...
git submodule update --init --recursive || goto fail

rem A running game locks bin\.
taskkill /f /im Content.Server.exe >nul 2>&1
taskkill /f /im Content.Client.exe >nul 2>&1

if /i "%~1"=="nobuild" goto start

echo Building the server (Tools)... the first build takes a few minutes.
dotnet build Content.Server -c Tools -p:TreatWarningsAsErrors=false -nologo -v q -clp:ErrorsOnly
if errorlevel 1 goto fail
if /i "%~1"=="server" goto start
echo Building the client (Tools)...
dotnet build Content.Client -c Tools -p:TreatWarningsAsErrors=false -nologo -v q -clp:ErrorsOnly
if errorlevel 1 goto fail

:start
echo Starting the server...
rem 60 ticks a second: the engine's example server_config.toml, copied next to the build, says 30.
start "vgstation14 server" cmd /k dotnet run --project Content.Server -c Tools --no-build -- --cvar net.tickrate=60
if /i "%~1"=="server" goto done

rem The server answers on its status port once the round starts loading.
echo Waiting for the server to come up...
set /a tries=0
:wait
curl -s -o nul -m 2 http://localhost:1212/status && goto client
set /a tries+=1
if %tries% geq 180 (
    echo The server didn't answer in 3 minutes; check its window for errors.
    goto fail
)
timeout /t 1 /nobreak >nul
goto wait

:client
echo Starting the client...
start "vgstation14 client" dotnet run --project Content.Client -c Tools --no-build -- --connect --connect-address 127.0.0.1:1212

:done
echo Done. Close the server window to stop the game.
timeout /t 5 >nul
exit /b 0

:fail
echo.
echo Something failed - see the errors above.
pause
exit /b 1

:nodotnet
echo The .NET 10 SDK isn't installed. Get the x64 SDK from https://dotnet.microsoft.com/download/dotnet/10.0
echo (or into %USERPROFILE%\.dotnet), then run this again.
pause
exit /b 1
