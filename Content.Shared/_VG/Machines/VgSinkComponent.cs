using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 /obj/structure/wc/sink (watercloset.dm): an empty hand on it washes your hands, an item is washed under
///     the tap (4 seconds each, one at a time), with what the sink holds.
/// </summary>
[RegisterComponent]
public sealed partial class VgSinkComponent : Component
{
    /// <summary>The solution the tap runs from (vg13 watersource).</summary>
    [DataField]
    public string Solution = "tank";

    /// <summary>vg13 do_after(M, src, 40).</summary>
    [DataField]
    public TimeSpan WashTime = TimeSpan.FromSeconds(4);

    /// <summary>vg13 busy: something's being washed at the moment.</summary>
    [ViewVariables]
    public bool Busy;
}

[Serializable, NetSerializable]
public sealed partial class VgSinkWashDoAfterEvent : SimpleDoAfterEvent;
