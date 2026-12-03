using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Chemistry.Machines;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Placeable;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Chemistry.Machines;

/// <summary>
///     vg13 chemHandC.dm. The container sits on the machine (SS14's item placer, one container); a click on the machine,
///     or alt-click, turns it on or off ("Toggle active"); it needs a container to start, and with the container gone a
///     click turns it off. Working and powered, every 2 s it moves its energy into the container: vg13 heating(), the
///     temperature changing by energy / thermal mass (heat capacity times CC_PER_U, no densities in SS14), the cooler
///     stopping at 0 K. Working draws 5000 W, idle 25 W.
/// </summary>
public sealed class VgChemTemperSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private PowerStateSystem _powerState = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private PopupSystem _popup = default!;

    /// <summary>vg13 CC_PER_U: thermal mass is volume * density * specific heat * 10.</summary>
    public const float CcPerU = 10;

    /// <summary>vg13 TCMB, the coldest a cooler gets.</summary>
    public const float Tcmb = 2.7f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgChemTemperComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgChemTemperComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgChemTemperComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgChemTemperComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnMapInit(Entity<VgChemTemperComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
        SetWorking(ent, ent.Comp.Working);
    }

    private void OnActivate(Entity<VgChemTemperComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        Toggle(ent, args.User);
        args.Handled = true;
    }

    private void OnAltVerbs(Entity<VgChemTemperComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-chem-temper-toggle"),
            Act = () => Toggle(ent, user),
            Priority = 2,
        });
    }

    private void OnPowerChanged(Entity<VgChemTemperComponent> ent, ref PowerChangedEvent args)
    {
        // vg13 power_change(): it stays switched on, it just does nothing unpowered.
        SetVisuals(ent);
    }

    private bool HasContainer(EntityUid uid)
    {
        return TryComp<ItemPlacerComponent>(uid, out var placer) && placer.PlacedEntities.Count > 0;
    }

    /// <summary>vg13 toggle().</summary>
    public void Toggle(Entity<VgChemTemperComponent> ent, EntityUid? user)
    {
        if (!_power.IsPowered(ent))
            return;

        if (!HasContainer(ent))
        {
            if (ent.Comp.Working)
            {
                SetWorking(ent, false);
                if (user != null)
                    _popup.PopupEntity(Loc.GetString("vg-chem-temper-off", ("machine", ent.Owner)), ent, user.Value);
            }
            else if (user != null)
                _popup.PopupEntity(Loc.GetString("vg-chem-temper-no-container", ("machine", ent.Owner)), ent, user.Value);
            return;
        }

        SetWorking(ent, !ent.Comp.Working);
        if (user != null)
            _popup.PopupEntity(Loc.GetString(ent.Comp.Working ? "vg-chem-temper-on" : "vg-chem-temper-off", ("machine", ent.Owner)), ent, user.Value);
    }

    public void SetWorking(Entity<VgChemTemperComponent> ent, bool working)
    {
        ent.Comp.Working = working;
        _powerState.TrySetWorkingState(ent.Owner, working);
        SetVisuals(ent);
    }

    private void SetVisuals(Entity<VgChemTemperComponent> ent)
    {
        _appearance.SetData(ent, VgChemTemperVisuals.Working, ent.Comp.Working && _power.IsPowered(ent));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgChemTemperComponent, ItemPlacerComponent>();
        while (query.MoveNext(out var uid, out var comp, out var placer))
        {
            if (now < comp.NextTick)
                continue;

            comp.NextTick = now + comp.Interval;
            if (!comp.Working || !_power.IsPowered(uid))
                continue;

            foreach (var held in placer.PlacedEntities)
            {
                Heat(held, comp.Energy, comp.Limit);
            }
        }
    }

    /// <summary>vg13 reagents.heating(power, max temperature) on everything the container holds.</summary>
    public void Heat(EntityUid container, float energy, float? limit)
    {
        foreach (var (_, soln) in _solutions.EnumerateSolutions(container))
        {
            var solution = soln.Comp.Solution;
            if (solution.Volume <= 0 || limit is { } l && MathHelper.CloseTo(solution.Temperature, l))
                continue;

            var mass = solution.GetHeatCapacity(_proto) * CcPerU;
            if (mass <= 0)
                continue;

            var temperature = solution.Temperature + energy / mass;
            temperature = energy > 0
                ? MathF.Min(temperature, limit ?? float.MaxValue)
                : MathF.Max(temperature, MathF.Max(limit ?? 0, Tcmb));
            _solutions.SetTemperature(soln, temperature);
        }
    }
}
