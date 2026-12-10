// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/power/rad_collector (collector.dm): bolted on a wire with a plasma tank in and switched on,
///     it turns the singularity's pulses into power (plasma moles × pulse × 3.5 W) and slowly burns its plasma.
/// </summary>
[RegisterComponent]
public sealed partial class VgRadCollectorComponent : Component
{
    public const string TankSlot = "vg_rad_collector_tank";

    [ViewVariables]
    public bool Active;

    /// <summary>vg13 locked: an ID locks the controls while it runs.</summary>
    [ViewVariables]
    public bool Locked;

    /// <summary>vg13 last_power: gathered since the last machine tick.</summary>
    [ViewVariables]
    public float LastPower;

    /// <summary>vg13 total_power_last_cycle: what the multitool reads, and what it gives the wire.</summary>
    [ViewVariables]
    public float TotalLastCycle;

    /// <summary>vg13 drain_ratio.</summary>
    [DataField]
    public float DrainRatio = 3.5f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

[Serializable, NetSerializable]
public enum VgRadCollectorVisuals : byte
{
    Active,
    Tank,
}
