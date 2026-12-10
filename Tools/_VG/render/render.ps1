# Offline renders of NanoUI windows, dialogs and sprites, drawn by the real game client (Clyde, the real fonts,
# styles and textures), so UI and sprite work can be checked in pixels without playing or looking at the screen.
#
# The client runs on a hidden Windows desktop of its own: no window, message box or focus change reaches the
# desktop you're using. It runs `vg_render <job> quit` (Content.Client/_VG/Render/VgRenderRunner.cs, which describes
# the job format), writes the PNGs and report.txt, and quits. It keeps its own config (--self-contained, in
# bin/Content.Client/user_data), so your client settings are not touched.
#
#   .\Tools\_VG\render\render.ps1 -Job Tools\_VG\render\examples\supply.yml
#   .\Tools\_VG\render\render.ps1 -Job my_job.yml -Out C:\somewhere -NoBuild
#
# Files beside the job (data .json/.yml) go with it. Live machine data: see dump.ps1.

param(
    [Parameter(Mandatory = $true)][string]$Job,
    [string]$Out,
    [switch]$NoBuild,
    [int]$TimeoutSec = 240,
    [int]$Width = 1600,
    [int]$Height = 1200,
    [double]$UiScale = 1
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$Job = (Resolve-Path $Job).Path
$jobDir = Split-Path -Parent $Job
if (-not $Out) { $Out = Join-Path $jobDir 'out' }

$dotnetHome = Join-Path $HOME '.dotnet'
if (Test-Path (Join-Path $dotnetHome 'dotnet.exe')) {
    $env:DOTNET_ROOT = $dotnetHome
    $env:PATH = "$dotnetHome;$env:PATH"
}
$env:MSBUILDDISABLENODEREUSE = '1'
$dotnet = (Get-Command dotnet).Source

if (-not $NoBuild) {
    Write-Host 'Building Content.Client (Tools)...'
    Push-Location $root
    dotnet build Content.Client -c Tools -p:TreatWarningsAsErrors=false -v q -nologo -clp:ErrorsOnly
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { Write-Host 'Content.Client failed to build.'; exit 1 }
}

$bin = Join-Path $root 'bin\Content.Client'
$work = Join-Path $bin 'user_data\vg_render'
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory -Force $work | Out-Null
Get-ChildItem $jobDir -File | Where-Object { $_.Extension -in '.yml', '.yaml', '.json' } |
    Copy-Item -Destination $work
Copy-Item $Job (Join-Path $work 'job.yml') -Force
$log = Join-Path $work 'client.log'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class VgHiddenDesktop
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr sa);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcessW(string app, System.Text.StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit,
        uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(IntPtr handle, uint ms);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    static extern bool GetExitCodeProcess(IntPtr process, out uint code);

    const uint GENERIC_ALL = 0x10000000;
    const uint CREATE_NO_WINDOW = 0x08000000;

    // Runs a command line on a desktop of its own and waits: the exit code, or -1 on timeout (then the caller
    // kills the process tree by pid).
    public static int Run(string desktopName, string commandLine, string dir, int timeoutMs, out int pid)
    {
        pid = 0;
        var desktop = CreateDesktopW(desktopName, IntPtr.Zero, IntPtr.Zero, 0, GENERIC_ALL, IntPtr.Zero);
        if (desktop == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "CreateDesktop");
        try
        {
            var si = new STARTUPINFO();
            si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
            si.lpDesktop = desktopName;
            PROCESS_INFORMATION pi;
            if (!CreateProcessW(null, new System.Text.StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false,
                    CREATE_NO_WINDOW, IntPtr.Zero, dir, ref si, out pi))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "CreateProcess");
            pid = pi.dwProcessId;
            try
            {
                if (WaitForSingleObject(pi.hProcess, (uint) timeoutMs) != 0)
                    return -1;
                uint code;
                GetExitCodeProcess(pi.hProcess, out code);
                return (int) code;
            }
            finally
            {
                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
            }
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }
}
'@

$clientArgs = @(
    'Content.Client.dll', '--self-contained',
    '--cvar', "display.width=$Width", '--cvar', "display.height=$Height",
    '--cvar', "display.uiScale=$UiScale", '--cvar', 'interface.resolutionAutoScaleEnabled=false',
    '--cvar', 'display.vsync=false', '--cvar', 'discord.enabled=false',
    '"+vg_render /vg_render/job.yml quit"'
) -join ' '
$cmd = "`"$env:ComSpec`" /c `"`"$dotnet`" $clientArgs > `"$log`" 2>&1`""

Write-Host 'Rendering on a hidden desktop...'
$pidOut = 0
$code = [VgHiddenDesktop]::Run("vgrender_$PID", $cmd, $bin, $TimeoutSec * 1000, [ref]$pidOut)
if ($code -eq -1) {
    Write-Host "Timed out after $TimeoutSec s; stopping the client."
    & taskkill /T /F /PID $pidOut | Out-Null
}

New-Item -ItemType Directory -Force $Out | Out-Null
$outDir = Join-Path $work 'out'
if (Test-Path $outDir) { Copy-Item (Join-Path $outDir '*') $Out -Force }
Copy-Item $log $Out -Force -ErrorAction SilentlyContinue

$report = Join-Path $Out 'report.txt'
if (Test-Path (Join-Path $outDir 'report.txt')) {
    Get-Content $report
} else {
    Write-Host "No report: the client did not finish. Last lines of $log :"
    Get-Content $log -Tail 30 -ErrorAction SilentlyContinue
    exit 1
}
Write-Host "PNGs in $Out"
