using System.Linq;
using Content.Server._VG.Chemistry.Machines;
using Content.Server._VG.NanoUI;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Kitchen.SmartFridge;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Power;
using Content.Shared.Storage;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 smartfridge.dm. Items it accepts go in by hand or from a bag (with access, if it checks it, and while it's
///     powered and whole); they keep cold (4 C, -75 J every 2 s) while it's powered, whole and anchored. Its window lists
///     them in piles by name on four shelves; vending drops them in front of it. An emag toggles its access check; an EMP
///     can break it, after which it takes and vends nothing.
/// </summary>
public sealed class VgSmartFridgeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private VgChemTemperSystem _temper = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSmartFridgeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgSmartFridgeComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgSmartFridgeComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgSmartFridgeComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<VgSmartFridgeComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgSmartFridgeComponent, VgNanoActionEvent>(OnNanoAction);
        SubscribeLocalEvent<VgSmartFridgeComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgSmartFridgeComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<VgSmartFridgeComponent, PowerChangedEvent>((uid, comp, _) => UpdateVisuals((uid, comp)));
        SubscribeLocalEvent<VgSmartFridgeComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnMapInit(Entity<VgSmartFridgeComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        foreach (var (id, count) in ent.Comp.StartingItems)
        {
            for (var i = 0; i < count; i++)
            {
                var item = Spawn(id, Transform(ent).Coordinates);
                if (!_container.Insert(item, container))
                    QueueDel(item);
                else
                    ent.Comp.Total += Size(item);
            }
        }

        UpdatePiles(ent);
        UpdateVisuals(ent);
    }

    // ---------------------------------------------------------------- what it takes

    /// <summary>vg13 w_class, from SS14's item sizes.</summary>
    private int Size(EntityUid item)
    {
        if (!TryComp<ItemComponent>(item, out var comp))
            return 3;
        return comp.Size.Id switch
        {
            "Tiny" => 1,
            "Small" => 2,
            "Normal" => 3,
            "Large" => 4,
            "Huge" => 5,
            _ => 6,
        };
    }

    /// <summary>vg13 accept_check().</summary>
    public bool Accepts(Entity<VgSmartFridgeComponent> ent, EntityUid item)
    {
        if (ent.Comp.Accept != null && _whitelist.IsValid(ent.Comp.Accept, item))
            return true;
        var id = MetaData(item).EntityPrototype?.ID;
        if (id == null)
            return false;
        foreach (var parent in ent.Comp.AcceptParents)
        {
            if (id == parent.Id || _proto.EnumerateAllParents<EntityPrototype>(id).Any(p => p.id == parent.Id))
                return true;
        }

        return false;
    }

    private bool Working(EntityUid uid) => _power.IsPowered(uid);

    private bool Allowed(Entity<VgSmartFridgeComponent> ent, EntityUid user) =>
        ent.Comp.Emagged || _access.IsAllowed(user, ent);

    private void Deny(Entity<VgSmartFridgeComponent> ent, EntityUid user)
    {
        _vgPopup.Self(user, Loc.GetString("vg-smartfridge-denied"), null);
        _appearance.SetData(ent, VgSmartFridgeVisuals.Deny, true);
        Timer.Spawn(TimeSpan.FromSeconds(1), () =>
        {
            if (!TerminatingOrDeleted(ent))
                _appearance.SetData(ent, VgSmartFridgeVisuals.Deny, false);
        });
    }

    private void OnInteractUsing(Entity<VgSmartFridgeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.User;
        if (ent.Comp.Broken)
        {
            _vgPopup.Self(user, Loc.GetString("vg-smartfridge-broken-refuses", ("fridge", ent.Owner)), null);
            return;
        }

        if (!Working(ent))
        {
            _vgPopup.Self(user, Loc.GetString("vg-smartfridge-unpowered", ("fridge", ent.Owner)), null);
            return;
        }

        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        if (container.ContainedEntities.Count >= ent.Comp.MaxItems)
        {
            _vgPopup.Self(user, Loc.GetString("vg-smartfridge-full", ("fridge", ent.Owner)), null);
            return;
        }

        if (!TryInsert(ent, args.Used, user) && !TryDumpBag(ent, args.Used, user))
            _vgPopup.Self(user, Loc.GetString("vg-smartfridge-refuses", ("fridge", ent.Owner), ("item", args.Used)), null);
    }

    /// <summary>vg13 try_insert_item(): false when it doesn't accept the item at all.</summary>
    public bool TryInsert(Entity<VgSmartFridgeComponent> ent, EntityUid item, EntityUid user)
    {
        if (!Accepts(ent, item))
            return false;

        if (!Allowed(ent, user))
        {
            Deny(ent, user);
            return true;
        }

        if (ent.Comp.MaxContained is { } max)
        {
            if (ent.Comp.Total >= max)
            {
                _vgPopup.Self(user, Loc.GetString("vg-smartfridge-full", ("fridge", ent.Owner)), null);
                return true;
            }

            if (ent.Comp.Total + Size(item) > max)
            {
                _vgPopup.Self(user, Loc.GetString("vg-smartfridge-too-large", ("item", item)), null);
                return true;
            }
        }

        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        if (!_container.Insert(item, container))
            return true;
        ent.Comp.Total += Size(item);
        _vgPopup.Visible(user, Loc.GetString("vg-smartfridge-added-others", ("user", user), ("item", item), ("fridge", ent.Owner)),
            Loc.GetString("vg-smartfridge-added-self", ("item", item), ("fridge", ent.Owner)), null,
            Content.Shared.Popups.PopupType.Small);
        UpdatePiles(ent);
        return true;
    }

    /// <summary>
    ///     vg13 conveyor_act(): powered and not full, it takes what it accepts off the belt, or what it accepts out of
    ///     a bag on it. No access check: belts aren't people.
    /// </summary>
    private void OnConveyorAct(Entity<VgSmartFridgeComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        if (!Working(ent) || container.ContainedEntities.Count >= ent.Comp.MaxItems)
            return;

        bool Fits(EntityUid item) => ent.Comp.MaxContained is not { } max || ent.Comp.Total + Size(item) <= max;

        if (Accepts(ent, args.Item))
        {
            if (!Fits(args.Item) || !_container.Insert(args.Item, container))
                return;
            ent.Comp.Total += Size(args.Item);
            UpdatePiles(ent);
            args.Handled = true;
            return;
        }

        if (!TryComp<StorageComponent>(args.Item, out var bag))
            return;
        var loaded = false;
        foreach (var item in bag.Container.ContainedEntities.ToList())
        {
            if (container.ContainedEntities.Count >= ent.Comp.MaxItems)
                break;
            if (!Accepts(ent, item) || !Fits(item) || !_container.Insert(item, container))
                continue;
            ent.Comp.Total += Size(item);
            loaded = true;
        }
        if (loaded)
            UpdatePiles(ent);
    }

    /// <summary>vg13 dump_bag(): everything it accepts out of a bag.</summary>
    public bool TryDumpBag(Entity<VgSmartFridgeComponent> ent, EntityUid bag, EntityUid user)
    {
        if (!TryComp<StorageComponent>(bag, out var storage))
            return false;

        if (!Allowed(ent, user))
        {
            Deny(ent, user);
            return true;
        }

        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        var loaded = 0;
        foreach (var item in storage.Container.ContainedEntities.ToList())
        {
            if (!Accepts(ent, item))
                continue;
            if (ent.Comp.MaxContained is { } max)
            {
                if (ent.Comp.Total >= max)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-smartfridge-now-full", ("fridge", ent.Owner)), null);
                    break;
                }

                if (ent.Comp.Total + Size(item) > max)
                    continue;
            }

            if (!_container.Insert(item, container))
                continue;
            ent.Comp.Total += Size(item);
            loaded++;
        }

        if (loaded > 0)
        {
            _vgPopup.Visible(user, Loc.GetString("vg-smartfridge-loads-others", ("user", user), ("bag", bag), ("fridge", ent.Owner)),
                Loc.GetString("vg-smartfridge-loads-self", ("bag", bag), ("fridge", ent.Owner)), null,
                Content.Shared.Popups.PopupType.Small);
            if (storage.Container.ContainedEntities.Count > 0)
                _vgPopup.Self(user, Loc.GetString("vg-smartfridge-some-refused"), null);
            UpdatePiles(ent);
        }

        return true;
    }

    // ---------------------------------------------------------------- the window

    private void OnOpenAttempt(Entity<VgSmartFridgeComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (ent.Comp.Broken)
            args.Cancel();
    }

    private string PileName(EntityUid item) => Name(item).Trim();

    /// <summary>vg13 piles: one per name, sorted, keeping the shelves they were moved to.</summary>
    public void UpdatePiles(Entity<VgSmartFridgeComponent> ent)
    {
        var shelves = ent.Comp.Piles.ToDictionary(p => p.Name, p => p.Shelf);
        var piles = new Dictionary<string, VgFridgePile>();
        var count = 0;
        if (_container.TryGetContainer(ent, ent.Comp.Container, out var container))
        {
            foreach (var item in container.ContainedEntities)
            {
                count++;
                var name = PileName(item);
                if (!piles.TryGetValue(name, out var pile))
                {
                    pile = new VgFridgePile
                    {
                        Name = name,
                        Shelf = shelves.GetValueOrDefault(name, 2),
                        Icon = MetaData(item).EntityPrototype?.ID,
                    };
                    piles[name] = pile;
                }

                pile.Amount++;
            }
        }

        ent.Comp.Piles = piles.Values.OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        var fullness = (int) MathF.Round(100f * count / ent.Comp.MaxItems);
        if (ent.Comp.MaxContained is { } max && max > 0)
            fullness = Math.Max(fullness, (int) MathF.Round(100f * ent.Comp.Total / max));
        ent.Comp.Fullness = fullness;
        Dirty(ent);
        _nano.Update(ent);
    }

    private bool CanUse(Entity<VgSmartFridgeComponent> ent, EntityUid user)
    {
        if (ent.Comp.Broken)
        {
            _vgPopup.Self(user, Loc.GetString("vg-smartfridge-broken", ("fridge", ent.Owner)), null);
            return false;
        }

        if (!Working(ent))
        {
            _vgPopup.Self(user, Loc.GetString("vg-smartfridge-no-response", ("fridge", ent.Owner)), null);
            return false;
        }

        if (!Allowed(ent, user))
        {
            Deny(ent, user);
            return false;
        }

        return true;
    }

    /// <summary>vg13 interact(): fullness, then the piles shelf by shelf.</summary>
    private void OnNanoData(Entity<VgSmartFridgeComponent> ent, ref VgNanoDataEvent args)
    {
        args.Data = new
        {
            Fullness = ent.Comp.Fullness,
            Shelves = Enumerable.Range(1, 4).Select(shelf => ent.Comp.Piles
                .Where(p => p.Shelf == shelf)
                .Select(p => new { p.Name, p.Amount, p.Icon, p.Shelf })
                .ToList()).ToList(),
            Empty = ent.Comp.Piles.Count == 0,
        };
    }

    /// <summary>vg13 Topic(): "amount" vends, "shelf" moves a pile up or down.</summary>
    private void OnNanoAction(Entity<VgSmartFridgeComponent> ent, ref VgNanoActionEvent args)
    {
        if (!CanUse(ent, args.Actor) || !args.TryGetString("pile", out var pile))
            return;
        switch (args.Action)
        {
            case "vend" when args.TryGetInt("amount", out var amount):
                Vend(ent, pile, amount);
                break;
            case "shelf" when args.TryGetBool("up", out var up):
                MoveShelf(ent, pile, up);
                break;
        }
    }

    /// <summary>vg13 Topic() "amount": that many of the pile drop in front of it.</summary>
    public int Vend(Entity<VgSmartFridgeComponent> ent, string pile, int amount)
    {
        if (amount <= 0 || !_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            return 0;

        var coords = _transform.GetMoverCoordinates(ent);
        var vended = 0;
        foreach (var item in container.ContainedEntities.ToList())
        {
            if (PileName(item) != pile)
                continue;
            _container.Remove(item, container, destination: coords);
            if (++vended >= amount)
                break;
        }

        UpdatePiles(ent);
        return vended;
    }

    private void OnRemoved(Entity<VgSmartFridgeComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.Container)
            return;
        ent.Comp.Total = Math.Max(0, ent.Comp.Total - Size(args.Entity));
    }

    private void MoveShelf(Entity<VgSmartFridgeComponent> ent, string name, bool up)
    {
        var pile = ent.Comp.Piles.FirstOrDefault(p => p.Name == name);
        if (pile == null)
            return;
        pile.Shelf = Math.Clamp(pile.Shelf + (up ? -1 : 1), 1, 4);
        Dirty(ent);
        _nano.Update(ent);
    }

    // ---------------------------------------------------------------- damage and state

    private void OnEmagged(Entity<VgSmartFridgeComponent> ent, ref GotEmaggedEvent args)
    {
        if ((args.Type & EmagType.Access) == 0)
            return;
        ent.Comp.Emagged = !ent.Comp.Emagged;
        _vgPopup.Self(args.UserUid, Loc.GetString(ent.Comp.Emagged ? "vg-smartfridge-emagged" : "vg-smartfridge-unemagged"), null);
        args.Handled = true;
        args.Repeatable = true;
    }

    /// <summary>vg13 emp_act(): a 75% chance to break down (a heavy pulse).</summary>
    private void OnEmp(Entity<VgSmartFridgeComponent> ent, ref EmpPulseEvent args)
    {
        if (!ent.Comp.Broken && _random.Prob(0.75f))
            Break(ent);
    }

    public void Break(Entity<VgSmartFridgeComponent> ent)
    {
        ent.Comp.Broken = true;
        Dirty(ent);
        _ui.CloseUi(ent.Owner, VgNanoUiKey.Key);
        UpdateVisuals(ent);
    }

    private void UpdateVisuals(Entity<VgSmartFridgeComponent> ent)
    {
        _appearance.SetData(ent, VgSmartFridgeVisuals.Broken, ent.Comp.Broken);
        _light.SetEnabled(ent, !ent.Comp.Broken && Working(ent));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgSmartFridgeComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (now < comp.NextTick)
                continue;
            comp.NextTick = now + comp.Interval;
            if (comp.Broken || !xform.Anchored || !Working(uid) ||
                !_container.TryGetContainer(uid, comp.Container, out var container))
            {
                continue;
            }

            // vg13 process(): attempt_heating() on everything inside.
            foreach (var item in container.ContainedEntities)
                _temper.Heat(item, comp.Energy, comp.Temperature);
        }
    }
}
