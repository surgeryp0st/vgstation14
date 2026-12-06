// ReSharper disable once CheckNamespace
namespace Content.Client.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    /// <summary>
    ///     Redraws a gun's ammo counter from its current (server) state. Shooting runs on the server only, so the
    ///     client's own shot code no longer refreshes it (<see cref="Content.Client._VG.Weapons.VgAmmoCounterSystem"/>).
    /// </summary>
    public void VgRefreshAmmoCount(EntityUid uid)
    {
        UpdateAmmoCount(uid, prediction: false);
    }
}
