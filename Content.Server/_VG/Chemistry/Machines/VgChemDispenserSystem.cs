using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Chemistry.Machines;
using Content.Shared.Atmos;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Chemistry.Machines;

/// <summary>
///     vg13 chem_dispenser.dm: reagents made from energy (10 units a point) into the loaded container, at the amount
///     picked (5 to 100, or a custom one from 1 to the container's volume); energy refills by the recharge rate every
///     34 s while powered. Shown in SS14's dispenser window layout.
/// </summary>
public sealed class VgChemDispenserSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    /// <summary>
    ///     vg13 dispense_reagent(): reagents come out at T0C+20 unless listed hotter.
    /// </summary>
    public const float DispenseTemperature = Atmospherics.T20C;

    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgChemDispenserComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgChemDispenserComponent, BoundUIOpenedEvent>(OnChanged);
        SubscribeLocalEvent<VgChemDispenserComponent, SolutionChangedEvent>(OnChanged);
        SubscribeLocalEvent<VgChemDispenserComponent, EntInsertedIntoContainerMessage>(OnChanged);
        SubscribeLocalEvent<VgChemDispenserComponent, EntRemovedFromContainerMessage>(OnChanged);
        SubscribeLocalEvent<VgChemDispenserComponent, VgChemDispenserDispenseMessage>(OnDispense);
        SubscribeLocalEvent<VgChemDispenserComponent, VgChemDispenserAmountMessage>(OnAmount);
    }

    private void OnChanged<T>(Entity<VgChemDispenserComponent> ent, ref T args)
    {
        UpdateUi(ent);
    }

    private void OnMapInit(Entity<VgChemDispenserComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextRecharge = _timing.CurTime + ent.Comp.RechargeDelay;
        // vg13 New() sortList()s dispensable_reagents.
        ent.Comp.Reagents.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgChemDispenserComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextRecharge)
                continue;

            comp.NextRecharge = now + comp.RechargeDelay;
            Recharge((uid, comp));
        }
    }

    /// <summary>
    ///     vg13 recharge(): powered, the energy goes up by the recharge rate.
    /// </summary>
    public void Recharge(Entity<VgChemDispenserComponent> ent)
    {
        if (!_power.IsPowered(ent))
            return;

        var old = ent.Comp.Energy;
        ent.Comp.Energy = MathF.Min(ent.Comp.Energy + ent.Comp.RechargeRate, ent.Comp.MaxEnergy);
        if (!MathHelper.CloseTo(old, ent.Comp.Energy))
            UpdateUi(ent);
    }

    private void OnAmount(Entity<VgChemDispenserComponent> ent, ref VgChemDispenserAmountMessage args)
    {
        // vg13: amount clamped to 1 .. the container's volume (100 with none).
        var max = Output(ent) is { } output ? output.Comp.Solution.MaxVolume.Int() : 100;
        ent.Comp.Amount = Math.Clamp(args.Amount, 1, Math.Max(max, 1));
        ent.Comp.Custom = args.Custom;
        UpdateUi(ent);
    }

    private void OnDispense(Entity<VgChemDispenserComponent> ent, ref VgChemDispenserDispenseMessage args)
    {
        if (!_power.IsPowered(ent))
            return;

        Dispense(ent, args.Reagent);
        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-2f));
        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 dispense_reagent(): min(amount, energy * 10, free space) of the reagent, costing a point per 10 units.
    /// </summary>
    public FixedPoint2 Dispense(Entity<VgChemDispenserComponent> ent, string reagent)
    {
        if (!ent.Comp.Reagents.Contains(reagent) || Output(ent) is not { } output)
            return 0;

        var space = output.Comp.Solution.AvailableVolume;
        var amount = FixedPoint2.Min(FixedPoint2.Min(ent.Comp.Amount, FixedPoint2.New(ent.Comp.Energy * 10)), space);
        if (amount <= 0)
            return 0;

        var temperature = ent.Comp.Temperatures.GetValueOrDefault(reagent, DispenseTemperature);
        var solution = output.Comp.Solution;
        var oldCapacity = solution.GetHeatCapacity(_proto);
        var oldTemperature = solution.Temperature;
        _solutions.TryAddReagent(output, reagent, amount, out var added);
        // vg13 add_reagent(reagtemp): the new reagent's heat mixes in by amount. (SS14's temperature overload leaves the
        // amount out, and a reagent with no specific heat, like ice, would make the whole solution 0 K.)
        var newCapacity = solution.GetHeatCapacity(_proto);
        _solutions.SetTemperature(output, newCapacity > 0
            ? (oldTemperature * oldCapacity + temperature * (newCapacity - oldCapacity)) / newCapacity
            : temperature);
        ent.Comp.Energy = MathF.Max(ent.Comp.Energy - added.Float() / 10f, 0);
        return added;
    }

    private Entity<SolutionComponent>? Output(EntityUid uid)
    {
        if (_slots.GetItemOrNull(uid, SharedReagentDispenser.OutputSlotName) is not { } container)
            return null;

        if (_solutions.TryGetFitsInDispenser(container, out var soln, out _))
            return soln;

        // vg13's condiment dispenser fills snacks and condiment bottles: their food solution.
        if (_solutions.TryGetSolution(container, "food", out var food, out _))
            return food;

        return null;
    }

    public void UpdateUi(Entity<VgChemDispenserComponent> ent)
    {
        var container = _slots.GetItemOrNull(ent.Owner, SharedReagentDispenser.OutputSlotName);
        ContainerInfo? info = null;
        if (container != null && Output(ent) is { } output)
        {
            var solution = output.Comp.Solution;
            info = new ContainerInfo(Name(container.Value), solution.Volume, solution.MaxVolume) { Reagents = solution.Contents };
        }

        var reagents = new List<string>();
        foreach (var id in ent.Comp.Reagents)
        {
            if (_proto.HasIndex<ReagentPrototype>(id))
                reagents.Add(id);
        }

        _ui.SetUiState(ent.Owner, VgChemDispenserUiKey.Key, new VgChemDispenserState(info, GetNetEntity(container), reagents,
            ent.Comp.Energy, ent.Comp.MaxEnergy, ent.Comp.Amount, ent.Comp.Custom));
    }
}
