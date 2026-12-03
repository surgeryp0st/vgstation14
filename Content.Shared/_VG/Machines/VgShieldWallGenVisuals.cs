using Robust.Shared.Serialization;

namespace Content.Shared._VG.Machines;

/// <summary>vg13 shield wall generator: on (Shield_Gen +a) or off (Shield_Gen).</summary>
[Serializable, NetSerializable]
public enum VgShieldWallGenVisuals : byte
{
    Active,
}
