using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Species;
using Content.Shared.Buckle;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Sprite;
using Content.Shared.Standing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13 blood on the floor and on feet: blood_splatter() and drips, Crossed() getting it on shoes or bare feet
///     (add_blood_to_feet()), and turf Entered() leaving footprints with it (AddTracks()).
/// </summary>
public sealed partial class VgFloorSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private Content.Server._VG.Painting.VgPaintSystem _paint = default!;

    public static readonly EntProtoId Blood = "VgBlood";
    public static readonly EntProtoId Splatter = "VgBloodSplatter";
    public static readonly EntProtoId Drip = "VgBloodDrip";
    public static readonly EntProtoId Footprints = "VgFootprints";

    /// <summary>
    ///     vg13 drip.dmi's five drops; no two alike on a tile.
    /// </summary>
    private static readonly string[] DripStates = ["1", "2", "3", "4", "5"];

    private void InitializeTracks()
    {
        SubscribeLocalEvent<VgTileMoverComponent, VgSteppedEvent>(OnStepped);
    }

    #region Blood

    /// <summary>
    ///     vg13 blood_splatter(): a drip of blood (five drips on a tile become a splatter), or with
    ///     <paramref name="large"/> a splatter, onto the floor at <paramref name="coords"/>, in the blood's colour and
    ///     with its DNA.
    /// </summary>
    public EntityUid? BloodSplatter(EntityCoordinates coords, Color color, IEnumerable<string>? dna, bool large)
    {
        return TryFloor(coords, out var tile) ? BloodSplatter(tile.Value, color, dna, large) : null;
    }

    /// <inheritdoc cref="BloodSplatter(EntityCoordinates,Color,IEnumerable{string},bool)"/>
    public EntityUid BloodSplatter(TileRef tile, Color color, IEnumerable<string>? dna, bool large)
    {
        var type = Splatter;
        var freeDrips = DripStates.ToList();
        if (!large)
        {
            // Only so many drips go on a tile: five make a proper splatter.
            var drips = new List<EntityUid>();
            foreach (var uid in OnTile(tile))
            {
                if (TerminatingOrDeleted(uid) || MetaData(uid).EntityPrototype?.ID != Drip.Id)
                    continue;
                drips.Add(uid);
                if (TryComp<RandomSpriteComponent>(uid, out var sprite) && sprite.Selected.TryGetValue(ColorLayer, out var state))
                    freeDrips.Remove(state.State);
            }

            if (drips.Count >= 5)
            {
                foreach (var drop in drips)
                {
                    QueueDel(drop);
                }
            }
            else
            {
                type = Drip;
            }
        }

        // Find a splatter, or make a new one (every drip is new).
        var mess = type == Splatter && FindMess(tile, Splatter) is { } existing
            ? existing
            : MakeMess(type, tile);

        if (type == Drip && freeDrips.Count > 0 && TryComp<RandomSpriteComponent>(mess, out var drip))
        {
            drip.Selected[ColorLayer] = (_random.Pick(freeDrips), color);
            Dirty(mess, drip);
        }

        SetColor(mess, color);
        if (dna != null)
        {
            // vg13 resets blood_DNA to this blood's.
            var cleanable = Comp<VgCleanableComponent>(mess);
            cleanable.Dna.Clear();
            AddDna((mess, cleanable), dna);
        }

        _made = mess;
        return mess;
    }

    #endregion

    #region Feet

    /// <summary>
    ///     vg13 on_foot(): not lying down or buckled to something.
    /// </summary>
    public bool OnFoot(EntityUid mob)
    {
        return !_standing.IsDown(mob) && !_buckle.IsBuckled(mob);
    }

    /// <summary>
    ///     Where blood on the feet goes: the shoes, or the bare feet (the mob).
    /// </summary>
    public EntityUid Feet(EntityUid mob)
    {
        return _inventory.TryGetSlotEntity(mob, "shoes", out var shoes) ? shoes.Value : mob;
    }

    /// <summary>
    ///     vg13 add_blood_to_feet(): blood (or vomit) on the shoes or bare feet, good for <paramref name="amount"/>
    ///     footprints, mixed with what was already there.
    /// </summary>
    public void AddBloodToFeet(EntityUid mob, int amount, Color color, IEnumerable<string> dna)
    {
        var feet = Feet(mob);
        var track = EnsureComp<VgTrackBloodComponent>(feet);
        track.Steps = Math.Max(Math.Max(0, amount), track.Steps);
        track.Color = track.Dna.Count > 0 ? VgRyb.Blend(track.Color, color, 0.5f) : color;
        track.Dna.UnionWith(dna);

        // vg13 set_blood_overlay(): the shoes look bloody.
        if (feet != mob)
        {
            var stain = EnsureComp<VgBloodStainedComponent>(feet);
            stain.Color = track.Color;
            Dirty(feet, stain);
        }
    }

    /// <summary>
    ///     vg13 get_footprint_type(): the shoes' footprints, else the species', else human footprints.
    /// </summary>
    public EntProtoId FootprintType(EntityUid mob)
    {
        if (_inventory.TryGetSlotEntity(mob, "shoes", out var shoes))
            return TryComp<VgFootprintsComponent>(shoes, out var prints) ? prints.Tracks : Footprints;

        return _species.Get(mob)?.Footprints ?? Footprints;
    }

    /// <summary>
    ///     vg13 turf Entered() for a human on foot: footprints with what's on their feet, coming onto this tile and
    ///     going out of the last; then cleanable Crossed(): what's on this tile gets on their feet.
    /// </summary>
    private void OnStepped(Entity<VgTileMoverComponent> ent, ref VgSteppedEvent args)
    {
        var mob = ent.Owner;
        if (!HasComp<VgBodyComponent>(mob) || !OnFoot(mob))
            return;

        var xform = Transform(mob);
        if (!TryFloor(xform.Coordinates, out var tile))
            return;

        var feet = Feet(mob);
        if (TryComp<VgTrackBloodComponent>(feet, out var track) && track.Steps > 0)
        {
            track.Steps--;
            var type = FootprintType(mob);
            AddTracks(tile.Value, type, track.Color, track.Dna, args.Dir, null);

            var from = new Vector2i(tile.Value.GridIndices.X, tile.Value.GridIndices.Y) - args.Dir.ToIntVec();
            var grid = Comp<MapGridComponent>(tile.Value.GridUid);
            if (_map.TryGetTileRef(tile.Value.GridUid, grid, from, out var old) && !old.Tile.IsEmpty && !_turf.IsSpace(old))
                AddTracks(old, type, track.Color, track.Dna, null, args.Dir);
        }

        foreach (var uid in OnTile(tile.Value).ToArray())
        {
            if (!TryComp<VgCleanableComponent>(uid, out var mess) || mess.Amount <= 1)
                continue;

            AddBloodToFeet(mob, mess.Amount, mess.Color, mess.Dna);
            mess.Amount--;
        }

        // vg13 turf Entered(): paint_overlay.add_paint_to_feet().
        _paint.Stepped(mob, tile.Value);
    }

    #endregion

    #region Tracks

    /// <summary>
    ///     vg13 turf AddTracks(): footprints (or wheel tracks) of kind <paramref name="type"/> on a tile, coming in from
    ///     <paramref name="coming"/> and going out to <paramref name="going"/> (a diagonal marks both its ways), in
    ///     <paramref name="color"/>.
    /// </summary>
    public EntityUid AddTracks(TileRef tile, EntProtoId type, Color color, IEnumerable<string> dna, Direction? coming, Direction? going)
    {
        var tracks = FindMess(tile, type) ?? MakeMess(type, tile);
        var comp = EnsureComp<VgTracksComponent>(tracks);

        Mark(comp, coming, false, color);
        Mark(comp, going, true, color);

        if (TryComp<VgCleanableComponent>(tracks, out var cleanable))
        {
            AddDna((tracks, cleanable), dna);
            cleanable.Color = color;
        }

        Dirty(tracks, comp);
        return tracks;
    }

    private static void Mark(VgTracksComponent comp, Direction? dir, bool going, Color color)
    {
        if (dir is not { } way)
            return;

        foreach (var cardinal in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
        {
            if (Covers(way, cardinal))
                comp.Tracks[VgTracksComponent.Index(cardinal, going)] = color;
        }
    }

    /// <summary>
    ///     BYOND's dir &amp; cardinal: a diagonal counts as both its cardinals.
    /// </summary>
    private static bool Covers(Direction dir, Direction cardinal)
    {
        return dir switch
        {
            Direction.NorthEast => cardinal is Direction.North or Direction.East,
            Direction.NorthWest => cardinal is Direction.North or Direction.West,
            Direction.SouthEast => cardinal is Direction.South or Direction.East,
            Direction.SouthWest => cardinal is Direction.South or Direction.West,
            _ => dir == cardinal,
        };
    }

    #endregion
}
