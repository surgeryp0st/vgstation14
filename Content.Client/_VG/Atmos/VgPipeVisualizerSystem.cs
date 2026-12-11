using System.Linq;
using System.Numerics;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared.SubFloor;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client._VG.Atmos;

/// <summary>
///     Draws vg13 pipes and the pipe stubs under atmos devices (atmospherics.dm update_icon, pipes.dm): a simple
///     pipe is "intact" when both ends connect and "exposed" with a stub on each side otherwise; a manifold is its
///     body and centre with a stub on each side; a device gets a stub on each of its sides, coloured as what it
///     connects to there, under its own sprite. A stub is pipe_intact where something connects and pipe_exposed where
///     not. Each piece is cut into one state per direction, so the sprite doesn't turn with the entity. Shifted
///     diagonally by piping layer. A loose one is drawn as vg13's fitting (pipe-item.dmi).
/// </summary>
public sealed partial class VgPipeVisualizerSystem : EntitySystem
{
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedSubFloorHideSystem _subFloor = default!;

    private static readonly ResPath Pipes = new("_VG/obj/atmospherics/pipes.rsi");
    private static readonly ResPath Fittings = new("_VG/obj/atmospherics/pipe_fittings.rsi");

    private const string BaseKey = "vgPipeBase";
    private const string CentreKey = "vgPipeCentre";
    private const string ItemKey = "vgPipeItem";
    private const string DeviceKey = "vgDevice";
    private static readonly string[] UnderKeys = ["vgUnder0", "vgUnder1", "vgUnder2", "vgUnder3", "vgUnder4"];
    private static readonly string[] OverKeys = ["vgOver0", "vgOver1", "vgOver2", "vgOver3", "vgOver4", "vgOver5"];
    private static readonly string[] StubKeys = ["vgPipeN", "vgPipeS", "vgPipeE", "vgPipeW"];
    private static readonly string[] DirNames = ["n", "s", "e", "w"];

    /// <summary>Layers hidden while the thing is loose, and whether each was visible.</summary>
    private readonly Dictionary<EntityUid, Dictionary<int, bool>> _hidden = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAtmosComponent, ComponentStartup>((uid, comp, _) => Update((uid, comp)));
        SubscribeLocalEvent<VgAtmosComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update((uid, comp)));
        SubscribeLocalEvent<VgAtmosComponent, AnchorStateChangedEvent>((uid, comp, _) => Update((uid, comp)));
        SubscribeLocalEvent<VgAtmosComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<VgAtmosComponent, ComponentShutdown>((uid, _, _) => _hidden.Remove(uid));
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        var grid = args.Entity.Comp;
        foreach (var change in args.Changes)
        {
            var anchored = _maps.GetAnchoredEntitiesEnumerator(args.Entity.Owner, grid, change.GridIndices);
            while (anchored.MoveNext(out var uid))
            {
                if (TryComp<VgAtmosComponent>(uid, out var comp))
                    Update((uid.Value, comp));
            }
        }
    }

    /// <summary>vg13 hide(): below the floor and the tile has one.</summary>
    private bool Covered(VgAtmosComponent comp, TransformComponent xform)
    {
        return comp.Pipe && comp.Hidden && xform.Anchored && xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var gridComp) &&
               _subFloor.HasFloorCover(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, xform.Coordinates));
    }

    private void OnMove(Entity<VgAtmosComponent> ent, ref MoveEvent args)
    {
        if (args.NewRotation.GetDir() != args.OldRotation.GetDir())
            Update(ent);
    }

    private int Layer(Entity<SpriteComponent> sprite, string key, ResPath rsi, bool top = false)
    {
        if (_sprite.LayerMapTryGet(sprite.AsNullable(), key, out var index, false))
            return index;
        // vg13 draws the stubs as underlays.
        index = _sprite.AddLayer(sprite.AsNullable(), new PrototypeLayerData { RsiPath = rsi.ToString(), Visible = false },
            top ? null : 0);
        _sprite.LayerMapSet(sprite.AsNullable(), key, index);
        return index;
    }

    private void Update(Entity<VgAtmosComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var spriteComp))
            return;
        var sprite = (ent.Owner, spriteComp);
        var comp = ent.Comp;
        var xform = Transform(ent);
        var dir = VgPipes.FromAngle(xform.LocalRotation);

        // Make every layer first: adding one under the others moves their indices.
        foreach (var key in StubKeys)
            Layer(sprite, key, Pipes);
        if (comp.Body)
        {
            Layer(sprite, BaseKey, Pipes, top: true);
            Layer(sprite, CentreKey, Pipes, top: true);
        }
        if (comp.Rsi != null)
        {
            var rsi = new ResPath(comp.Rsi);
            foreach (var key in UnderKeys)
                Layer(sprite, key, rsi, top: true);
            Layer(sprite, DeviceKey, rsi, top: true);
            foreach (var key in OverKeys)
                Layer(sprite, key, rsi, top: true);
        }
        Layer(sprite, ItemKey, Fittings, top: true);

        var stubs = new int[4];
        for (var i = 0; i < 4; i++)
            stubs[i] = Layer(sprite, StubKeys[i], Pipes);
        int? baseLayer = comp.Body ? Layer(sprite, BaseKey, Pipes) : null;
        int? centre = comp.Body ? Layer(sprite, CentreKey, Pipes) : null;
        var item = Layer(sprite, ItemKey, Fittings);

        if (!xform.Anchored && comp.Machine)
        {
            foreach (var stub in stubs)
                _sprite.LayerSetVisible(sprite, stub, false);
            return;
        }
        if (!xform.Anchored)
        {
            ShowLoose(sprite, item, dir, comp);
            return;
        }
        ShowFastened(sprite, item);
        _sprite.SetVisible(sprite, !Covered(comp, xform));

        var ports = VgPipes.Ports(comp.Shape, dir);
        var shown = 0;
        foreach (var side in ports)
            shown |= side;

        if (comp.Rsi != null)
            DrawDevice(sprite, comp, dir);
        // Heat-exchange pipes and layer pieces draw their own ends.
        if (comp.HeatExchange || comp.Pipe && !comp.Body)
            shown = 0;

        if (baseLayer is { } b && centre is { } c)
        {
            var whole = comp.Shape == VgAtmosShape.Simple && (comp.Connected & shown) == shown;
            var body = comp.Shape switch
            {
                VgAtmosShape.Simple => (whole ? "intact_" : "exposed_") + Name(dir),
                VgAtmosShape.Manifold => "manifold_" + Name(dir),
                VgAtmosShape.Fourway => "manifold4w",
                _ => "cap_" + Name(dir),
            };
            var middle = comp.Shape switch
            {
                VgAtmosShape.Manifold => "manifold_centre_" + Name(dir),
                VgAtmosShape.Fourway => "manifold4w_centre",
                _ => null,
            };
            _sprite.LayerSetRsi(sprite, b, Pipes, body);
            _sprite.LayerSetColor(sprite, b, comp.Color);
            _sprite.LayerSetVisible(sprite, b, true);
            _sprite.LayerSetVisible(sprite, c, middle != null);
            if (middle != null)
            {
                _sprite.LayerSetRsi(sprite, c, Pipes, middle);
                _sprite.LayerSetColor(sprite, c, comp.Color);
            }
            if (whole)
                shown = 0;
        }

        for (var i = 0; i < 4; i++)
        {
            var side = VgPipes.Cardinals[i];
            var visible = (shown & side) != 0;
            _sprite.LayerSetVisible(sprite, stubs[i], visible);
            if (!visible)
                continue;
            var connected = (comp.Connected & side) != 0;
            _sprite.LayerSetRsi(sprite, stubs[i], Pipes, (connected ? "con_" : "ex_") + DirNames[i]);
            _sprite.LayerSetColor(sprite, stubs[i], comp.Pipe || !connected ? comp.Color : comp.SideColors[i]);
        }

        // vg13's layer manifold and adapter icons are drawn at each layer already.
        var offset = comp.Shape is VgAtmosShape.LayerManifold or VgAtmosShape.LayerAdapter ? 0 : comp.Layer - VgPipes.DefaultLayer;
        _sprite.SetOffset(sprite, new Vector2(1, -1) * (offset * VgPipes.LayerOffset));
    }

    /// <summary>vg13 update_icon(): icon_state, overlays and underlays, each in the device's dir.</summary>
    private void DrawDevice(Entity<SpriteComponent> sprite, VgAtmosComponent comp, int dir)
    {
        var rsi = new ResPath(comp.Rsi!);
        void Set(string key, string? state)
        {
            var index = Layer(sprite, key, rsi);
            _sprite.LayerSetVisible(sprite.AsNullable(), index, !string.IsNullOrEmpty(state));
            if (string.IsNullOrEmpty(state))
                return;
            _sprite.LayerSetRsi(sprite.AsNullable(), index, rsi, DeviceState(rsi, state, dir));
            // A pipe's own icon takes its colour (vg13 heat glow, layer pieces).
            _sprite.LayerSetColor(sprite.AsNullable(), index, comp.Pipe ? comp.Color : Color.White);
        }

        // vg13 layer_adapter: "adapter_<piping_layer>".
        Set(DeviceKey, comp.Shape == VgAtmosShape.LayerAdapter ? $"adapter_{comp.Layer}" : comp.IconState);
        for (var i = 0; i < UnderKeys.Length; i++)
            Set(UnderKeys[i], i < comp.Underlays.Count ? comp.Underlays[i] : null);
        for (var i = 0; i < OverKeys.Length; i++)
            Set(OverKeys[i], i < comp.Overlays.Count ? comp.Overlays[i] : null);
    }

    /// <summary>A vg13 state in a dir (diagonals fall back to their vertical side), or the state itself if it has one direction.</summary>
    private string DeviceState(ResPath path, string state, int dir)
    {
        var rsi = _resources.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path).RSI;
        var named = $"{state}_{Name(dir)}";
        if (rsi.TryGetState(named, out _))
            return named;
        var cardinal = $"{state}_{Name((dir & (VgPipes.North | VgPipes.South)) is var v and not 0 ? v : dir)}";
        return rsi.TryGetState(cardinal, out _) ? cardinal : state;
    }

    private void ShowLoose(Entity<SpriteComponent> sprite, int item, int dir, VgAtmosComponent comp)
    {
        if (!_hidden.TryGetValue(sprite, out var hidden))
        {
            hidden = new Dictionary<int, bool>();
            var layers = sprite.Comp.AllLayers.Cast<SpriteComponent.Layer>().ToArray();
            for (var i = 0; i < layers.Length; i++)
            {
                if (i == item)
                    continue;
                hidden[i] = layers[i].Visible;
                _sprite.LayerSetVisible(sprite.AsNullable(), i, false);
            }
            _hidden[sprite] = hidden;
        }

        var state = FittingState(comp.ItemState, dir);
        _sprite.LayerSetRsi(sprite.AsNullable(), item, Fittings, state);
        _sprite.LayerSetColor(sprite.AsNullable(), item, comp.Paintable ? comp.Color : Color.White);
        _sprite.LayerSetVisible(sprite.AsNullable(), item, true);
        _sprite.SetVisible(sprite.AsNullable(), true);
        _sprite.SetOffset(sprite.AsNullable(), Vector2.Zero);
    }

    private void ShowFastened(Entity<SpriteComponent> sprite, int item)
    {
        _sprite.LayerSetVisible(sprite.AsNullable(), item, false);
        if (!_hidden.Remove(sprite, out var hidden))
            return;
        foreach (var (index, visible) in hidden)
            _sprite.LayerSetVisible(sprite.AsNullable(), index, visible);
    }

    /// <summary>The fitting's state for a dir: a straight pipe's item has only N and E, a 1-dir state has no suffix.</summary>
    private string FittingState(string state, int dir)
    {
        var rsi = _resources.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / Fittings).RSI;
        if (rsi.TryGetState(state, out _))
            return state;
        // A 4-direction fitting laid diagonally has no such state: its cardinal part.
        var named = $"{state}_{Name(dir)}";
        return rsi.TryGetState(named, out _) ? named : $"{state}_{Name(dir & (VgPipes.North | VgPipes.South))}";
    }

    private static string Name(int dir)
    {
        var s = "";
        if ((dir & VgPipes.North) != 0) s += "n";
        if ((dir & VgPipes.South) != 0) s += "s";
        if ((dir & VgPipes.East) != 0) s += "e";
        if ((dir & VgPipes.West) != 0) s += "w";
        return s == "" ? "s" : s;
    }
}
