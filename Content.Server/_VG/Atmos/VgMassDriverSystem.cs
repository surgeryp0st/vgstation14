using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Security;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos;

/// <summary>vg13 mass drivers and their buttons (mass_driver.dm, door_control.dm). See <see cref="VgMassDriverComponent"/>.</summary>
public sealed partial class VgMassDriverSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedDoorSystem _door = default!;

    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");
    private static readonly TimeSpan DriveDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FlickTime = TimeSpan.FromSeconds(0.5);

    private readonly HashSet<EntityUid> _onTile = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDriverButtonComponent, InteractHandEvent>(OnButton);
    }

    private void OnButton(Entity<VgDriverButtonComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Press(ent);
    }

    /// <summary>vg13 driver_button attack_hand(): clicks; if powered and not already going, starts launch_sequence().</summary>
    public void Press(Entity<VgDriverButtonComponent> ent)
    {
        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));
        if (!_power.IsPowered(ent) || ent.Comp.DriveAt != null || ent.Comp.CloseAt != null)
            return;

        _appearance.SetData(ent, VgDriverButtonVisuals.Active, true);
        foreach (var door in Doors(ent.Comp.IdTag))
        {
            _door.TryOpen(door);
        }
        ent.Comp.DriveAt = _timing.CurTime + DriveDelay;
    }

    private List<Entity<DoorComponent>> Doors(string idTag)
    {
        var doors = new List<Entity<DoorComponent>>();
        var query = EntityQueryEnumerator<VgIdTagComponent, DoorComponent>();
        while (query.MoveNext(out var uid, out var tag, out var door))
        {
            if (tag.IdTag == idTag)
                doors.Add((uid, door));
        }
        return doors;
    }

    /// <summary>vg13 drive(): throws what isn't anchored on its tile toward the edge of the map it faces.</summary>
    public int Drive(Entity<VgMassDriverComponent> ent)
    {
        if (!_power.IsPowered(ent))
            return 0;

        var xform = Transform(ent);
        var direction = _transform.GetWorldRotation(xform).GetDir().ToVec();
        var range = (int) (ent.Comp.Range * ent.Comp.Power);
        _onTile.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, 0.4f, _onTile, LookupFlags.Dynamic | LookupFlags.Sundries);

        var launched = 0;
        foreach (var uid in _onTile)
        {
            if (uid == ent.Owner || launched >= ent.Comp.Limit)
                continue;
            if (!TryComp<PhysicsComponent>(uid, out var physics) || Transform(uid).Anchored ||
                Transform(uid).ParentUid != xform.ParentUid)
                continue;

            launched++;
            _throwing.TryThrow(uid, direction * range, baseThrowSpeed: 10f * ent.Comp.Power, playSound: false, doSpin: true);
            if (TryComp<VgThrownComponent>(uid, out var thrown))
            {
                // vg13 throw_at(target, drive_range * power, power): a tile a decisecond, all the way.
                thrown.Range = range;
                thrown.Speed = ent.Comp.Power;
            }
        }

        ent.Comp.FlickEnd = _timing.CurTime + FlickTime;
        _appearance.SetData(ent, VgMassDriverVisuals.Firing, true);
        return launched;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var buttons = EntityQueryEnumerator<VgDriverButtonComponent>();
        while (buttons.MoveNext(out var uid, out var button))
        {
            if (button.DriveAt is { } driveAt && now >= driveAt)
            {
                button.DriveAt = null;
                button.CloseAt = now + button.DoorDelay;
                var drivers = EntityQueryEnumerator<VgMassDriverComponent>();
                while (drivers.MoveNext(out var driverUid, out var driver))
                {
                    if (driver.IdTag == button.IdTag)
                        Drive((driverUid, driver));
                }
            }
            else if (button.CloseAt is { } closeAt && now >= closeAt)
            {
                button.CloseAt = null;
                foreach (var door in Doors(button.IdTag))
                {
                    _door.TryClose(door);
                }
                _appearance.SetData(uid, VgDriverButtonVisuals.Active, false);
            }
        }

        var query = EntityQueryEnumerator<VgMassDriverComponent>();
        while (query.MoveNext(out var uid, out var driver))
        {
            if (driver.FlickEnd is { } end && now >= end)
            {
                driver.FlickEnd = null;
                _appearance.SetData(uid, VgMassDriverVisuals.Firing, false);
            }
        }
    }
}
