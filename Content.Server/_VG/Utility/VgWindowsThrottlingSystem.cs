using System.Runtime.InteropServices;

namespace Content.Server._VG.Utility;

/// <summary>
///     Windows 11 throttles background, windowless processes ("efficiency mode"): their threads may wake late and their
///     timer resolution request (the engine's <c>sys.win_tick_period</c>) is ignored. A local test server runs as just
///     such a process, so its network thread read player input in late bursts and players rubber-banded on local
///     servers only. This opts the server process out of both, as Microsoft documents for latency-sensitive processes.
/// </summary>
public sealed partial class VgWindowsThrottlingSystem : EntitySystem
{
    private const int ProcessPowerThrottling = 4; // PROCESS_INFORMATION_CLASS.ProcessPowerThrottling
    private const uint ProcessPowerThrottlingCurrentVersion = 1;
    private const uint ExecutionSpeed = 0x1; // PROCESS_POWER_THROTTLING_EXECUTION_SPEED
    private const uint IgnoreTimerResolution = 0x4; // PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int informationClass,
        ref ProcessPowerThrottlingState information, uint size);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    public override void Initialize()
    {
        base.Initialize();

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;

        // Control both behaviours, with neither turned on: always full speed, and timer requests are honoured.
        var state = new ProcessPowerThrottlingState
        {
            Version = ProcessPowerThrottlingCurrentVersion,
            ControlMask = ExecutionSpeed | IgnoreTimerResolution,
            StateMask = 0,
        };

        if (SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state,
                (uint) Marshal.SizeOf<ProcessPowerThrottlingState>()))
        {
            Log.Info("Opted out of Windows power throttling (background efficiency mode and timer resolution).");
        }
        else
        {
            Log.Warning($"Couldn't opt out of Windows power throttling: error {Marshal.GetLastWin32Error()}.");
        }
    }
}
