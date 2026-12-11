using System.Linq;
using Content.Server._VG.VGUI;
using Content.Server.Popups;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.VGUI;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Atmos;

/// <summary>vg13 tank storage units (tank_dispenser.dm). See <see cref="VgTankDispenserComponent"/>.</summary>
public sealed partial class VgTankDispenserSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTankDispenserComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgTankDispenserComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgTankDispenserComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgTankDispenserComponent, VgUiActionEvent>(OnVgUiAction);
    }

    private void OnMapInit(Entity<VgTankDispenserComponent> ent, ref MapInitEvent args)
    {
        var oxygen = _container.EnsureContainer<Container>(ent, ent.Comp.OxygenContainer);
        var plasma = _container.EnsureContainer<Container>(ent, ent.Comp.PlasmaContainer);
        var coords = Transform(ent).Coordinates;
        for (var i = 0; i < ent.Comp.StartOxygen; i++)
        {
            _container.Insert(Spawn(ent.Comp.OxygenTank, coords), oxygen);
        }
        for (var i = 0; i < ent.Comp.StartPlasma; i++)
        {
            _container.Insert(Spawn(ent.Comp.PlasmaTank, coords), plasma);
        }
        UpdateIcon(ent);
    }

    public int Count(Entity<VgTankDispenserComponent> ent, bool plasma)
    {
        return _container.EnsureContainer<Container>(ent, plasma ? ent.Comp.PlasmaContainer : ent.Comp.OxygenContainer)
            .ContainedEntities.Count;
    }

    /// <summary>vg13 attackby(): an oxygen, air or anesthetic tank goes in the oxygen rack, a plasma tank in the other.</summary>
    private void OnInteractUsing(Entity<VgTankDispenserComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        bool plasma;
        if (Is(args.Used, ent.Comp.PlasmaTypes))
            plasma = true;
        else if (Is(args.Used, ent.Comp.OxygenTypes))
            plasma = false;
        else
            return;
        args.Handled = true;

        var rack = _container.EnsureContainer<Container>(ent, plasma ? ent.Comp.PlasmaContainer : ent.Comp.OxygenContainer);
        if (rack.ContainedEntities.Count >= ent.Comp.Capacity)
        {
            _popup.PopupEntity(Loc.GetString("vg-tank-dispenser-full", ("dispenser", ent.Owner)), ent, args.User);
            return;
        }

        if (!_container.Insert(args.Used, rack))
            return;
        _popup.PopupEntity(Loc.GetString("vg-tank-dispenser-put", ("tank", args.Used), ("dispenser", ent.Owner)), ent, args.User);
        UpdateIcon(ent);
        UpdateUi(ent);
    }

    private bool Is(EntityUid uid, List<EntProtoId> types)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;
        foreach (var type in types)
        {
            if (proto.ID == type || _proto.EnumerateAllParents<EntityPrototype>(proto.ID).Any(p => p.id == type))
                return true;
        }
        return false;
    }

    private void OnVgUiData(Entity<VgTankDispenserComponent> ent, ref VgUiDataEvent args)
    {
        args.Data = new { Oxygen = Count(ent, false), Plasma = Count(ent, true) };
    }

    /// <summary>vg13 Topic(): the last tank put in that rack, into the user's hands.</summary>
    private void OnVgUiAction(Entity<VgTankDispenserComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Action is "oxygen" or "plasma")
            Take(ent, args.Actor, args.Action == "plasma");
    }

    public EntityUid? Take(Entity<VgTankDispenserComponent> ent, EntityUid user, bool plasma)
    {
        var rack = _container.EnsureContainer<Container>(ent, plasma ? ent.Comp.PlasmaContainer : ent.Comp.OxygenContainer);
        if (rack.ContainedEntities.Count == 0)
            return null;

        var tank = rack.ContainedEntities[^1];
        _container.Remove(tank, rack, destination: Transform(user).Coordinates);
        _hands.PickupOrDrop(user, tank);
        _popup.PopupEntity(Loc.GetString("vg-tank-dispenser-take", ("tank", tank), ("dispenser", ent.Owner)), ent, user);
        UpdateIcon(ent);
        UpdateUi(ent);
        return tank;
    }

    private void UpdateUi(Entity<VgTankDispenserComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>vg13 update_icon(): oxygen-1 to oxygen-4 (four or more), plasma-1 to plasma-5.</summary>
    private void UpdateIcon(Entity<VgTankDispenserComponent> ent)
    {
        _appearance.SetData(ent, VgTankDispenserVisuals.Oxygen, Math.Min(Count(ent, false), 4));
        _appearance.SetData(ent, VgTankDispenserVisuals.Plasma, Math.Min(Count(ent, true), 5));
    }
}
