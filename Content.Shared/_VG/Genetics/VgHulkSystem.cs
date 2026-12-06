using Content.Shared._VG.Popups;
using Content.Shared.Cuffs.Components;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._VG.Genetics;

/// <summary>
///     vg13 M_HULK where it's checked outside combat: cuffs break in 5 seconds (resist_restraints()) and a hulk's meaty
///     finger doesn't fit a trigger guard (gun.dm can_fire()). Punches, kicks, item hits and stun immunity are in
///     <c>VgCombatSystem</c> and <c>VgStatusSystem</c>.
/// </summary>
public sealed class VgHulkSystem : EntitySystem
{
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 resist_restraints(): a hulk breaks cuffs in 5 seconds.</summary>
    public const float CuffBreakTime = 5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDnaComponent, ModifyUncuffDurationEvent>(OnUncuffDuration);
        SubscribeLocalEvent<VgDnaComponent, ShotAttemptedEvent>(OnShotAttempted);
    }

    public bool IsHulk(EntityUid uid) => VgMutations.Has(EntityManager, uid, VgMutations.Hulk);

    private void OnUncuffDuration(Entity<VgDnaComponent> ent, ref ModifyUncuffDurationEvent args)
    {
        if (args.User == args.Target && ent.Comp.Mutations.Contains(VgMutations.Hulk))
            args.Duration = MathF.Min(args.Duration, CuffBreakTime);
    }

    private void OnShotAttempted(Entity<VgDnaComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!ent.Comp.Mutations.Contains(VgMutations.Hulk))
            return;

        _vgPopup.Self(ent, Loc.GetString("vg-hulk-trigger-guard"), null);
        args.Cancel();
    }
}
