// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using System.Numerics;
using Content.Server._VG.Construction;
using Content.Server._VG.Machines;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared._VG.Construction;
using Content.Shared.Atmos.Components;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Ghost.Components;
using Content.Shared.Gibbing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared._VG.Body;
using Content.Shared.Roles.Jobs;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Slippery;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's gravitational singularity (singularity.dm) and its generator (generator.dm). Every 2 s (vg13's
///     machinery tick) it loses energy, grows or shrinks to the size its energy allows, and from size 3 wanders a tile
///     (preferring the way it last went), unless a containment field or a switched-on field generator is where its
///     edge would go; then it pulls everything within its reach a step closer and eats what's within its consume
///     range, gaining energy: 20 a person (100 an engineer, -300 to 300 a clown), 2 an object or floor. Now and then
///     it EMPs, poisons or stuns those around it. From size 3 its pulses power the radiation collectors within 15
///     tiles. A generator charged to 200 by the particle accelerator turns into a singularity with 50 energy.
/// </summary>
public sealed class VgSingularitySystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private TileSystem _tile = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgRadCollectorSystem _collectors = default!;
    [Dependency] private VgAntimatterSystem _antimatter = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgStructureSystem _structure = default!;
    [Dependency] private VgTileMovementSystem _tileMovement = default!;
    [Dependency] private VgWrenchableSystem _wrench = default!;

    private const string SingularityProto = "VgSingularity";
    /// <summary>vg13 SS_WAIT_MACHINERY.</summary>
    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    /// <summary>How long a pulled thing takes over its step.</summary>
    private static readonly TimeSpan PullGlide = TimeSpan.FromSeconds(0.2);
    private const float GeneratorThreshold = 200;
    private const float StartingEnergy = 50;

    private static readonly Direction[] AllDirs =
    {
        Direction.North, Direction.South, Direction.East, Direction.West,
        Direction.NorthEast, Direction.NorthWest, Direction.SouthEast, Direction.SouthWest,
    };
    private static readonly Direction[] Cardinals = { Direction.North, Direction.South, Direction.East, Direction.West };

    /// <summary>vg13 expand(): grav_pull, consume_range, dissipate_delay, dissipate_strength and whether it dissipates, by size.</summary>
    private static readonly Dictionary<int, (int Pull, int Consume, int Delay, int Strength, bool Dissipates)> Sizes = new()
    {
        [1] = (4, 0, 10, 1, true),
        [3] = (6, 1, 5, 5, true),
        [5] = (8, 2, 4, 20, true),
        [7] = (10, 3, 10, 10, true),
        [9] = (10, 4, 10, 10, false),
    };

    private readonly HashSet<EntityUid> _near = new();
    private readonly List<(EntityUid Sing, EntityUid Other)> _crossed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSingularityComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgSingularityComponent, ActivateInWorldEvent>(OnInteractHand);
        SubscribeLocalEvent<VgSingularityComponent, StartCollideEvent>(OnCollide);
        SubscribeLocalEvent<VgSingularityGeneratorComponent, MapInitEvent>(OnGeneratorMapInit);
    }

    private void OnMapInit(Entity<VgSingularityComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        CheckEnergy(ent);
    }

    private void OnGeneratorMapInit(Entity<VgSingularityGeneratorComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
    }

    /// <summary>vg13 attack_hand(): touching it is being eaten.</summary>
    private void OnInteractHand(Entity<VgSingularityComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Consume(ent, args.User);
    }

    /// <summary>vg13 Crossed() and Bumped(): whatever comes onto it is eaten.</summary>
    private void OnCollide(Entity<VgSingularityComponent> ent, ref StartCollideEvent args)
    {
        // Eaten after the physics step, not inside it.
        if (!TerminatingOrDeleted(args.OtherEntity) && Eatable(ent, args.OtherEntity))
            _crossed.Add((ent.Owner, args.OtherEntity));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        foreach (var (sing, other) in _crossed)
        {
            if (TryComp<VgSingularityComponent>(sing, out var singComp) && !TerminatingOrDeleted(sing))
                Consume((sing, singComp), other);
        }
        _crossed.Clear();

        var gens = EntityQueryEnumerator<VgSingularityGeneratorComponent>();
        while (gens.MoveNext(out var uid, out var gen))
        {
            if (now < gen.NextProcess)
                continue;
            gen.NextProcess = now + ProcessTime;
            if (gen.Energy < GeneratorThreshold)
                continue;

            // vg13 the_singularitygen/process().
            Log.Info($"{ToPrettyString(uid)} made a singularity.");
            var sing = Spawn(SingularityProto, Transform(uid).Coordinates);
            Comp<VgSingularityComponent>(sing).Energy = StartingEnergy;
            QueueDel(uid);
        }

        var query = EntityQueryEnumerator<VgSingularityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.SecondStep is { } second && now >= second)
            {
                comp.SecondStep = null;
                if (comp.LastMove is { } dir)
                    StepTo((uid, comp), dir, ProcessTime / 2);
            }

            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            Process((uid, comp));
        }
    }

    /// <summary>vg13 singularity/process().</summary>
    private void Process(Entity<VgSingularityComponent> ent)
    {
        Dissipate(ent);
        if (!CheckEnergy(ent))
            return;

        if (ent.Comp.CurrentSize >= 3)
        {
            Move(ent);
            // vg13 pulse(): emitted_harvestable_radiation() for the collectors and fuel jars within 15 tiles.
            _collectors.Pulse(_transform.GetMapCoordinates(ent), ent.Comp.Energy, 15);
            _antimatter.Pulse(_transform.GetMapCoordinates(ent), ent.Comp.Energy, 15);
            if (_random.Prob(ent.Comp.CurrentSize > 9 ? 0.25f : 0.15f))
                Event(ent);
        }

        Eat(ent);
    }

    /// <summary>vg13 dissipate(): it loses dissipate_strength every dissipate_delay ticks, except at size 9.</summary>
    private void Dissipate(Entity<VgSingularityComponent> ent)
    {
        var size = Stats(ent.Comp.CurrentSize);
        if (!size.Dissipates)
            return;

        if (ent.Comp.DissipateTrack >= size.Delay)
        {
            ent.Comp.Energy -= size.Strength;
            ent.Comp.DissipateTrack = 0;
        }
        else
        {
            ent.Comp.DissipateTrack++;
        }
    }

    /// <summary>vg13 check_energy(): gone at 0, otherwise the size its energy allows.</summary>
    private bool CheckEnergy(Entity<VgSingularityComponent> ent)
    {
        if (ent.Comp.Energy <= 0)
        {
            Log.Info($"{ToPrettyString(ent)} collapsed.");
            QueueDel(ent);
            return false;
        }

        var allowed = ent.Comp.Energy switch
        {
            < 200 => 1,
            < 500 => 3,
            < 1000 => 5,
            < 2000 => 7,
            _ => 9,
        };

        if (allowed != ent.Comp.CurrentSize && ent.Comp.CurrentSize < 11)
            Expand(ent, allowed, allowed > ent.Comp.CurrentSize);
        return true;
    }

    /// <summary>vg13 expand(): takes the new size and says so; a growing one first moves off a field it's against.</summary>
    public void Expand(Entity<VgSingularityComponent> ent, int size, bool growing)
    {
        if (!Sizes.ContainsKey(size))
        {
            Log.Error($"{ToPrettyString(ent)}: no singularity size {size}.");
            return;
        }

        if (growing && size <= 9 && NearShield(ent))
            MoveAwayFromShield(ent);

        ent.Comp.CurrentSize = size;
        ent.Comp.DissipateTrack = 0;
        Dirty(ent);

        var id = (size, growing) switch
        {
            (1, _) => "vg-singularity-size-1",
            (3, true) => "vg-singularity-grow-3",
            (3, false) => "vg-singularity-shrink-3",
            (5, true) => "vg-singularity-grow-5",
            (5, false) => "vg-singularity-shrink-5",
            (7, true) => "vg-singularity-grow-7",
            (7, false) => "vg-singularity-shrink-7",
            (9, true) => "vg-singularity-grow-9",
            _ => "vg-singularity-shrink-9",
        };
        _vgPopup.Visible(ent, Loc.GetString(id, ("singularity", ent.Owner)), null, null);
        Log.Info($"{ToPrettyString(ent)} grew to size {size}.");
    }

    private static (int Pull, int Consume, int Delay, int Strength, bool Dissipates) Stats(int size)
    {
        return Sizes.TryGetValue(size, out var stats) ? stats : Sizes[9];
    }

    #region Moving

    /// <summary>
    ///     The grid the singularity's tiles are counted on: the one it's on, else the last one it was on (it ate the
    ///     floor under it), else one it's over; with none it moves in the map's directions.
    /// </summary>
    private Entity<MapGridComponent>? Frame(Entity<VgSingularityComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            ent.Comp.Grid = gridUid;
            return (gridUid, grid);
        }
        if (ent.Comp.Grid is { } last && TryComp<MapGridComponent>(last, out var lastGrid) &&
            Transform(last).MapID == xform.MapID)
            return (last, lastGrid);
        if (_map.TryFindGridAt(_transform.GetMapCoordinates(ent, xform), out var found, out var foundGrid))
        {
            ent.Comp.Grid = found;
            return (found, foundGrid);
        }
        return null;
    }

    private Vector2i TileOf(Entity<MapGridComponent> grid, EntityUid uid)
    {
        return _map.WorldToTile(grid, grid, _transform.GetWorldPosition(uid));
    }

    /// <summary>
    ///     vg13 move(): a random way other than the one it last failed, or 2 in 3 the way it last went; size 9 goes
    ///     two tiles whatever is in the way, smaller ones only where check_turfs_in() finds no field.
    /// </summary>
    private void Move(Entity<VgSingularityComponent> ent)
    {
        if (!ent.Comp.MoveSelf)
            return;

        var options = AllDirs.Where(d => d != ent.Comp.LastFailed).ToArray();
        var dir = _random.Pick(options);
        if (ent.Comp.LastMove is { } last && ent.Comp.LastFailed != last && _random.Prob(0.66f))
            dir = last;
        ent.Comp.LastMove = dir;

        if (ent.Comp.CurrentSize >= 9)
        {
            StepTo(ent, dir, ProcessTime / 2);
            ent.Comp.SecondStep = _timing.CurTime + ProcessTime / 2;
            return;
        }

        if (CheckTurfsIn(ent, dir))
        {
            ent.Comp.LastFailed = null;
            StepTo(ent, dir, ProcessTime);
        }
        else
        {
            ent.Comp.LastFailed = dir;
        }
    }

    /// <summary>vg13 Move(): forceMove() a tile, through anything.</summary>
    private void StepTo(Entity<VgSingularityComponent> ent, Direction dir, TimeSpan glide)
    {
        Vector2 target;
        if (Frame(ent) is { } grid)
        {
            var tile = TileOf(grid, ent) + dir.ToIntVec();
            target = Vector2.Transform(_map.TileCenterToVector(grid, tile), _transform.GetWorldMatrix(grid));
        }
        else
        {
            target = _transform.GetWorldPosition(ent) + dir.ToVec();
        }

        var map = _transform.GetMapId(ent.Owner);
        _tileMovement.Slide(ent, _transform.ToCoordinates(new MapCoordinates(target, map)), glide);
    }

    /// <summary>
    ///     vg13 check_turfs_in(): the row of tiles its edge would move onto, ceil(size/2) tiles out that way and as far
    ///     either side, must have no field (only the corner tile for a diagonal).
    /// </summary>
    private bool CheckTurfsIn(Entity<VgSingularityComponent> ent, Direction dir, Vector2i? start = null)
    {
        if (Frame(ent) is not { } grid)
            return true;

        var steps = (ent.Comp.CurrentSize + 1) / 2;
        var front = (start ?? TileOf(grid, ent)) + dir.ToIntVec() * steps;
        if (!CanMove(grid, front))
            return false;

        Vector2i side = dir switch
        {
            Direction.North or Direction.South => new Vector2i(1, 0),
            Direction.East or Direction.West => new Vector2i(0, 1),
            _ => Vector2i.Zero,
        };
        if (side == Vector2i.Zero)
            return true;

        for (var i = 1; i <= steps; i++)
        {
            if (!CanMove(grid, front + side * i) || !CanMove(grid, front - side * i))
                return false;
        }
        return true;
    }

    /// <summary>vg13 can_move(): no containment field, and no switched-on field generator.</summary>
    private bool CanMove(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var e))
        {
            if (HasComp<VgContainmentFieldComponent>(e.Value))
                return false;
            if (TryComp<VgFieldGeneratorComponent>(e.Value, out var gen) && gen.Active > 0)
                return false;
        }
        return true;
    }

    /// <summary>vg13 is_near_shield().</summary>
    private bool NearShield(Entity<VgSingularityComponent> ent)
    {
        return Cardinals.Any(d => !CheckTurfsIn(ent, d));
    }

    /// <summary>vg13 move_away_from_shield(): a step to where no edge touches a field, if there is one.</summary>
    private void MoveAwayFromShield(Entity<VgSingularityComponent> ent)
    {
        if (Frame(ent) is not { } grid)
            return;

        var here = TileOf(grid, ent);
        var dirs = AllDirs.ToList();
        _random.Shuffle(dirs);
        foreach (var dir in dirs)
        {
            if (!CheckTurfsIn(ent, dir))
                continue;
            var next = here + dir.ToIntVec();
            if (Cardinals.Any(d => !CheckTurfsIn(ent, d, next)))
                continue;
            StepTo(ent, dir, ProcessTime);
            return;
        }
    }

    #endregion

    #region Eating

    /// <summary>
    ///     vg13 eat(): everything within grav_pull tiles is pulled a step closer (singularity_pull()), and what's within
    ///     consume_range is eaten (consume()), floors included.
    /// </summary>
    private void Eat(Entity<VgSingularityComponent> ent)
    {
        var stats = Stats(ent.Comp.CurrentSize);
        var size = ent.Comp.CurrentSize;
        var grid = Frame(ent);
        var centre = _transform.GetWorldPosition(ent);
        var mapCoords = _transform.GetMapCoordinates(ent);

        _near.Clear();
        _lookup.GetEntitiesIntersecting(mapCoords.MapId,
            Box2.CenteredAround(centre, new Vector2(stats.Pull * 2 + 1, stats.Pull * 2 + 1)), _near,
            LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries);

        var here = grid is { } g ? TileOf(g, ent) : Vector2i.Zero;
        foreach (var other in _near)
        {
            if (TerminatingOrDeleted(other) || !Eatable(ent, other))
                continue;

            int dist;
            if (grid is { } frame)
            {
                var d = TileOf(frame, other) - here;
                dist = Math.Max(Math.Abs(d.X), Math.Abs(d.Y));
            }
            else
            {
                var d = _transform.GetWorldPosition(other) - centre;
                dist = (int) MathF.Round(MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Y)));
            }
            if (dist > stats.Pull)
                continue;

            if (dist > stats.Consume)
                Pull(ent, other, size);
            else
                Consume(ent, other);
        }

        if (grid is not { } floorGrid)
            return;

        for (var x = -stats.Pull; x <= stats.Pull; x++)
        {
            for (var y = -stats.Pull; y <= stats.Pull; y++)
            {
                var pos = here + new Vector2i(x, y);
                if (!_map.TryGetTileRef(floorGrid, floorGrid, pos, out var tileRef) || tileRef.Tile.IsEmpty)
                    continue;

                if (Math.Max(Math.Abs(x), Math.Abs(y)) <= stats.Consume)
                {
                    // vg13 turf/singularity_act(): the floor goes back to space.
                    _map.SetTile(floorGrid, floorGrid, pos, Tile.Empty);
                    ent.Comp.Energy += 2;
                }
                // vg13 floor/singularity_pull(): torn up to plating at sizes 7 and 9.
                else if (size >= 9 ? _random.Prob(0.75f) : size == 7 && _random.Prob(0.3f))
                {
                    _tile.PryTile(tileRef);
                }
            }
        }

    }

    private bool Eatable(EntityUid sing, EntityUid other)
    {
        if (other == sing || HasComp<MapGridComponent>(other) || HasComp<MapComponent>(other))
            return false;
        // vg13 observers, beams and overlays are untouched; so is anything with no body (markers and the like).
        if (HasComp<GhostComponent>(other) || HasComp<VgEmitterBeamComponent>(other) || !HasComp<PhysicsComponent>(other))
            return false;
        return Transform(other).ParentUid is var parent && (HasComp<MapGridComponent>(parent) || HasComp<MapComponent>(parent));
    }

    /// <summary>vg13 singularity_pull() for each kind of thing.</summary>
    private void Pull(Entity<VgSingularityComponent> ent, EntityUid other, int size)
    {
        var xform = Transform(other);

        // vg13 wall/singularity_pull(): dismantled now and then at sizes 7 and 9 (reinforced only at 9).
        if (TryComp<VgWallComponent>(other, out var wall))
        {
            var chance = wall.Reinforced ? (size >= 9 ? 0.3f : 0f) : size >= 9 ? 0.75f : size == 7 ? 0.3f : 0f;
            if (chance > 0 && _random.Prob(chance))
                _structure.Dismantle(other);
            return;
        }

        // vg13 pipes stay put.
        if (HasComp<PipeAppearanceComponent>(other))
            return;

        if (HasComp<MobStateComponent>(other))
        {
            PullMob(ent, other, size);
            return;
        }

        if (xform.Anchored)
        {
            if (size < 9)
                return;
            _transform.Unanchor(other, xform);
            if (TryComp<VgWrenchableComponent>(other, out var wrench))
                _wrench.SetState((other, wrench), 0);
        }

        if (HasComp<ItemComponent>(other))
        {
            // vg13 item/singularity_pull(): two steps from size 7, one from 3.
            if (size >= 7)
            {
                StepToward(ent, other);
                StepToward(ent, other);
            }
            else if (size > 1)
            {
                StepToward(ent, other);
            }
            return;
        }

        StepToward(ent, other);
    }

    /// <summary>
    ///     vg13 living/singularity_pull(), and human/: from size 5 it may tear things out of your hands; it irradiates
    ///     you (size × 3); no-slip shoes hold you up to size 7.
    /// </summary>
    private void PullMob(Entity<VgSingularityComponent> ent, EntityUid mob, int size)
    {
        if (HasComp<VgBodyComponent>(mob))
        {
            if (size >= 5)
            {
                foreach (var held in _hands.EnumerateHeld(mob).ToList())
                {
                    if (!_random.Prob(size * 0.05f) || WClass(held) < (11 - size) / 2f || !_hands.TryDrop(mob, held))
                        continue;
                    StepToward(ent, held);
                    _vgPopup.Self(mob, Loc.GetString("vg-singularity-pull-held", ("singularity", ent.Owner), ("item", held)), null);
                }
            }

            _radiation.Irradiate(mob, size * 3);

            if (size <= 7 && _inventory.TryGetSlotEntity(mob, "shoes", out var shoes) && HasComp<NoSlipComponent>(shoes))
                return;
        }

        StepToward(ent, mob);
    }

    /// <summary>vg13 w_class from an SS14 item size.</summary>
    private int WClass(EntityUid item)
    {
        if (!TryComp<ItemComponent>(item, out var comp))
            return 0;
        return comp.Size.Id switch
        {
            "Tiny" => 1,
            "Small" => 2,
            "Normal" => 3,
            "Large" => 4,
            "Huge" => 5,
            _ => 6,
        };
    }

    /// <summary>vg13 step_towards().</summary>
    private void StepToward(EntityUid sing, EntityUid other)
    {
        var d = _transform.GetWorldPosition(sing) - _transform.GetWorldPosition(other);
        if (d.LengthSquared() < 0.25f)
            return;
        var dir = DirFrom(d);
        _tileMovement.Step(other, dir, PullGlide);
    }

    /// <summary>BYOND get_dir(): eight ways, a diagonal unless one axis is under half a tile off.</summary>
    private static Direction DirFrom(Vector2 d)
    {
        var x = MathF.Abs(d.X) < 0.5f ? 0 : Math.Sign(d.X);
        var y = MathF.Abs(d.Y) < 0.5f ? 0 : Math.Sign(d.Y);
        return (x, y) switch
        {
            (0, 1) => Direction.North,
            (0, -1) => Direction.South,
            (1, 0) => Direction.East,
            (-1, 0) => Direction.West,
            (1, 1) => Direction.NorthEast,
            (-1, 1) => Direction.NorthWest,
            (1, -1) => Direction.SouthEast,
            _ => Direction.SouthWest,
        };
    }

    /// <summary>
    ///     vg13 consume() and singularity_act(): a person is gibbed (20 energy; 100 for an engineer, -300 to 300 for a
    ///     clown), a smaller or equal singularity merges in (half its energy), an accelerated particle gives its energy,
    ///     anything else is gone (2).
    /// </summary>
    public void Consume(Entity<VgSingularityComponent> ent, EntityUid other)
    {
        if (TerminatingOrDeleted(other) || other == ent.Owner)
            return;

        if (TryComp<VgSingularityComponent>(other, out var otherSing))
        {
            if (ent.Comp.CurrentSize < otherSing.CurrentSize)
                return;
            ent.Comp.Energy += otherSing.Energy / 2;
            QueueDel(other);
            return;
        }

        // vg13 accelerated_particle/singularity_act(): its energy.
        if (TryComp<VgAcceleratedParticleComponent>(other, out var particle))
        {
            ent.Comp.Energy += particle.Energy;
            QueueDel(other);
            return;
        }

        // vg13 supermatter singularity_act(): 20000 a crystal, 15000 a shard.
        if (TryComp<VgSupermatterComponent>(other, out var supermatter))
        {
            ent.Comp.Energy += supermatter.SingularityEnergy;
            Log.Info($"{ToPrettyString(ent)} gained {supermatter.SingularityEnergy} energy eating {ToPrettyString(other)}.");
            QueueDel(other);
            return;
        }

        if (HasComp<MobStateComponent>(other))
        {
            ent.Comp.Energy += MobGain(other);
            Log.Info($"{ToPrettyString(other)} was consumed by {ToPrettyString(ent)}.");
            _gibbing.Gib(other);
            if (!TerminatingOrDeleted(other))
                QueueDel(other);
            return;
        }

        ent.Comp.Energy += 2;
        QueueDel(other);
    }

    private float MobGain(EntityUid mob)
    {
        if (!HasComp<VgBodyComponent>(mob) || !_minds.TryGetMind(mob, out var mind, out _) ||
            !_jobs.MindTryGetJobId(mind, out var job) || job == null)
            return 20;

        return job.Value.Id switch
        {
            "StationEngineer" or "ChiefEngineer" => 100,
            "Clown" => _random.Next(-300, 301),
            _ => 20,
        };
    }

    #endregion

    #region Events

    /// <summary>vg13 event(): one in six an EMP, two in six poison, one in six staring stuns, otherwise nothing.</summary>
    private void Event(Entity<VgSingularityComponent> ent)
    {
        switch (_random.Next(1, 7))
        {
            case 1:
                // vg13 emp_area(): empulse(src, 8, 10).
                _emp.EmpPulse(_transform.GetMapCoordinates(ent), 10, 50000, TimeSpan.FromSeconds(20));
                break;
            case 2:
            case 3:
                ToxMob(ent);
                break;
            case 4:
                Mezzer(ent);
                break;
        }
    }

    /// <summary>vg13 toxmob(): toxin damage to every mob within sight (10 tiles), less their radiation armor.</summary>
    private void ToxMob(Entity<VgSingularityComponent> ent)
    {
        var tox = 4f;
        if (ent.Comp.Energy > 200)
            tox = MathF.Round((ent.Comp.Energy - 150) / 50 * 4);

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(_transform.GetMapCoordinates(ent), 10))
        {
            if (!_examine.InRangeUnOccluded(ent.Owner, mob.Owner, 10))
                continue;
            var damage = new DamageSpecifier { DamageDict = { ["Toxin"] = tox } }.WithVgAttack(Content.Shared._VG.Armor.VgArmorType.Rad, null);
            _damageable.TryChangeDamage(mob.Owner, damage, origin: ent);
        }
    }

    /// <summary>
    ///     vg13 mezzer(): a conscious person within 8 tiles who sees it stares into it and is stunned, unless they wear
    ///     meson glasses (which, as in vg13, ends the whole check there).
    /// </summary>
    private void Mezzer(Entity<VgSingularityComponent> ent)
    {
        foreach (var mob in _lookup.GetEntitiesInRange<VgBodyComponent>(_transform.GetMapCoordinates(ent), 8))
        {
            if (!_mobState.IsAlive(mob) || !_examine.InRangeUnOccluded(mob.Owner, ent.Owner, 8))
                continue;

            if (Mesons(mob) && ent.Comp.CurrentSize < 11)
            {
                _vgPopup.Self(mob, Loc.GetString("vg-singularity-mezzer-safe", ("singularity", ent.Owner)), null);
                return;
            }

            _vgPopup.Visible(mob, Loc.GetString("vg-singularity-mezzer", ("mob", mob.Owner), ("singularity", ent.Owner)),
                Loc.GetString("vg-singularity-mezzer-self", ("singularity", ent.Owner)), null);
            _status.Stun(mob, 3);
        }
    }

    public bool Mesons(EntityUid mob)
    {
        if (!_inventory.TryGetSlotEntity(mob, "eyes", out var eyes) || MetaData(eyes.Value).EntityPrototype is not { } proto)
            return false;
        return _proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true)
            .Any(p => p.ID is "VgGlassesScannerMeson" or "ClothingEyesGlassesMeson" or "ClothingEyesGlassesChiefEngineer");
    }

    #endregion
}
