// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Stack;
using Content.Shared._VG.Lighting;
using Content.Shared._VG.Popups;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.Tools.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Lighting;

/// <summary>vg13 /obj/item/stack/light_w: glass and two lengths of cable, and back.</summary>
public sealed class VgWiredGlassSystem : EntitySystem
{
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly ProtoId<StackPrototype> Cable = "Cable";
    private static readonly ProtoId<StackPrototype> Glass = "Glass";
    private static readonly ProtoId<StackPrototype> WiredGlass = "VgWiredGlass";
    private const string CuttingQuality = "Cutting";
    private const int CableCost = 2;

    public override void Initialize()
    {
        SubscribeLocalEvent<VgWireableGlassComponent, InteractUsingEvent>(OnGlassInteractUsing, before: [typeof(StackSystem)]);
        SubscribeLocalEvent<VgWiredGlassComponent, InteractUsingEvent>(OnWiredInteractUsing, before: [typeof(StackSystem)]);
    }

    private void OnGlassInteractUsing(Entity<VgWireableGlassComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp(args.Used, out StackComponent? coil) || coil.StackTypeId != Cable)
            return;
        args.Handled = true;
        if (_stacks.GetCount((args.Used, coil)) < CableCost)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-wired-glass-not-enough"), null);
            return;
        }
        if (!_stacks.TryUse((args.Used, coil), CableCost))
            return;
        _vgPopup.Self(args.User, Loc.GetString("vg-wired-glass-attach", ("glass", ent.Owner)), null);
        _stacks.SpawnMultipleNextToOrDrop(WiredGlass, 1, args.User);
        _stacks.TryUse(ent.Owner, 1);
    }

    private void OnWiredInteractUsing(Entity<VgWiredGlassComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tools.HasQuality(args.Used, CuttingQuality))
            return;
        args.Handled = true;
        _stacks.SpawnMultipleNextToOrDrop(Cable, CableCost, args.User);
        _stacks.SpawnMultipleNextToOrDrop(Glass, 1, args.User);
        _stacks.TryUse(ent.Owner, 1);
    }
}
