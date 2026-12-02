using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 targeted_by: someone with guns aimed at them in gun mode (<see cref="VgAimSystem"/>). Shown with vg13's
///     Targeted overlay, "locking" for the first two seconds and "locked" after.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class VgHeldUpComponent : Component
{
    /// <summary>
    ///     The guns aimed at them.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<EntityUid> Guns = new();

    /// <summary>
    ///     When the lock-on finishes: the overlay goes from "locking" to "locked".
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan LockedAt;
}

/// <summary>
///     What someone held up did, for <see cref="VgAimSystem.TargetActed"/>.
/// </summary>
public enum VgHeldUpAction : byte
{
    Walked,
    Ran,
    Clicked,
}
