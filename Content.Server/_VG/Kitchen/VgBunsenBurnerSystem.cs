using Content.Server._VG.Chemistry.Machines;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Placeable;
using Content.Server.Stack;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 bunsen_burner.dm. Click to light or put out; alt-click to open or close the fuel port. With the port open, an
///     open container of a fuel pours 10 units in (only one fuel at a time). A container put on it sits on it (SS14's
///     item placer) and is heated while lit; a frying pan cooks on it (a cooktop at the fuel's temperature). Lit, every
///     2 s it burns its first fuel of plasma, glycerol, welding fuel, ethanol (vg13 possible_fuels), refills itself from
///     a chem dispenser or fuel tank next to it when dry, and goes out without fuel or oxygen. A wrench takes it apart.
/// </summary>
public sealed class VgBunsenBurnerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private VgChemTemperSystem _temper = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 possible_fuels, in order: (reagent, max temperature, thermal energy a tick, used a tick).</summary>
    public static readonly (ProtoId<ReagentPrototype> Id, float MaxTemperature, float Energy, float Rate)[] Fuels =
    {
        ("Plasma", 4500, 27000, 0.02f),
        ("glycerol", 1833.15f, 18000, 0.05f),
        ("WeldingFuel", 3480, 16200, 0.1f),
        ("Ethanol", 1833.15f, 11700, 0.1f),
    };

    private static readonly EntProtoId Steel = "SheetSteel1";
    private const float MinOxygen = 0.1f;
    private static readonly ProtoId<ToolQualityPrototype> Anchoring = "Anchoring";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBunsenBurnerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgBunsenBurnerComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgBunsenBurnerComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgBunsenBurnerComponent, InteractUsingEvent>(OnInteractUsing,
            after: new[] { typeof(VgPanSystem) }, before: new[] { typeof(VgCookingMachineSystem) });
        SubscribeLocalEvent<VgBunsenBurnerComponent, VgBunsenDismantleDoAfterEvent>(OnDismantle);
        SubscribeLocalEvent<VgBunsenBurnerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgBunsenBurnerComponent, VgCooktopCanCookEvent>(OnCanCook);
    }

    private void OnMapInit(Entity<VgBunsenBurnerComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
        UpdateVisuals(ent);
    }

    private void OnCanCook(Entity<VgBunsenBurnerComponent> ent, ref VgCooktopCanCookEvent args)
    {
        if (ent.Comp.State != VgBunsenState.On)
            args.Cancelled = true;
    }

    private void OnExamined(Entity<VgBunsenBurnerComponent> ent, ref ExaminedEvent args)
    {
        switch (ent.Comp.State)
        {
            case VgBunsenState.On:
                args.PushMarkup(Loc.GetString("vg-bunsen-examine-on", ("burner", ent.Owner)));
                break;
            case VgBunsenState.Open:
                args.PushMarkup(Loc.GetString("vg-bunsen-examine-open", ("burner", ent.Owner)));
                break;
        }
    }

    /// <summary>vg13 attack_hand(): with no pan on it, a click lights it or puts it out.</summary>
    private void OnActivate(Entity<VgBunsenBurnerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || CompOrNull<VgCooktopComponent>(ent)?.Vessel != null)
            return;
        args.Handled = true;
        Toggle(ent, args.User);
    }

    private void OnAltVerbs(Entity<VgBunsenBurnerComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-bunsen-verb-toggle"),
            Act = () => Toggle(ent, user),
            Priority = 2,
        });
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-bunsen-verb-fuelport"),
            Act = () => ToggleFuelPort(ent, user),
            Priority = 1,
        });
    }

    public void Toggle(Entity<VgBunsenBurnerComponent> ent, EntityUid? user)
    {
        if (ent.Comp.State == VgBunsenState.Open)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-bunsen-close-port-first"), null);
            return;
        }

        SetState(ent, ent.Comp.State == VgBunsenState.On ? VgBunsenState.Off : VgBunsenState.On);
    }

    public void ToggleFuelPort(Entity<VgBunsenBurnerComponent> ent, EntityUid user)
    {
        switch (ent.Comp.State)
        {
            case VgBunsenState.On:
                _vgPopup.Self(user, Loc.GetString("vg-bunsen-turn-off-first", ("burner", ent.Owner)), null);
                return;
            case VgBunsenState.Off:
                SetState(ent, VgBunsenState.Open);
                _vgPopup.Self(user, Loc.GetString("vg-bunsen-port-opened", ("burner", ent.Owner)), null);
                break;
            case VgBunsenState.Open:
                SetState(ent, VgBunsenState.Off);
                _vgPopup.Self(user, Loc.GetString("vg-bunsen-port-closed", ("burner", ent.Owner)), null);
                break;
        }
    }

    private void SetState(Entity<VgBunsenBurnerComponent> ent, VgBunsenState state)
    {
        if (state == VgBunsenState.On && ent.Comp.State != VgBunsenState.On)
            ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
        ent.Comp.State = state;
        UpdateVisuals(ent);
    }

    private void UpdateVisuals(Entity<VgBunsenBurnerComponent> ent)
    {
        _appearance.SetData(ent, VgBunsenVisuals.State, ent.Comp.State);
        _light.SetEnabled(ent, ent.Comp.State == VgBunsenState.On);
    }

    private void OnInteractUsing(Entity<VgBunsenBurnerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_tool.HasQuality(args.Used, Anchoring))
        {
            args.Handled = true;
            _vgPopup.Visible(args.User, Loc.GetString("vg-bunsen-dismantle-others", ("user", args.User), ("burner", ent.Owner)),
                Loc.GetString("vg-bunsen-dismantle-self", ("burner", ent.Owner)), null);
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(5),
                new VgBunsenDismantleDoAfterEvent(), ent, ent, args.Used)
            {
                BreakOnMove = true,
                NeedHand = true,
            });
            return;
        }

        // vg13: with the fuel port open, an open container pours 10 units of the fuel it holds.
        if (ent.Comp.State == VgBunsenState.Open && !_openable.IsClosed(args.Used) &&
            _solutions.TryGetDrainableSolution(args.Used, out var fromSoln, out var from) &&
            _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var tankSoln, out var tank))
        {
            foreach (var fuel in Fuels)
            {
                var id = new ReagentId(fuel.Id, null);
                if (from.GetReagentQuantity(id) <= 0 || tank.Volume > 0 && tank.GetReagentQuantity(id) <= 0)
                    continue;

                var amount = FixedPoint2.Min(FixedPoint2.Min(from.GetReagentQuantity(id), 10), tank.AvailableVolume);
                if (amount <= 0)
                    continue;
                _solutions.RemoveReagent(fromSoln.Value, id, amount);
                _solutions.TryAddReagent(tankSoln.Value, id, amount, out _);
                _vgPopup.Self(args.User, Loc.GetString("vg-bunsen-fueled", ("amount", amount), ("fuel", _proto.Index(fuel.Id).LocalizedName), ("burner", ent.Owner)), null);
                args.Handled = true;
                return;
            }
        }
    }

    private void OnDismantle(Entity<VgBunsenBurnerComponent> ent, ref VgBunsenDismantleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        var coords = Transform(ent).Coordinates;
        _stack.SpawnMultipleAtPosition(Steel, _random.Next(3, 5), coords);
        QueueDel(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgBunsenBurnerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.State != VgBunsenState.On || now < comp.NextTick)
                continue;
            comp.NextTick = now + comp.Interval;
            Process((uid, comp));
        }
    }

    /// <summary>vg13 process(): one machinery tick lit.</summary>
    public void Process(Entity<VgBunsenBurnerComponent> ent)
    {
        var air = _atmos.GetContainingMixture(ent.Owner, excite: true);
        if (air == null || air.GetMoles(Gas.Oxygen) * Atmospherics.CellVolume / air.Volume < MinOxygen)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-bunsen-no-oxygen", ("burner", ent.Owner)), null, null);
            SetState(ent, VgBunsenState.Off);
            return;
        }

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var tankSoln, out var tank))
            return;
        if (tank.Volume <= 0)
            RefillNearby(ent, tankSoln.Value);

        foreach (var fuel in Fuels)
        {
            var id = new ReagentId(fuel.Id, null);
            if (tank.GetReagentQuantity(id) <= 0)
                continue;

            _solutions.RemoveReagent(tankSoln.Value, id, FixedPoint2.New(fuel.Rate));
            var cooktop = CompOrNull<VgCooktopComponent>(ent);
            if (cooktop != null)
                cooktop.Temperature = fuel.MaxTemperature;
            if (TryComp<ItemPlacerComponent>(ent, out var placer))
            {
                foreach (var held in placer.PlacedEntities)
                {
                    if (held != cooktop?.Vessel)
                        _temper.Heat(held, fuel.Energy, fuel.MaxTemperature);
                }
            }

            return;
        }

        _vgPopup.Visible(ent, Loc.GetString("vg-bunsen-no-fuel", ("burner", ent.Owner)), null, null);
        SetState(ent, VgBunsenState.Off);
    }

    /// <summary>vg13 try_refill_nearby(): 5 units of ethanol from a chem dispenser, or of welding fuel from a fuel tank.</summary>
    private void RefillNearby(Entity<VgBunsenBurnerComponent> ent, Entity<SolutionComponent> tank)
    {
        foreach (var near in _lookup.GetEntitiesInRange(ent.Owner, 1.5f, LookupFlags.Static | LookupFlags.Dynamic))
        {
            if (TryComp<VgChemDispenserComponent>(near, out var dispenser) && dispenser.Energy > 0.5f)
            {
                dispenser.Energy -= 0.5f;
                _solutions.TryAddReagent(tank, "Ethanol", 5);
                return;
            }
        }

        foreach (var near in _lookup.GetEntitiesInRange(ent.Owner, 1.5f, LookupFlags.Static | LookupFlags.Dynamic))
        {
            if (!HasComp<Content.Shared.Chemistry.Components.ReagentTankComponent>(near) ||
                !_solutions.TryGetSolution(near, "tank", out var fuelSoln, out var fuel))
            {
                continue;
            }

            var amount = FixedPoint2.Min(fuel.GetReagentQuantity(new ReagentId("WeldingFuel", null)), 5);
            if (amount <= 0)
                continue;
            _solutions.RemoveReagent(fuelSoln.Value, "WeldingFuel", amount);
            _solutions.TryAddReagent(tank, "WeldingFuel", amount);
            return;
        }
    }
}
