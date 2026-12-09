using System.Numerics;
using System.Linq;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.Cosmetics;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Painting;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Crayon;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Painting;

/// <summary>
///     vg13 custom paintings (paintings_custom.dm, easel.dm, palette.dm, custom_painting_datum.dm): canvases painted on
///     in a painting window with a brush, pen, crayon or hair dye, hung on walls or put on easels; palettes that keep
///     colours to mix on the brush.
/// </summary>
public sealed class VgCanvasSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    private static readonly ProtoId<TagPrototype> SoapTag = "Soap";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly SoundSpecifier HangSound = new SoundPathSpecifier("/Audio/_VG/Items/deconstruct.ogg", AudioParams.Default.WithVolume(-6));
    private static readonly SoundSpecifier TakeSound = new SoundPathSpecifier("/Audio/_VG/Hallucination/thudswoosh.ogg", AudioParams.Default.WithVolume(-6));
    private static readonly SoundSpecifier ShatterSound = new SoundCollectionSpecifier("GlassBreak");

    /// <summary>vg13 crayons' shadeColour, by mainColour.</summary>
    private static readonly Dictionary<string, Color> CrayonShades = new()
    {
        ["#DA0000"] = Color.FromHex("#810C0C"),
        ["#FF9300"] = Color.FromHex("#A55403"),
        ["#FFF200"] = Color.FromHex("#886422"),
        ["#A8E61D"] = Color.FromHex("#61840F"),
        ["#00B7EF"] = Color.FromHex("#0082A8"),
        ["#DA00FF"] = Color.FromHex("#810CFF"),
        ["#222222"] = Color.FromHex("#000000"),
        ["#FFFFFF"] = Color.FromHex("#000000"),
    };

    /// <summary>A painter's work waiting on the three seconds it takes to put it down.</summary>
    private readonly Dictionary<(EntityUid Canvas, EntityUid User), PendingWork> _pending = new();

    private sealed record PendingWork(List<Color> Bitmap, List<Color> Nanomap, string Title, string Author, string Description);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCanvasComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgCanvasComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCanvasComponent, AfterInteractEvent>(OnCanvasAfterInteract);
        SubscribeLocalEvent<VgCanvasComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgCanvasComponent, VgCanvasWorkDoAfterEvent>(OnWork);
        SubscribeLocalEvent<VgCanvasComponent, VgCanvasSubmitDoAfterEvent>(OnSubmitDone);
        SubscribeLocalEvent<VgCanvasComponent, ComponentShutdown>(OnCanvasShutdown);
        SubscribeLocalEvent<VgCanvasComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgCanvasComponent, VgNanoActionEvent>(OnNanoAction);

        SubscribeLocalEvent<VgEaselComponent, InteractUsingEvent>(OnEaselInteractUsing);
        SubscribeLocalEvent<VgEaselComponent, EntityTerminatingEvent>(OnEaselTerminating);

        SubscribeLocalEvent<VgPaletteComponent, InteractUsingEvent>(OnPaletteInteractUsing);
        SubscribeLocalEvent<VgPaletteComponent, UseInHandEvent>(OnPaletteUseInHand);
        SubscribeLocalEvent<VgPaletteComponent, VgPaletteWashDoAfterEvent>(OnPaletteWashed);
        SubscribeLocalEvent<VgPaletteComponent, VgNanoDataEvent>(OnPaletteNanoData);
        SubscribeLocalEvent<VgPaletteComponent, VgNanoActionEvent>(OnPaletteNanoAction);
    }

    #region Canvas

    private void OnMapInit(Entity<VgCanvasComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Bitmap.Count != ent.Comp.Width * ent.Comp.Height || ent.Comp.Nanomap.Count != ent.Comp.Bitmap.Count)
            VgCanvas.Blank(ent.Comp);
        UpdateCanvas(ent);
    }

    /// <summary>vg13 update_painting(): the name and plaque, the glow.</summary>
    public void UpdateCanvas(Entity<VgCanvasComponent> ent)
    {
        var canvas = ent.Comp;
        string name, desc;
        if (VgCanvas.IsBlank(canvas))
        {
            name = Loc.GetString(canvas.BaseName);
            desc = Loc.GetString(canvas.BaseDesc);
        }
        else
        {
            var materials = VgCanvas.Materials(canvas.Components);
            name = canvas.Title != string.Empty ? canvas.Title : Loc.GetString("vg-canvas-untitled");
            if (canvas.Author != string.Empty)
                name += ", " + (materials != string.Empty ? materials + " " : string.Empty) + Loc.GetString("vg-canvas-by", ("author", canvas.Author));
            else if (materials != string.Empty)
                name += ", " + materials;
            desc = canvas.Description != string.Empty
                ? Loc.GetString("vg-canvas-plaque", ("text", canvas.Description))
                : Loc.GetString("vg-canvas-meaning");
        }

        if (canvas.Glass)
            desc += "\n" + Loc.GetString("vg-canvas-glass");

        _meta.SetEntityName(ent, name);
        _meta.SetEntityDescription(ent, desc);

        // vg13 luminosity = 2 * has_nano_paint, on the wall.
        if (canvas.Hung)
        {
            if (VgCanvas.Glows(canvas))
            {
                var light = _light.EnsureLight(ent);
                _light.SetRadius(ent, 2f, light);
                _light.SetEnergy(ent, 0.6f, light);
                _light.SetEnabled(ent, true, light);
            }
            else if (TryComp<PointLightComponent>(ent, out var light))
            {
                _light.SetEnabled(ent, false, light);
            }
        }

        Dirty(ent);
    }

    /// <summary>The same painting on another canvas (vg13 set_painting_data() between item and structure).</summary>
    private void CopyCanvas(VgCanvasComponent from, Entity<VgCanvasComponent> to)
    {
        var c = to.Comp;
        c.Width = from.Width;
        c.Height = from.Height;
        c.OffsetX = from.OffsetX;
        c.OffsetY = from.OffsetY;
        c.BaseColor = from.BaseColor;
        c.Bitmap = new List<Color>(from.Bitmap);
        c.Nanomap = new List<Color>(from.Nanomap);
        c.Title = from.Title;
        c.Author = from.Author;
        c.Description = from.Description;
        c.Components = new List<string>(from.Components);
        c.Framed = from.Framed;
        c.Glass = from.Glass;
        c.Base = from.Base;
        c.Frame = from.Frame;
        c.BaseName = from.BaseName;
        c.BaseDesc = from.BaseDesc;
        UpdateCanvas(to);
    }

    private Entity<VgCanvasComponent> Convert(Entity<VgCanvasComponent> ent, Robust.Shared.Map.EntityCoordinates coords)
    {
        var other = Spawn(ent.Comp.Other, coords);
        var comp = EnsureComp<VgCanvasComponent>(other);
        CopyCanvas(ent.Comp, (other, comp));
        QueueDel(ent);
        return (other, comp);
    }

    /// <summary>vg13 mounted frame do_build(): hung on the wall next to the user, drawn on it.</summary>
    private void OnCanvasAfterInteract(Entity<VgCanvasComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || ent.Comp.Hung || args.Target is not { } wall || !Mountable(wall))
            return;

        var user = args.User;
        var userXform = Transform(user);
        if (userXform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return;

        var tile = _maps.TileIndicesFor(grid, gridComp, userXform.Coordinates);
        var delta = _maps.TileIndicesFor(grid, gridComp, Transform(wall).Coordinates) - tile;
        if (Math.Abs(delta.X) + Math.Abs(delta.Y) != 1)
            return;

        args.Handled = true;
        _popup.Self(user, Loc.GetString("vg-canvas-hang", ("canvas", ent.Owner), ("wall", wall)), null);
        var hung = Convert(ent, _maps.GridTileToLocal(grid, gridComp, tile));
        hung.Comp.HangOffset = new Vector2(delta.X, delta.Y);
        Dirty(hung);
        _audio.PlayPvs(HangSound, hung);
    }

    private bool Mountable(EntityUid uid) =>
        EntityManager.ComponentFactory.TryGetRegistration("Wall", out var wall) && HasComp(uid, wall.Type)
        || _tags.HasTag(uid, WindowTag);

    /// <summary>vg13 /obj/structure/painting attack_hand(): taken off the wall or the easel.</summary>
    private void OnInteractHand(Entity<VgCanvasComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.Hung)
            return;

        args.Handled = true;
        var user = args.User;
        _popup.Self(user, Loc.GetString("vg-canvas-take", ("canvas", ent.Owner)), null);
        _audio.PlayPvs(TakeSound, ent);
        var item = Convert(ent, Transform(ent).Coordinates);
        _hands.TryPickupAnyHand(user, item);
    }

    private void OnCanvasShutdown(Entity<VgCanvasComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Easel is { } easel && TryComp<VgEaselComponent>(easel, out var comp) && comp.Canvas == ent.Owner)
        {
            comp.Canvas = null;
            Dirty(easel, comp);
        }
    }

    private void OnInteractUsing(Entity<VgCanvasComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        var used = args.Used;
        var canvas = ent.Comp;

        // Painting.
        if (Utensil(user, used) is { Palette.Count: > 0 } utensil)
        {
            args.Handled = true;
            if (canvas.Glass)
            {
                _popup.Self(user, Loc.GetString("vg-canvas-glass-stops-paint", ("canvas", ent.Owner)), null);
                return;
            }

            // What's in the hand is read each time the window's data is made (OnNanoData).
            _nano.Open(ent.Owner, user);
            return;
        }

        // Pouring.
        if (_solutions.TryGetDrainableSolution(used, out _, out var solution) && !_openable.IsClosed(used))
        {
            if (canvas.Glass || solution.Volume <= 0)
                return;

            args.Handled = true;
            _popup.Self(user, Loc.GetString(canvas.Hung ? "vg-canvas-splash" : "vg-canvas-pour", ("container", used), ("canvas", ent.Owner)), null);
            StartWork(ent, user, used, VgCanvasWork.Pour, TimeSpan.FromSeconds(1));
            return;
        }

        // Covering with a roller.
        if (TryComp<VgPaintToolComponent>(used, out var roller) && roller.Roller)
        {
            if (canvas.Glass)
                return;

            args.Handled = true;
            if (roller.Color == null)
            {
                if (!canvas.Hung)
                {
                    _popup.Self(user, Loc.GetString("vg-canvas-roller-empty"), null);
                    return;
                }

                _popup.Self(user, Loc.GetString("vg-canvas-roller-smear"), null);
            }
            else
            {
                _popup.Self(user, Loc.GetString("vg-canvas-roller-cover", ("canvas", ent.Owner), ("roller", used)), null);
            }

            StartWork(ent, user, used, VgCanvasWork.Roll, TimeSpan.FromSeconds(1));
            return;
        }

        // Cleaning.
        if (_tags.HasTag(used, SoapTag))
        {
            args.Handled = true;
            if (canvas.Glass)
            {
                _popup.Self(user, Loc.GetString("vg-canvas-glass-stops-clean", ("canvas", ent.Owner)), null);
                return;
            }

            _popup.Self(user, Loc.GetString("vg-canvas-clean-start", ("canvas", ent.Owner)), null);
            StartWork(ent, user, used, VgCanvasWork.Soap, TimeSpan.FromSeconds(2));
            return;
        }

        if (!TryComp<StackComponent>(used, out var stack))
        {
            // Unframing.
            if (canvas.Framed && _tool.HasQuality(used, "Prying"))
            {
                args.Handled = true;
                _popup.Self(user, Loc.GetString("vg-canvas-unframe-start", ("canvas", ent.Owner)), null);
                StartWork(ent, user, used, VgCanvasWork.Unframe, TimeSpan.FromSeconds(0.6));
                return;
            }

            // Taking the glass off.
            if (canvas.Glass && _tool.HasQuality(used, "Screwing"))
            {
                args.Handled = true;
                canvas.Glass = false;
                Spawn("SheetGlass1", Transform(user).Coordinates);
                _popup.Self(user, Loc.GetString("vg-canvas-unglass", ("canvas", ent.Owner)), null);
                UpdateCanvas(ent);
            }

            return;
        }

        // Framing.
        if (stack.StackTypeId == "WoodPlank" && !canvas.Framed)
        {
            args.Handled = true;
            if (!_stack.TryUse((used, stack), 1))
                return;
            canvas.Framed = true;
            _popup.Self(user, Loc.GetString("vg-canvas-frame", ("canvas", ent.Owner)), null);
            UpdateCanvas(ent);
            return;
        }

        // Covering with glass.
        if (stack.StackTypeId == "Glass" && !canvas.Glass)
        {
            args.Handled = true;
            if (!canvas.Framed)
            {
                _popup.Self(user, Loc.GetString("vg-canvas-glass-needs-frame", ("canvas", ent.Owner)), null);
                return;
            }

            if (!_stack.TryUse((used, stack), 1))
                return;
            canvas.Glass = true;
            _popup.Self(user, Loc.GetString("vg-canvas-glass-on", ("canvas", ent.Owner)), null);
            UpdateCanvas(ent);
        }
    }

    private void StartWork(Entity<VgCanvasComponent> ent, EntityUid user, EntityUid used, VgCanvasWork work, TimeSpan delay)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, delay, new VgCanvasWorkDoAfterEvent(work), ent, ent, used)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnWork(Entity<VgCanvasComponent> ent, ref VgCanvasWorkDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } used)
            return;

        args.Handled = true;
        var user = args.User;
        var canvas = ent.Comp;
        var area = canvas.Width * canvas.Height;
        var random = new System.Random(_random.Next());
        switch (args.Work)
        {
            case VgCanvasWork.Pour:
            {
                if (!_solutions.TryGetDrainableSolution(used, out var soln, out var solution))
                    return;

                var cleaning = VgPaint.CleaningPercent(solution);
                if (cleaning > 1)
                {
                    // Acetone or bleach.
                    VgCanvas.Blank(canvas);
                    _popup.Self(user, Loc.GetString("vg-canvas-wash", ("canvas", ent.Owner)), null);
                }
                else if (cleaning >= VgPaint.CleanerThreshold)
                {
                    // Water, or diluted cleaners.
                    if (canvas.Hung)
                    {
                        VgCanvas.Smear(canvas, area / 2, 1, random);
                        VgCanvas.Smear(canvas, area / 2, 2, random);
                    }
                    else
                    {
                        VgCanvas.Smear(canvas, area / 2, 3, random);
                    }

                    _popup.Self(user, Loc.GetString("vg-canvas-smear", ("canvas", ent.Owner)), null);
                }
                else
                {
                    if (VgPaint.PigmentColor(solution, _proto) is not { } color)
                    {
                        _popup.Self(user, Loc.GetString("vg-canvas-no-pigments", ("container", used)), null);
                        return;
                    }

                    canvas.Components = VgPaint.PigmentNames(solution, _proto);
                    VgCanvas.BucketFill(canvas, color.WithAlpha(1f), VgPaint.MaxLight(solution));
                }

                _audio.PlayPvs(VgPaintSystem.SloshSound, ent);
                _solutions.SplitSolution(soln.Value, 5);
                break;
            }
            case VgCanvasWork.Roll:
            {
                if (!TryComp<VgPaintToolComponent>(used, out var roller))
                    return;

                if (roller.Color is { } color)
                {
                    VgCanvas.BucketFill(canvas, color, roller.Light);
                }
                else
                {
                    VgCanvas.Smear(canvas, area / 2, 1, random);
                    _audio.PlayPvs(VgPaintSystem.MopSound, ent);
                }

                break;
            }
            case VgCanvasWork.Soap:
                VgCanvas.Blank(canvas);
                break;
            case VgCanvasWork.Unframe:
            {
                if (!canvas.Framed)
                    return;

                var coords = Transform(user).Coordinates;
                if (canvas.Glass)
                {
                    canvas.Glass = false;
                    if (canvas.Hung)
                    {
                        // vg13: the glass pops out and breaks.
                        _popup.Self(user, Loc.GetString("vg-canvas-glass-breaks", ("canvas", ent.Owner)), null);
                        _audio.PlayPvs(ShatterSound, ent);
                        Spawn("ShardGlass", coords);
                    }
                    else
                    {
                        _popup.Self(user, Loc.GetString("vg-canvas-glass-pops", ("canvas", ent.Owner)), null);
                        Spawn("SheetGlass1", coords);
                    }
                }

                canvas.Framed = false;
                Spawn("MaterialWoodPlank1", coords);
                _popup.Self(user, Loc.GetString("vg-canvas-unframe", ("canvas", ent.Owner)), null);
                break;
            }
        }

        UpdateCanvas(ent);
    }

    #endregion

    #region Painting window

    /// <summary>vg13 /datum/painting_utensil: what <paramref name="user"/> can paint with holding <paramref name="item"/>.</summary>
    public VgPaintUtensil? Utensil(EntityUid user, EntityUid item)
    {
        var utensil = new VgPaintUtensil();

        if (TryComp<VgPaintUtensilComponent>(item, out var pen))
        {
            utensil.MaxStrength = VgCanvas.PencilStrength;
            utensil.Palette.Add(new VgPaletteColor(pen.Color, VgPaintLight.None, new List<string>()));
            utensil.BaseColor = pen.Color;
            utensil.Components = new List<string> { pen.Component };
        }
        else if (TryComp<CrayonComponent>(item, out var crayon))
        {
            utensil.MaxStrength = VgCanvas.PencilStrength;
            utensil.Components = new List<string> { "crayon" };
            // Every crayon in a box held in the other hand.
            foreach (var held in _hands.EnumerateHeld(user))
            {
                if (!TryComp<StorageComponent>(held, out var box))
                    continue;
                foreach (var inBox in box.Container.ContainedEntities)
                {
                    if (TryComp<CrayonComponent>(inBox, out var boxed))
                        AddCrayon(utensil, boxed.Color);
                }
            }

            AddCrayon(utensil, crayon.Color);
            utensil.BaseColor = crayon.Color;
        }
        else if (TryComp<VgHairDyeComponent>(item, out var dye))
        {
            utensil.MaxStrength = VgCanvas.PencilStrength;
            utensil.Palette.Add(new VgPaletteColor(dye.Color, VgPaintLight.None, new List<string>()));
            utensil.BaseColor = dye.Color;
            utensil.Components = new List<string> { "hair dye" };
        }
        else if (TryComp<VgPaintToolComponent>(item, out var brush) && !brush.Roller)
        {
            utensil.Components = new List<string>(brush.Components);
            // A palette held in the other hand lends its colours.
            foreach (var held in _hands.EnumerateHeld(user))
            {
                if (TryComp<VgPaletteComponent>(held, out var palette))
                    utensil.Palette.AddRange(palette.Colors);
            }

            if (brush.Color is { } color)
            {
                if (!utensil.Palette.Any(p => VgCanvas.SameRgba(p.Color, color)))
                    utensil.Palette.Add(new VgPaletteColor(color, brush.Light, new List<string>(brush.Components)));
                utensil.BaseColor = color;
                utensil.Light = brush.Light;
            }
        }
        else
        {
            return null;
        }

        return utensil;
    }

    private static void AddCrayon(VgPaintUtensil utensil, Color main)
    {
        var shade = CrayonShades.TryGetValue(main.ToHexNoAlpha().ToUpperInvariant(), out var known)
            ? known
            : Color.InterpolateBetween(main, Color.Black, 0.4f);
        utensil.Palette.Add(new VgPaletteColor(main, VgPaintLight.None, new List<string>()));
        utensil.Palette.Add(new VgPaletteColor(shade, VgPaintLight.None, new List<string>()));
    }

    /// <summary>vg13 border colours of a paint's light in the palettes (nano_palette).</summary>
    private static string LightBorder(VgPaintLight light) => light switch
    {
        VgPaintLight.Full => "#FFFFFF",
        VgPaintLight.Limited => "#999999",
        _ => "#161616",
    };

    /// <summary>vg13 custom_painting_datum interact(): the canvas, and what the painter's hand holds to paint with.</summary>
    private void OnNanoData(Entity<VgCanvasComponent> ent, ref VgNanoDataEvent args)
    {
        var canvas = ent.Comp;
        var utensil = _hands.GetActiveItem(args.Actor) is { } held ? Utensil(args.Actor, held) : null;
        var palette = new List<Dictionary<string, object>>();
        var pick = 0;
        if (utensil != null)
        {
            for (var i = 0; i < utensil.Palette.Count; i++)
            {
                var entry = utensil.Palette[i];
                palette.Add(new Dictionary<string, object>
                {
                    ["color"] = entry.Color.ToHexNoAlpha(),
                    ["border"] = LightBorder(entry.Light),
                    ["light"] = (int) entry.Light,
                    ["text"] = entry.Color.ToHexNoAlpha() + entry.Light switch
                    {
                        VgPaintLight.Full => " " + Loc.GetString("vg-canvas-window-nano"),
                        VgPaintLight.Limited => " " + Loc.GetString("vg-canvas-window-nano-limited"),
                        _ => string.Empty,
                    },
                });
            }

            if (utensil.BaseColor is { } baseColor)
            {
                var found = utensil.Palette.FindIndex(p => VgCanvas.SameRgba(p.Color, baseColor));
                pick = Math.Max(0, found);
                // The brush's own light, as vg13's initCanvas() sets it.
                if (found >= 0)
                    palette[found]["light"] = (int) utensil.Light;
            }
        }

        var bitmap = canvas.Bitmap.Select(c => c.ToHexNoAlpha()).ToList();
        var nanomap = canvas.Nanomap.Select(c => c.ToHexNoAlpha()).ToList();
        var version = 17;
        foreach (var hex in bitmap.Concat(nanomap))
        {
            foreach (var ch in hex)
                version = unchecked(version * 31 + ch);
        }

        args.Data = new Dictionary<string, object>
        {
            ["width"] = canvas.Width,
            ["height"] = canvas.Height,
            ["bitmap"] = bitmap,
            ["nanomap"] = nanomap,
            ["version"] = version.ToString(),
            ["title"] = canvas.Title,
            ["author"] = canvas.Author,
            ["description"] = canvas.Description,
            ["palette"] = palette,
            ["pick"] = pick,
            ["minStrength"] = utensil?.MinStrength ?? 0f,
            ["maxStrength"] = utensil?.MaxStrength ?? 1f,
            ["canPaint"] = palette.Count > 0 && !canvas.Glass,
        };
    }

    private void OnNanoAction(Entity<VgCanvasComponent> ent, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "save":
                if (args.TryGetString("bitmap", out var bitmap) && args.TryGetString("nanomap", out var nanomap))
                {
                    args.TryGetString("title", out var title);
                    args.TryGetString("author", out var author);
                    args.TryGetString("description", out var description);
                    Submit(ent, args.Actor, ParseColors(bitmap), ParseColors(nanomap), title ?? string.Empty, author ?? string.Empty,
                        description ?? string.Empty);
                }
                break;
            case "newcolor" when args.TryGetInt("index", out var index):
                PickColor(args.Actor, index);
                break;
        }
    }

    private static List<Color> ParseColors(string text)
    {
        var list = new List<Color>();
        foreach (var part in text.Split(','))
        {
            // A bad pixel makes the whole thing the wrong length, and it's refused.
            if (!Color.TryFromHex(part.Trim(), out var color))
                return new List<Color>();
            list.Add(color);
        }

        return list;
    }

    /// <summary>vg13 Topic() save: three seconds' work, holding something to paint with.</summary>
    public void Submit(Entity<VgCanvasComponent> ent, EntityUid user, List<Color> bitmap, List<Color> nanomap, string title, string author,
        string description)
    {
        var size = ent.Comp.Width * ent.Comp.Height;
        if (bitmap.Count != size || nanomap.Count != size || ent.Comp.Glass)
            return;

        if (_hands.GetActiveItem(user) is not { } held || Utensil(user, held) is not { Palette.Count: > 0 })
        {
            _popup.Self(user, Loc.GetString("vg-canvas-need-utensil"), null);
            return;
        }

        _pending[(ent.Owner, user)] = new PendingWork(bitmap, nanomap, title, author, description);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(3), new VgCanvasSubmitDoAfterEvent(), ent, ent, held)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnSubmitDone(Entity<VgCanvasComponent> ent, ref VgCanvasSubmitDoAfterEvent args)
    {
        if (!_pending.Remove((ent.Owner, args.User), out var work) || args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        Paint(ent, args.User, work.Bitmap, work.Nanomap, work.Title, work.Author, work.Description);
        _audio.PlayPvs(VgPaintSystem.MopSound, args.User);
    }

    /// <summary>The painter's work goes on the canvas, sanitized.</summary>
    public void Paint(Entity<VgCanvasComponent> ent, EntityUid user, List<Color> bitmap, List<Color> nanomap, string title,
        string author, string description)
    {
        var canvas = ent.Comp;
        if (bitmap.Count != canvas.Width * canvas.Height || nanomap.Count != bitmap.Count)
            return;

        if (_hands.GetActiveItem(user) is { } held && Utensil(user, held) is { } utensil)
        {
            foreach (var component in utensil.Components)
            {
                if (!canvas.Components.Contains(component))
                    canvas.Components.Add(component);
            }
        }

        canvas.Bitmap = bitmap.Select(c => c.WithAlpha(1f)).ToList();
        canvas.Nanomap = nanomap.Select(c => c.WithAlpha(1f)).ToList();
        canvas.Title = Clip(title, VgCanvas.MaxName);
        canvas.Author = Clip(author, VgCanvas.MaxName);
        canvas.Description = Clip(description, VgCanvas.MaxDescription);
        UpdateCanvas(ent);
    }

    private static string Clip(string text, int length)
    {
        text = text.Trim().Replace("\n", " ");
        return text.Length > length ? text[..length] : text;
    }

    /// <summary>vg13 Topic() newcolor: the colour picked in the window goes on the brush.</summary>
    private void PickColor(EntityUid user, int index)
    {
        if (_hands.GetActiveItem(user) is not { } held || !TryComp<VgPaintToolComponent>(held, out var brush) || brush.Roller ||
            Utensil(user, held) is not { } utensil || index < 0 || index >= utensil.Palette.Count)
        {
            return;
        }

        var entry = utensil.Palette[index];
        brush.Color = entry.Color;
        brush.Light = entry.Light;
        if (entry.Components.Count > 0)
            brush.Components = new List<string>(entry.Components);
        Dirty(held, brush);
    }

    #endregion

    #region Easel

    /// <summary>vg13 easel attackby(): a canvas rests on it.</summary>
    private void OnEaselInteractUsing(Entity<VgEaselComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Canvas != null || !TryComp<VgCanvasComponent>(args.Used, out var item) || item.Hung)
            return;

        args.Handled = true;
        var user = args.User;
        if (!_hands.TryDrop(user, args.Used, checkActionBlocker: false))
            return;

        var canvas = Convert((args.Used, item), Transform(ent).Coordinates);
        canvas.Comp.Easel = ent.Owner;
        Dirty(canvas);
        ent.Comp.Canvas = canvas.Owner;
        Dirty(ent);
        _popup.Self(user, Loc.GetString("vg-easel-attach", ("canvas", canvas.Owner), ("easel", ent.Owner)), null);
        _audio.PlayPvs(HangSound, ent);
    }

    /// <summary>vg13 easel Destroy() and wrenching: the canvas comes off as an item.</summary>
    private void OnEaselTerminating(Entity<VgEaselComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Canvas is not { } canvas || TerminatingOrDeleted(canvas) || !TryComp<VgCanvasComponent>(canvas, out var comp))
            return;

        comp.Easel = null;
        Convert((canvas, comp), Transform(ent).Coordinates);
    }

    #endregion

    #region Palette

    /// <summary>vg13 palette attackby(): a utensil's colour goes on the palette.</summary>
    private void OnPaletteInteractUsing(Entity<VgPaletteComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || Utensil(args.User, args.Used) is not { BaseColor: { } color } utensil)
            return;

        args.Handled = true;
        ent.Comp.Colors.Add(new VgPaletteColor(color, utensil.Light, new List<string>(utensil.Components)));
        Dirty(ent);
        _popup.Self(args.User, Loc.GetString("vg-palette-add", ("palette", ent.Owner)), null);
    }

    private void OnPaletteUseInHand(Entity<VgPaletteComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = _nano.Open(ent.Owner, args.User);
    }

    private Entity<VgPaintToolComponent>? HeldBrush(EntityUid user)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (TryComp<VgPaintToolComponent>(held, out var tool) && !tool.Roller)
                return (held, tool);
        }

        return null;
    }

    /// <summary>vg13 palette ui_interact(): each colour with its light as a border.</summary>
    private void OnPaletteNanoData(Entity<VgPaletteComponent> ent, ref VgNanoDataEvent args)
    {
        var colours = new List<Dictionary<string, object>>();
        for (var i = 0; i < ent.Comp.Colors.Count; i++)
        {
            var entry = ent.Comp.Colors[i];
            colours.Add(new Dictionary<string, object>
            {
                ["tag"] = i,
                ["base_color"] = entry.Color.ToHexNoAlpha(),
                ["nano_paint"] = LightBorder(entry.Light),
            });
        }

        args.Data = new Dictionary<string, object> { ["paint_colours"] = colours };
    }

    /// <summary>vg13 palette Topic().</summary>
    private void OnPaletteNanoAction(Entity<VgPaletteComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action == "wash_pencil")
        {
            PaletteWash(ent, args.Actor);
            return;
        }

        if (args.Action != "colour" || !args.TryGetInt("colour", out var index) || !args.TryGetString("act", out var act))
            return;

        switch (act)
        {
            case "apply":
                PaletteApply(ent, args.Actor, index, args.TryGetFloat("strength", out var strength) ? strength : 0.5f);
                break;
            case "duplicate":
                PaletteDuplicate(ent, index);
                break;
            case "delete":
                PaletteDelete(ent, index);
                break;
        }
    }

    /// <summary>
    ///     vg13 palette Topic() apply: the colour on a clean brush, or mixed with the brush's (RYB, or additive when
    ///     nano paint is in it), both taking the mix.
    /// </summary>
    public void PaletteApply(Entity<VgPaletteComponent> ent, EntityUid user, int index, float strengthArg)
    {
        if (index < 0 || index >= ent.Comp.Colors.Count)
            return;
        if (HeldBrush(user) is not { } brush)
        {
            _popup.Self(user, Loc.GetString("vg-palette-need-brush", ("palette", ent.Owner)), null);
            return;
        }

        var entry = ent.Comp.Colors[index];
        if (brush.Comp.Color is not { } brushColor)
        {
            brush.Comp.Color = entry.Color;
            brush.Comp.Light = entry.Light;
            brush.Comp.Components = new List<string>(entry.Components);
            _popup.Self(user, Loc.GetString("vg-palette-apply", ("brush", brush.Owner)), null);
        }
        else
        {
            var strength = Math.Clamp(strengthArg, 0f, 1f);
            foreach (var component in entry.Components)
            {
                if (!brush.Comp.Components.Contains(component))
                    brush.Comp.Components.Add(component);
            }

            Color mixed;
            VgPaintLight light;
            if (entry.Light == VgPaintLight.Full || brush.Comp.Light == VgPaintLight.Full)
            {
                mixed = VgPaint.AddRgb(entry.Color, brushColor, strength);
                light = VgPaintLight.Full;
            }
            else
            {
                mixed = Content.Shared._VG.Cleaning.VgRyb.Blend(brushColor, entry.Color, strength);
                light = entry.Light == VgPaintLight.Limited && brush.Comp.Light == VgPaintLight.Limited
                    ? VgPaintLight.Limited
                    : VgPaintLight.None;
            }

            // vg13 keeps the palette colour's own light unless nano paint got in it.
            entry = new VgPaletteColor(mixed, light == VgPaintLight.Full ? light : entry.Light, new List<string>(brush.Comp.Components));
            ent.Comp.Colors[index] = entry;
            brush.Comp.Color = mixed;
            brush.Comp.Light = light;
            _popup.Self(user, Loc.GetString("vg-palette-mix"), null);
        }

        Dirty(brush);
        Dirty(ent);
    }

    private void PaletteDuplicate(Entity<VgPaletteComponent> ent, int index)
    {
        if (index < 0 || index >= ent.Comp.Colors.Count)
            return;

        var entry = ent.Comp.Colors[index];
        ent.Comp.Colors.Add(entry with { Components = new List<string>(entry.Components) });
        Dirty(ent);
    }

    private void PaletteDelete(Entity<VgPaletteComponent> ent, int index)
    {
        if (index < 0 || index >= ent.Comp.Colors.Count)
            return;

        ent.Comp.Colors.RemoveAt(index);
        Dirty(ent);
    }

    /// <summary>vg13 palette Topic() wash_pencil: a second to clean the brush.</summary>
    private void PaletteWash(Entity<VgPaletteComponent> ent, EntityUid user)
    {
        if (HeldBrush(user) is not { } brush)
            return;

        _popup.Self(user, Loc.GetString("vg-palette-wash-start", ("brush", brush.Owner)), null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(1), new VgPaletteWashDoAfterEvent(), ent, ent, brush)
        {
            BreakOnMove = true,
        });
    }

    private void OnPaletteWashed(Entity<VgPaletteComponent> ent, ref VgPaletteWashDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } used || !TryComp<VgPaintToolComponent>(used, out var brush))
            return;

        args.Handled = true;
        brush.Color = null;
        brush.Light = VgPaintLight.None;
        brush.Components.Clear();
        Dirty(used, brush);
        _popup.Self(args.User, Loc.GetString("vg-palette-wash-done", ("brush", used)), null);
    }

    #endregion
}
