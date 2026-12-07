using Robust.Shared.Serialization;

namespace Content.Shared._VG.Economy;

/// <summary>vg13 /obj/machinery/pos update_icon(): nothing without power, standby, or working once a cashier is logged in.</summary>
[Serializable, NetSerializable]
public enum VgPosVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum VgPosState : byte
{
    Off,
    Standby,
    Working,
}
