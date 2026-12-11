using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Reactions;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos.Pipes;

/// <summary>vg13 /datum/pipeline: pipes joined end to end, one mixture of their summed volume.</summary>
public sealed class VgPipeline
{
    public readonly List<EntityUid> Members = new();
    public GasMixture Air = new();
    public VgPipeNet? Net;
    public float AlertPressure = float.MaxValue;
}

/// <summary>vg13 /datum/pipe_network: pipelines and device ports joined together, evened out every 2 s.</summary>
public sealed class VgPipeNet
{
    public readonly List<VgPipeline> Lines = new();
    public readonly List<(EntityUid Device, int Port)> Ports = new();
    public readonly List<GasMixture> Gases = new();
    public float Volume;

    /// <summary>vg13 update: something changed, so it evens out (and reacts) on the next tick.</summary>
    public bool Update = true;
}

/// <summary>
///     vg13's pipe networks (datum_pipeline.dm, datum_pipe_network.dm, controllers/subsystem/pipenet.dm). Anchored
///     <see cref="VgAtmosComponent"/>s connect to neighbours with a side facing back on the same layer; pipes make
///     pipelines, and pipelines and device ports make networks. Every 2 s the devices act
///     (<see cref="VgPipeProcessEvent"/>) and then each network that changed evens out all its mixtures. A grid's
///     networks are rebuilt the tick after anything on it is anchored, unanchored, turned or removed; a pipeline's air
///     is shared among its pipes by volume first and gathered again (vg13 temporarily_store_air).
/// </summary>
public sealed partial class VgPipeNetSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private TransformSystem _transform = default!;

    /// <summary>vg13 SSpipenet wait.</summary>
    public static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);

    private readonly HashSet<EntityUid> _dirtyGrids = new();
    private readonly Dictionary<EntityUid, VgPipeline> _lineOf = new();
    private readonly Dictionary<(EntityUid, int), VgPipeNet> _netOf = new();
    private readonly Dictionary<EntityUid, List<VgPipeNet>> _gridNets = new();

    /// <summary>A pipe's share of its old pipeline while its grid is rebuilt.</summary>
    private readonly Dictionary<EntityUid, GasMixture> _stored = new();

    private TimeSpan _nextProcess;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAtmosComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgAtmosComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgAtmosComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<VgAtmosComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<VgAtmosComponent, ComponentShutdown>(OnShutdown);
    }

    #region Events

    private void OnInit(Entity<VgAtmosComponent> ent, ref ComponentInit args)
    {
        if (ent.Comp.Pipe)
            return;
        var ports = VgPipes.Ports(ent.Comp.Shape, VgPipes.South).Length;
        ent.Comp.Air = new GasMixture[ports];
        for (var i = 0; i < ports; i++)
            ent.Comp.Air[i] = new GasMixture(ent.Comp.Volume) { Temperature = Atmospherics.T20C };
    }

    private void OnMapInit(Entity<VgAtmosComponent> ent, ref MapInitEvent args)
    {
        MarkDirty(ent);
    }

    private void OnAnchorChanged(Entity<VgAtmosComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
            Leave(ent);
        MarkDirty(ent);
    }

    private void OnMove(Entity<VgAtmosComponent> ent, ref MoveEvent args)
    {
        if (args.NewRotation.GetDir() != args.OldRotation.GetDir() && args.Component.Anchored)
            MarkDirty(ent);
    }

    private void OnShutdown(Entity<VgAtmosComponent> ent, ref ComponentShutdown args)
    {
        Leave(ent);
        MarkDirty(ent);
    }

    /// <summary>
    ///     vg13 pipe Destroy(): a pipe leaving its pipeline lets its share of the air out where it was; a device lets
    ///     out what is in its ports.
    /// </summary>
    private void Leave(Entity<VgAtmosComponent> ent)
    {
        if (!ent.Comp.Pipe)
        {
            if (_atmos.GetContainingMixture(ent.Owner, excite: true) is not { } room)
                return;
            foreach (var air in ent.Comp.Air)
            {
                _atmos.Merge(room, air);
                air.Clear();
            }
            return;
        }
        if (!_lineOf.TryGetValue(ent, out var line) || line.Air.Volume <= 0)
            return;
        var share = line.Air.RemoveVolume(ent.Comp.Volume);
        line.Air.Volume = Math.Max(0, line.Air.Volume - ent.Comp.Volume);
        line.Members.Remove(ent);
        _lineOf.Remove(ent);
        if (_atmos.GetContainingMixture(ent.Owner, excite: true) is { } tile)
            _atmos.Merge(tile, share);
    }

    /// <summary>Rebuild the networks of the grid <paramref name="uid"/> is on, next tick.</summary>
    public void MarkDirty(EntityUid uid)
    {
        if (Transform(uid).GridUid is { } grid)
            _dirtyGrids.Add(grid);
    }

    /// <summary>Rebuild a grid's networks now, to see what something just anchored connects to.</summary>
    public void RebuildNow(EntityUid grid)
    {
        _dirtyGrids.Remove(grid);
        Rebuild(grid);
    }

    #endregion

    #region Queries

    /// <summary>The world sides <paramref name="uid"/> connects on, in port order.</summary>
    public int[] Ports(EntityUid uid, VgAtmosComponent comp)
    {
        return VgPipes.Ports(comp.Shape, VgPipes.FromAngle(Transform(uid).LocalRotation));
    }

    /// <summary>The mixture of the pipeline a pipe is part of (vg13 pipe return_air()).</summary>
    /// <summary>vg13 RPD paint: a pipe takes a new colour, and the devices on it show it on their stubs.</summary>
    public void Paint(Entity<VgAtmosComponent> pipe, Color color)
    {
        pipe.Comp.Color = color;
        Dirty(pipe);
        MarkDirty(pipe);
    }

    public GasMixture? PipeAir(EntityUid pipe)
    {
        return _lineOf.TryGetValue(pipe, out var line) ? line.Air : null;
    }

    public VgPipeline? Line(EntityUid pipe) => _lineOf.GetValueOrDefault(pipe);

    /// <summary>The network on a device's port (vg13 network1, network2...).</summary>
    public VgPipeNet? Net(EntityUid device, int port) => _netOf.GetValueOrDefault((device, port));

    /// <summary>vg13 network.update = 1: the network on this port evens out on the next tick.</summary>
    public void Touch(EntityUid device, int port)
    {
        if (_netOf.TryGetValue((device, port), out var net))
            net.Update = true;
    }

    /// <summary>vg13 pipeline network.update = 1, for something that changed a pipe's air.</summary>
    public void TouchPipe(EntityUid pipe)
    {
        if (_lineOf.TryGetValue(pipe, out var line) && line.Net != null)
            line.Net.Update = true;
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_dirtyGrids.Count > 0)
        {
            foreach (var grid in _dirtyGrids.ToArray())
                Rebuild(grid);
            _dirtyGrids.Clear();
        }

        if (_timing.CurTime < _nextProcess)
            return;
        _nextProcess = _timing.CurTime + ProcessTime;

        // vg13 SSpipenet fire(): the machines, then the networks.
        var query = EntityQueryEnumerator<VgAtmosComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            // Pipes don't process, but heat-exchanging ones (vg13 pipe/simple/heat_exchanging process()).
            if (!xform.Anchored || comp.Pipe && !HasComp<VgHeatPipeComponent>(uid))
                continue;
            var ev = new VgPipeProcessEvent();
            RaiseLocalEvent(uid, ref ev);
        }

        foreach (var nets in _gridNets.Values)
        {
            foreach (var net in nets)
            {
                if (!net.Update)
                    continue;
                net.Update = false;
                Reconcile(net);
            }
        }
    }

    /// <summary>vg13 pipe_network reconcile_air(): every mixture made the same, after letting them react.</summary>
    private void Reconcile(VgPipeNet net)
    {
        if (net.Volume <= 0)
            return;
        var total = new GasMixture(net.Volume);
        foreach (var gas in net.Gases)
            _atmos.Merge(total, gas);
        if (_atmos.React(total, null) != ReactionResult.NoReaction)
            net.Update = true;
        foreach (var gas in net.Gases)
        {
            var volume = gas.Volume;
            gas.CopyFrom(total);
            gas.Multiply(volume / net.Volume);
            gas.Volume = volume;
        }
    }

    #region Building

    private void Rebuild(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp))
        {
            ForgetGrid(grid);
            return;
        }

        // vg13 temporarily_store_air(): each pipe keeps its share of its old pipeline.
        if (_gridNets.TryGetValue(grid, out var oldNets))
        {
            foreach (var net in oldNets)
            {
                foreach (var line in net.Lines)
                    StoreAir(line);
            }
        }
        ForgetGrid(grid);

        // Everything anchored on the grid, by tile.
        var members = new List<Entity<VgAtmosComponent>>();
        var byTile = new Dictionary<Vector2i, List<Entity<VgAtmosComponent>>>();
        var query = EntityQueryEnumerator<VgAtmosComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.GridUid != grid || !xform.Anchored)
                continue;
            members.Add((uid, comp));
            var tile = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates);
            if (!byTile.TryGetValue(tile, out var list))
                byTile[tile] = list = new List<Entity<VgAtmosComponent>>();
            list.Add((uid, comp));
        }

        // vg13 findConnecting(): a neighbour with a side facing back, on the same layer.
        var ports = new Dictionary<EntityUid, int[]>();
        var tiles = new Dictionary<EntityUid, Vector2i>();
        foreach (var (tile, list) in byTile)
        {
            foreach (var ent in list)
            {
                ports[ent] = Ports(ent, ent.Comp);
                tiles[ent] = tile;
            }
        }

        foreach (var ent in members)
        {
            var mine = ports[ent];
            ent.Comp.Links.Clear();
            var connected = 0;
            for (var i = 0; i < mine.Length; i++)
            {
                if (!byTile.TryGetValue(tiles[ent] + VgPipes.Offset(mine[i]), out var there))
                    continue;
                var back = VgPipes.Reverse(mine[i]);
                var layer = VgPipes.PortLayer(ent.Comp, i);
                foreach (var other in there)
                {
                    var theirs = Array.IndexOf(ports[other], back);
                    if (theirs < 0)
                        continue;
                    var otherLayer = VgPipes.PortLayer(other.Comp, theirs);
                    if (layer != 0 && otherLayer != 0 && layer != otherLayer ||
                        VgPipes.PortHe(ent.Comp, i) != VgPipes.PortHe(other.Comp, theirs))
                        continue;
                    ent.Comp.Links.Add((i, other));
                    connected |= mine[i];
                    // Only a port joining every layer takes more than one.
                    if (layer != 0)
                        break;
                }
            }

            var dirty = ent.Comp.Connected != connected;
            ent.Comp.Connected = connected;
            if (!ent.Comp.Pipe)
            {
                foreach (var (port, node) in ent.Comp.Links)
                {
                    var side = VgPipes.SideIndex(mine[port]);
                    var color = Comp<VgAtmosComponent>(node).Color;
                    if (ent.Comp.SideColors[side] == color)
                        continue;
                    ent.Comp.SideColors[side] = color;
                    dirty = true;
                }
            }
            if (dirty)
                Dirty(ent);
        }

        // Pipelines: pipes joined to pipes.
        foreach (var ent in members)
        {
            if (!ent.Comp.Pipe || _lineOf.ContainsKey(ent))
                continue;
            BuildLine(ent);
        }

        // Networks: pipelines and device ports joined together.
        var nets = new List<VgPipeNet>();
        foreach (var ent in members)
        {
            if (ent.Comp.Pipe)
            {
                var line = _lineOf[ent];
                if (line.Net == null)
                    nets.Add(BuildNet(line, null));
                continue;
            }
            for (var i = 0; i < ent.Comp.Air.Length; i++)
            {
                if (!_netOf.ContainsKey((ent, i)))
                    nets.Add(BuildNet(null, (ent, i)));
            }
        }
        _gridNets[grid] = nets;
        _stored.Clear();
    }

    private static bool SameLayer(VgAtmosComponent a, VgAtmosComponent b)
    {
        return a.Layer == b.Layer || a.AllLayers || b.AllLayers;
    }

    private void StoreAir(VgPipeline line)
    {
        foreach (var member in line.Members)
        {
            if (!TryComp<VgAtmosComponent>(member, out var comp) || line.Air.Volume <= 0)
                continue;
            var share = new GasMixture(comp.Volume);
            share.CopyFrom(line.Air);
            share.Multiply(comp.Volume / line.Air.Volume);
            share.Volume = comp.Volume;
            _stored[member] = share;
        }
    }

    private void ForgetGrid(EntityUid grid)
    {
        if (!_gridNets.Remove(grid, out var nets))
            return;
        foreach (var net in nets)
        {
            foreach (var line in net.Lines)
            {
                foreach (var member in line.Members)
                    _lineOf.Remove(member);
            }
            foreach (var port in net.Ports)
                _netOf.Remove(port);
        }
    }

    /// <summary>vg13 build_pipeline(): every pipe joined to this one, the air they kept gathered.</summary>
    private void BuildLine(Entity<VgAtmosComponent> start)
    {
        var line = new VgPipeline();
        var volume = 0f;
        var stack = new Stack<EntityUid>();
        stack.Push(start);
        _lineOf[start] = line;
        while (stack.Count > 0)
        {
            var uid = stack.Pop();
            var comp = Comp<VgAtmosComponent>(uid);
            line.Members.Add(uid);
            volume += comp.Volume;
            line.AlertPressure = Math.Min(line.AlertPressure, comp.AlertPressure);
            if (_stored.Remove(uid, out var kept))
                _atmos.Merge(line.Air, kept);
            foreach (var (_, next) in comp.Links)
            {
                if (_lineOf.ContainsKey(next) || !TryComp<VgAtmosComponent>(next, out var nextComp) || !nextComp.Pipe)
                    continue;
                _lineOf[next] = line;
                stack.Push(next);
            }
        }
        line.Air.Volume = volume;
    }

    /// <summary>vg13 build_network(): from a pipeline or a device port, everything joined to it.</summary>
    private VgPipeNet BuildNet(VgPipeline? startLine, (EntityUid, int)? startPort)
    {
        var net = new VgPipeNet();
        var lines = new Stack<VgPipeline>();
        var devicePorts = new Stack<(EntityUid Device, int Port)>();

        void AddLine(VgPipeline line)
        {
            if (line.Net != null)
                return;
            line.Net = net;
            net.Lines.Add(line);
            lines.Push(line);
        }

        void AddPort((EntityUid, int) port)
        {
            if (!_netOf.TryAdd(port, net))
                return;
            net.Ports.Add(port);
            devicePorts.Push(port);
        }

        if (startLine != null)
            AddLine(startLine);
        if (startPort is { } sp)
            AddPort(sp);

        while (lines.Count > 0 || devicePorts.Count > 0)
        {
            if (lines.Count > 0)
            {
                var line = lines.Pop();
                foreach (var member in line.Members)
                {
                    var comp = Comp<VgAtmosComponent>(member);
                    foreach (var (_, device) in comp.Links)
                    {
                        if (TryComp<VgAtmosComponent>(device, out var deviceComp) && !deviceComp.Pipe &&
                            PortTowards(deviceComp, member) is { } port)
                            AddPort((device, port));
                    }
                }
                continue;
            }

            var (dev, index) = devicePorts.Pop();
            var devComp = Comp<VgAtmosComponent>(dev);
            if (devComp.Groups is { } groups && index < groups.Length)
            {
                for (var other = 0; other < groups.Length; other++)
                {
                    if (other != index && groups[other] == groups[index])
                        AddPort((dev, other));
                }
            }
            foreach (var (p, neighbour) in devComp.Links)
            {
                if (p != index || !TryComp<VgAtmosComponent>(neighbour, out var neighbourComp))
                    continue;
                if (neighbourComp.Pipe)
                {
                    if (_lineOf.TryGetValue(neighbour, out var line))
                        AddLine(line);
                }
                else if (PortTowards(neighbourComp, dev) is { } back)
                {
                    AddPort((neighbour, back));
                }
            }
        }

        foreach (var line in net.Lines)
            net.Gases.Add(line.Air);
        foreach (var (device, port) in net.Ports)
        {
            var comp = Comp<VgAtmosComponent>(device);
            if (port < comp.Air.Length)
                net.Gases.Add(comp.Air[port]);
            if (port == 0 && comp.Extra != null)
                net.Gases.Add(comp.Extra);
        }
        net.Volume = net.Gases.Sum(g => g.Volume);
        return net;
    }

    private static int? PortTowards(VgAtmosComponent comp, EntityUid neighbour)
    {
        foreach (var (port, node) in comp.Links)
        {
            if (node == neighbour)
                return port;
        }
        return null;
    }

    /// <summary>What is connected to a device's port (vg13 node1, node2...).</summary>
    public EntityUid? Node(EntityUid uid, VgAtmosComponent comp, int port)
    {
        foreach (var (p, node) in comp.Links)
        {
            if (p == port)
                return node;
        }
        return null;
    }

    #endregion
}

/// <summary>Raised on an anchored atmos device every 2 s, before its networks even out (vg13 process()).</summary>
[ByRefEvent]
public record struct VgPipeProcessEvent;
