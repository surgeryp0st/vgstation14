using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Surgery;

/// <summary>
///     vg13 /obj/item/tool/scalpel/laser: a scalpel with a laser cautery built in. In hand it switches between cutting
///     (a laser scalpel in the surgery steps' tool tables) and cautery mode (a cautery); a screwdriver takes the
///     cautery off in cautery mode, and a laser cautery goes back on by hand.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgLaserScalpelComponent : Component
{
    public const string ContainerId = "vg_laser_cautery";

    /// <summary>What it counts as in cutting mode.</summary>
    public static readonly EntProtoId CutAs = "ScalpelLaser";

    /// <summary>What it counts as in cautery mode.</summary>
    public static readonly EntProtoId CauterizeAs = "VgCautery";

    [DataField, AutoNetworkedField]
    public bool CauteryMode;

    /// <summary>The cautery it comes with.</summary>
    [DataField(required: true)]
    public EntProtoId Cautery;

    [ViewVariables]
    public ContainerSlot Slot = default!;
}

/// <summary>vg13 /obj/item/tool/cautery/laser: a laser scalpel's cautery module, off the scalpel.</summary>
[RegisterComponent]
public sealed partial class VgLaserCauteryComponent : Component;
