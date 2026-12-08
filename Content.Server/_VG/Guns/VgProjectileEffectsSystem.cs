using Robust.Shared.Random;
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
        SubscribeLocalEvent<Content.Shared._VG.Body.VgBodyComponent, Content.Shared._VG.Combat.VgShotEffectsEvent>(OnShotEffects);
    }

    /// <summary>
    ///     vg13 on_hit() of the plasma bolts, the radiation bolt and the scrambler ray.
    /// </summary>
    private void OnShotEffects(Entity<Content.Shared._VG.Body.VgBodyComponent> target, ref Content.Shared._VG.Combat.VgShotEffectsEvent args)
    {
        var shot = args.Shot;
        var popup = EntityManager.System<Content.Shared._VG.Popups.VgPopupSystem>();
        var disease = EntityManager.System<Content.Server._VG.Disease.VgDiseaseSystem>();
        var random = IoCManager.Resolve<Robust.Shared.Random.IRobustRandom>();

        if (shot.Contaminate)
            EntityManager.System<Content.Server._VG.Atmos.VgPlasmaContaminationSystem>().Contaminate(target);

        if (shot.KnockdownChance > 0 && random.Prob(shot.KnockdownChance / 100f))
        {
            disease.ShakeCamera(target, 3, 2);
            EntityManager.System<Content.Shared._VG.Status.VgStatusSystem>().Knockdown(target, 2);
            popup.Self(target, Loc.GetString("vg-shot-plasma-knockdown"), null);
        }

        if (shot.RadScramble && TryComp<Content.Shared._VG.Genetics.VgDnaComponent>(target, out var dna))
        {
            var genetics = EntityManager.System<Content.Server._VG.Genetics.VgGeneticsSystem>();
            Entity<Content.Shared._VG.Genetics.VgDnaComponent> mob = (target.Owner, dna);
            var profile = CompOrNull<Content.Shared.Humanoid.HumanoidProfileComponent>(target);
            var name = EntityManager.System<Content.Shared.Humanoid.NamingSystem>().GetName(profile?.Species ?? dna.Species, profile?.Gender);
            genetics.SetRealName(mob, name);
            EntityManager.System<MetaDataSystem>().SetEntityName(target, name);
            genetics.Scramble(mob, identity: true, 1f);
            genetics.Scramble(mob, identity: false, 0.05f);
            genetics.UpdateAppearance(mob);
            EntityManager.System<Content.Shared._VG.Radiation.VgRadiationSystem>().Irradiate(target.Owner, random.Next(50, 251));
        }

        if (shot.ScramblerRay)
        {
            popup.Self(target, Loc.GetString("vg-shot-scrambler"), null);
            EntityManager.System<Content.Shared._VG.Status.VgStatusSystem>().AdjustBlur(target, 5, 5);
            EntityManager.System<Content.Shared._VG.Body.SharedVgBodySystem>().AdjustBrainLoss((target.Owner, target.Comp), 2);
            var hands = EntityManager.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            if (hands.GetActiveItem(target.Owner) is { } held)
                hands.TryDrop(target.Owner, held);
            disease.Vomit(target);
        }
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
