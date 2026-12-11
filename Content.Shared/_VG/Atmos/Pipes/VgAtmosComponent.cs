using System.Linq;
using Content.Shared.Atmos;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos.Pipes;

/// <summary>
///     vg13 /obj/machinery/atmospherics: a pipe or atmos device on vg13's pipe networks (VgPipeNetSystem). Its entity
///     rotation is its vg13 dir (8 ways), from which <see cref="Shape"/> gives the sides it connects on; it connects to
///     a neighbour with a side facing back on the same piping layer.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgAtmosComponent : Component
{
    [DataField]
    public VgAtmosShape Shape = VgAtmosShape.Simple;

    /// <summary>A pipe: it joins the pipeline of the pipes it touches. Otherwise a device with a mixture a port.</summary>
    [DataField]
    public bool Pipe = true;

    /// <summary>vg13 volume (a pipe's share of its pipeline) or starting_volume (each port of a device), litres.</summary>
    [DataField]
    public float Volume = 70f;

    /// <summary>vg13 alert_pressure: a pipe bursts above it.</summary>
    [DataField]
    public float AlertPressure = 80 * Atmospherics.OneAtmosphere;

    /// <summary>vg13 piping_layer, 1 to 5 (3 the middle); pipes connect only on the same layer.</summary>
    [DataField, AutoNetworkedField]
    public int Layer = VgPipes.DefaultLayer;

    /// <summary>vg13 ALL_LAYER: connects on any layer.</summary>
    [DataField]
    public bool AllLayers;

    /// <summary>vg13 PIPE_TYPE_HE: a heat-exchanging pipe, joining only other heat-exchanging ports.</summary>
    [DataField]
    public bool HeatExchange;

    /// <summary>vg13 color (pipes) or default_colour.</summary>
    [DataField, AutoNetworkedField]
    public Color Color = VgPipes.Grey;

    /// <summary>Whether the colour can be changed (vg13 can_be_coloured).</summary>
    [DataField]
    public bool Paintable = true;

    /// <summary>The world sides (vg13 dir bits) that have something connected, for drawing.</summary>
    [AutoNetworkedField, ViewVariables]
    public int Connected;

    /// <summary>A device's pipe stub colour on each side (N, S, E, W): what it connects to there (vg13 node_color_for).</summary>
    [AutoNetworkedField, ViewVariables]
    public Color[] SideColors = [VgPipes.Grey, VgPipes.Grey, VgPipes.Grey, VgPipes.Grey];

    /// <summary>vg13 level LEVEL_BELOW_FLOOR: hidden, and out of reach, while a floor tile covers it.</summary>
    [DataField, AutoNetworkedField]
    public bool Hidden = true;

    /// <summary>
    ///     A machine with its own sprite and its own way of being bolted down (a circulator, a cryo cell, a tank): not
    ///     wrenched or carried as a pipe fitting; only its pipe stubs are drawn here, while bolted.
    /// </summary>
    [DataField]
    public bool Machine;

    /// <summary>Drawn as a vg13 pipe or endcap by VgPipeVisualizerSystem; a device draws its own body.</summary>
    [DataField]
    public bool Body;

    /// <summary>A device's vg13 icon, cut into one state per direction (Tools/_VG/atmos/gen_pipe_sprites.py).</summary>
    [DataField]
    public string? Rsi;

    /// <summary>A device's vg13 icon_state, overlays and underlays (drawn as "state_dir"), set by its system.</summary>
    [DataField, AutoNetworkedField]
    public string IconState = "";

    [DataField, AutoNetworkedField]
    public List<string> Overlays = new();

    [DataField, AutoNetworkedField]
    public List<string> Underlays = new();

    /// <summary>The vg13 pipe-item state a loose one is drawn with (pipe_fittings.rsi, cut by direction).</summary>
    [DataField]
    public string ItemState = "simple";

    /// <summary>Server: what each port is connected to (vg13 node1, node2...; a layer manifold's front has several).</summary>
    [ViewVariables]
    public List<(int Port, EntityUid Node)> Links = new();

    /// <summary>
    ///     Server: ports in the same group are one network (an open valve's two sides; a switching valve's joined pair).
    ///     Null: each port its own.
    /// </summary>
    [ViewVariables]
    public int[]? Groups;

    /// <summary>Server: a portable's air on port 0's network (vg13 connector return_network_air()).</summary>
    [ViewVariables]
    public GasMixture? Extra;

    /// <summary>Server: a device's mixture at each port (vg13 air_contents, air1, air2, air3).</summary>
    [ViewVariables]
    public GasMixture[] Air = [];
}

/// <summary>vg13's port layouts.</summary>
public enum VgAtmosShape : byte
{
    /// <summary>A simple pipe: straight along a cardinal dir, or bent joining a diagonal's two sides.</summary>
    Simple,
    /// <summary>A manifold: every side but its dir.</summary>
    Manifold,
    /// <summary>A 4-way manifold.</summary>
    Fourway,
    /// <summary>vg13 unary: one port, its dir (caps, vents, connectors, injectors).</summary>
    Unary,
    /// <summary>vg13 binary: port 1 behind (turn(dir, 180)), port 2 its dir (pumps, valves, gates).</summary>
    Binary,
    /// <summary>vg13 trinary: port 1 behind, port 2 to its right (turn(dir, -90)), port 3 its dir (filters, mixers).</summary>
    Trinary,
    /// <summary>vg13 heat-exchange junction: a normal port behind, a heat-exchanging one its dir.</summary>
    Junction,
    /// <summary>vg13 trinary IS_MIRROR: ports 1 and 3 swapped.</summary>
    TrinaryMirrored,
    /// <summary>vg13 pipe/layer_manifold: its dir joins every layer, behind it the middle one.</summary>
    LayerManifold,
    /// <summary>vg13 pipe/layer_adapter: its dir on the middle layer, behind it its own.</summary>
    LayerAdapter,
}

[Serializable, NetSerializable]
public enum VgPipeVisualLayers : byte
{
    Base,
}

/// <summary>vg13 directions and pipe constants.</summary>
public static class VgPipes
{
    public const int North = 1, South = 2, East = 4, West = 8;
    public const int DefaultLayer = 3, MinLayer = 1, MaxLayer = 5;

    /// <summary>vg13 PIPING_LAYER_P_X / P_Y: each layer up moves a pipe 5 px right and 5 px down.</summary>
    public const float LayerOffset = 5f / 32f;

    public static readonly Color Grey = Color.FromHex("#B4B4B4");

    public static readonly int[] Cardinals = [North, South, East, West];

    public static int Reverse(int dir) => ((dir & (North | South)) != 0 ? (dir ^ (North | South)) & (North | South) : 0)
                                         | ((dir & (East | West)) != 0 ? (dir ^ (East | West)) & (East | West) : 0);

    /// <summary>vg13 turn(dir, 90): a quarter turn anticlockwise.</summary>
    public static int TurnLeft(int dir) => dir switch { North => West, West => South, South => East, East => North, _ => dir };

    /// <summary>vg13 turn(dir, -90): a quarter turn clockwise.</summary>
    public static int TurnRight(int dir) => dir switch { North => East, East => South, South => West, West => North, _ => dir };

    /// <summary>The vg13 dir an entity rotation stands for (0 is south, anticlockwise, as SS14's directions).</summary>
    public static int FromAngle(Angle rotation) => rotation.GetDir() switch
    {
        Direction.North => North,
        Direction.South => South,
        Direction.East => East,
        Direction.West => West,
        Direction.NorthEast => North | East,
        Direction.NorthWest => North | West,
        Direction.SouthEast => South | East,
        Direction.SouthWest => South | West,
        _ => South,
    };

    /// <summary>A cardinal's index in N, S, E, W order.</summary>
    public static int SideIndex(int dir) => dir switch { North => 0, South => 1, East => 2, _ => 3 };

    /// <summary>Whether a port is heat-exchanging (vg13 getNodeType(dir) == PIPE_TYPE_HE).</summary>
    public static bool PortHe(VgAtmosComponent comp, int port)
    {
        return comp.Shape == VgAtmosShape.Junction ? port == 1 : comp.HeatExchange;
    }

    /// <summary>The piping layer a port connects on (vg13 get_layer_of_dir), or 0 for any layer.</summary>
    public static int PortLayer(VgAtmosComponent comp, int port)
    {
        return comp.Shape switch
        {
            VgAtmosShape.LayerManifold => port == 0 ? 0 : DefaultLayer,
            VgAtmosShape.LayerAdapter => port == 0 ? DefaultLayer : comp.Layer,
            _ => comp.AllLayers ? 0 : comp.Layer,
        };
    }

    public static Angle ToAngle(int dir) => ToDirection(dir).ToAngle();

    public static Direction ToDirection(int dir) => dir switch
    {
        North => Direction.North,
        East => Direction.East,
        West => Direction.West,
        North | East => Direction.NorthEast,
        North | West => Direction.NorthWest,
        South | East => Direction.SouthEast,
        South | West => Direction.SouthWest,
        _ => Direction.South,
    };

    public static Vector2i Offset(int dir) => new(((dir & East) != 0 ? 1 : 0) - ((dir & West) != 0 ? 1 : 0),
        ((dir & North) != 0 ? 1 : 0) - ((dir & South) != 0 ? 1 : 0));

    /// <summary>The world sides a shape connects on with this dir, in vg13's port order (node1, node2, ...).</summary>
    public static int[] Ports(VgAtmosShape shape, int dir)
    {
        var cardinal = dir is North or South or East or West ? dir : South;
        switch (shape)
        {
            case VgAtmosShape.Simple:
                if (dir is North or South)
                    return [North, South];
                if (dir is East or West)
                    return [East, West];
                return [dir & (North | South), dir & (East | West)];
            case VgAtmosShape.Manifold:
                return Cardinals.Where(d => d != cardinal).ToArray();
            case VgAtmosShape.Fourway:
                return Cardinals;
            case VgAtmosShape.Unary:
                return [cardinal];
            case VgAtmosShape.Binary:
            case VgAtmosShape.Junction:
                return [Reverse(cardinal), cardinal];
            case VgAtmosShape.LayerManifold:
            case VgAtmosShape.LayerAdapter:
                return [cardinal, Reverse(cardinal)];
            case VgAtmosShape.Trinary:
                return [Reverse(cardinal), TurnRight(cardinal), cardinal];
            case VgAtmosShape.TrinaryMirrored:
                return [cardinal, TurnRight(cardinal), Reverse(cardinal)];
            default:
                return [];
        }
    }
}
