// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;

namespace Content.Shared._VG.Movement;

/// <summary>
///     A z-level grid's hull is its every square, space included, so another grid (a shuttle docking, a ruin) would always
///     be inside it. Grids don't collide with a z-level grid: as in BYOND, only what stands on the tiles does.
/// </summary>
public sealed class VgZLevelPhysicsSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgZLevelComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<MapGridComponent, PreventCollideEvent>(OnGridPreventCollide);
    }

    private void OnPreventCollide(Entity<VgZLevelComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<MapGridComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnGridPreventCollide(Entity<MapGridComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<VgZLevelComponent>(args.OtherEntity))
            args.Cancelled = true;
    }
}
