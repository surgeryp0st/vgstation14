using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Robust.Shared.Containers;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13's defibrillator and its wall recharger. Clicks are handled on both sides so the client runs nothing else for
///     them; what they do is the server's.
/// </summary>
public abstract class SharedVgDefibrillatorSystem : EntitySystem
{
    [Dependency] protected SharedContainerSystem Containers = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDefibrillatorComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgDefibrillatorComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgDefibrillatorComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgDefibrillatorComponent, VgDefibDoAfterEvent>(OnDoAfter);

        SubscribeLocalEvent<VgDefibRechargerComponent, ComponentStartup>(OnRechargerStartup);
        SubscribeLocalEvent<VgDefibRechargerComponent, InteractUsingEvent>(OnRechargerInteractUsing);
        SubscribeLocalEvent<VgDefibRechargerComponent, InteractHandEvent>(OnRechargerInteractHand);
    }

    private void OnUseInHand(Entity<VgDefibrillatorComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        AttackSelf(ent, args.User);
    }

    /// <summary>
    ///     vg13 attack(): the defibrillator never hits a mob, it only does its job on them.
    /// </summary>
    private void OnAfterInteract(Entity<VgDefibrillatorComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<MobStateComponent>(target))
            return;

        args.Handled = true;
        Attack(ent, args.User, target);
    }

    /// <summary>
    ///     vg13 emag_act(): toggles the safety protocols, so it can be emagged again.
    /// </summary>
    private void OnEmagged(Entity<VgDefibrillatorComponent> ent, ref GotEmaggedEvent args)
    {
        args.Handled = true;
        args.Repeatable = true;
        ToggleEmag(ent, args.UserUid);
    }

    private void OnDoAfter(Entity<VgDefibrillatorComponent> ent, ref VgDefibDoAfterEvent args)
    {
        if (args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (!args.Cancelled)
            FinishDefib(ent, args.User, target);
    }

    private void OnRechargerStartup(Entity<VgDefibRechargerComponent> ent, ref ComponentStartup args)
    {
        RechargerSlot(ent);
    }

    protected ContainerSlot RechargerSlot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgDefibRechargerComponent.ContainerId);
    }

    public EntityUid? Charging(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgDefibRechargerComponent.ContainerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    private void OnRechargerInteractUsing(Entity<VgDefibRechargerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        RechargerInsert(ent, args.User, args.Used);
    }

    /// <summary>
    ///     vg13 recharger attack_hand(): takes out what's charging.
    /// </summary>
    private void OnRechargerInteractHand(Entity<VgDefibRechargerComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || Charging(ent) == null)
            return;

        args.Handled = true;
        RechargerTake(ent, args.User);
    }

    protected virtual void AttackSelf(Entity<VgDefibrillatorComponent> ent, EntityUid user)
    {
    }

    protected virtual void Attack(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
    }

    protected virtual void ToggleEmag(Entity<VgDefibrillatorComponent> ent, EntityUid user)
    {
    }

    protected virtual void FinishDefib(Entity<VgDefibrillatorComponent> ent, EntityUid user, EntityUid target)
    {
    }

    protected virtual void RechargerInsert(Entity<VgDefibRechargerComponent> ent, EntityUid user, EntityUid used)
    {
    }

    protected virtual void RechargerTake(Entity<VgDefibRechargerComponent> ent, EntityUid user)
    {
    }
}
