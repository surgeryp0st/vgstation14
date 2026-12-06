using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 syringes (syringes.dm) on SS14's injector. Drawing and injecting stay SS14's (with vg13's 5 units and
///     timings, set on the syringe's injector modes); this adds afterattack()'s harm-intent syringestab(), the broken
///     needle it leaves, and update_icon()'s appearance.
/// </summary>
public sealed class VgSyringeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private VgArmorSystem _armor = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;

    private static readonly ProtoId<DamageTypePrototype> Brute = "Brute";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSyringeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgSyringeComponent, AfterInteractEvent>(OnAfterInteract, before: [typeof(InjectorSystem)]);
        SubscribeLocalEvent<VgSyringeComponent, UseInHandEvent>(OnUseInHand, before: [typeof(InjectorSystem)]);
        SubscribeLocalEvent<VgSyringeComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<VgSyringeComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<VgSyringeComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<VgSyringeComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetData(ent, VgSyringeVisuals.Broken, ent.Comp.Broken);
        if (TryComp<InjectorComponent>(ent, out var injector) && _proto.Resolve(injector.ActiveModeProtoId, out var mode))
            SetMode(ent, mode);
    }

    /// <summary>Called when SS14's injector changes mode (a `// VG` line in InjectorSystem.ToggleMode).</summary>
    public void SetMode(EntityUid uid, InjectorModePrototype mode)
    {
        if (HasComp<VgSyringeComponent>(uid))
            _appearance.SetData(uid, VgSyringeVisuals.Draw, mode.Behavior.HasFlag(InjectorBehavior.Draw));
    }

    private void OnInserted(Entity<VgSyringeComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        _appearance.SetData(ent, VgSyringeVisuals.Held, HasComp<MobStateComponent>(args.Container.Owner));
    }

    private void OnRemoved(Entity<VgSyringeComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        _appearance.SetData(ent, VgSyringeVisuals.Held, false);
    }

    private void OnExamined(Entity<VgSyringeComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Broken)
            args.PushMarkup(Loc.GetString("vg-syringe-examine-broken"));
    }

    private void OnUseInHand(Entity<VgSyringeComponent> ent, ref UseInHandEvent args)
    {
        // vg13 attack_self(): a broken syringe has no mode to switch.
        if (ent.Comp.Broken)
            args.Handled = true;
    }

    private void OnAfterInteract(Entity<VgSyringeComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { Valid: true } target)
            return;

        if (ent.Comp.Broken)
        {
            args.Handled = true;
            _vgPopup.Self(args.User, Loc.GetString("vg-syringe-broken", ("syringe", ent.Owner)), args.User);
            return;
        }

        if (_combat.GetIntent(args.User) != VgIntent.Harm || !HasComp<MobStateComponent>(target))
            return;

        if (!ent.Comp.CanStab && target != args.User)
        {
            args.Handled = true;
            _vgPopup.Self(args.User, Loc.GetString("vg-syringe-cant-stab", ("syringe", ent.Owner)), args.User);
            return;
        }

        // Combat runs on the server (docs/_VG/port-decisions.md).
        args.Handled = true;
        if (_tile.ServerOnly(args.User) || _net.IsClient)
            return;

        Stab(ent, args.User, target);
    }

    /// <summary>vg13 syringestab().</summary>
    public void Stab(Entity<VgSyringeComponent> ent, EntityUid user, EntityUid target)
    {
        var userName = Identity.Entity(user, EntityManager);
        var targetName = user == target ? Loc.GetString("vg-syringe-themself", ("user", userName)) : Identity.Name(target, EntityManager);
        var selfTarget = user == target ? Loc.GetString("vg-syringe-yourself") : targetName;
        var zone = VgLimbs.CheckZone(CompOrNull<VgIntentComponent>(user)?.Zone);
        var damage = new DamageSpecifier(_proto.Index(Brute), ent.Comp.StabDamage);

        if (TryComp<VgBodyComponent>(target, out var body))
        {
            if (!_body.TryGetLimb((target, body), zone, out var limb))
                return;
            var limbName = Loc.GetString(limb.Name);
            if (!limb.IsExisting)
            {
                _vgPopup.Self(user, Loc.GetString("vg-syringe-what-limb", ("limb", limbName)), null);
                return;
            }

            // Armour on the spot turns the needle half the time, and breaks it.
            if (target != user && _armor.GetArmor(target, limb.BodyPart, VgArmorType.Melee).Armor > 5 && _random.Prob(0.5f))
            {
                _vgPopup.Visible(user,
                    Loc.GetString("vg-syringe-deflected", ("user", userName), ("target", targetName), ("limb", limbName), ("syringe", ent.Owner)),
                    Loc.GetString("vg-syringe-deflected-self", ("selfTarget", selfTarget), ("limb", limbName), ("syringe", ent.Owner)),
                    null, PopupType.MediumCaution);
                Break(ent);
                return;
            }

            _vgPopup.Visible(user,
                Loc.GetString("vg-syringe-stab", ("user", userName), ("target", targetName), ("limb", limbName), ("syringe", ent.Owner)),
                Loc.GetString("vg-syringe-stab-self", ("selfTarget", selfTarget), ("limb", limbName), ("syringe", ent.Owner)),
                null, PopupType.MediumCaution);
            damage = damage.WithVgZone(zone);
        }
        else
        {
            _vgPopup.Visible(user,
                Loc.GetString("vg-syringe-stab-mob", ("user", userName), ("target", targetName), ("syringe", ent.Owner)),
                Loc.GetString("vg-syringe-stab-mob-self", ("selfTarget", selfTarget), ("syringe", ent.Owner)),
                null, PopupType.MediumCaution);
        }

        _damageable.TryChangeDamage(target, damage, origin: user);

        // Some of what's in it goes in: rand(min(volume, 2), volume - 5), "nerfed by popular demand".
        if (TryComp<InjectorComponent>(ent, out var injector) &&
            _solutions.TryGetSolution(ent.Owner, injector.SolutionName, out var own, out var solution) &&
            solution.Volume > 0)
        {
            var volume = solution.Volume.Float();
            var low = MathF.Min(volume, 2);
            var amount = MathF.Max(0, low + _random.NextFloat() * MathF.Max(0, volume - 5 - low));
            if (amount > 0 && _solutions.TryGetInjectableSolution(target, out var into, out _))
            {
                var split = _solutions.SplitSolution(own.Value, amount);
                _solutions.TryAddSolution(into.Value, split);
            }
        }

        Break(ent);
    }

    /// <summary>vg13 break_needle().</summary>
    public void Break(Entity<VgSyringeComponent> ent)
    {
        ent.Comp.Broken = true;
        Dirty(ent);
        _appearance.SetData(ent, VgSyringeVisuals.Broken, true);
    }
}
