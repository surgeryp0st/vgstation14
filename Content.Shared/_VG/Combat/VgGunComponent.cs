using Robust.Shared.GameStates;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 gun state on an SS14 gun (code/modules/projectiles/gun.dm, targeting.dm). Given to every gun at map init.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgGunComponent : Component
{
    /// <summary>
    ///     vg13 automatic: the gun could fire in bursts or full auto in SS14, so in aim mode it can hold up to five people
    ///     at once. vg13 guns fire one shot a click either way.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Automatic;

    /// <summary>
    ///     vg13 firerate: keep shooting each time a held-up target acts (true), or shoot once and lower the aim.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool KeepFiring = true;

    /// <summary>
    ///     vg13 target: who it's aimed at in aim mode.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<EntityUid> Targets = new();

    /// <summary>
    ///     vg13 lock_time: a held-up target's actions don't set it off before this (the two seconds to realise, then
    ///     1.5 s between reflex shots).
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan LockTime;
}
