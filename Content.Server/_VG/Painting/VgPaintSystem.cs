using System.Linq;
using System.Numerics;
using Content.Server._VG.Body;
using Content.Server._VG.Cleaning;
using Content.Shared._VG.Body;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Glue;
using Content.Shared._VG.Painting;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.Painting;

/// <summary>
///     vg13 paint (code/game/turfs/paint_overlay.dm, code/modules/painting/): coats and strokes of paint on floors and
///     walls, wet paint getting on feet, the brush and roller picking up paint and putting it on floors, walls and
///     people, metal and paint buckets, paint and acetone splashed on things.
/// </summary>
public sealed partial class VgPaintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgBodySystem _body = default!;
    [Dependency] private VgFloorSystem _floor = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private INetConfigurationManager _netConfig = default!;

    public static readonly EntProtoId Coat = "VgPaintCoat";
    public const string WetPaint = "wet paint";
    public static readonly SoundSpecifier MopSound = new SoundCollectionSpecifier("VgMop", AudioParams.Default.WithVolume(-20f));
    public static readonly SoundSpecifier SloshSound = new SoundPathSpecifier("/Audio/_VG/Effects/slosh.ogg", AudioParams.Default.WithVolume(-12f));

    /// <summary>vg13 PAINT_OPACITY_THRESHOLD_FOR_FOOTPRINTS_REMOVAL.</summary>
    private const float FootprintsRemovalAlpha = 200 / 255f;

    /// <summary>
    ///     vg13 paint_roller stroke_states, in the order the roller goes through them.
    /// </summary>
    public static readonly string[] Strokes =
    [
        "border_roller", "border_half", "border_quarter", "border_trim", "border_arrow", "border_concave",
        "border_convex", "border_corner",
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);

        SubscribeLocalEvent<VgPaintToolComponent, AfterInteractEvent>(OnToolAfterInteract);
        SubscribeLocalEvent<VgPaintToolComponent, UseInHandEvent>(OnToolUseInHand);
        SubscribeLocalEvent<VgPaintToolComponent, GetVerbsEvent<AlternativeVerb>>(OnToolVerbs);
        SubscribeLocalEvent<VgPaintToolComponent, ExaminedEvent>(OnToolExamined);

        InitializeBuckets();
        InitializeReactions();
    }

    #region Coats and strokes

    /// <summary>
    ///     The paint on a floor tile, made if <paramref name="create"/>.
    /// </summary>
    public Entity<VgPaintedComponent>? FloorPaint(TileRef tile, bool create)
    {
        if (!TryComp<MapGridComponent>(tile.GridUid, out var grid))
            return null;

        var anchored = _map.GetAnchoredEntitiesEnumerator(tile.GridUid, grid, tile.GridIndices);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp<VgPaintedComponent>(uid, out var painted) && painted.Floor)
                return (uid.Value, painted);
        }

        if (!create || tile.Tile.IsEmpty || _turf.IsSpace(tile))
            return null;

        var coat = Spawn(Coat, _map.GridTileToLocal(tile.GridUid, grid, tile.GridIndices));
        var comp = EnsureComp<VgPaintedComponent>(coat);
        comp.Floor = true;
        Dirty(coat, comp);
        return (coat, comp);
    }

    /// <summary>
    ///     vg13 apply_paint_overlay() on a floor: a whole coat, over the strokes under it if it's opaque.
    /// </summary>
    public void CoatFloor(TileRef tile, Color color, bool nano = false, IEnumerable<string>? dna = null)
    {
        if (FloorPaint(tile, true) is { } painted)
            Apply(painted, color, null, Direction.South, dna, nano);
    }

    /// <summary>
    ///     vg13 apply_paint_stroke() on a floor.
    /// </summary>
    public void StrokeFloor(TileRef tile, Color color, Direction dir, string stroke, bool nano = false, IEnumerable<string>? dna = null)
    {
        if (FloorPaint(tile, true) is { } painted)
            AddStroke(painted, color, dir, stroke, dna, nano);
    }

    /// <summary>
    ///     Paint on a wall: the wall itself carries it.
    /// </summary>
    public Entity<VgPaintedComponent> WallPaint(EntityUid wall)
    {
        var painted = EnsureComp<VgPaintedComponent>(wall);
        return (wall, painted);
    }

    /// <summary>
    ///     vg13 iswall(): a wall (SS14's Wall component, which only the server knows).
    /// </summary>
    public bool IsWall(EntityUid uid)
    {
        return EntityManager.ComponentFactory.TryGetRegistration("Wall", out var wall) && HasComp(uid, wall.Type);
    }

    /// <summary>
    ///     vg13 /datum/paint_overlay/add_border_stroke(): a roller stroke the same paint and way as the last one
    ///     covers more of the tile (the third covers it all); a second wall_side covers the wall.
    /// </summary>
    public void AddStroke(Entity<VgPaintedComponent> ent, Color color, Direction dir, string stroke, IEnumerable<string>? dna, bool nano)
    {
        if (ent.Comp.Layers.Count > 0 && ent.Comp.Layers[^1] is { Mask: { } last } layer && SamePaint(layer.Color, color) &&
            layer.Dir == dir)
        {
            switch (stroke, last)
            {
                case ("border_roller", "border_roller"):
                    Apply(ent, color, "border_roller_progress", dir, dna, nano);
                    return;
                case ("border_roller", "border_roller_progress"):
                case ("wall_side", "wall_side"):
                    Apply(ent, color, null, dir, dna, nano);
                    return;
            }
        }

        Apply(ent, color, stroke, dir, dna, nano);
    }

    private static bool SamePaint(Color a, Color b)
    {
        return a.ToHexNoAlpha() == b.ToHexNoAlpha() && MathF.Round(a.A * 255) == MathF.Round(b.A * 255);
    }

    /// <summary>
    ///     vg13 /datum/paint_overlay/apply().
    /// </summary>
    public void Apply(Entity<VgPaintedComponent> ent, Color color, string? mask, Direction dir, IEnumerable<string>? dna, bool nano)
    {
        var comp = ent.Comp;
        if (comp.Layers.Count >= VgPaintedComponent.MaxLayers)
        {
            mask = null;
            color = color.WithAlpha(1f);
        }

        if (mask == null && color.A >= 1f)
        {
            // A full opaque coat: what was under it is gone.
            comp.Layers.Clear();
            comp.Dna.Clear();
        }

        if (mask == null)
        {
            if (nano || comp.Nano)
            {
                comp.MainColor = color;
                comp.Nano = nano;
            }

            comp.Layers.Add(new VgPaintLayer(null, Direction.South, color));
            if (color.A >= FootprintsRemovalAlpha)
            {
                Wet(comp, color, TimeSpan.FromSeconds(10), 3);
                if (comp.Floor && _turf.GetTileRef(Transform(ent).Coordinates) is { } tile)
                {
                    foreach (var uid in _floor.OnTile(tile).ToArray())
                    {
                        if (HasComp<VgTracksComponent>(uid))
                            QueueDel(uid);
                    }
                }
            }
        }
        else
        {
            comp.Layers.Add(new VgPaintLayer(mask, dir, color));
        }

        if (dna != null)
            comp.Dna.UnionWith(dna);
        if (comp.Dna.Count == 0)
            comp.Dna.Add(WetPaint);

        UpdateLight(ent);
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 /datum/paint_overlay/wet(): fresh paint gets on the feet of who walks on it.
    /// </summary>
    public void Wet(VgPaintedComponent comp, Color color, TimeSpan duration, int amount)
    {
        comp.WetUntil = _timing.CurTime + duration;
        comp.WetColor = color;
        comp.WetAmount = amount;
    }

    /// <summary>
    ///     vg13 remove_paint_overlay(TRUE): the paint is gone (acetone, bleach).
    /// </summary>
    public void RemoveFloorPaint(TileRef tile)
    {
        if (FloorPaint(tile, false) is { } painted)
            QueueDel(painted);
    }

    /// <summary>
    ///     Nano paint (vg13 nano_paint and paint lights): the tile glows in its colour.
    /// </summary>
    private void UpdateLight(Entity<VgPaintedComponent> ent)
    {
        if (!ent.Comp.Floor)
            return;

        if (!ent.Comp.Nano)
        {
            if (TryComp<PointLightComponent>(ent, out var off))
                _light.SetEnabled(ent, false, off);
            return;
        }

        var light = _light.EnsureLight(ent);
        _light.SetColor(ent, ent.Comp.MainColor, light);
        _light.SetRadius(ent, 1.2f, light);
        _light.SetEnergy(ent, 1f, light);
        _light.SetEnabled(ent, true, light);
    }

    /// <summary>
    ///     vg13 turf Entered() → add_paint_to_feet(): a human stepping on wet paint gets it on their shoes or feet.
    ///     Called by VgFloorSystem after the footprints.
    /// </summary>
    public void Stepped(EntityUid mob, TileRef tile)
    {
        if (FloorPaint(tile, false) is not { } painted || painted.Comp.WetUntil < _timing.CurTime)
            return;

        _floor.AddBloodToFeet(mob, painted.Comp.WetAmount, painted.Comp.WetColor, painted.Comp.Dna);
        MarkPaint(_floor.Feet(mob));
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (!TryComp<MapGridComponent>(args.Entity, out var grid))
            return;

        foreach (var change in args.Changes)
        {
            var anchored = _map.GetAnchoredEntitiesEnumerator(args.Entity, grid, change.GridIndices);
            while (anchored.MoveNext(out var uid))
            {
                if (TryComp<VgPaintedComponent>(uid, out var painted) && painted.Floor)
                    QueueDel(uid.Value);
            }
        }
    }

    #endregion

    #region People

    /// <summary>
    ///     vg13 paint reaction_mob() and a brush or roller on a human: paint on the clothes (bloody_body), the hands
    ///     (bloody_hands) or the feet (add_blood_to_feet). <paramref name="zone"/> picks one; null is all of them.
    /// </summary>
    public void PaintPerson(EntityUid mob, Color color, string? zone, IEnumerable<string>? dna = null)
    {
        var hands = zone is null or VgLimbs.LeftHand or VgLimbs.RightHand;
        var feet = zone is null or VgLimbs.LeftFoot or VgLimbs.RightFoot;
        var body = zone == null || !hands && !feet;
        if (body)
        {
            _body.StainBody(mob, color);
            MarkPaint(mob, "outerClothing", "jumpsuit");
        }

        if (hands)
        {
            _body.StainHands(mob, color);
            MarkPaint(mob, "gloves");
            if (!_inventory.TryGetSlotEntity(mob, "gloves", out _))
                MarkPaint(mob);
        }

        if (feet)
        {
            _floor.AddBloodToFeet(mob, 3, color, dna ?? [WetPaint]);
            MarkPaint(_floor.Feet(mob));
        }
    }

    private void MarkPaint(EntityUid mob, params string[] slots)
    {
        foreach (var slot in slots)
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var item))
                MarkPaint(item.Value);
        }
    }

    private void MarkPaint(EntityUid uid)
    {
        if (TryComp<VgBloodStainedComponent>(uid, out var stain) && !stain.Paint)
        {
            stain.Paint = true;
            Dirty(uid, stain);
        }
    }

    public void PaintItem(EntityUid item, Color color)
    {
        _body.Stain(item, color);
        MarkPaint(item);
    }

    #endregion

    #region Brush and roller

    /// <summary>
    ///     vg13 painting_brush/paint_roller afterattack().
    /// </summary>
    private void OnToolAfterInteract(Entity<VgPaintToolComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        var user = args.User;
        var tool = ent.Comp;
        if (args.Target is { } target && _solutions.TryGetDrainableSolution(target, out _, out var solution) &&
            !_openable.IsClosed(target) && solution.Volume > FixedPoint2.Zero)
        {
            args.Handled = true;
            Dip(ent, target, solution, user);
            return;
        }

        if (args.Target is { } person && HasComp<VgBodyComponent>(person))
        {
            if (tool.Color is not { } paint)
                return;

            args.Handled = true;
            var zone = CompOrNull<VgIntentComponent>(user)?.Zone;
            PaintPerson(person, paint, zone, tool.Dna);
            if (!tool.Roller && person == user && zone == VgLimbs.Mouth)
            {
                _popup.Visible(user, Loc.GetString("vg-paint-brush-lick-others", ("user", user)),
                    Loc.GetString("vg-paint-brush-lick-self"), null);
            }

            _audio.PlayPvs(MopSound, person);
            return;
        }

        if (!tool.Roller)
            return;

        if (args.Target is { } wall && IsWall(wall))
        {
            args.Handled = true;
            if (tool.Color is not { } paint)
            {
                _popup.Self(user, Loc.GetString("vg-paint-roller-empty"), null);
                return;
            }

            AddStroke(WallPaint(wall), paint, Facing(user, wall), "wall_side", tool.Dna, tool.Light == VgPaintLight.Full);
            _audio.PlayPvs(MopSound, wall);
            return;
        }

        if (args.Target != null && !_floor.TryFloor(args.ClickLocation, out _))
            return;

        if (!_floor.TryFloor(args.ClickLocation, out var floor))
            return;

        args.Handled = true;
        if (tool.Color is not { } color)
        {
            _popup.Self(user, Loc.GetString("vg-paint-roller-empty"), null);
            return;
        }

        var dir = ByClick(user) ? ClickDirection(floor.Value, args.ClickLocation, tool.Stroke) : Facing(user, args.ClickLocation);
        StrokeFloor(floor.Value, color, dir, tool.Stroke, tool.Light == VgPaintLight.Full, tool.Dna);
        _audio.PlayPvs(MopSound, _floor.Center(floor.Value));
    }

    /// <summary>The player's "strokes face where you click" option (<see cref="VgCCVars.PaintStrokeByClick"/>).</summary>
    private bool ByClick(EntityUid user)
    {
        return _player.TryGetSessionByEntity(user, out var session) && _netConfig.GetClientCVar(session.Channel, VgCCVars.PaintStrokeByClick);
    }

    /// <summary>The corner strokes (vg13 masks facing south cover the bottom left, north the top right, east the bottom
    ///     right, west the top left).</summary>
    private static readonly HashSet<string> CornerStrokes = new() { "border_corner", "border_concave", "border_convex" };

    /// <summary>
    ///     The stroke facing the part of the tile clicked: a corner stroke its quadrant, the others the nearest edge.
    /// </summary>
    private Direction ClickDirection(TileRef tile, EntityCoordinates click, string stroke)
    {
        var local = _transform.WithEntityId(click, tile.GridUid).Position - (tile.GridIndices + new Vector2(0.5f, 0.5f));
        if (CornerStrokes.Contains(stroke))
        {
            return local.X < 0
                ? local.Y < 0 ? Direction.South : Direction.West
                : local.Y < 0 ? Direction.East : Direction.North;
        }

        return Math.Abs(local.X) > Math.Abs(local.Y)
            ? local.X > 0 ? Direction.East : Direction.West
            : local.Y > 0 ? Direction.North : Direction.South;
    }

    /// <summary>
    ///     vg13: the user's facing when on the tile, else the way from the tile to the user (get_dir_cardinal(F, T)).
    /// </summary>
    private Direction Facing(EntityUid user, EntityUid target)
    {
        return Facing(user, Transform(target).Coordinates);
    }

    private Direction Facing(EntityUid user, EntityCoordinates target)
    {
        var userPos = _transform.GetMapCoordinates(user).Position;
        var targetPos = _transform.ToMapCoordinates(target).Position;
        var userTile = new Vector2i((int) MathF.Floor(userPos.X), (int) MathF.Floor(userPos.Y));
        var targetTile = new Vector2i((int) MathF.Floor(targetPos.X), (int) MathF.Floor(targetPos.Y));
        if (userTile == targetTile)
            return Transform(user).LocalRotation.GetCardinalDir();

        var delta = userTile - targetTile;
        return Math.Abs(delta.X) > Math.Abs(delta.Y)
            ? delta.X > 0 ? Direction.East : Direction.West
            : delta.Y > 0 ? Direction.North : Direction.South;
    }

    /// <summary>
    ///     Dipping a brush or roller in a container: water or cleaner cleans it, else it takes the pigments' colour.
    /// </summary>
    public void Dip(Entity<VgPaintToolComponent> ent, EntityUid container, Solution solution, EntityUid user)
    {
        var tool = ent.Comp;
        if (VgPaint.CleaningPercent(solution) >= VgPaint.CleanerThreshold)
        {
            Clean(ent);
            _popup.Self(user, Loc.GetString("vg-paint-tool-clean", ("tool", ent.Owner), ("container", container)), null);
            return;
        }

        if (VgPaint.PigmentColor(solution, _proto) is not { } pigment)
        {
            _popup.Self(user, Loc.GetString("vg-paint-tool-no-pigment", ("tool", ent.Owner), ("container", container)), null);
            return;
        }

        tool.Color = pigment.WithAlpha(VgPaint.MixAlpha(solution.Contents) / 255f);
        tool.Light = VgPaint.MaxLight(solution);
        tool.Components = VgPaint.PigmentNames(solution, _proto);
        tool.Dna.Clear();
        foreach (var (reagent, _) in solution.Contents)
        {
            if (reagent.Prototype != VgPaint.Blood)
                continue;
            foreach (var data in reagent.Data?.OfType<DnaData>() ?? [])
            {
                tool.Dna.Add(data.DNA);
            }
        }

        if (tool.Dna.Count == 0)
            tool.Dna.Add(WetPaint);
        else
            _body.Stain(ent, pigment);

        Dirty(ent);
        _popup.Self(user, Loc.GetString("vg-paint-tool-dip", ("tool", ent.Owner), ("container", container)), null);
    }

    /// <summary>
    ///     vg13 clean_act() and dipping in a cleaner.
    /// </summary>
    public void Clean(Entity<VgPaintToolComponent> ent)
    {
        ent.Comp.Color = null;
        ent.Comp.Light = VgPaintLight.None;
        ent.Comp.Components.Clear();
        ent.Comp.Dna.Clear();
        Dirty(ent);
    }

    private void OnToolUseInHand(Entity<VgPaintToolComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !ent.Comp.Roller)
            return;

        // vg13 shows a radial menu of the strokes; using it in hand goes to the next.
        args.Handled = true;
        var next = (Array.IndexOf(Strokes, ent.Comp.Stroke) + 1) % Strokes.Length;
        SetStroke(ent, Strokes[next], args.User);
    }

    private void SetStroke(Entity<VgPaintToolComponent> ent, string stroke, EntityUid user)
    {
        ent.Comp.Stroke = stroke;
        Dirty(ent);
        _popup.Self(user, Loc.GetString("vg-paint-roller-mode", ("mode", Loc.GetString($"vg-paint-stroke-{stroke}"))), null);
    }

    private void OnToolVerbs(Entity<VgPaintToolComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!ent.Comp.Roller || !args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        var priority = Strokes.Length;
        foreach (var stroke in Strokes)
        {
            var s = stroke;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString($"vg-paint-stroke-{s}"),
                Category = VerbCategory.SelectType,
                Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/obj/painting_items.rsi"), "radial-" + s),
                Priority = priority--,
                Disabled = ent.Comp.Stroke == s,
                Act = () => SetStroke(ent, s, user),
            });
        }
    }

    private void OnToolExamined(Entity<VgPaintToolComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Roller)
            args.PushMarkup(Loc.GetString("vg-paint-roller-examine-mode", ("mode", Loc.GetString($"vg-paint-stroke-{ent.Comp.Stroke}"))));
    }

    #endregion
}
