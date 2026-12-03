using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Storage;

/// <summary>
///     vg13 /obj/structure/closet/walllocker/emerglocker: a wall locker that, clicked with an empty hand, puts a set of
///     emergency supplies on the floor under it, <see cref="Amount"/> times.
/// </summary>
[RegisterComponent]
public sealed partial class VgEmergencyLockerComponent : Component
{
    /// <summary>vg13 spawnitems: one of each per click.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Items = new();

    /// <summary>vg13 amount: how many sets are left.</summary>
    [DataField]
    public int Amount = 3;
}
