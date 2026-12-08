using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13's SLOWDOWN_WHEN_CARRIED: an item whose slowdown multiplies its holder's movement delay while it's in a
///     hand (movement_tally_multiplier()), not only when worn.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgHeldSlowdownComponent : Component
{
    /// <summary>
    ///     vg13 slowdown.
    /// </summary>
    [DataField]
    public float Slowdown = 1;

    /// <summary>
    ///     vg13 update_wield(): the slowdown while wielded. Null: the same.
    /// </summary>
    [DataField]
    public float? Wielded;

    /// <summary>
    ///     vg13's Hecate changes its slowdown in attack_self(), not update_wield(): letting go of it wielded leaves it
    ///     as heavy as it was until it's used in hand again.
    /// </summary>
    [DataField]
    public bool KeepWhenDropped;

    /// <summary>
    ///     The slowdown now. Null: <see cref="Slowdown"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float? Current;
}
