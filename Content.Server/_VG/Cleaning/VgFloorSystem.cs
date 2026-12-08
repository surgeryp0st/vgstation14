using Content.Server.Sprite;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Slip;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Forensics.Components;
using Content.Shared.Maps;
using Content.Shared.Sprite;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13's floors: there are no puddles. A spill does what each reagent does to a floor (vg13 reaction_turf(): water
///     and lube wet it, blood and vomit leave a mess, cleaners clean) and the rest is gone. Wet floors dry (vg13
///     /obj/effect/overlay/puddle), and blood gets on feet and leaves footprints (VgFloorSystem.Tracks.cs).
/// </summary>
public sealed partial class VgFloorSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private Content.Server._VG.Disease.VgDiseaseSystem _disease = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    public static readonly EntProtoId WetFloor = "VgWetFloor";

    /// <summary>
    ///     vg13 wet(delay = 800): a wet floor dries after 80 seconds.
    /// </summary>
    public static readonly TimeSpan WetTime = TimeSpan.FromSeconds(80);

    private static readonly TimeSpan DryInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextDry;

    /// <summary>
    ///     The mess a spill's floor reactions made, which the spill hands back as its "puddle".
    /// </summary>
    private EntityUid? _made;

    private readonly HashSet<EntityUid> _onTile = new();

    /// <summary>
    ///     The <c>RandomSprite</c> layer a wet floor or mess is coloured on, unless it names its own.
    /// </summary>
    public const string ColorLayer = "color";

    public override void Initialize()
    {
        base.Initialize();
        InitializeTracks();
        InitializeReactions();
        SubscribeLocalEvent<VgDryingComponent, MapInitEvent>(OnDryingInit, after: [typeof(RandomSpriteSystem)]);
        SubscribeLocalEvent<VgCleanableComponent, MapInitEvent>(OnMessInit, after: [typeof(RandomSpriteSystem)]);
    }

    /// <summary>
    ///     A mess is drawn in its colour (vg13 basecolor), once its random sprite is picked.
    /// </summary>
    private void OnMessInit(Entity<VgCleanableComponent> ent, ref MapInitEvent args)
    {
        SetColor(ent, ent.Comp.Color);
    }

    private void OnDryingInit(Entity<VgDryingComponent> ent, ref MapInitEvent args)
    {
        var seconds = _random.NextFloat((float) ent.Comp.MinTime.TotalSeconds, (float) ent.Comp.MaxTime.TotalSeconds);
        ent.Comp.DriesAt = _timing.CurTime + TimeSpan.FromSeconds(seconds);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        UpdateFuel(now);
        UpdateSprays(now);
        if (now < _nextDry)
            return;
        _nextDry = now + DryInterval;

        // vg13 puddle process(): gone once its lifespan is up.
        var query = EntityQueryEnumerator<VgWetFloorComponent>();
        while (query.MoveNext(out var uid, out var wet))
        {
            if (now >= wet.DriesAt)
                QueueDel(uid);
        }

        _drying.Clear();
        var drying = EntityQueryEnumerator<VgDryingComponent>();
        while (drying.MoveNext(out var uid, out var comp))
        {
            if (now >= comp.DriesAt)
                _drying.Add((uid, comp));
        }

        foreach (var ent in _drying)
        {
            DryUp(ent);
        }
    }

    private readonly List<Entity<VgDryingComponent>> _drying = new();

    /// <summary>
    ///     vg13 vomit dry(): "dry vomit", its dry sprite, nothing left to track, and its reagents gone.
    /// </summary>
    public void DryUp(Entity<VgDryingComponent> ent)
    {
        _metaData.SetEntityName(ent, Loc.GetString(ent.Comp.DryName));
        if (TryComp<VgCleanableComponent>(ent, out var cleanable))
            cleanable.Amount = 0;

        if (TryComp<RandomSpriteComponent>(ent, out var sprite) && sprite.Selected.TryGetValue(ColorLayer, out var state) &&
            !state.State.EndsWith("_dry"))
        {
            sprite.Selected[ColorLayer] = (state.State + "_dry", state.Color);
            Dirty(ent, sprite);
        }

        if (_solutions.TryGetSolution(ent.Owner, DryingSolution, out var soln))
            _solutions.RemoveAllSolution(soln.Value);

        RemComp<VgDryingComponent>(ent);
    }

    public const string DryingSolution = "vomit";

    public static readonly EntProtoId Vomit = "VgVomitActive";

    /// <summary>
    ///     vg13 add_vomit_floor(active = 1): a fresh pool of vomit holding <paramref name="contents"/> (vg13's 2 to 5
    ///     units of vomit and what came up with it, up to 10 units).
    /// </summary>
    public EntityUid? AddVomit(EntityCoordinates coords, Solution? contents)
    {
        if (!TryFloor(coords, out var tile))
            return null;

        var vomit = MakeMess(Vomit, tile.Value);
        if (contents != null && _solutions.TryGetSolution(vomit, DryingSolution, out var soln))
            _solutions.TryAddSolution(soln.Value, contents);
        return vomit;
    }

    #region Spills

    /// <summary>
    ///     Called by a <c>// VG</c> hook in SS14's <c>PuddleSystem.TrySpillAt</c> for every spill: vg13's
    ///     reagents.reaction(turf), each reagent's reaction_turf() (its tile reactions), and no puddle. What the
    ///     reactions don't use stays in <paramref name="solution"/>, as SS14 leaves it; it doesn't go on the floor.
    ///     Gives back the mess the spill left (vomit, blood), if any, for callers that mark it (DNA, pathogens).
    /// </summary>
    public bool Spill(TileRef tile, Solution solution, bool tileReact, out EntityUid made)
    {
        made = EntityUid.Invalid;
        if (!tileReact || solution.Volume <= 0 || tile.Tile.IsEmpty || _turf.IsSpace(tile))
            return false;

        _made = null;
        _puddle.DoTileReactions(tile, solution);
        if (_made is not { } mess || Deleted(mess))
            return false;

        made = mess;
        return true;
    }

    #endregion

    #region Tiles

    /// <summary>
    ///     The tile under <paramref name="coords"/>, if it's a floor (vg13 turf/simulated): not space.
    /// </summary>
    public bool TryFloor(EntityCoordinates coords, [NotNullWhen(true)] out TileRef? tile)
    {
        tile = null;
        if (!_turf.TryGetTileRef(coords, out var found) || found.Value.Tile.IsEmpty || _turf.IsSpace(found.Value))
            return false;

        tile = found;
        return true;
    }

    /// <summary>
    ///     What lies on a tile.
    /// </summary>
    public HashSet<EntityUid> OnTile(TileRef tile)
    {
        _onTile.Clear();
        if (TryComp<MapGridComponent>(tile.GridUid, out var grid))
            _lookup.GetLocalEntitiesIntersecting(tile.GridUid, tile.GridIndices, _onTile, 0f, gridComp: grid);
        return _onTile;
    }

    private EntityCoordinates Center(TileRef tile)
    {
        return _map.GridTileToLocal(tile.GridUid, Comp<MapGridComponent>(tile.GridUid), tile.GridIndices);
    }

    #endregion

    #region Wet floors

    /// <summary>
    ///     vg13 turf/simulated wet(): wets the floor for <paramref name="delay"/> (vg13's 800 deciseconds by default).
    ///     A floor already wet only gets wetter (water, then lube, then ice) and stays wet the longer of the two.
    /// </summary>
    public EntityUid? Wet(TileRef tile, VgSlipKind kind = VgSlipKind.Water, TimeSpan? delay = null, Color? color = null)
    {
        var lifespan = _timing.CurTime + (delay ?? WetTime);
        if (FindWet(tile) is { } existing)
        {
            // vg13 is_wet() finds ice too, which nothing wetter goes on.
            if (!TryComp<VgSlipComponent>(existing, out var slip))
                return existing;

            if (kind > slip.Kind && TryComp<VgWetFloorComponent>(existing, out var wet))
            {
                slip.Kind = kind;
                if (wet.DriesAt < lifespan)
                    wet.DriesAt = lifespan;
            }

            if (color != null)
                SetColor(existing, color.Value);
            return existing;
        }

        var puddle = Spawn(WetFloor, Center(tile));
        EnsureComp<VgSlipComponent>(puddle).Kind = kind;
        EnsureComp<VgWetFloorComponent>(puddle).DriesAt = lifespan;
        if (color != null)
            SetColor(puddle, color.Value);
        return puddle;
    }

    /// <summary>
    ///     vg13 dry(): dries the floor, unless it's wetter than <paramref name="kind"/>.
    /// </summary>
    public void Dry(TileRef tile, VgSlipKind kind = VgSlipKind.Water)
    {
        if (FindWet(tile) is not { } wet || !TryComp<VgSlipComponent>(wet, out var slip) || slip.Kind > kind)
            return;

        QueueDel(wet);
    }

    /// <summary>
    ///     vg13 is_wet(): the wet floor or ice on a tile.
    /// </summary>
    public EntityUid? FindWet(TileRef tile)
    {
        foreach (var uid in OnTile(tile))
        {
            if (!TerminatingOrDeleted(uid) && (HasComp<VgWetFloorComponent>(uid) || HasComp<VgIceComponent>(uid)))
                return uid;
        }

        return null;
    }

    #endregion

    #region Mess

    /// <summary>
    ///     Makes a mess (a <see cref="VgCleanableComponent"/> entity) on a floor tile, in <paramref name="color"/> if
    ///     given. It soaks up the mess of the kinds it absorbs (vg13 absorbs_types) already there.
    /// </summary>
    public EntityUid MakeMess(EntProtoId proto, TileRef tile, Color? color = null, IEnumerable<string>? dna = null)
    {
        var mess = Spawn(proto, Center(tile));
        var cleanable = EnsureComp<VgCleanableComponent>(mess);

        if (dna != null)
            AddDna((mess, cleanable), dna);

        if (cleanable.Absorbs.Count > 0)
        {
            foreach (var other in OnTile(tile).ToArray())
            {
                if (other == mess || TerminatingOrDeleted(other) || !TryComp<VgCleanableComponent>(other, out var old) ||
                    MetaData(other).EntityPrototype?.ID is not { } id || !cleanable.Absorbs.Contains(id))
                {
                    continue;
                }

                if (cleanable.Blood)
                    AddDna((mess, cleanable), old.Dna);
                cleanable.Amount += old.Amount;
                QueueDel(other);
            }
        }

        if (color != null)
            SetColor(mess, color.Value);

        _made = mess;
        return mess;
    }

    /// <summary>
    ///     The first mess of kind <paramref name="proto"/> on a tile.
    /// </summary>
    public EntityUid? FindMess(TileRef tile, EntProtoId proto)
    {
        foreach (var uid in OnTile(tile))
        {
            if (!TerminatingOrDeleted(uid) && MetaData(uid).EntityPrototype?.ID == proto.Id)
                return uid;
        }

        return null;
    }

    /// <summary>
    ///     A spill's floor reaction made this mess (or made an old one bloodier), for the spill to hand back.
    /// </summary>
    public void Made(EntityUid mess)
    {
        _made = mess;
    }

    /// <summary>
    ///     vg13 basecolor / color: draws the mess (or wet floor) in <paramref name="color"/>.
    /// </summary>
    public void SetColor(EntityUid uid, Color color)
    {
        var layer = ColorLayer;
        if (TryComp<VgCleanableComponent>(uid, out var cleanable))
        {
            cleanable.Color = color;
            if (cleanable.ColorLayer is { } own)
                layer = own;
        }

        if (!TryComp<RandomSpriteComponent>(uid, out var sprite) || !sprite.Selected.TryGetValue(layer, out var selected))
            return;

        sprite.Selected[layer] = (selected.State, color);
        Dirty(uid, sprite);
    }

    /// <summary>
    ///     vg13 blood_DNA: adds DNA to a mess, and to its forensics for the detective's scanner.
    /// </summary>
    public void AddDna(Entity<VgCleanableComponent> mess, IEnumerable<string> dna)
    {
        var forensics = EnsureComp<ForensicsComponent>(mess);
        foreach (var strand in dna)
        {
            if (string.IsNullOrEmpty(strand))
                continue;
            mess.Comp.Dna.Add(strand);
            forensics.DNAs.Add(strand);
        }
    }

    #endregion
}
