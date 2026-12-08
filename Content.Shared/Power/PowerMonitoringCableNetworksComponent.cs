using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Power;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedPowerMonitoringConsoleSystem))]
public sealed partial class PowerMonitoringCableNetworksComponent : Component
{
    /// <summary>
    /// A dictionary of the all the nav map chunks that contain anchored power cables
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<Vector2i, PowerCableChunk> AllChunks = new();

    /// <summary>
    /// A dictionary of the all the nav map chunks that contain anchored power cables
    /// that are directly connected to the console's current focus
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<Vector2i, PowerCableChunk> FocusChunks = new();
}

[Serializable, NetSerializable]
public struct PowerCableChunk
{
    public readonly Vector2i Origin;

    /// <summary>
    /// Bitmask dictionary for power cables, 1 for occupied and 0 for empty.
    /// </summary>
    public int[] PowerCableData;

    // VG: vg13 cables are drawn by their ends, not by what lies next to them: for each tile of the chunk, a bit for
    // each way a cable end on it points (VgCableEnds in _VG/Power).
    public byte[] VgEnds;

    public PowerCableChunk(Vector2i origin)
    {
        Origin = origin;
        VgEnds = new byte[SharedPowerMonitoringConsoleSystem.ChunkSize * SharedPowerMonitoringConsoleSystem.ChunkSize]; // VG
        PowerCableData = new int[Enum.GetNames(typeof(CableType)).Length];
    }
}
