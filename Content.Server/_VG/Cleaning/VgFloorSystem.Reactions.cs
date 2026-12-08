using Content.Shared._VG.Body;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Traits;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Slip;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13 reaction_turf()s with more to them than a mess: liquid fuel that runs into the next tiles and burns, sodium
///     polyacrylate soaking up a wet floor, bleach washing blood off what's on the floor, glue slowing you down.
/// </summary>
public sealed partial class VgFloorSystem
{
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private VgMovementSystem _vgMovement = default!;
    [Dependency] private Content.Server._VG.Botany.Hydroponics.VgGrownSystem _grown = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;

    public static readonly EntProtoId LiquidFuel = "VgLiquidFuel";
    public static readonly EntProtoId Gel = "VgPolyacrylateGel";
    public static readonly EntProtoId FruitSmudge = "VgFruitSmudge";
    public const string FuelSolution = "fuel";

    /// <summary>
    ///     Mobs whose speed counts something on their tile (vg13 adjust_slowdown()), to set right once they step off.
    /// </summary>
    private readonly HashSet<EntityUid> _slowedByTile = new();

    private static readonly TimeSpan FuelInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextFuel;
    private readonly List<EntityUid> _emptyFuel = new();

    /// <summary>
    ///     vg13 has_dense_content(): something solid on the tile, which salt and pepper don't go under.
    /// </summary>
    public bool HasDenseContent(TileRef tile)
    {
        return _turf.IsTileBlocked(tile, CollisionGroup.Impassable);
    }

    #region Liquid fuel

    /// <summary>
    ///     vg13 /obj/effect/decal/cleanable/liquid_fuel New(): <paramref name="volume"/> units of
    ///     <paramref name="reagent"/> on the floor. Fuel already there takes it in and spreads; otherwise the new fuel
    ///     spreads (vg13 Spread()).
    /// </summary>
    public EntityUid? AddLiquidFuel(TileRef tile, ProtoId<ReagentPrototype> reagent, FixedPoint2 volume)
    {
        if (volume <= FixedPoint2.Zero)
            return null;

        if (FindMess(tile, LiquidFuel) is { } other)
        {
            if (_solutions.TryGetSolution(other, FuelSolution, out var soln))
                _solutions.TryAddReagent(soln.Value, reagent.Id, volume);
            SyncFuelAmount(other);
            SpreadFuel(other);
            Made(other);
            return other;
        }

        var fuel = MakeMess(LiquidFuel, tile);
        if (_solutions.TryGetSolution(fuel, FuelSolution, out var fresh))
            _solutions.TryAddReagent(fresh.Value, reagent.Id, volume);
        SyncFuelAmount(fuel);
        SpreadFuel(fuel);
        return fuel;
    }

    /// <summary>
    ///     vg13 liquid_fuel amount is both how much fuel there is and how many steps of it get on your feet.
    /// </summary>
    private void SyncFuelAmount(EntityUid fuel)
    {
        if (TryComp<VgCleanableComponent>(fuel, out var cleanable) &&
            _solutions.TryGetSolution(fuel, FuelSolution, out _, out var solution))
        {
            cleanable.Amount = (int) solution.Volume.Float();
        }
    }

    /// <summary>
    ///     vg13 liquid_fuel Spread(): a quarter of the fuel runs into each open floor next to it with no fuel yet (each
    ///     spreading on in turn), until there's less than half a unit.
    /// </summary>
    public void SpreadFuel(EntityUid fuel)
    {
        if (!_solutions.TryGetSolution(fuel, FuelSolution, out var soln, out var solution) || solution.Volume < 0.5f ||
            !TryFloor(Transform(fuel).Coordinates, out var origin) ||
            !TryComp<MapGridComponent>(origin.Value.GridUid, out var grid))
        {
            return;
        }

        foreach (var dir in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
        {
            // vg13 if(rand(25)): true unless it rolls 0.
            if (_random.Next(26) == 0)
                continue;

            var indices = origin.Value.GridIndices + dir.ToIntVec();
            if (!_map.TryGetTileRef(origin.Value.GridUid, grid, indices, out var target) || target.Tile.IsEmpty ||
                _turf.IsSpace(target) || _turf.IsTileBlocked(target, CollisionGroup.Impassable) ||
                FindMess(target, LiquidFuel) != null)
            {
                continue;
            }

            if (soln.Value.Comp.Solution.Volume < 0.5f)
                break;

            var part = _solutions.SplitSolution(soln.Value, soln.Value.Comp.Solution.Volume * 0.25f);
            var spread = Spawn(LiquidFuel, Center(target));
            if (_solutions.TryGetSolution(spread, FuelSolution, out var into))
                _solutions.TryAddSolution(into.Value, part);
            SyncFuelAmount(spread);
            SpreadFuel(spread);
        }

        SyncFuelAmount(fuel);
    }

    /// <summary>
    ///     vg13 burnLiquidFuel(): fuel that has burnt away is gone.
    /// </summary>
    private void UpdateFuel(TimeSpan now)
    {
        if (now < _nextFuel)
            return;
        _nextFuel = now + FuelInterval;

        _emptyFuel.Clear();
        var query = EntityQueryEnumerator<VgLiquidFuelComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!_solutions.TryGetSolution(uid, FuelSolution, out _, out var solution) || solution.Volume <= 0)
                _emptyFuel.Add(uid);
            else
                SyncFuelAmount(uid);
        }

        foreach (var uid in _emptyFuel)
        {
            QueueDel(uid);
        }
    }

    #endregion

    /// <summary>
    ///     vg13 sodium polyacrylate reaction_turf(): a wet floor is soaked up (water or lube; not ice), leaving a bit
    ///     of gel. Vapor salt dries it without the gel.
    /// </summary>
    public void SoakUp(TileRef tile, bool gel = true)
    {
        if (FindWet(tile) == null)
            return;

        if (gel && FindMess(tile, Gel) == null)
            MakeMess(Gel, tile);
        Dry(tile, VgSlipKind.Lube);
    }

    /// <summary>
    ///     vg13 bleach reaction_turf(): clean_blood() on everything on the tile.
    /// </summary>
    public void CleanBloodOnTile(TileRef tile)
    {
        foreach (var uid in OnTile(tile))
        {
            RemComp<VgBloodStainedComponent>(uid);
            RemComp<VgTrackBloodComponent>(uid);
        }
    }

    #region Produce

    private void InitializeReactions()
    {
        SubscribeLocalEvent<VgGrownComponent, VgProduceSplatEvent>(OnProduceSplat);
    }

    /// <summary>
    ///     vg13 grown splat_decal(): the seed's splat_type (a fruit smudge in the produce's filling colour, named after
    ///     the seed, unless it says otherwise), glowing if the plant glows.
    /// </summary>
    private void OnProduceSplat(Entity<VgGrownComponent> ent, ref VgProduceSplatEvent args)
    {
        if (!TryFloor(args.Coords, out var tile))
            return;

        var seed = _grown.GetSeed(ent.Comp);
        var type = seed?.SplatType ?? FruitSmudge;
        var mess = MakeMess(type, tile.Value);

        if (type == FruitSmudge)
        {
            // vg13 filling_color, or else the average colour of its icon; we take the colour of its juice instead.
            var color = TryComp<VgFoodComponent>(ent, out var food) ? food.FillingColor : Color.White;
            if (color == Color.White &&
                _solutions.TryGetSolution(ent.Owner, Content.Server._VG.Botany.Hydroponics.VgGrownSystem.Solution, out _, out var juice) &&
                juice.Volume > 0)
            {
                color = juice.GetColor(_proto);
            }

            SetColor(mess, color);
            if (seed != null && seed.SeedName != string.Empty)
                _metaData.SetEntityName(mess, Loc.GetString("vg-fruit-smudge-name", ("seed", seed.SeedName)));
        }

        if (seed is { Biolum: true, BiolumColour: { } glow })
        {
            var light = _lights.EnsureLight(mess);
            _lights.SetRadius(mess, 1, light);
            _lights.SetColor(mess, glow, light);
        }
    }

    #endregion

    #region Luminol

    public static readonly EntProtoId BlueGlow = "VgBlueGlow";

    /// <summary>
    ///     vg13 turf had_blood: blood was splashed on this floor once, cleaned up or not.
    /// </summary>
    public void MarkBlood(TileRef tile)
    {
        EnsureComp<VgFloorHistoryComponent>(tile.GridUid).HadBlood.Add(tile.GridIndices);
    }

    public bool HadBlood(TileRef tile)
    {
        return TryComp<VgFloorHistoryComponent>(tile.GridUid, out var history) && history.HadBlood.Contains(tile.GridIndices);
    }

    /// <summary>
    ///     vg13 luminol reaction_turf() (turf apply_luminol()): a floor that ever had blood on it glows blue.
    /// </summary>
    public void ApplyLuminol(TileRef tile)
    {
        if (HadBlood(tile) && FindMess(tile, BlueGlow) == null)
            MakeMess(BlueGlow, tile);
    }

    #endregion

    /// <summary>
    ///     vg13 movement_tally_multiplier() looks at the turf every step: a mob stepping onto or off something that
    ///     slows it down (glue) gets its speed worked out again.
    /// </summary>
    private void RefreshTileSlowdown(EntityUid mob)
    {
        if (!HasComp<VgMovementComponent>(mob))
            return;

        var slowed = _vgMovement.TileSlowdown(mob) != 1f;
        if (!slowed && !_slowedByTile.Contains(mob))
            return;

        if (slowed)
            _slowedByTile.Add(mob);
        else
            _slowedByTile.Remove(mob);
        _speed.RefreshMovementSpeedModifiers(mob);
    }
}
