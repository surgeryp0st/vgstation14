using Content.Shared.Damage.Systems;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;

namespace Content.Shared.Weapons.Hitscan.Systems;

public sealed partial class HitscanBasicDamageSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private Content.Shared._VG.Armor.VgArmorSystem _vgArmor = default!; // VG

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HitscanBasicDamageComponent, HitscanRaycastFiredEvent>(OnHitscanHit);
    }

    private void OnHitscanHit(Entity<HitscanBasicDamageComponent> ent, ref HitscanRaycastFiredEvent args)
    {
        if (args.Data.HitEntity == null)
            return;

        var dmg = ent.Comp.Damage * _damage.UniversalHitscanDamageModifier;

        // VG: vg13 shots hit the shooter's selected zone, can narrowly miss, and check laser armor;
        // vg13 bad smoke halves a beam for each puff it passes through (server, VgFireSmokeSystem).
        var vgDamage = _vgArmor.AimShot(args.Data.Gun, args.Data.HitEntity.Value, args.Data.Shooter, dmg);
        var vgEv = new Content.Shared._VG.Fire.VgHitscanDamageEvent(args.Data.Gun, args.Data.HitEntity.Value, vgDamage);
        RaiseLocalEvent(ref vgEv);
        if (vgEv.Damage == null)
            return;
        dmg = vgEv.Damage;

        if(!_damage.TryChangeDamage(args.Data.HitEntity.Value, dmg, out var damageDealt, origin: args.Data.Gun))
            return;

        var damageEvent = new HitscanDamageDealtEvent
        {
            Target = args.Data.HitEntity.Value,
            DamageDealt = damageDealt,
        };

        RaiseLocalEvent(ent, ref damageEvent);
    }
}
