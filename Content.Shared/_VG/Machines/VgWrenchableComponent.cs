// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 machine_flags WRENCHMOVE | FIXED2WORK (| WELD_FIXED): a wrench bolts it to the floor or frees it (3 s), and
///     with <see cref="Weld"/> a welder then welds it down or cuts it loose (2 s). Server-side
///     (<c>VgWrenchableSystem</c>); the machine hears <see cref="VgWrenchStateChangedEvent"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgWrenchableComponent : Component
{
    /// <summary>vg13 state: 0 loose, 1 bolted, 2 welded. A map sets it (dmm2map: vg13's state var).</summary>
    [DataField]
    public int State;

    /// <summary>vg13 anchored, as a map gives it: bolted down (state 1) when the map names no state.</summary>
    [DataField]
    public bool Anchored;

    /// <summary>vg13 WELD_FIXED: it can be welded to the floor, and must be cut loose before it's unbolted.</summary>
    [DataField]
    public bool Weld;

    /// <summary>vg13 wrenchAnchor() time_to_wrench.</summary>
    [DataField]
    public float WrenchSeconds = 3f;
}

/// <summary>Raised on the machine before a wrench moves it; cancel with a message (vg13: "Turn off the emitter first.").</summary>
[ByRefEvent]
public record struct VgWrenchAttemptEvent(EntityUid User, bool Cancelled = false, string? Reason = null);

/// <summary>Raised on the machine when its vg13 state changes (bolted, welded, freed).</summary>
[ByRefEvent]
public readonly record struct VgWrenchStateChangedEvent(int OldState, int NewState);
