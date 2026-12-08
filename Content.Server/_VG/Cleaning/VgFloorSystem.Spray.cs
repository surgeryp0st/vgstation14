using Content.Server._VG.Body;
using Content.Shared._VG.Body;
using Content.Shared.Item;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13 human spray_blood() and /obj/effect/decal/cleanable/blood/hitsplatter: a hard hit sprays blood away from
///     the shooter, a tile every 0.2 seconds for <c>damage / 5</c> tiles, bloodying what it passes and leaving a
///     splatter on each floor, until it has bloodied that many things or hits a wall.
/// </summary>
public sealed partial class VgFloorSystem
{
    [Dependency] private VgBodySystem _vgBody = default!;

    public static readonly EntProtoId HitSplatter = "VgHitSplatter";
    private static readonly TimeSpan SprayStep = TimeSpan.FromSeconds(0.2);

    private sealed class Spray
    {
        public EntityUid Splat;
        public EntityUid Source;
        public EntityUid Grid;
        public Vector2i Tile;
        public Vector2i Target;
        public int StepsLeft;
        public float Strength;
        public Color Color;
        public List<string> Dna = new();
        public TimeSpan NextStep;
    }

    private readonly List<Spray> _sprays = new();
    private readonly List<Spray> _spraysDone = new();

    /// <summary>
    ///     vg13 spray_blood(splat_dir, splat_strength): blood flies from <paramref name="mob"/> towards
    ///     <paramref name="direction"/>, <paramref name="strength"/> tiles.
    /// </summary>
    public void SprayBlood(EntityUid mob, Direction direction, float strength, Color color, IEnumerable<string> dna)
    {
        var xform = Transform(mob);
        if (!TryFloor(xform.Coordinates, out var tile) || !TryComp<MapGridComponent>(tile.Value.GridUid, out _))
            return;

        var splat = Spawn(HitSplatter, Center(tile.Value));
        _transform.SetLocalRotation(splat, direction.ToAngle());
        SetColor(splat, color);

        // vg13 get_ranged_target_turf(src, splat_dir, splat_strength).
        var reach = (int) strength;
        _sprays.Add(new Spray
        {
            Splat = splat,
            Source = mob,
            Grid = tile.Value.GridUid,
            Tile = tile.Value.GridIndices,
            Target = tile.Value.GridIndices + direction.ToIntVec() * reach,
            StepsLeft = reach,
            Strength = strength,
            Color = color,
            Dna = new List<string>(dna),
            NextStep = _timing.CurTime + SprayStep,
        });
    }

    private void UpdateSprays(TimeSpan now)
    {
        _spraysDone.Clear();
        foreach (var spray in _sprays)
        {
            if (now < spray.NextStep)
                continue;
            spray.NextStep = now + SprayStep;

            if (!StepSpray(spray))
                _spraysDone.Add(spray);
        }

        foreach (var spray in _spraysDone)
        {
            _sprays.Remove(spray);
            QueueDel(spray.Splat);
        }
    }

    /// <summary>
    ///     vg13 hitsplatter fly_towards(), one step. False once it's done.
    /// </summary>
    private bool StepSpray(Spray spray)
    {
        if (spray.StepsLeft <= 0 || TerminatingOrDeleted(spray.Splat) || !TryComp<MapGridComponent>(spray.Grid, out var grid))
            return false;
        spray.StepsLeft--;

        // vg13 step_towards().
        var delta = spray.Target - spray.Tile;
        var step = new Vector2i(Math.Sign(delta.X), Math.Sign(delta.Y));
        if (step == Vector2i.Zero)
            return false;

        var next = spray.Tile + step;
        if (!_map.TryGetTileRef(spray.Grid, grid, next, out var nextTile) || nextTile.Tile.IsEmpty)
            return false;

        // vg13 to_bump(): a wall stops it, leaving its last splatter against it.
        if (_turf.IsTileBlocked(nextTile, CollisionGroup.Impassable))
        {
            if (_map.TryGetTileRef(spray.Grid, grid, spray.Tile, out var last) && !last.Tile.IsEmpty && !_turf.IsSpace(last))
            {
                // vg13 puts it on the wall's turf; ours would be under the wall, so it goes on the floor before it.
                SprayMess(spray, MakeMess(Blood, last, spray.Color, spray.Dna));
            }
            return false;
        }

        spray.Tile = next;
        _transform.SetCoordinates(spray.Splat, Center(nextTile));

        // vg13 add_blood_from_data() on what's there, until the strength is used up.
        foreach (var uid in OnTile(nextTile))
        {
            if (spray.Strength <= 0)
                break;
            if (uid == spray.Splat || TerminatingOrDeleted(uid))
                continue;

            // vg13 counts everything in the turf, bloodied or not.
            if (HasComp<VgBodyComponent>(uid))
                _vgBody.StainBody(uid, spray.Color);
            else if (HasComp<ItemComponent>(uid))
                _vgBody.Stain(uid, spray.Color);

            spray.Strength--;
        }

        if (spray.Strength <= 0)
            return false;

        if (!_turf.IsSpace(nextTile))
            SprayMess(spray, BloodSplatter(nextTile, spray.Color, spray.Dna, large: true));
        return true;
    }

    /// <summary>
    ///     vg13 hitsplatter blood_data: the victim's blood-borne pathogens go with the blood.
    /// </summary>
    private void SprayMess(Spray spray, EntityUid mess)
    {
        if (!TerminatingOrDeleted(spray.Source))
            _disease.BloodMess(mess, spray.Source);
    }
}
