// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Security;
using Content.Shared._VG.WallMount;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power;
using Robust.Shared.Timing;

namespace Content.Server._VG.WallMount;

/// <summary>vg13 remote door controls (door_control.dm). See <see cref="VgDoorControlComponent"/>.</summary>
public sealed partial class VgDoorControlSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    // vg13 spawn(15) for the pressed light; the denied flick is two frames.
    private static readonly TimeSpan PressedTime = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan DeniedTime = TimeSpan.FromSeconds(0.5);

    /// <summary>vg13 specialfunctions bits.</summary>
    public const int Open = 1, Bolts = 4;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDoorControlComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgDoorControlComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgDoorControlComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnMapInit(Entity<VgDoorControlComponent> ent, ref MapInitEvent args) => UpdateAppearance(ent);

    private void OnPowerChanged(Entity<VgDoorControlComponent> ent, ref PowerChangedEvent args)
    {
        ent.Comp.ResetAt = null;
        UpdateAppearance(ent);
    }

    private void OnInteractHand(Entity<VgDoorControlComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Press(ent, args.User);
    }

    /// <summary>vg13 attack_hand(): checks access, then opens or shuts what it controls.</summary>
    public void Press(Entity<VgDoorControlComponent> ent, EntityUid? user)
    {
        if (!_power.IsPowered(ent))
            return;

        if (user != null && !_access.IsAllowed(user.Value, ent))
        {
            _popup.PopupEntity(Loc.GetString("vg-door-control-denied"), ent, user.Value, PopupType.SmallCaution);
            _appearance.SetData(ent, VgDoorControlVisuals.State, VgDoorControlState.Denied);
            ent.Comp.ResetAt = _timing.CurTime + DeniedTime;
            return;
        }

        _appearance.SetData(ent, VgDoorControlVisuals.State, VgDoorControlState.Pressed);
        ent.Comp.ResetAt = _timing.CurTime + PressedTime;

        foreach (var (door, comp) in Doors(ent))
        {
            if (ent.Comp.Windoors)
            {
                // vg13 W.attack_hand(user): the windoor checks the user's access itself.
                _door.TryToggleDoor(door, comp, user);
                continue;
            }

            if (ent.Comp.NormalDoorControl)
            {
                if ((ent.Comp.SpecialFunctions & Bolts) != 0 && TryComp<DoorBoltComponent>(door, out var bolt))
                    _door.TrySetBoltDown((door, bolt), !bolt.BoltsDown);
                if ((ent.Comp.SpecialFunctions & Open) == 0)
                    continue;
            }

            if (comp.State is DoorState.Closed or DoorState.Closing)
                _door.TryOpen(door, comp);
            else
                _door.TryClose(door, comp);
        }
    }

    /// <summary>
    ///     What it works: blast doors and shutters with its id_tag anywhere (vg13 poddoors), or with normaldoorcontrol or
    ///     the windoor variant the airlocks or windoors with its id_tag within range.
    /// </summary>
    private List<(EntityUid, DoorComponent)> Doors(Entity<VgDoorControlComponent> ent)
    {
        var doors = new List<(EntityUid, DoorComponent)>();
        if (ent.Comp.IdTag.Length == 0)
            return doors;

        var ranged = ent.Comp.NormalDoorControl || ent.Comp.Windoors;
        var origin = _transform.GetMapCoordinates(ent);
        var query = EntityQueryEnumerator<VgIdTagComponent, DoorComponent>();
        while (query.MoveNext(out var uid, out var tag, out var door))
        {
            if (tag.IdTag != ent.Comp.IdTag || HasComp<AirlockComponent>(uid) != ranged)
                continue;
            if (ranged)
            {
                // vg13 range(): a square of that many tiles around the button.
                var at = _transform.GetMapCoordinates(uid);
                if (at.MapId != origin.MapId)
                    continue;
                var d = at.Position - origin.Position;
                if (MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Y)) > ent.Comp.Range + 0.5f)
                    continue;
            }
            doors.Add((uid, door));
        }
        return doors;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgDoorControlComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.ResetAt is not { } at || now < at)
                continue;
            comp.ResetAt = null;
            UpdateAppearance((uid, comp));
        }
    }

    private void UpdateAppearance(Entity<VgDoorControlComponent> ent)
    {
        _appearance.SetData(ent, VgDoorControlVisuals.State,
            _power.IsPowered(ent) ? VgDoorControlState.Idle : VgDoorControlState.Unpowered);
    }
}
