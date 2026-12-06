using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Fitness;

/// <summary>
///     vg13 /obj/structure/stacklifter (fitness.dm), the weight machine: a click sits you in it facing south, stunned
///     for four ticks, and you do six lifts (0.9 s each, a spring sound each) unless you leave it; then it clicks and
///     you feel stronger. Purely for show, as in vg13.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgStackLifterComponent : Component
{
    [DataField]
    public int Lifts = 6;

    /// <summary>vg13 sleep(3) three times a lift.</summary>
    [DataField]
    public TimeSpan LiftTime = TimeSpan.FromSeconds(0.9);

    [ViewVariables]
    public EntityUid? User;

    [ViewVariables]
    public int LiftsDone;

    [ViewVariables]
    public TimeSpan NextLift;
}

[Serializable, NetSerializable]
public enum VgStackLifterVisuals : byte
{
    InUse,
}
