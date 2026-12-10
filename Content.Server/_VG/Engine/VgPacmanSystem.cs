// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Explosion;
using Content.Server._VG.Machines;
using Content.Server._VG.NanoUI;
using Content.Server.Power.Components;
using Content.Server.Stack;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Machines;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Emag.Systems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's P.A.C.M.A.N. generators (port_gen.dm). A wrench bolts one down (not while it runs); sheets of its fuel
///     go in by hand, up to its matter bin's 50 × rating²; its panel switches it on, sets the output (1 to 4, more once
///     emagged) and ejects the fuel. Running and bolted on a wire, every 2 s it puts power_gen × output on the wire
///     (power_gen = base × (laser + capacitor ratings) / 2, at least the base) and burns output / time_per_sheet of a
///     sheet; heat climbs towards 56 to 76 + 10 × output (wildly past output 4), and past 300 it blows up. Off, it cools
///     2 a tick.
/// </summary>
public sealed class VgPacmanSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private VgMachinePartsSystem _parts = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    private const int MaxOutput = 4;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPacmanComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgPacmanComponent, VgRefreshPartsEvent>(OnRefreshParts);
        SubscribeLocalEvent<VgPacmanComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgPacmanComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgPacmanComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgPacmanComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgPacmanComponent, VgNanoActionEvent>(OnNanoAction);
        SubscribeLocalEvent<VgPacmanComponent, VgWrenchAttemptEvent>(OnWrenchAttempt);
        SubscribeLocalEvent<VgPacmanComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgPacmanComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnMapInit(Entity<VgPacmanComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        ent.Comp.PowerGen = ent.Comp.BasePower;
        _parts.Refresh(ent);
        UpdateIcon(ent);
    }

    /// <summary>vg13 RefreshParts().</summary>
    private void OnRefreshParts(Entity<VgPacmanComponent> ent, ref VgRefreshPartsEvent args)
    {
        var bin = 0;
        foreach (var part in _parts.Parts(ent))
        {
            if (part.Comp.Kind == VgPartKind.MatterBin)
                bin = part.Comp.Rating;
        }
        if (bin > 0)
            ent.Comp.MaxSheets = bin * bin * 50;
        var rating = _parts.Sum(ent, VgPartKind.MicroLaser) + _parts.Sum(ent, VgPartKind.Capacitor);
        ent.Comp.PowerGen = MathF.Round(ent.Comp.BasePower * (Math.Max(2, rating) / 2f));
    }

    /// <summary>vg13 attackby(): sheets of its fuel go in.</summary>
    private void OnInteractUsing(Entity<VgPacmanComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(args.Used, out var stack) || stack.StackTypeId != ent.Comp.Fuel)
            return;
        args.Handled = true;
        var amount = Math.Min(ent.Comp.MaxSheets - ent.Comp.Sheets, stack.Count);
        if (amount < 1)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-pacman-full", ("target", ent)), null);
            return;
        }
        _vgPopup.Self(args.User, Loc.GetString("vg-pacman-add", ("amount", amount), ("target", ent)), null);
        ent.Comp.Sheets += amount;
        _stack.ReduceCount((args.Used, stack), amount);
        _nano.Update(ent);
    }

    /// <summary>vg13 attack_hand(): the panel, once bolted down.</summary>
    private void OnActivate(Entity<VgPacmanComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !Transform(ent).Anchored)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    private void OnExamined(Entity<VgPacmanComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Active ? "vg-pacman-examine-on" : "vg-pacman-examine-off"));
        args.PushMarkup(Loc.GetString("vg-pacman-examine-fuel", ("sheets", ent.Comp.Sheets),
            ("fuel", FuelName(ent.Comp)), ("power", ent.Comp.PowerGen)));
    }

    private string FuelName(VgPacmanComponent comp)
    {
        return _proto.TryIndex(comp.Fuel, out var stack) ? Loc.GetString(stack.Name) : comp.Fuel.Id;
    }

    private void OnNanoData(Entity<VgPacmanComponent> ent, ref VgNanoDataEvent args)
    {
        var c = ent.Comp;
        var connected = TryComp<PowerSupplierComponent>(ent, out var supplier) && Transform(ent).Anchored;
        args.Data = new
        {
            Name = Name(ent),
            Active = c.Active,
            Fuel = FuelName(c),
            Sheets = c.Sheets,
            Stack = Math.Round(c.SheetLeft * 100),
            Output = c.PowerGen * c.Output,
            Current = connected ? Math.Round(supplier!.CurrentSupply).ToString() : "Unconnected",
            Heat = Math.Round(c.Heat),
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgPacmanComponent> ent, ref VgNanoActionEvent args)
    {
        var c = ent.Comp;
        switch (args.Action)
        {
            case "enable" when !c.Active && HasFuel(c):
                SetActive(ent, true);
                break;
            case "disable" when c.Active:
                SetActive(ent, false);
                break;
            case "eject" when !c.Active:
                DropFuel(ent);
                break;
            case "lower_power" when c.Output > 1:
                c.Output--;
                break;
            case "higher_power" when c.Output < MaxOutput || _emag.CheckFlag(ent, EmagType.Interaction):
                c.Output++;
                break;
        }
    }

    private void SetActive(Entity<VgPacmanComponent> ent, bool active)
    {
        ent.Comp.Active = active;
        if (!active)
            SetSupply(ent, 0);
        UpdateIcon(ent);
        _nano.Update(ent);
    }

    private void UpdateIcon(Entity<VgPacmanComponent> ent)
    {
        _appearance.SetData(ent, VgPacmanVisuals.State, ent.Comp.Active ? ent.Comp.ActiveState : "portgen0");
    }

    private void SetSupply(EntityUid uid, float watts)
    {
        if (TryComp<PowerSupplierComponent>(uid, out var supplier))
            supplier.MaxSupply = watts;
        else
            Log.Error($"{ToPrettyString(uid)}: a PACMAN with no power supplier.");
    }

    /// <summary>vg13 wrenchAnchor() is only reached while it's off.</summary>
    private void OnWrenchAttempt(Entity<VgPacmanComponent> ent, ref VgWrenchAttemptEvent args)
    {
        if (!ent.Comp.Active)
            return;
        args.Cancelled = true;
        args.Reason = Loc.GetString("vg-pacman-turn-off-first", ("target", ent));
    }

    /// <summary>vg13 emag_act(): the output limit is gone.</summary>
    private void OnEmagged(Entity<VgPacmanComponent> ent, ref GotEmaggedEvent args)
    {
        if (args.Type != EmagType.Interaction || _emag.CheckFlag(ent, EmagType.Interaction))
            return;
        args.Handled = true;
    }

    /// <summary>vg13 Destroy(): the fuel spills out.</summary>
    private void OnShutdown(Entity<VgPacmanComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(Transform(ent).ParentUid))
            DropFuel(ent);
    }

    /// <summary>vg13 DropFuel().</summary>
    private void DropFuel(Entity<VgPacmanComponent> ent)
    {
        if (ent.Comp.Sheets <= 0)
            return;
        _stack.SpawnMultipleAtPosition(ent.Comp.Fuel, ent.Comp.Sheets, Transform(ent).Coordinates);
        ent.Comp.Sheets = 0;
        _nano.Update(ent);
    }

    /// <summary>vg13 HasFuel().</summary>
    private static bool HasFuel(VgPacmanComponent c)
    {
        return c.Sheets >= 1 / (c.TimePerSheet / c.Output) - c.SheetLeft;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgPacmanComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            Process((uid, comp), xform);
        }
    }

    /// <summary>vg13 process().</summary>
    private void Process(Entity<VgPacmanComponent> ent, TransformComponent xform)
    {
        var c = ent.Comp;
        if (c.Active && xform.Anchored)
        {
            if (HasFuel(c))
            {
                SetSupply(ent, c.PowerGen * c.Output);
                UseFuel(ent);
            }
            else
            {
                SetSupply(ent, 0);
            }
            _nano.Update(ent);
            return;
        }

        if (c.Active)
            SetActive(ent, false);
        // vg13 handleInactive()
        if (c.Heat > 0)
        {
            c.Heat = MathF.Max(c.Heat - 2, 0);
            _nano.Update(ent);
        }
    }

    /// <summary>vg13 UseFuel(): burns its share of a sheet and heats up.</summary>
    private void UseFuel(Entity<VgPacmanComponent> ent)
    {
        var c = ent.Comp;
        var needed = 1 / (c.TimePerSheet / c.Output);
        var temp = MathF.Min(needed, c.SheetLeft);
        needed -= temp;
        c.SheetLeft -= temp;
        c.Sheets -= (int) MathF.Round(needed);
        needed -= MathF.Round(needed);
        if (c.SheetLeft <= 0 && c.Sheets > 0)
        {
            c.SheetLeft = 1 - needed;
            c.Sheets--;
        }

        var lower = 56 + c.Output * 10;
        var upper = 76 + c.Output * 10;
        var bias = 0;
        if (c.Output > MaxOutput)
        {
            upper = 400;
            bias = c.Output * 3;
        }
        if (c.Heat < lower)
        {
            c.Heat += 3;
        }
        else
        {
            c.Heat += _random.Next(-7 + bias, 8 + bias);
            c.Heat = Math.Clamp(c.Heat, lower, upper);
        }

        if (c.Heat > 300)
        {
            var e = c.Explosion;
            _explosion.Explode(_transform.GetMapCoordinates(ent), e[0], e[1], e[2], ent);
            QueueDel(ent);
        }
    }
}
