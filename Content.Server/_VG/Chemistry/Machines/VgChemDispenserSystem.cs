using Content.Server._VG.VGUI;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Chemistry.Machines;
using Content.Shared._VG.VGUI;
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
    [Dependency] private VgUiSystem _vgui = default!;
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
        SubscribeLocalEvent<VgChemDispenserComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgChemDispenserComponent, VgUiActionEvent>(OnVgUiAction);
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

    /// <summary>vg13 Topic(): amount (a preset, or the custom one typed in), dispense and ejectBeaker.</summary>
    private void OnVgUiAction(Entity<VgChemDispenserComponent> ent, ref VgUiActionEvent args)
    {
        switch (args.Action)
        {
            case "amount" when args.TryGetFloat("amount", out var amount):
                // vg13: amount clamped to 1 .. the container's volume (100 with none); a custom 0 does nothing.
                args.TryGetBool("custom", out var custom);
                if (custom && MathF.Round(amount) == 0)
                    return;
                var max = Output(ent) is { } output ? output.Comp.Solution.MaxVolume.Int() : 100;
                ent.Comp.Amount = Math.Clamp((int) MathF.Round(amount), 1, Math.Max(max, 1));
                ent.Comp.Custom = custom;
                break;
            case "dispense" when args.TryGetString("id", out var reagent) && _power.IsPowered(ent):
                Dispense(ent, reagent);
                _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-2f));
                break;
            case "ejectBeaker":
                if (_slots.TryGetSlot(ent.Owner, SharedReagentDispenser.OutputSlotName, out var slot))
                    _slots.TryEjectToHands(ent, slot, args.Actor, true);
                break;
        }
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
        _vgui.Update(ent);
    }

    /// <summary>vg13 chem_dispenser ui_interact()'s data, with its field names.</summary>
    private void OnVgUiData(Entity<VgChemDispenserComponent> ent, ref VgUiDataEvent args)
    {
        var comp = ent.Comp;
        var output = _slots.GetItemOrNull(ent.Owner, SharedReagentDispenser.OutputSlotName) != null ? Output(ent) : null;
        var contents = new List<object>();
        if (output is { } o)
        {
            foreach (var r in o.Comp.Solution.Contents)
            {
                contents.Add(new
                {
                    Name = _proto.TryIndex<ReagentPrototype>(r.Reagent.Prototype, out var p) ? p.LocalizedName : (string) r.Reagent.Prototype,
                    Volume = r.Quantity.Float(),
                });
            }
        }

        var chemicals = new List<object>();
        foreach (var id in comp.Reagents)
        {
            if (_proto.TryIndex<ReagentPrototype>(id, out var reagent))
                chemicals.Add(new { Title = char.ToUpperInvariant(reagent.LocalizedName[0]) + reagent.LocalizedName[1..], Id = (string) id });
        }

        args.Data = new
        {
            comp.Amount,
            Energy = MathF.Round(comp.Energy, 1),
            comp.MaxEnergy,
            IsBeakerLoaded = output != null,
            comp.Custom,
            BeakerContents = contents,
            BeakerCurrentVolume = output?.Comp.Solution.Volume.Float(),
            BeakerMaxVolume = output?.Comp.Solution.MaxVolume.Float(),
            Chemicals = chemicals,
            comp.Condiment,
            Amounts = comp.Condiment ? new[] { 5, 10, 15, 20, 25, 30 } : new[] { 5, 10, 15, 20, 25, 30, 50, 100 },
        };
    }
}
