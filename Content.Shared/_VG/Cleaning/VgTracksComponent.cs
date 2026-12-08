using Content.Shared._VG.Slip;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Cleaning;

/// <summary>
///     vg13 /obj/effect/decal/cleanable/blood/tracks: footprints or wheel tracks on one tile, a mark for each way they
///     came in and went out, each in the colour of what made it. One per tile and kind (vg13 AddTracks()).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgTracksComponent : Component
{
    /// <summary>
    ///     vg13 coming_state: the mark for tracks coming in, drawn facing the way they came.
    /// </summary>
    [DataField(required: true)]
    public string ComingState = "human1";

    /// <summary>
    ///     vg13 going_state: the mark for tracks going out, drawn facing the way they went; the coming mark if none
    ///     (wheels).
    /// </summary>
    [DataField]
    public string? GoingState = "human2";

    /// <summary>
    ///     vg13 setdirs: the colour of the latest track each way, coming north, south, east, west, then going north,
    ///     south, east, west (<see cref="Index"/>). Transparent where there is none.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color[] Tracks = new Color[8];

    /// <summary>
    ///     The slot in <see cref="Tracks"/> for coming in from (or going out to) <paramref name="dir"/>.
    /// </summary>
    public static int Index(Direction dir, bool going)
    {
        var slot = dir switch
        {
            Direction.North => 0,
            Direction.South => 1,
            Direction.East => 2,
            _ => 3,
        };
        return going ? slot + 4 : slot;
    }

    /// <summary>
    ///     The way a slot of <see cref="Tracks"/> faces.
    /// </summary>
    public static Direction Facing(int index)
    {
        return (index % 4) switch
        {
            0 => Direction.North,
            1 => Direction.South,
            2 => Direction.East,
            _ => Direction.West,
        };
    }
}

/// <summary>
///     vg13 shoes track_blood/blood_color, or a barefoot human's track_blood/feet_blood_color: blood (or vomit) on the
///     feet, leaving footprints for <see cref="Steps"/> more steps. On the shoes if there are some, otherwise on the mob.
/// </summary>
[RegisterComponent]
public sealed partial class VgTrackBloodComponent : Component
{
    /// <summary>
    ///     vg13 track_blood: footprints left to make.
    /// </summary>
    [ViewVariables]
    public int Steps;

    /// <summary>
    ///     vg13 blood_color: what the footprints are drawn in (a mix of every colour stepped in).
    /// </summary>
    [ViewVariables]
    public Color Color;

    /// <summary>
    ///     vg13 blood_DNA on the shoes or feet_blood_DNA.
    /// </summary>
    [ViewVariables]
    public HashSet<string> Dna = new();
}

/// <summary>
///     vg13 /obj/effect/overlay/puddle: a wet (or lubed) floor, slippery until it dries (vg13 lifespan). Slips by
///     its <see cref="VgSlipComponent"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgWetFloorComponent : Component
{
    /// <summary>
    ///     When it dries.
    /// </summary>
    [ViewVariables]
    public TimeSpan DriesAt;
}

/// <summary>
///     vg13 shoes footprint_type: the footprints these shoes leave (magboots, clown shoes, boots, vox shoes). Shoes
///     without it leave human footprints.
/// </summary>
[RegisterComponent]
public sealed partial class VgFootprintsComponent : Component
{
    [DataField(required: true)]
    public Robust.Shared.Prototypes.EntProtoId Tracks;
}

/// <summary>
///     vg13 /obj/effect/decal/cleanable/vomit/active dry_state: fresh vomit, a small pool you can scoop up, that dries
///     after a while into dry vomit (its sprite's <c>_dry</c> state, nothing left to track or scoop).
/// </summary>
[RegisterComponent]
public sealed partial class VgDryingComponent : Component
{
    /// <summary>
    ///     vg13 dry_state = rand(50, 80) process ticks of 2 seconds.
    /// </summary>
    [DataField]
    public TimeSpan MinTime = TimeSpan.FromSeconds(100);

    [DataField]
    public TimeSpan MaxTime = TimeSpan.FromSeconds(160);

    /// <summary>
    ///     The name once dry.
    /// </summary>
    [DataField(required: true)]
    public LocId DryName;

    [ViewVariables]
    public TimeSpan DriesAt;
}

/// <summary>
///     vg13 /obj/effect/decal/cleanable/liquid_fuel: fuel on the floor, in its <c>fuel</c> solution, which a fire on
///     the tile burns (VgFireSystem) and which runs into the tiles next to it when spilled.
/// </summary>
[RegisterComponent]
public sealed partial class VgLiquidFuelComponent : Component;

/// <summary>
///     vg13 turf had_blood, on a grid: the tiles blood was ever splashed on, which luminol shows.
/// </summary>
[RegisterComponent]
public sealed partial class VgFloorHistoryComponent : Component
{
    [DataField]
    public HashSet<Vector2i> HadBlood = new();
}
