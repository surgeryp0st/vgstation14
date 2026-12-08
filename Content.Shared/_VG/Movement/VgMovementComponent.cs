using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     Moves at vg13 speeds, with vg13's slowdowns (see <see cref="VgMovementSystem"/>). Needs a vg13 body.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgMovementComponent : Component
{
    /// <summary>
    ///     Where this mob has been lately while pulling something, for <see cref="VgPullController"/>. Not networked;
    ///     each side records it as the mob moves.
    /// </summary>
    [ViewVariables]
    public List<System.Numerics.Vector2> PullTrail = new();

    [ViewVariables]
    public bool PullDriving;

    /// <summary>
    ///     vg13 reagents.has_any_reagents(HYPERZINES), kept by the server's metabolism (the blood is the server's).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Hyperzine;

    /// <summary>vg13 reagents.has_reagent(SUX): four times as slow, unless on hyperzine.</summary>
    [DataField, AutoNetworkedField]
    public bool Suxameth;
}
