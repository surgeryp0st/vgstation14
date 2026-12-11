using System.Linq;
using Content.Server._VG.DoAfter;
using Content.Server._VG.NanoUI;
using Content.Server._VG.Tools;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.EntitySystems;
using Content.Server._VG.Atmos.Pipes;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared._VG.Atmos.Pipes;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13's pipe dispensers (ATMOSPHERICS/pipe/pipe_dispenser.dm), RPD (RCD/RPD.dm, RCD/schematics/pipe.dm) and
///     the meter and gas sensor fittings (pipe/construction.dm, atmoalter/meter.dm). A pipe or device made here is
///     SS14's own, left unanchored: picked up and carried as vg13's fitting is, and wrenched down by SS14's anchoring.
/// </summary>
public sealed class VgPipeDispenserSystem : EntitySystem
{
    [Dependency] private VgPipeNetSystem _nets = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgDoAfterSystem _doAfter = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPipeDispenserDropSystem _fittings = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgToolUseSystem _tools = default!;

    private static readonly SoundSpecifier Click = new SoundPathSpecifier("/Audio/_VG/Machines/click.ogg");

    /// <summary>vg13 RPD: building a pipe takes 2 s, eating one half a second.</summary>
    private const float BuildSeconds = 2f;
    private const float EatSeconds = 0.5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPipeDispenserComponent, ActivateInWorldEvent>(OnDispenserActivate);
        SubscribeLocalEvent<VgPipeDispenserComponent, VgNanoDataEvent>(OnDispenserData);
        SubscribeLocalEvent<VgPipeDispenserComponent, VgNanoActionEvent>(OnDispenserAction);
        SubscribeLocalEvent<VgPipeDispenserComponent, InteractUsingEvent>(OnDispenserInteractUsing);
        SubscribeLocalEvent<VgPipeDispenserComponent, DragDropTargetEvent>(OnDispenserDragDrop);

        SubscribeLocalEvent<VgRpdComponent, UseInHandEvent>(OnRpdUse);
        SubscribeLocalEvent<VgRpdComponent, VgNanoDataEvent>(OnRpdData);
        SubscribeLocalEvent<VgRpdComponent, VgNanoActionEvent>(OnRpdAction);
        SubscribeLocalEvent<VgRpdComponent, AfterInteractEvent>(OnRpdAfterInteract);

        SubscribeLocalEvent<VgPipeFittingComponent, InteractUsingEvent>(OnFittingInteractUsing);
        SubscribeLocalEvent<VgPipeUnfastenComponent, InteractUsingEvent>(OnUnfastenInteractUsing);
    }

    #region Schematics

    /// <summary>The vg13 dirs a schematic of this shape can be laid in, in vg13's order.</summary>
    public static int[] Dirs(VgPipeShape shape) => shape switch
    {
        VgPipeShape.Straight => [1, 4],
        VgPipeShape.Bent => [5, 6, 10, 9],
        VgPipeShape.Manifold or VgPipeShape.Dir => [1, 4, 2, 8],
        _ => [],
    };

    /// <summary>
    ///     The rotation of the SS14 prototype for a vg13 dir. At no rotation SS14's straight pipe runs north-south, its
    ///     bend joins south and west, its T-junction lacks north and its devices face south; a positive rotation turns
    ///     them counterclockwise (as dmm2map converts mapped pipes).
    /// </summary>
    public static Angle Rotation(VgPipeShape shape, int dir) => shape switch
    {
        VgPipeShape.Straight => (dir & 12) != 0 ? Math.PI / 2 : 0,
        VgPipeShape.Bent => dir switch { 5 => Math.PI, 6 => Math.PI / 2, 9 => 3 * Math.PI / 2, _ => 0 },
        VgPipeShape.Manifold => dir switch { 8 => Math.PI / 2, 2 => Math.PI, 4 => 3 * Math.PI / 2, _ => 0 },
        VgPipeShape.Dir => dir switch { 1 => Math.PI, 4 => Math.PI / 2, 8 => 3 * Math.PI / 2, _ => 0 },
        _ => 0,
    };

    private static string DirName(int dir) => dir switch
    {
        1 => "North", 2 => "South", 4 => "East", 8 => "West",
        5 => "North-East", 6 => "South-East", 9 => "North-West", 10 => "South-West",
        _ => "?",
    };

    private VgPipeSchematicsPrototype? List(ProtoId<VgPipeSchematicsPrototype> id)
    {
        if (_proto.TryIndex(id, out var list))
            return list;
        Log.Error($"Missing pipe schematics {id}.");
        return null;
    }

    private static VgPipeSchematic? Find(VgPipeSchematicsPrototype list, string? cat, string? index)
    {
        if (!int.TryParse(cat, out var c) || !int.TryParse(index, out var i) ||
            c < 0 || c >= list.Categories.Count || i < 0 || i >= list.Categories[c].Schematics.Count)
            return null;
        return list.Categories[c].Schematics[i];
    }

    /// <summary>Makes <paramref name="s"/> loose on <paramref name="at"/>, laid in <paramref name="dir"/>.</summary>
    private EntityUid Make(VgPipeSchematic s, int dir, EntityCoordinates at)
    {
        var uid = Spawn(s.Proto, at);
        // vg13's pipes and devices turn to their vg13 dir; SS14's (disposals) by their own convention.
        _transform.SetLocalRotation(uid, HasComp<VgAtmosComponent>(uid) ? VgPipes.ToAngle(dir) : Rotation(s.Shape, dir));
        if (Transform(uid).Anchored)
            _transform.Unanchor(uid);
        return uid;
    }

    #endregion

    #region Dispenser

    private void OnDispenserActivate(Entity<VgPipeDispenserComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || !Transform(ent).Anchored)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    private void OnDispenserData(Entity<VgPipeDispenserComponent> ent, ref VgNanoDataEvent args)
    {
        if (List(ent.Comp.Schematics) is not { } list)
            return;
        args.Data = new
        {
            Categories = list.Categories.Select((cat, c) => new
            {
                cat.Name,
                Items = cat.Schematics.Select((s, i) => new { s.Name, Cat = c, Index = i }).ToList(),
            }).ToList(),
        };
    }

    private void OnDispenserAction(Entity<VgPipeDispenserComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action != "make" || !Transform(ent).Anchored || _timing.CurTime < ent.Comp.NextMake ||
            List(ent.Comp.Schematics) is not { } list)
            return;
        args.TryGetString("cat", out var cat);
        args.TryGetString("index", out var index);
        if (Find(list, cat, index) is not { } s)
            return;

        Make(s, s.Dir, Transform(ent).Coordinates);
        ent.Comp.NextMake = _timing.CurTime + TimeSpan.FromSeconds(s.Wait ?? ent.Comp.Wait);
    }

    /// <summary>vg13 attackby: a fitting it makes goes back in.</summary>
    private void OnDispenserInteractUsing(Entity<VgPipeDispenserComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || Transform(args.Used).Anchored || !_fittings.IsFitting(args.Used, ent.Comp.Schematics))
            return;
        args.Handled = true;
        _popup.Self(args.User, Loc.GetString("vg-pipe-dispenser-return", ("item", args.Used), ("dispenser", ent.Owner)), null);
        QueueDel(args.Used);
    }

    /// <summary>vg13 disposal dispenser MouseDropTo: a loose fitting within 2 tiles, dragged by someone next to it.</summary>
    private void OnDispenserDragDrop(Entity<VgPipeDispenserComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || Transform(args.Dragged).Anchored || !_fittings.IsFitting(args.Dragged, ent.Comp.Schematics))
            return;
        var at = Transform(ent).Coordinates;
        if (!_transform.InRange(Transform(args.User).Coordinates, at, 1.5f) ||
            !_transform.InRange(Transform(args.Dragged).Coordinates, at, 2.5f))
            return;
        args.Handled = true;
        QueueDel(args.Dragged);
    }

    #endregion

    #region RPD

    private void OnRpdUse(Entity<VgRpdComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    private VgPipeSchematic? Selected(VgRpdComponent rpd, VgPipeSchematicsPrototype list)
    {
        var parts = rpd.Selected.Split(':');
        return parts.Length == 2 ? Find(list, parts[0], parts[1]) : null;
    }

    private void OnRpdData(Entity<VgRpdComponent> ent, ref VgNanoDataEvent args)
    {
        if (List(ent.Comp.Schematics) is not { } list)
            return;
        var c = ent.Comp;
        var selected = Selected(c, list);
        args.Data = new
        {
            Selected = c.Selected,
            SelectedName = c.Selected switch
            {
                "eat" => "Eat pipes",
                "paint" => "Paint pipes",
                _ => selected?.Name ?? "",
            },
            Dirs = selected == null
                ? []
                : Dirs(selected.Shape).Select(d => new { Dir = d, Name = DirName(d), On = d == c.Dir }).ToList(),
            Colors = c.Selected == "paint"
                ? c.Colors.Select(kv => new { Name = kv.Key, Hex = kv.Value.ToHex(), On = kv.Key == c.Color }).ToList()
                : [],
            Categories = list.Categories.Select((cat, ci) => new
            {
                cat.Name,
                Items = cat.Schematics.Select((s, i) => new { s.Name, Key = $"{ci}:{i}", On = c.Selected == $"{ci}:{i}" })
                    .ToList(),
            }).ToList(),
        };
    }

    private void OnRpdAction(Entity<VgRpdComponent> ent, ref VgNanoActionEvent args)
    {
        var c = ent.Comp;
        switch (args.Action)
        {
            case "select" when args.TryGetString("key", out var key):
                if (key is "eat" or "paint")
                {
                    c.Selected = key;
                    break;
                }
                if (List(c.Schematics) is not { } list)
                    return;
                var parts = key.Split(':');
                if (parts.Length != 2 || Find(list, parts[0], parts[1]) is not { } s)
                    return;
                c.Selected = key;
                // vg13 keeps a schematic's dir; a dir the new one can't take falls back to its first.
                var dirs = Dirs(s.Shape);
                if (dirs.Length > 0 && !dirs.Contains(c.Dir))
                    c.Dir = dirs[0];
                break;
            case "dir" when args.TryGetString("dir", out var dirText) && int.TryParse(dirText, out var dir):
                c.Dir = dir;
                break;
            case "color" when args.TryGetString("color", out var color) && c.Colors.ContainsKey(color):
                c.Color = color;
                break;
        }
    }

    private void OnRpdAfterInteract(Entity<VgRpdComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;
        var c = ent.Comp;
        var user = args.User;
        var rpd = ent.Owner;

        if (c.Selected == "eat")
        {
            // vg13 decon_pipes: only loose fittings.
            if (args.Target is not { } fitting || Transform(fitting).Anchored || !_fittings.IsFitting(fitting, c.Schematics))
                return;
            args.Handled = true;
            _popup.Self(user, Loc.GetString("vg-rpd-eating"), null);
            _audio.PlayPvs(Click, rpd);
            _doAfter.Start(user, EatSeconds, fitting, () =>
            {
                if (!Exists(fitting) || Transform(fitting).Anchored)
                    return;
                _audio.PlayPvs(VgToolUseSystem.DeconstructSound, rpd);
                QueueDel(fitting);
            }, used: rpd);
            return;
        }

        if (c.Selected == "paint")
        {
            if (args.Target is not { } pipe || !TryComp<VgAtmosComponent>(pipe, out var colorComp) || !colorComp.Paintable)
                return;
            args.Handled = true;
            if (!c.Colors.TryGetValue(c.Color, out var color))
                return;
            _audio.PlayPvs(Click, rpd);
            _nets.Paint((pipe, colorComp), color);
            _popup.Visible(user, Loc.GetString("vg-rpd-paint", ("user", user), ("target", pipe), ("color", c.Color)),
                Loc.GetString("vg-rpd-paint-self", ("target", pipe), ("color", c.Color)), null);
            return;
        }

        if (List(c.Schematics) is not { } list || Selected(c, list) is not { } s)
            return;
        args.Handled = true;
        var at = TileCenter(args.ClickLocation);
        var dir = c.Dir;
        _popup.Self(user, Loc.GetString("vg-rpd-building"), null);
        _audio.PlayPvs(Click, user);
        _doAfter.Start(user, BuildSeconds, null, () =>
        {
            _audio.PlayPvs(VgToolUseSystem.DeconstructSound, user);
            Make(s, dir, at);
        }, used: rpd);
    }

    /// <summary>The middle of the tile <paramref name="coords"/> is on (vg13 RCD_GET_TURF).</summary>
    private EntityCoordinates TileCenter(EntityCoordinates coords)
    {
        if (_transform.GetGrid(coords) is { } grid && TryComp<MapGridComponent>(grid, out var gridComp))
            return _maps.GridTileToLocal(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, coords));
        var map = _transform.ToMapCoordinates(coords);
        var mapUid = _transform.GetMap(coords);
        var center = new System.Numerics.Vector2(MathF.Floor(map.Position.X) + 0.5f, MathF.Floor(map.Position.Y) + 0.5f);
        return mapUid is { } m ? new EntityCoordinates(m, center) : coords;
    }

    #endregion

    #region Fittings

    /// <summary>vg13 pipe_meter / pipe_gsensor attackby: a wrench fastens it where it lies.</summary>
    private void OnFittingInteractUsing(Entity<VgPipeFittingComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tools.Is(args.Used, "Anchoring"))
            return;
        args.Handled = true;
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp) ||
            ent.Comp.NeedsPipe && !OnPipe(grid, gridComp, xform.Coordinates))
        {
            _popup.Self(args.User, Loc.GetString("vg-pipe-fitting-needs-pipe"), null);
            return;
        }

        _tools.Sound(args.Used, args.User);
        var at = _maps.GridTileToLocal(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, xform.Coordinates));
        var made = Spawn(ent.Comp.Result, at);
        _popup.Self(args.User, Loc.GetString("vg-pipe-fitting-fastened", ("target", made)), null);
        QueueDel(ent);
    }

    private bool OnPipe(EntityUid grid, MapGridComponent gridComp, EntityCoordinates at)
    {
        foreach (var uid in _maps.GetAnchoredEntities(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, at)))
        {
            if (TryComp<VgAtmosComponent>(uid, out var atmos) && atmos.Pipe)
                return true;
        }
        return false;
    }

    /// <summary>vg13 meter attackby: a wrench unfastens it in 4 s.</summary>
    private void OnUnfastenInteractUsing(Entity<VgPipeUnfastenComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tools.Is(args.Used, "Anchoring"))
            return;
        args.Handled = true;
        var user = args.User;
        var target = ent.Owner;
        var item = ent.Comp.Item;
        _tools.Sound(args.Used, user);
        _popup.Self(user, Loc.GetString("vg-pipe-unfasten-start", ("target", target)), null);
        _tools.Use(user, args.Used, target, ent.Comp.Seconds, () => true, () =>
        {
            Spawn(item, Transform(target).Coordinates);
            _tools.Say(user, target, "vg-pipe-unfasten");
            QueueDel(target);
        });
    }

    #endregion
}
