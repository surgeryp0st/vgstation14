using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Combat;

/// <summary>
///     The end of vg13's BS12 momentum-transfer code in /mob/living/hitby() (living_defense.dm): something pointed that
///     hit at EMBED_THROWING_SPEED or faster and is stuck in a mob pins them to a wall within two tiles the way it was
///     flying. They stay anchored there until it's ripped out.
/// </summary>
public sealed partial class VgPinSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    /// <summary>vg13 src.embedded of a mob that isn't human (humans keep what's stuck in them in the limb).</summary>
    private const string EmbeddedContainer = "vg-embedded";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgPinnedComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
        SubscribeLocalEvent<VgPinnedComponent, BeingPulledAttemptEvent>(OnBeingPulled);
        SubscribeLocalEvent<VgPinnedComponent, VgYankedOutEvent>(OnYankedOut);
    }

    /// <summary>
    ///     vg13: the mob goes to the tile in front of the wall and is pinned there by the item.
    /// </summary>
    public void TryPin(EntityUid mob, EntityUid item, Direction dir)
    {
        // vg13: handles embedding for non-humans and simple_animals.
        if (!HasComp<VgBodyComponent>(mob))
            _containers.Insert(item, _containers.EnsureContainer<Container>(mob, EmbeddedContainer), force: true);

        if (NearWall(mob, dir, 2) is not { } spot)
            return;

        _transform.SetCoordinates(mob, spot);
        _popup.Visible(mob,
            VgChatFormat.Wrap("vg-throw-pinned", ("target", Identity.Entity(mob, EntityManager)), ("item", item)),
            Loc.GetString("vg-throw-pinned-self", ("item", item)), null, PopupType.LargeCaution);

        var pinned = EnsureComp<VgPinnedComponent>(mob);
        if (!pinned.Items.Contains(item))
            pinned.Items.Add(item);
        _blocker.UpdateCanMove(mob);
    }

    /// <summary>
    ///     vg13 near_wall(direction, distance): the tile next to the first wall within that many tiles that way.
    /// </summary>
    private EntityCoordinates? NearWall(EntityUid mob, Direction dir, int distance)
    {
        var xform = Transform(mob);
        if (xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var step = dir.ToIntVec();
        var last = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        var tile = last + step;
        for (var i = 1; i <= distance; i++)
        {
            if (IsWall(gridUid, grid, tile))
                return _map.GridTileToLocal(gridUid, grid, last);

            last = tile;
            tile += step;
        }

        return null;
    }

    private bool IsWall(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        if (!EntityManager.ComponentFactory.TryGetRegistration("Wall", out var wall))
            return false;

        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp(uid.Value, wall.Type))
                return true;
        }

        return false;
    }

    private void OnUpdateCanMove(Entity<VgPinnedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnBeingPulled(EntityUid uid, VgPinnedComponent comp, BeingPulledAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>
    ///     vg13 yank_out_object(): <c>pinned -= selection</c>, and <c>if(!pinned.len) anchored = 0</c>.
    /// </summary>
    private void OnYankedOut(Entity<VgPinnedComponent> ent, ref VgYankedOutEvent args)
    {
        ent.Comp.Items.Remove(args.Item);
        if (ent.Comp.Items.Count > 0)
            return;

        RemComp<VgPinnedComponent>(ent);
        _blocker.UpdateCanMove(ent);
    }
}
