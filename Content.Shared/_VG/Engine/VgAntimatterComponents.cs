// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/power/am_control_unit (modules/power/antimatter/control.dm): bolted down, it links the
///     reactor sections deployed around it; switched on with a fuel jar in, every 8 s it injects fuel into its cores
///     and puts (fuel / cores) × fuel × 20000 W on the wire, more fuel than twice its cores can take damaging them.
/// </summary>
[RegisterComponent]
public sealed partial class VgAmControlComponent : Component
{
    public const string JarSlot = "vg_am_fuel_jar";

    /// <summary>vg13 active.</summary>
    [ViewVariables]
    public bool Active;

    /// <summary>vg13 fuel_injection: units injected each power cycle, at least 1.</summary>
    [DataField]
    public int FuelInjection = 2;

    /// <summary>vg13 stability: 0 and the control unit is gone.</summary>
    [DataField]
    public float Stability = 100;

    /// <summary>vg13 linked_shielding and linked_cores.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Shielding = new(), Cores = new();

    /// <summary>vg13 reported_core_efficiency: what its cores count for (1 each).</summary>
    [ViewVariables]
    public float CoreEfficiency;

    /// <summary>vg13 stored_core_stability: its cores' average stability.</summary>
    [ViewVariables]
    public float CoreStability;

    /// <summary>vg13 stored_power: watts on the wire each tick, set each power cycle.</summary>
    [ViewVariables]
    public float StoredPower;

    /// <summary>vg13 power_cycle: machine ticks since fuel was last injected (every 4).</summary>
    [ViewVariables]
    public int PowerCycle;

    /// <summary>vg13 exploding: a core gave way under the fuel; it blows on the next tick.</summary>
    [ViewVariables]
    public bool Exploding;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

/// <summary>
///     vg13 /obj/machinery/am_shielding: an antimatter reactor section, linked to a control unit. One with sections or
///     the control unit all around it (all eight ways) is a core.
/// </summary>
[RegisterComponent]
public sealed partial class VgAmShieldingComponent : Component
{
    [ViewVariables]
    public EntityUid? Control;

    /// <summary>vg13 processing: it's a core.</summary>
    [ViewVariables]
    public bool Core;

    /// <summary>vg13 stability: 0 and it melts.</summary>
    [DataField]
    public float Stability = 100;

    /// <summary>vg13 efficiency: what it counts for as a core.</summary>
    [DataField]
    public float Efficiency = 1;
}

/// <summary>vg13 /obj/item/device/am_shielding_container: a packaged reactor section; a multitool deploys it.</summary>
[RegisterComponent]
public sealed partial class VgAmShieldingContainerComponent : Component;

/// <summary>vg13 /obj/item/weapon/am_containment: an antimatter fuel jar. A singularity's pulses refill it.</summary>
[RegisterComponent]
public sealed partial class VgAmContainmentComponent : Component
{
    [DataField]
    public float Fuel = 1000;

    [DataField]
    public float FuelMax = 1000;

    /// <summary>vg13 stability: explosions wear it down before one sets it off.</summary>
    [DataField]
    public float Stability = 100;

    /// <summary>vg13 icon_state: the jar's look, and the control unit's overlay (control-&lt;this&gt;).</summary>
    [DataField]
    public string JarState = "jar";
}

[Serializable, NetSerializable]
public enum VgAntimatterVisuals : byte
{
    /// <summary>The sprite's state: control, control_on, core1, shield_5, ...</summary>
    State,
    /// <summary>The control unit's jar overlay (control-jar, ...) or "" for none.</summary>
    Jar,
    /// <summary>A section's core glow (core_overlay) shows.</summary>
    CoreGlow,
    /// <summary>A jar's gauge, 0 to 8.</summary>
    Gauge,
}

[Serializable, NetSerializable]
public enum VgAntimatterLayers : byte
{
    Base,
    Overlay,
}
