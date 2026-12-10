// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/field_generator (field_generator.dm): a thermal battery charged by emitter beams. Switched
///     on, it warms up for 10 s, then throws containment fields to every switched-on generator in line with it up to 8
///     tiles away, and pays for its fields out of its charge (or its neighbours'). Server-side
///     (<c>VgFieldGeneratorSystem</c>).
/// </summary>
[RegisterComponent]
public sealed partial class VgFieldGeneratorComponent : Component
{
    /// <summary>vg13 active: 0 off, 1 warming up, 2 throwing its fields.</summary>
    [ViewVariables]
    public int Active;

    /// <summary>vg13 warming_up: 1 to 3, one step every 5 s.</summary>
    [ViewVariables]
    public int WarmingUp;

    /// <summary>vg13 power: its charge, up to 250.</summary>
    [DataField]
    public float Power = 20f;

    [ViewVariables]
    public List<EntityUid> Fields = new();

    /// <summary>vg13 connected_gens: the generators its fields run to.</summary>
    [ViewVariables]
    public List<EntityUid> Connected = new();

    /// <summary>The emitters whose beams end on it.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Beams = new();

    [ViewVariables]
    public TimeSpan NextWarm;

    [ViewVariables]
    public TimeSpan NextProcess;

    [ViewVariables]
    public bool CleanUp;
}

/// <summary>vg13 /obj/machinery/containment_field: a tile of the field between two generators.</summary>
[RegisterComponent]
public sealed partial class VgContainmentFieldComponent : Component
{
    [ViewVariables]
    public EntityUid Generator1;

    [ViewVariables]
    public EntityUid Generator2;

    /// <summary>vg13 hasShocked: 2 s between shocks.</summary>
    [ViewVariables]
    public TimeSpan NextShock;
}

[Serializable, NetSerializable]
public enum VgFieldGeneratorVisuals : byte
{
    /// <summary>The +a1..+a3 warm-up overlay (0 none).</summary>
    Warming,
    /// <summary>The +on overlay: it has fields.</summary>
    On,
    /// <summary>The +p1..+p6 charge overlay (0 none).</summary>
    Charge,
}
