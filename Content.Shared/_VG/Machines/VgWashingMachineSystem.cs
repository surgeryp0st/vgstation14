using System.Linq;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Combat;
using Content.Shared.Armor;
using Content.Shared.Clothing.Components;
using Content.Shared.Crayon;
using Content.Shared.Inventory;
using Content.Shared.Forensics.Components;
using Content.Shared.Gibbing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 washing machine. Loading, the door and starting it are predicted; the wash finishing and gibbing what was
///     inside happen on the server.
/// </summary>
public sealed class VgWashingMachineSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgGrabSystem _grab = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgWashingMachineComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgWashingMachineComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgWashingMachineComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgWashingMachineComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgWashingMachineComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
    }

    private void OnStartup(Entity<VgWashingMachineComponent> ent, ref ComponentStartup args)
    {
        Contents(ent);
        UpdateAppearance(ent);
    }

    private Container Contents(EntityUid uid)
    {
        return _container.EnsureContainer<Container>(uid, VgWashingMachineComponent.ContainerId);
    }

    private ContainerSlot Crayon(EntityUid uid)
    {
        return _container.EnsureContainer<ContainerSlot>(uid, VgWashingMachineComponent.CrayonContainerId);
    }

    private void SetState(Entity<VgWashingMachineComponent> ent, VgWashState state)
    {
        ent.Comp.State = state;
        Dirty(ent);
        UpdateAppearance(ent);
    }

    private void UpdateAppearance(Entity<VgWashingMachineComponent> ent)
    {
        _appearance.SetData(ent, VgWashingMachineVisuals.State, ent.Comp.State);
    }

    /// <summary>
    ///     vg13 is_in_blacklist(): helmets, armor, space suits and cigarettes don't fit a tier 1 drum, nor do people.
    /// </summary>
    public bool Blacklisted(EntityUid uid)
    {
        if (HasComp<HumanoidProfileComponent>(uid) || HasComp<ArmorComponent>(uid) || HasComp<SmokableComponent>(uid))
            return true;

        return _clothing.Get(uid) is { } clothing &&
               (clothing.Get(VgArmorType.Melee) > 0 || clothing.Get(VgArmorType.Bullet) > 0 ||
                clothing.Get(VgArmorType.Laser) > 0 || clothing.Get(VgArmorType.Bomb) > 0);
    }

    /// <summary>
    ///     vg13 is_in_whitelist(): clothes, and bedsheets (which SS14 makes clothing).
    /// </summary>
    public bool Whitelisted(EntityUid uid)
    {
        return HasComp<ClothingComponent>(uid);
    }

    private void OnInteractUsing(Entity<VgWashingMachineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        var contents = Contents(ent);

        // vg13: a crayon goes in to dye the wash, one at a time, while the door's open.
        if (HasComp<CrayonComponent>(args.Used))
        {
            args.Handled = true;
            if (ent.Comp.State is VgWashState.EmptyOpen or VgWashState.FullOpen or VgWashState.BloodOpen &&
                Crayon(ent).ContainedEntity == null)
            {
                _container.Insert(args.Used, Crayon(ent));
            }

            return;
        }

        // vg13: a grab puts who you're holding in (the machine is hacked by default), and so does a held animal.
        var animal = TryComp<VgGrabItemComponent>(args.Used, out var grab) ? grab.Victim : (EntityUid?) null;
        if (animal == null && HasComp<MobStateComponent>(args.Used))
            animal = args.Used;

        if (animal is { } mob)
        {
            args.Handled = true;
            if (Blacklisted(mob))
            {
                _popup.PopupClient(Loc.GetString("vg-washing-machine-no-fit"), ent, user);
                return;
            }

            if (contents.ContainedEntities.Count >= ent.Comp.Capacity)
            {
                _popup.PopupClient(Loc.GetString("vg-washing-machine-full", ("machine", ent.Owner)), ent, user);
                return;
            }

            if (ent.Comp.State != VgWashState.EmptyOpen)
                return;

            if (grab != null)
                _grab.Release(grab.Grabber);
            if (mob == args.Used)
                _hands.TryDrop(user, mob, checkActionBlocker: false);

            if (_container.Insert(mob, contents))
                SetState(ent, VgWashState.FullOpen);
            return;
        }

        if (Blacklisted(args.Used))
        {
            args.Handled = true;
            _popup.PopupClient(Loc.GetString("vg-washing-machine-no-fit"), ent, user);
            return;
        }

        if (!Whitelisted(args.Used))
            return;

        args.Handled = true;
        if (contents.ContainedEntities.Count >= ent.Comp.Capacity)
        {
            _popup.PopupClient(Loc.GetString("vg-washing-machine-full", ("machine", ent.Owner)), ent, user);
            return;
        }

        if (ent.Comp.State is not (VgWashState.EmptyOpen or VgWashState.FullOpen))
        {
            _popup.PopupClient(Loc.GetString("vg-washing-machine-not-now"), ent, user);
            return;
        }

        if (_container.Insert(args.Used, contents))
            SetState(ent, VgWashState.FullOpen);
    }

    /// <summary>
    ///     vg13 attack_hand(): open and close the door; opening it empties it.
    /// </summary>
    private void OnInteractHand(Entity<VgWashingMachineComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var running = ent.Comp.State is VgWashState.Running or VgWashState.BloodRunning;

        if (!_power.IsPowered(ent.Owner))
        {
            if (running)
            {
                _popup.PopupClient(Loc.GetString("vg-washing-machine-busy", ("machine", ent.Owner)), ent, args.User);
                return;
            }

            _popup.PopupClient(Loc.GetString("vg-washing-machine-unpowered", ("machine", ent.Owner)), ent, args.User);
            Empty(ent);
            SetState(ent, VgWashState.EmptyOpen);
            return;
        }

        switch (ent.Comp.State)
        {
            case VgWashState.EmptyOpen:
                SetState(ent, VgWashState.EmptyClosed);
                break;
            case VgWashState.EmptyClosed:
            case VgWashState.FullClosed:
                Empty(ent);
                SetState(ent, VgWashState.EmptyOpen);
                break;
            case VgWashState.FullOpen:
                SetState(ent, VgWashState.FullClosed);
                break;
            case VgWashState.Running:
            case VgWashState.BloodRunning:
                _popup.PopupClient(Loc.GetString("vg-washing-machine-busy", ("machine", ent.Owner)), ent, args.User);
                break;
            case VgWashState.BloodOpen:
                SetState(ent, VgWashState.BloodClosed);
                break;
            case VgWashState.BloodClosed:
                // Gibbing isn't predicted, so the server opens it.
                if (_net.IsClient)
                    return;

                if (ent.Comp.GibsReady)
                {
                    ent.Comp.GibsReady = false;
                    foreach (var mob in Contents(ent).ContainedEntities.Where(HasComp<MobStateComponent>).ToList())
                    {
                        _container.Remove(mob, Contents(ent));
                        _gibbing.Gib(mob, user: args.User);
                    }
                }

                Empty(ent);
                SetState(ent, VgWashState.EmptyOpen);
                break;
        }
    }

    private void Empty(Entity<VgWashingMachineComponent> ent)
    {
        _container.EmptyContainer(Contents(ent), force: true);
        _container.EmptyContainer(Crayon(ent), force: true);
    }

    private void OnAltVerbs(Entity<VgWashingMachineComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-washing-machine-verb-start"),
            Act = () => TryStart(ent, user),
        });
    }

    /// <summary>
    ///     vg13 start(): only when full with the door shut.
    /// </summary>
    public bool TryStart(Entity<VgWashingMachineComponent> ent, EntityUid? user)
    {
        if (ent.Comp.State != VgWashState.FullClosed)
        {
            if (user != null)
                _popup.PopupClient(Loc.GetString("vg-washing-machine-cannot-run", ("machine", ent.Owner)), ent, user.Value);
            return false;
        }

        var hasMob = Contents(ent).ContainedEntities.Any(HasComp<MobStateComponent>);
        ent.Comp.FinishAt = _timing.CurTime + ent.Comp.WashTime;
        SetState(ent, hasMob ? VgWashState.BloodRunning : VgWashState.Running);
        return true;
    }

    /// <summary>
    ///     vg13 climb_out(): someone inside gets out while the door is open.
    /// </summary>
    private void OnRelayMovement(Entity<VgWashingMachineComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (ent.Comp.State is not (VgWashState.EmptyOpen or VgWashState.FullOpen or VgWashState.BloodOpen))
            return;

        _container.Remove(args.Entity, Contents(ent));
        if (Contents(ent).ContainedEntities.Count == 0 && ent.Comp.State == VgWashState.FullOpen)
            SetState(ent, VgWashState.EmptyOpen);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<VgWashingMachineComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.State is not (VgWashState.Running or VgWashState.BloodRunning) || _timing.CurTime < comp.FinishAt)
                continue;

            Finish((uid, comp));
        }
    }

    /// <summary>
    ///     The end of vg13 start(): everything inside is washed (clean_blood(), and SS14's forensic traces with it).
    /// </summary>
    private void Finish(Entity<VgWashingMachineComponent> ent)
    {
        foreach (var item in Contents(ent).ContainedEntities)
        {
            RemComp<VgBloodStainedComponent>(item);
            RemComp<Content.Shared._VG.Cleaning.VgTrackBloodComponent>(item);
            if (TryComp<ForensicsComponent>(item, out var forensics))
            {
                forensics.Fibers.Clear();
                forensics.Fingerprints.Clear();
                forensics.Residues.Clear();
                if (forensics.CanDnaBeCleaned)
                    forensics.DNAs.Clear();
                Dirty(item, forensics);
            }
        }

        // vg13: a crayon in the wash dyes the clothes, and is used up whatever its colour.
        if (Crayon(ent).ContainedEntity is { } crayon)
        {
            if (GetDye(crayon) is { } dye)
                Dye(ent, dye);
            Del(crayon);
        }

        if (Contents(ent).ContainedEntities.Any(HasComp<MobStateComponent>))
        {
            ent.Comp.GibsReady = true;
            SetState(ent, VgWashState.BloodClosed);
        }
        else
        {
            SetState(ent, VgWashState.FullClosed);
        }
    }

    /// <summary>
    ///     The vg13 colour a crayon dyes with, looked up by its prototype and parents.
    /// </summary>
    public VgDyePrototype? GetDye(EntityUid crayon)
    {
        if (MetaData(crayon).EntityPrototype is not { } entity)
            return null;

        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(entity.ID, includeSelf: true))
        {
            foreach (var dye in _proto.EnumeratePrototypes<VgDyePrototype>())
            {
                if (dye.Crayons.Contains(parent.ID))
                    return dye;
            }
        }

        return null;
    }

    /// <summary>
    ///     vg13 start()'s dyeing: each jumpsuit, pair of gloves or shoes, bedsheet and soft cap becomes the item of that
    ///     colour, with "The colors are a bit dodgy." for a description.
    /// </summary>
    private void Dye(Entity<VgWashingMachineComponent> ent, VgDyePrototype dye)
    {
        foreach (var item in Contents(ent).ContainedEntities.ToList())
        {
            if (DyeResult(item, dye) is not { } result || MetaData(item).EntityPrototype?.ID == result.Id)
                continue;

            _container.Remove(item, Contents(ent), force: true);
            Del(item);
            var dyed = Spawn(result, Transform(ent).Coordinates);
            _metaData.SetEntityDescription(dyed, Loc.GetString("vg-washing-machine-dyed"));
            _container.Insert(dyed, Contents(ent));
        }
    }

    private EntProtoId? DyeResult(EntityUid item, VgDyePrototype dye)
    {
        if (MetaData(item).EntityPrototype is { } entity)
        {
            foreach (var parent in _proto.EnumerateParents<EntityPrototype>(entity.ID, includeSelf: true))
            {
                if (parent.ID == "BedsheetBase")
                    return dye.Bedsheet;
                if (parent.ID == "ClothingHeadHeadHatBaseFlippable")
                    return dye.Cap;
            }
        }

        if (!TryComp<ClothingComponent>(item, out var clothing))
            return null;

        if ((clothing.Slots & SlotFlags.INNERCLOTHING) != 0)
            return dye.Jumpsuit;
        if ((clothing.Slots & SlotFlags.GLOVES) != 0)
            return dye.Gloves;
        if ((clothing.Slots & SlotFlags.FEET) != 0)
            return dye.Shoes;
        return null;
    }
}
