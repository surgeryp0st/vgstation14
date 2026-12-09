using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Painting;

/// <summary>
///     One coat or stroke of paint (vg13 paint_overlay sub_overlays): a whole coat when <see cref="Mask"/> is null,
///     else a stroke shaped by a state of paint_masks.dmi, facing <see cref="Dir"/>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public partial record struct VgPaintLayer
{
    [DataField]
    public string? Mask;

    [DataField]
    public Direction Dir;

    [DataField]
    public Color Color;

    public VgPaintLayer(string? mask, Direction dir, Color color)
    {
        Mask = mask;
        Dir = dir;
        Color = color;
    }
}

/// <summary>
///     vg13 /datum/paint_overlay: the paint on a floor (on the tile's <c>VgPaintCoat</c>) or on a wall. Drawn by the
///     client's VgPaintVisualsSystem in the shape of the floor or wall under it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgPaintedComponent : Component
{
    /// <summary>
    ///     vg13 arbitrary_overlay_limit: past this many layers, a stroke covers the whole tile.
    /// </summary>
    public const int MaxLayers = 32;

    [DataField, AutoNetworkedField]
    public List<VgPaintLayer> Layers = new();

    /// <summary>
    ///     A floor's coat (drawn in the tile's shape) rather than a wall's (in the wall sprite's).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Floor;

    /// <summary>
    ///     vg13 nano_paint: the last whole coat was nano paint, which lights the tile up in <see cref="MainColor"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Nano;

    [DataField, AutoNetworkedField]
    public Color MainColor = Color.Black;

    /// <summary>
    ///     vg13 wet_time + wet_duration: till when the paint is wet enough to get on feet.
    /// </summary>
    [DataField]
    public TimeSpan WetUntil;

    [DataField]
    public Color WetColor = Color.White;

    /// <summary>vg13 wet_amount: how many footprints it's good for.</summary>
    [DataField]
    public int WetAmount = 3;

    /// <summary>vg13 blood_DNA: "wet paint", or the DNA of blood painted with.</summary>
    [DataField]
    public HashSet<string> Dna = new();
}

/// <summary>
///     The paint a brush or roller picked up from a container (vg13 painting_brush/paint_roller paint_color).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgPaintToolComponent : Component
{
    /// <summary>
    ///     The paint, with the mix's alpha; null when clean.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color? Color;

    [DataField, AutoNetworkedField]
    public VgPaintLight Light;

    /// <summary>vg13 blood_data: "wet paint", or the DNA of the blood it was dipped in.</summary>
    [DataField]
    public HashSet<string> Dna = new();

    /// <summary>vg13 painting_brush component: the names of the pigments on it, for the paintings it makes.</summary>
    [DataField, AutoNetworkedField]
    public List<string> Components = new();

    /// <summary>
    ///     A roller (vg13 /obj/item/paint_roller) paints floors in strokes; a brush (painting_brush) paints people and
    ///     writes on floors.
    /// </summary>
    [DataField]
    public bool Roller;

    /// <summary>vg13 stroke_state: the roller's stroke, a state of paint_masks.dmi.</summary>
    [DataField, AutoNetworkedField]
    public string Stroke = "border_roller";

    /// <summary>The overlay that shows the paint (painting_brush_overlay, paint_roller_overlay).</summary>
    [DataField]
    public string Overlay = "painting_brush_overlay";

    /// <summary>The in-hand overlay (brush_pigments, paint_roller_pigments).</summary>
    [DataField]
    public string InhandOverlay = "brush_pigments";
}

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/glass/metal_bucket: a metal or paint bucket, named after the colour of
///     its pigments and splotched with the paint it's handled with.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgPaintBucketComponent : Component
{
    /// <summary>vg13 name_base.</summary>
    [DataField(required: true)]
    public LocId NameBase;

    /// <summary>vg13 last_pigments: the colour it was last named after; the rim shows it.</summary>
    [DataField, AutoNetworkedField]
    public Color? Pigments;

    /// <summary>vg13 paint_inside: the colour of what's in it, or null when empty.</summary>
    [DataField, AutoNetworkedField]
    public Color? Inside;

    /// <summary>vg13 spots: the paint_spots1-4 splotches on the outside, in their colours.</summary>
    [DataField, AutoNetworkedField]
    public List<VgPaintSpot> Spots = new();

    /// <summary>vg13 icon_lid: the lid shown when it's closed.</summary>
    [DataField]
    public string Lid = "paint_cover";

    /// <summary>
    ///     A filled bucket's paint (vg13 metal_bucket/paint/filled paint_color), poured in on map init.
    /// </summary>
    [DataField]
    public Color? Fill;

    [DataField]
    public string FillReagent = VgPaint.Acrylic;

    /// <summary>vg13 filled/random: a colour picked from colors_all.</summary>
    [DataField]
    public bool RandomFill;
}

[DataDefinition, Serializable, NetSerializable]
public partial record struct VgPaintSpot
{
    [DataField]
    public int State;

    [DataField]
    public Color Color;

    public VgPaintSpot(int state, Color color)
    {
        State = state;
        Color = color;
    }
}

[Serializable, NetSerializable]
public enum VgPaintToolLayers : byte
{
    Paint,
    Glint,
}

[Serializable, NetSerializable]
public enum VgPaintBucketLayers : byte
{
    Pigments,
    Inside,
}
