using System.Linq;
using Content.Shared._VG.Disease;
using Content.Server._VG.Machines;
using Content.Shared._VG.Machines;
using Content.Shared._VG.VGUI;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Robust.Shared.Containers;

namespace Content.Server._VG.Disease.Virology;

/// <summary>
///     vg13 dishincubator.dm and centrifuge.dm.
/// </summary>
public sealed partial class VgVirologySystem
{
    public const string IncubatorContainer = "vg_incubator_dishes";
    public const string CentrifugeContainer = "vg_centrifuge_vials";

    private void InitializeMachines()
    {
        SubscribeLocalEvent<VgIncubatorComponent, ComponentInit>(OnIncubatorInit);
        SubscribeLocalEvent<VgIncubatorComponent, InteractUsingEvent>(OnIncubatorInteractUsing);
        SubscribeLocalEvent<VgIncubatorComponent, VgIncubatorPowerMessage>(OnIncubatorPower);
        SubscribeLocalEvent<VgIncubatorComponent, VgIncubatorSlotMessage>(OnIncubatorSlot);
        SubscribeLocalEvent<VgIncubatorComponent, VgIncubatorFocusMessage>(OnIncubatorFocus);
        SubscribeLocalEvent<VgIncubatorComponent, VgUiDataEvent>(OnIncubatorUiData);
        SubscribeLocalEvent<VgIncubatorComponent, VgUiActionEvent>(OnIncubatorUiAction);
        SubscribeLocalEvent<VgIncubatorComponent, EntRemovedFromContainerMessage>(OnIncubatorRemoved);
        SubscribeLocalEvent<VgIncubatorComponent, PowerChangedEvent>((uid, comp, _) => UpdateIncubator((uid, comp)));
        SubscribeLocalEvent<VgIncubatorComponent, VgRefreshPartsEvent>(OnIncubatorParts);

        SubscribeLocalEvent<VgIsolationCentrifugeComponent, ComponentInit>(OnCentrifugeInit);
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, InteractUsingEvent>(OnCentrifugeInteractUsing);
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, VgCentrifugePowerMessage>(OnCentrifugePower);
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, VgCentrifugeVialMessage>(OnCentrifugeVial);
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, VgUiDataEvent>(OnCentrifugeUiData);
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, VgUiActionEvent>(OnCentrifugeUiAction);
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, EntRemovedFromContainerMessage>(OnCentrifugeRemoved);
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, PowerChangedEvent>((uid, comp, _) => UpdateCentrifuge((uid, comp)));
        SubscribeLocalEvent<VgIsolationCentrifugeComponent, VgRefreshPartsEvent>(OnCentrifugeParts);
    }

    private void UpdateMachines(TimeSpan now)
    {
        var incubators = EntityQueryEnumerator<VgIncubatorComponent>();
        while (incubators.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessDelay;
            ProcessIncubator((uid, comp));
        }

        var centrifuges = EntityQueryEnumerator<VgIsolationCentrifugeComponent>();
        while (centrifuges.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessDelay;
            ProcessCentrifuge((uid, comp));
        }
    }

    #region Incubator

    private void OnIncubatorInit(Entity<VgIncubatorComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, IncubatorContainer);
    }

    /// <summary>
    ///     vg13 incubator RefreshParts(): mutatechance = 5 × max(1, scanning tiers above basic), growthrate = 4 + laser
    ///     tiers above basic, and focusing once the lasers are 4 tiers above basic.
    /// </summary>
    private void OnIncubatorParts(Entity<VgIncubatorComponent> ent, ref VgRefreshPartsEvent args)
    {
        var parts = EntityManager.System<VgMachinePartsSystem>();
        var scan = parts.SumAboveBasic(ent, VgPartKind.ScanningModule);
        var laser = parts.SumAboveBasic(ent, VgPartKind.MicroLaser);
        ent.Comp.MutateChance = 5 * Math.Max(1, scan);
        ent.Comp.GrowthRate = 4 + laser;
        ent.Comp.CanFocus = laser >= 4;
    }

    private void OnIncubatorInteractUsing(Entity<VgIncubatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<VgVirusDishComponent>(args.Used))
            return;

        args.Handled = true;
        for (var i = 0; i < VgIncubatorComponent.SlotCount; i++)
        {
            if (ent.Comp.Slots[i] != null)
                continue;
            AddDish(ent, args.Used, args.User, i);
            return;
        }

        _vgPopup.Self(args.User, Loc.GetString("vg-virology-incubator-full", ("machine", ent)), null);
    }

    /// <summary>
    ///     vg13 incubator addDish().
    /// </summary>
    private void AddDish(Entity<VgIncubatorComponent> ent, EntityUid dish, EntityUid user, int slot)
    {
        if (!IsOpen(dish))
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-incubator-lid"), null);
            return;
        }

        if (ent.Comp.Slots[slot] != null)
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-incubator-occupied"), null);
            return;
        }

        if (!_container.Insert(dish, _container.GetContainer(ent, IncubatorContainer)))
            return;

        ent.Comp.Slots[slot] = new VgIncubatorSlot(dish);
        _vgPopup.Visible(user, Loc.GetString("vg-virology-add-others", ("user", user), ("item", dish), ("machine", ent)),
            Loc.GetString("vg-virology-add-self", ("item", dish), ("machine", ent)), null);
        _audio.PlayPvs(Click, ent);
        UpdateIncubator(ent);
    }

    private void OnIncubatorRemoved(Entity<VgIncubatorComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        for (var i = 0; i < VgIncubatorComponent.SlotCount; i++)
        {
            if (ent.Comp.Slots[i]?.Dish == args.Entity)
                ent.Comp.Slots[i] = null;
        }

        UpdateIncubator(ent);
    }

    private void OnIncubatorPower(Entity<VgIncubatorComponent> ent, ref VgIncubatorPowerMessage args)
    {
        ent.Comp.On = !ent.Comp.On;
        if (ent.Comp.On)
        {
            foreach (var slot in ent.Comp.Slots)
            {
                if (slot != null)
                    DishDisease(slot.Dish)?.Log.Add($"Incubation started by {ToPrettyString(args.Actor)}");
            }
        }

        UpdateIncubator(ent);
    }

    private void OnIncubatorSlot(Entity<VgIncubatorComponent> ent, ref VgIncubatorSlotMessage args)
    {
        if (args.Slot < 0 || args.Slot >= VgIncubatorComponent.SlotCount)
            return;

        var slot = ent.Comp.Slots[args.Slot];
        switch (args.Action)
        {
            case VgIncubatorAction.Insert:
                if (slot == null && _hands.GetActiveItem(args.Actor) is { } held && HasComp<VgVirusDishComponent>(held))
                    AddDish(ent, held, args.Actor, args.Slot);
                break;
            case VgIncubatorAction.Eject:
                if (slot == null)
                    break;
                _container.Remove(slot.Dish, _container.GetContainer(ent, IncubatorContainer));
                if (_interaction.InRangeUnobstructed(args.Actor, ent.Owner))
                    _hands.PickupOrDrop(args.Actor, slot.Dish);
                break;
            case VgIncubatorAction.Examine:
                if (slot != null)
                    ExamineDish(slot.Dish, args.Actor);
                break;
            case VgIncubatorAction.Flush:
                if (slot != null && TryComp<VgVirusDishComponent>(slot.Dish, out var dish) &&
                    _solutions.TryGetSolution(slot.Dish, dish.Solution, out var soln))
                {
                    _solutions.RemoveAllSolution(soln.Value);
                }

                break;
        }

        UpdateIncubator(ent);
    }

    private void OnIncubatorFocus(Entity<VgIncubatorComponent> ent, ref VgIncubatorFocusMessage args)
    {
        if (!ent.Comp.CanFocus)
            return;

        ent.Comp.Focus = Math.Clamp(args.Stage, 0, 4);
        _vgPopup.Self(args.Actor, ent.Comp.Focus == 0
            ? Loc.GetString("vg-virology-incubator-focus-off")
            : Loc.GetString("vg-virology-incubator-focus", ("machine", ent), ("stage", ent.Comp.Focus)), null);
        UpdateIncubatorUi(ent);
    }

    /// <summary>
    ///     vg13 incubator process(): every dish incubates while it's on and powered.
    /// </summary>
    private void ProcessIncubator(Entity<VgIncubatorComponent> ent)
    {
        if (!_power.IsPowered(ent.Owner) || !ent.Comp.On)
        {
            UpdateIncubator(ent);
            return;
        }

        foreach (var slot in ent.Comp.Slots)
        {
            if (slot == null || !TryComp<VgVirusDishComponent>(slot.Dish, out var dish))
                continue;

            if (Incubate((slot.Dish, dish), ent.Comp.MutateChance, ent.Comp.GrowthRate, ent.Comp.Focus) is not { } result)
                continue;

            if (result.Major)
            {
                // vg13 update_major(): a new strain, its light blinks once.
                slot.Major++;
                slot.MajorNew = true;
                slot.MajorSeen = false;
            }

            if (result.StrengthChange != 0 || result.RobustnessChange != 0 || result.EffectStrengthChange != 0)
            {
                slot.Strength += result.StrengthChange;
                slot.Robustness += result.RobustnessChange;
                slot.Effects += result.EffectStrengthChange;
                slot.MinorNew = true;
                slot.MinorSeen = false;
            }
        }

        UpdateIncubator(ent);
    }

    /// <summary>
    ///     vg13 incubator update_icon() and its lights' alerts, and the window.
    /// </summary>
    private void UpdateIncubator(Entity<VgIncubatorComponent> ent)
    {
        var powered = _power.IsPowered(ent.Owner);
        _appearance.SetData(ent, VgVirologyVisuals.State, !powered ? "incubator0" : "incubator");
        _appearance.SetData(ent, VgVirologyVisuals.Special, powered && ent.Comp.On ? 1 : 0);

        var slots = new List<VgSlotVisual?>();
        foreach (var slot in ent.Comp.Slots)
        {
            if (slot == null || !TryComp<VgVirusDishComponent>(slot.Dish, out var dish))
            {
                slots.Add(null);
                continue;
            }

            var lit = powered && dish.Disease != null;
            var grown = dish.Growth >= 100;
            var grownUpdate = false;
            if (lit && grown && !slot.GrownSeen)
            {
                slot.GrownSeen = true;
                grownUpdate = true;
                AlertNoise(ent);
            }

            var dry = DishVolume((slot.Dish, dish)) < 0.02f;
            if (lit && slot.MajorNew && !slot.MajorSeen)
            {
                slot.MajorSeen = true;
                AlertNoise(ent, "beep");
            }

            slots.Add(new VgSlotVisual(dish.Disease != null, dish.Disease?.Color ?? Color.White,
                grown ? 7 : Math.Clamp((int) MathF.Round(dish.Growth * 70 / 1000), 1, 6), lit && grown, grownUpdate,
                lit && dry, lit && slot.MajorNew, lit && slot.MinorNew, 0));
        }

        _appearance.SetData(ent, VgVirologyVisuals.Slots, new VgSlotVisuals(slots));
        UpdateIncubatorUi(ent);
    }

    private float DishVolume(Entity<VgVirusDishComponent> dish)
    {
        return _solutions.TryGetSolution(dish.Owner, dish.Comp.Solution, out _, out var solution) ? solution.Volume.Float() : 0;
    }

    private void UpdateIncubatorUi(Entity<VgIncubatorComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>vg13 Topic(): power, insertdish, ejectdish, examinedish, flushdish (with the slot) and changefocus.</summary>
    private void OnIncubatorUiAction(Entity<VgIncubatorComponent> ent, ref VgUiActionEvent args)
    {
        args.TryGetInt("slot", out var slot);
        BoundUserInterfaceMessage? message = args.Action switch
        {
            "power" => new VgIncubatorPowerMessage(),
            "insertdish" => new VgIncubatorSlotMessage(slot, VgIncubatorAction.Insert),
            "ejectdish" => new VgIncubatorSlotMessage(slot, VgIncubatorAction.Eject),
            "examinedish" => new VgIncubatorSlotMessage(slot, VgIncubatorAction.Examine),
            "flushdish" => new VgIncubatorSlotMessage(slot, VgIncubatorAction.Flush),
            "changefocus" when args.TryGetInt("stage", out var stage) => new VgIncubatorFocusMessage(stage),
            _ => null,
        };
        if (message == null)
            return;
        message.Actor = args.Actor;
        RaiseLocalEvent(ent, (object) message);
    }

    private void OnIncubatorUiData(Entity<VgIncubatorComponent> ent, ref VgUiDataEvent args)
    {
        var dishes = new List<VgIncubatorDishState?>();
        foreach (var slot in ent.Comp.Slots)
        {
            if (slot == null || !TryComp<VgVirusDishComponent>(slot.Dish, out var dish))
            {
                dishes.Add(null);
                continue;
            }

            dishes.Add(new VgIncubatorDishState(Name(slot.Dish), dish.Growth, DishVolume((slot.Dish, dish)), slot.Major,
                slot.Strength, slot.Robustness, slot.Effects));
        }

        args.Data = new VgIncubatorState(ent.Comp.On, ent.Comp.CanFocus, ent.Comp.Focus, dishes);
    }

    #endregion

    #region Centrifuge

    private void OnCentrifugeInit(Entity<VgIsolationCentrifugeComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, CentrifugeContainer);
    }

    /// <summary>
    ///     vg13 centrifuge RefreshParts(): base_efficiency = 1 + 0.3 × (manipulator ratings - 2).
    /// </summary>
    private void OnCentrifugeParts(Entity<VgIsolationCentrifugeComponent> ent, ref VgRefreshPartsEvent args)
    {
        var parts = EntityManager.System<VgMachinePartsSystem>();
        ent.Comp.BaseEfficiency = 1 + 0.3f * parts.SumAboveBasic(ent, VgPartKind.Manipulator);
    }

    public bool IsVial(EntityUid uid)
    {
        return _tags.HasTag(uid, VialTag);
    }

    private void OnCentrifugeInteractUsing(Entity<VgIsolationCentrifugeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsVial(args.Used))
            return;

        args.Handled = true;
        if (!_power.IsPowered(ent.Owner))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-virology-unpowered", ("machine", ent)), null);
            return;
        }

        ent.Comp.Special = 0;
        if (ent.Comp.On)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-virology-centrifuge-locked"), null);
            return;
        }

        for (var i = 0; i < VgIsolationCentrifugeComponent.SlotCount; i++)
        {
            if (ent.Comp.Vials[i] != null)
                continue;
            InsertVial(ent, args.Used, args.User, i);
            return;
        }

        _vgPopup.Self(args.User, Loc.GetString("vg-virology-centrifuge-full"), null);
    }

    private void InsertVial(Entity<VgIsolationCentrifugeComponent> ent, EntityUid vial, EntityUid user, int slot)
    {
        if (!_container.Insert(vial, _container.GetContainer(ent, CentrifugeContainer)))
            return;

        ent.Comp.Vials[slot] = new VgCentrifugeVial(vial);
        _vgPopup.Visible(user, Loc.GetString("vg-virology-add-others", ("user", user), ("item", vial), ("machine", ent)),
            Loc.GetString("vg-virology-add-self", ("item", vial), ("machine", ent)), null);
        _audio.PlayPvs(Click, ent);
        UpdateCentrifuge(ent);
    }

    private void OnCentrifugeRemoved(Entity<VgIsolationCentrifugeComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        for (var i = 0; i < VgIsolationCentrifugeComponent.SlotCount; i++)
        {
            if (ent.Comp.Vials[i]?.Vial == args.Entity)
                ent.Comp.Vials[i] = null;
        }

        UpdateCentrifuge(ent);
    }

    private void OnCentrifugePower(Entity<VgIsolationCentrifugeComponent> ent, ref VgCentrifugePowerMessage args)
    {
        ent.Comp.Special = 0;
        ent.Comp.On = !ent.Comp.On;
        UpdateCentrifuge(ent);
    }

    private void OnCentrifugeVial(Entity<VgIsolationCentrifugeComponent> ent, ref VgCentrifugeVialMessage args)
    {
        if (args.Slot < 0 || args.Slot >= VgIsolationCentrifugeComponent.SlotCount)
            return;

        ent.Comp.Special = 0;
        var vial = ent.Comp.Vials[args.Slot];
        switch (args.Action)
        {
            case VgCentrifugeAction.Insert:
                if (_hands.GetActiveItem(args.Actor) is not { } held || !IsVial(held))
                {
                    _vgPopup.Self(args.Actor, Loc.GetString("vg-virology-centrifuge-no-vial"), null);
                    break;
                }

                if (ent.Comp.On)
                    _vgPopup.Self(args.Actor, Loc.GetString("vg-virology-centrifuge-locked"), null);
                else if (vial != null)
                    _vgPopup.Self(args.Actor, Loc.GetString("vg-virology-centrifuge-occupied"), null);
                else
                    InsertVial(ent, held, args.Actor, args.Slot);
                break;
            case VgCentrifugeAction.Eject:
                if (ent.Comp.On)
                {
                    _vgPopup.Self(args.Actor, Loc.GetString("vg-virology-centrifuge-locked"), null);
                    break;
                }

                if (vial == null)
                    break;
                _container.Remove(vial.Vial, _container.GetContainer(ent, CentrifugeContainer));
                if (_interaction.InRangeUnobstructed(args.Actor, ent.Owner))
                    _hands.PickupOrDrop(args.Actor, vial.Vial);
                break;
            case VgCentrifugeAction.Interrupt:
                if (vial != null)
                    vial.TaskDish = null;
                break;
            case VgCentrifugeAction.Isolate:
                if (vial != null)
                    StartIsolate(vial, args.Target);
                break;
            case VgCentrifugeAction.Vaccine:
                if (vial != null)
                    StartVaccine(vial, args.Target, args.Actor);
                break;
        }

        UpdateCentrifuge(ent);
    }

    private Solution? VialSolution(EntityUid vial, out Entity<SolutionComponent>? soln)
    {
        soln = null;
        foreach (var (_, s) in _solutions.EnumerateSolutions(vial))
        {
            soln = s;
            return s.Comp.Solution;
        }

        return null;
    }

    private static ReagentQuantity? FirstBlood(Solution solution)
    {
        foreach (var r in solution.Contents)
        {
            if (IsBlood(r.Reagent))
                return r;
        }

        return null;
    }

    /// <summary>
    ///     vg13 start_isolate(): isolate one of the sample's pathogens onto a dish.
    /// </summary>
    private void StartIsolate(VgCentrifugeVial vial, string key)
    {
        if (vial.TaskDish != null || VialSolution(vial.Vial, out _) is not { } solution)
            return;

        var pathogens = _disease.BloodPathogens(solution);
        if (!pathogens.TryGetValue(key, out var target))
            return;

        vial.TaskDish = true;
        vial.Target = key;
        vial.TargetName = _disease.DbName(target);
        vial.Progress = 0;
        vial.PathogenCount = pathogens.Count;
        vial.Disease = target;
    }

    /// <summary>
    ///     vg13 start_cure(): synthesize a vaccine from antibodies at 30% or more.
    /// </summary>
    private void StartVaccine(VgCentrifugeVial vial, string antigen, EntityUid user)
    {
        if (vial.TaskDish != null || VialSolution(vial.Vial, out _) is not { } solution ||
            FirstBlood(solution) is not { } blood || VgDiseaseSystem.PathogenData(blood.Reagent) is not { Antibodies: { } antibodies } data)
        {
            return;
        }

        if (data.ImmuneStrength < 1)
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-centrifuge-poor-immunity"), null);
            return;
        }

        var level = antibodies.GetValueOrDefault(antigen);
        if (level < 30)
        {
            _vgPopup.Self(user, Loc.GetString("vg-virology-centrifuge-too-low"), null);
            return;
        }

        if (level < 49)
            _vgPopup.Self(user, Loc.GetString("vg-virology-centrifuge-hint"), null);

        vial.TaskDish = false;
        vial.Target = antigen;
        vial.TargetName = antigen;
        vial.Progress = 0;
        vial.AntibodyDensity = level;
    }

    /// <summary>
    ///     vg13 centrifuge process(): balance the load, then work the vials' tasks.
    /// </summary>
    private void ProcessCentrifuge(Entity<VgIsolationCentrifugeComponent> ent)
    {
        if (!_power.IsPowered(ent.Owner) || !ent.Comp.On)
        {
            UpdateCentrifuge(ent);
            return;
        }

        // vg13: left against right, up against down, each vial weighing 5 plus its volume.
        float Weight(int i) => ent.Comp.Vials[i] is { } v ? 5 + (VialSolution(v.Vial, out _)?.Volume.Float() ?? 0) : 0;
        var x = Weight(0) - Weight(2);
        var y = Weight(1) - Weight(3);
        ent.Comp.Imbalance = Math.Abs(x) + Math.Abs(y);
        ent.Comp.Efficiency = ent.Comp.BaseEfficiency / (1 + ent.Comp.Imbalance / 60);

        foreach (var vial in ent.Comp.Vials)
        {
            if (vial?.TaskDish != null)
                CentrifugeAct(ent, vial);
        }

        UpdateCentrifuge(ent);
    }

    private void CentrifugeAct(Entity<VgIsolationCentrifugeComponent> ent, VgCentrifugeVial vial)
    {
        var efficiency = ent.Comp.Efficiency;
        if (vial.TaskDish == true)
        {
            // Other pathogens in the sample slow it down.
            vial.Progress += efficiency * 2 / (1 + 0.3f * vial.PathogenCount);
            if (vial.Progress < 100)
                return;

            vial.TaskDish = null;
            if (vial.Disease != null)
                PrintDish(ent, vial.Disease);
            return;
        }

        var density = vial.AntibodyDensity;
        vial.Progress += density > 50 ? efficiency * 2 * Math.Max(1, density - 50)
            : density < 50 ? efficiency * 2 / Math.Max(1, 50 - density)
            : efficiency * 2;
        if (vial.Progress < 100)
            return;

        vial.TaskDish = null;
        if (VialSolution(vial.Vial, out var soln) is { } solution && soln != null)
        {
            var amount = FixedPoint2.Zero;
            foreach (var r in solution.Contents.ToArray())
            {
                if (!IsBlood(r.Reagent))
                    continue;
                amount += r.Quantity;
                _solutions.RemoveReagent(soln.Value, r);
            }

            var vaccine = new ReagentId(VgDiseaseSystem.Vaccine, new List<ReagentData> { new VgVaccineData { Antigens = { vial.Target } } });
            _solutions.TryAddReagent(soln.Value, vaccine, amount, out _);
        }

        AlertNoise(ent);
        ent.Comp.Special = 1;
    }

    /// <summary>
    ///     vg13 print_dish(): a growth dish of the isolated strain, at its base infection chance.
    /// </summary>
    private void PrintDish(Entity<VgIsolationCentrifugeComponent> ent, VgDisease disease)
    {
        ent.Comp.Special = 1;
        AlertNoise(ent);
        _vgPopup.Visible(ent, Loc.GetString("vg-virology-centrifuge-prints", ("machine", ent)), null, null);
        var copy = disease.Copy();
        copy.InfectionChance = copy.InfectionChanceBase;
        var dish = Spawn(DishPrototype, Transform(ent).Coordinates);
        SetDisease((dish, EnsureComp<VgVirusDishComponent>(dish)), copy);
    }

    private void UpdateCentrifuge(Entity<VgIsolationCentrifugeComponent> ent)
    {
        var powered = _power.IsPowered(ent.Owner);
        _appearance.SetData(ent, VgVirologyVisuals.State, !powered ? "centrifuge0" : ent.Comp.On ? "centrifuge_moving" : "centrifuge");
        _appearance.SetData(ent, VgVirologyVisuals.Special, powered ? ent.Comp.Special : 0);

        var slots = new List<VgSlotVisual?>();
        foreach (var vial in ent.Comp.Vials)
        {
            if (vial == null)
            {
                slots.Add(null);
                continue;
            }

            var solution = VialSolution(vial.Vial, out _);
            var color = solution?.GetColor(_proto) ?? Color.White;
            slots.Add(new VgSlotVisual(false, color, 0, false, false, false, false, false, solution?.Volume.Float() ?? 0));
        }

        _appearance.SetData(ent, VgVirologyVisuals.Slots, new VgSlotVisuals(slots));
        UpdateCentrifugeUi(ent);
    }

    private void UpdateCentrifugeUi(Entity<VgIsolationCentrifugeComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>vg13 Topic(): power, insertvial, ejectvial, isolate, synthvaccine (with what to make) and interrupt.</summary>
    private void OnCentrifugeUiAction(Entity<VgIsolationCentrifugeComponent> ent, ref VgUiActionEvent args)
    {
        args.TryGetInt("slot", out var slot);
        args.TryGetString("target", out var target);
        BoundUserInterfaceMessage? message = args.Action switch
        {
            "power" => new VgCentrifugePowerMessage(),
            "insertvial" => new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Insert),
            "ejectvial" => new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Eject),
            "isolate" => new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Isolate, target ?? ""),
            "synthvaccine" => new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Vaccine, target ?? ""),
            "interrupt" => new VgCentrifugeVialMessage(slot, VgCentrifugeAction.Interrupt),
            _ => null,
        };
        if (message == null)
            return;
        message.Actor = args.Actor;
        RaiseLocalEvent(ent, (object) message);
    }

    private void OnCentrifugeUiData(Entity<VgIsolationCentrifugeComponent> ent, ref VgUiDataEvent args)
    {
        var vials = new List<VgCentrifugeVialState?>();
        foreach (var vial in ent.Comp.Vials)
        {
            if (vial == null)
            {
                vials.Add(null);
                continue;
            }

            var state = new VgCentrifugeVialState { Name = Name(vial.Vial) };
            vials.Add(state);
            if (vial.TaskDish != null)
            {
                state.TaskDish = vial.TaskDish;
                state.TaskTarget = vial.TargetName;
                state.TaskProgress = vial.Progress;
                continue;
            }

            if (VialSolution(vial.Vial, out _) is not { } solution)
                continue;

            if (FirstBlood(solution) is { } blood)
            {
                state.Reagent = "blood";
                foreach (var (key, d) in _disease.BloodPathogens(solution))
                {
                    state.Pathogens.Add(new VgCentrifugeChoice(key, _disease.DbName(d), 0));
                }

                if (VgDiseaseSystem.PathogenData(blood.Reagent) is { Antibodies: { } antibodies } data)
                {
                    state.PoorImmunity = data.ImmuneStrength < 1;
                    foreach (var antigen in VgAntigens.All)
                    {
                        var level = antibodies.GetValueOrDefault(antigen);
                        if (level >= 30)
                            state.Antibodies.Add(new VgCentrifugeChoice(antigen, antigen, level));
                    }
                }

                continue;
            }

            foreach (var r in solution.Contents)
            {
                if (r.Reagent.Prototype != VgDiseaseSystem.Vaccine)
                    continue;
                state.Reagent = "vaccine";
                state.Vaccines = string.Concat(r.Reagent.Data?.OfType<VgVaccineData>().SelectMany(v => v.Antigens) ?? Array.Empty<string>());
                break;
            }
        }

        args.Data = new VgCentrifugeState(ent.Comp.On, ent.Comp.Imbalance, ent.Comp.Efficiency, ent.Comp.BaseEfficiency, vials);
    }

    #endregion
}
