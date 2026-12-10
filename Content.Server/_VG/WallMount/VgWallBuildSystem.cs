// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Power;
using Content.Server._VG.Tools;
using Content.Server.Construction;
using Content.Server.Wires;
using Content.Shared._VG.Popups;
using Content.Shared._VG.WallMount;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Wires;
using Robust.Server.GameObjects;

namespace Content.Server._VG.WallMount;

/// <summary>
///     vg13's buildstage on wall machines (alarm.dm attackby() for air and fire alarms): a board in the frame, cable to
///     wire it, and back out with wirecutters, a crowbar and a wrench. Below stage 2 the wires stay exposed and the
///     machine has no power.
/// </summary>
public sealed class VgWallBuildSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private VgCableCoilSystem _cables = default!;
    [Dependency] private SharedPowerReceiverSystem _receiver = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    private const string Cable = "Cable";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgWallBuildComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgWallBuildComponent, InteractUsingEvent>(OnInteractUsing,
            before: [typeof(ConstructionSystem), typeof(WiresSystem), typeof(SharedWiresSystem)]);
        SubscribeLocalEvent<VgWallBuildComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<VgWallBuildComponent> ent, ref MapInitEvent args)
    {
        Refresh(ent);
    }

    private void Refresh(Entity<VgWallBuildComponent> ent)
    {
        var built = ent.Comp.Stage == 2;
        // Below stage 2 the wires are exposed: the built prototype starts with its panel open, and it stays so
        // (VgWallMachinePanelSystem), since the wiring only comes out with the panel open.
        _receiver.SetPowerDisabled(ent, !built);
        _appearance.SetData(ent, VgWallBuildVisuals.Stage, ent.Comp.Stage);
        Dirty(ent);
    }

    // vg13 examine(): "It is not wired." / "The circuit is missing."
    private void OnExamined(Entity<VgWallBuildComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Stage < 2)
            args.PushMarkup(Loc.GetString("vg-wall-build-not-wired"));
        if (ent.Comp.Stage < 1)
            args.PushMarkup(Loc.GetString("vg-wall-build-no-circuit"));
    }

    private void OnInteractUsing(Entity<VgWallBuildComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = TryUse(ent, args.User, args.Used);
    }

    private bool TryUse(Entity<VgWallBuildComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        var comp = ent.Comp;
        switch (comp.Stage)
        {
            case 0:
                if (MetaData(used).EntityPrototype?.ID == comp.Board.Id)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-wall-build-insert"), null);
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    QueueDel(used);
                    comp.Stage = 1;
                    Refresh(ent);
                    return true;
                }

                if (_tool.Is(used, VgToolUseSystem.Wrench))
                {
                    _vgPopup.Self(user, Loc.GetString("vg-wall-build-remove", ("target", uid)), null);
                    _tool.Sound(used, user);
                    Spawn(comp.Frame, Transform(user).Coordinates);
                    QueueDel(uid);
                    return true;
                }

                return false;

            case 1:
                if (CompOrNull<StackComponent>(used)?.StackTypeId.Id == Cable)
                {
                    if (!_stacks.TryUse((used, Comp<StackComponent>(used)), comp.Cable))
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-wall-build-more-cable"), null);
                        return true;
                    }

                    MendAll(uid, user);
                    _vgPopup.Self(user, Loc.GetString("vg-wall-build-wire", ("target", uid)), null);
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    comp.Stage = 2;
                    Refresh(ent);
                    return true;
                }

                if (_tool.Is(used, VgToolUseSystem.Crowbar))
                {
                    _vgPopup.Self(user, Loc.GetString("vg-wall-build-pry-start"), null);
                    _tool.Sound(used, user);
                    _tool.Use(user, used, uid, 2f,
                        () => Comp<VgWallBuildComponent>(uid).Stage == 1,
                        () =>
                        {
                            var build = Comp<VgWallBuildComponent>(uid);
                            _vgPopup.Self(user, Loc.GetString("vg-wall-build-pry"), null);
                            Spawn(build.Board, Transform(user).Coordinates);
                            build.Stage = 0;
                            Refresh((uid, build));
                        });
                    return true;
                }

                return false;

            default:
                if (!_tool.Is(used, VgToolUseSystem.Wirecutter) || !_wires.IsPanelOpen(uid))
                    return false;

                if (comp.CutSeconds <= 0)
                {
                    // vg13 air alarm: wirecutters on the wires until the last one is cut, then on the wiring.
                    if (!AllCut(uid))
                        return false;
                    CutOut((uid, comp), user);
                    _tool.Sound(used, user);
                    return true;
                }

                _vgPopup.Self(user, Loc.GetString("vg-wall-build-cut-start"), null);
                _tool.Sound(used, user);
                _tool.Use(user, used, uid, comp.CutSeconds,
                    () => Comp<VgWallBuildComponent>(uid).Stage == 2 && _wires.IsPanelOpen(uid),
                    () => CutOut((uid, Comp<VgWallBuildComponent>(uid)), user));
                return true;
        }
    }

    private void CutOut(Entity<VgWallBuildComponent> ent, EntityUid user)
    {
        ent.Comp.Stage = 1;
        _tool.Say(user, ent, "vg-wall-build-cut");
        _cables.SpawnCoil(Transform(user).Coordinates, ent.Comp.Cable, Color.Red);
        Refresh(ent);
    }

    private bool AllCut(EntityUid uid)
    {
        if (!TryComp<WiresComponent>(uid, out var wires))
            return true;
        foreach (var wire in wires.WiresList)
        {
            if (!wire.IsCut)
                return false;
        }

        return true;
    }

    // vg13: wiring it again makes every wire whole (wires.UpdateCut(i, 1)).
    private void MendAll(EntityUid uid, EntityUid user)
    {
        if (!TryComp<WiresComponent>(uid, out var wires))
            return;
        foreach (var wire in wires.WiresList)
        {
            if (wire.IsCut && (wire.Action == null || wire.Action.Mend(user, wire)))
                wire.IsCut = false;
            wire.Action?.Update(wire);
        }
    }
}
