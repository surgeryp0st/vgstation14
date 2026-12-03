using Robust.Shared.Serialization;

namespace Content.Shared._VG.Chemistry.Machines;

/// <summary>vg13 chemtemper: the beam (heater) or wave (cooler) overlays while it works.</summary>
[Serializable, NetSerializable]
public enum VgChemTemperVisuals : byte
{
    Working,
}
