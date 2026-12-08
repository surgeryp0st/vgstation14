using Content.Shared.Interaction.Events;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._VG.Guns;

/// <summary>
///     Use in hand on vg13's hand-worked energy guns (<see cref="SharedGunSystem.VgFirearmEnergyUse"/>), ahead of SS14's
///     mode switching. A system of its own because the gun system's other use-in-hand handlers are unordered, and
///     one system can't order only some of its subscriptions to an event.
/// </summary>
public sealed class VgEnergyGunUseSystem : EntitySystem
{
    [Dependency] private SharedGunSystem _gun = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VgFirearmComponent, UseInHandEvent>(OnUse, before: [typeof(BatteryWeaponFireModesSystem)]);
    }

    private void OnUse(Entity<VgFirearmComponent> gun, ref UseInHandEvent args)
    {
        _gun.VgFirearmEnergyUse(gun, ref args);
    }
}
