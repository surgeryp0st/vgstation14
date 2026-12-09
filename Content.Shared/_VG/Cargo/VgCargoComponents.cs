// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Cargo;

/// <summary>
///     vg13's supply consoles: <c>/obj/machinery/computer/supplycomp</c> (approves orders and moves the shuttle) or,
///     with <see cref="Approves"/> off, <c>/obj/machinery/computer/ordercomp</c> (the public one: orders only).
/// </summary>
[RegisterComponent]
public sealed partial class VgSupplyConsoleComponent : Component
{
    [DataField]
    public bool Approves = true;

    /// <summary>vg13's <c>can_order_contraband</c>: from a board with contraband enabled, or an emag.</summary>
    [DataField]
    public bool Contraband;

    /// <summary>vg13's <c>hacked</c>: emagged, so hidden packs are offered too.</summary>
    [DataField]
    public bool Hacked;

    /// <summary>vg13's <c>permissions_screen</c>: the permissions panel is open (it takes the Cargo PIN).</summary>
    public bool ShowPermissions;

    [DataField]
    public bool PrintRequests;

    [DataField]
    public bool PrintOrderManifests = true;

    [DataField]
    public bool PrintShuttleManifests = true;

    /// <summary>vg13's <c>reqtime</c>: no new requisition form before this.</summary>
    public TimeSpan NextRequest;

    public TimeSpan NextPrint;
}

/// <summary>
///     vg13's <c>/obj/docking_port/shuttle</c>: where a shuttle docks, facing out of it. The shuttle is moved so this
///     tile lies in front of the destination's <see cref="VgSupplyDockComponent"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgShuttlePortComponent : Component;

/// <summary>vg13's <c>/obj/docking_port/destination/supply/station</c>: where the supply shuttle docks, facing out.</summary>
[RegisterComponent]
public sealed partial class VgSupplyDockComponent : Component;

/// <summary>On the supply shuttle's grid.</summary>
[RegisterComponent]
public sealed partial class VgSupplyShuttleComponent : Component;

/// <summary>
///     vg13's <c>/obj/structure/largecrate</c>: a wooden crate pried open with a crowbar, which leaves wood and what was
///     inside, and for some animals (<see cref="Spawn"/>).
/// </summary>
[RegisterComponent]
public sealed partial class VgLargeCrateComponent : Component
{
    public const string ContainerId = "vg_largecrate";

    /// <summary>Let out when it's pried open (vg13's subtypes' attackby()).</summary>
    [DataField]
    public List<EntProtoId> Spawn = new();

    [DataField]
    public EntProtoId Wood = "MaterialWoodPlank1";
}
