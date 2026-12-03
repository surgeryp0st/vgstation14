using Content.Shared._VG.Doors;
using Content.Shared._VG.Movement;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VG.Doors;

/// <summary>vg13 table doors (table.dm). See <see cref="VgTableDoorComponent"/>.</summary>
public sealed partial class VgTableDoorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoorSystem _door = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTableDoorComponent, VgDoorBumpOpenedEvent>(OnBumpOpened);
    }

    private void OnBumpOpened(Entity<VgTableDoorComponent> ent, ref VgDoorBumpOpenedEvent args)
    {
        ent.Comp.CloseAt = _timing.CurTime + ent.Comp.BumpCloseDelay;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgTableDoorComponent, DoorComponent>();
        while (query.MoveNext(out var uid, out var table, out var door))
        {
            if (table.CloseAt is not { } at || now < at)
                continue;
            table.CloseAt = null;
            if (door.State == DoorState.Open)
                _door.TryClose(uid, door);
        }
    }
}
