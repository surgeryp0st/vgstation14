using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 /obj/structure/wc/urinal (watercloset.dm): click it to flush, which runs water through it for up to ten
///     seconds; clicking it while it flushes runs your hands under it. Its water comes from vg13's water core, which
///     refills itself, so it never runs dry here.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgUrinalComponent : Component
{
    /// <summary>vg13 flush(): ten one-second ticks.</summary>
    [DataField]
    public TimeSpan FlushTime = TimeSpan.FromSeconds(10);

    /// <summary>Water your hands are touched with when you run them under it.</summary>
    [DataField]
    public float HandWater = 5f;

    [ViewVariables]
    public TimeSpan? FlushEnd;
}

[Serializable, NetSerializable]
public enum VgUrinalVisuals : byte
{
    Flushing,
}
