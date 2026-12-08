using Content.Server._VG.Explosion;
using Content.Shared._VG.Guns;
using Content.Shared.Emp;
using Content.Shared.Projectiles;

namespace Content.Server._VG.Guns;

/// <summary>
///     What vg13's special projectiles do where they hit (<see cref="VgExplodeOnHitComponent"/>).
/// </summary>
public sealed class VgProjectileEffectsSystem : EntitySystem
{
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    ///     vg13 empulse() drains cells and stuns machines; SS14's pulse takes an energy drain and a time.
    /// </summary>
    private const float EmpEnergy = 50000;

    private static readonly TimeSpan EmpTime = TimeSpan.FromSeconds(20);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgExplodeOnHitComponent, ProjectileHitEvent>(OnExplodeHit);
    }

    private void OnExplodeHit(Entity<VgExplodeOnHitComponent> ent, ref ProjectileHitEvent args)
    {
        if (ent.Comp.Done)
            return;

        ent.Comp.Done = true;
        var where = _transform.GetMapCoordinates(args.Target);
        if (Math.Max(ent.Comp.Devastation, Math.Max(ent.Comp.Heavy, ent.Comp.Light)) >= 0)
            _explosion.Explode(where, ent.Comp.Devastation, ent.Comp.Heavy, ent.Comp.Light, args.Shooter);

        var emp = Math.Max(ent.Comp.EmpHeavy, ent.Comp.EmpLight);
        if (emp > 0)
            _emp.EmpPulse(where, emp, EmpEnergy, EmpTime, args.Shooter);
    }
}
