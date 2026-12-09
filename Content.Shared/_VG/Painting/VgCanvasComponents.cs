using System.Numerics;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Painting;

/// <summary>
///     vg13 /datum/custom_painting on a canvas (paintings_custom.dm): a small bitmap of colours, its glowing nano-paint
///     twin, and the plaque. The canvas is an item (/obj/item/mounted/frame/painting/custom) until it's hung on a wall
///     or put on an easel, when it becomes a structure (/obj/structure/painting/custom) carrying the same painting.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgCanvasComponent : Component
{
    /// <summary>vg13 painting_width/painting_height: the bitmap's size in pixels.</summary>
    [DataField, AutoNetworkedField]
    public int Width = 14;

    [DataField, AutoNetworkedField]
    public int Height = 14;

    /// <summary>vg13 painting_offset_x/y: where the bitmap's lower left corner is on the canvas sprite.</summary>
    [DataField, AutoNetworkedField]
    public int OffsetX = 9;

    [DataField, AutoNetworkedField]
    public int OffsetY = 10;

    /// <summary>vg13 base_color: a clean canvas.</summary>
    [DataField, AutoNetworkedField]
    public Color BaseColor = Color.White;

    /// <summary>vg13 bitmap: row by row from the upper left corner.</summary>
    [DataField, AutoNetworkedField]
    public List<Color> Bitmap = new();

    /// <summary>vg13 nanomap: what glows in the dark; black is nothing.</summary>
    [DataField, AutoNetworkedField]
    public List<Color> Nanomap = new();

    [DataField, AutoNetworkedField]
    public string Title = string.Empty;

    [DataField, AutoNetworkedField]
    public string Author = string.Empty;

    [DataField, AutoNetworkedField]
    public string Description = string.Empty;

    /// <summary>vg13 components: what it's painted with ("acrylic", "crayon", "pen ink").</summary>
    [DataField, AutoNetworkedField]
    public List<string> Components = new();

    [DataField, AutoNetworkedField]
    public bool Framed;

    /// <summary>vg13 protected_by_glass.</summary>
    [DataField, AutoNetworkedField]
    public bool Glass;

    /// <summary>vg13 base_icon_state, the blank canvas in paintings.rsi.</summary>
    [DataField, AutoNetworkedField]
    public string Base = "blank";

    /// <summary>vg13 frame_icon_state in painting_items.rsi.</summary>
    [DataField, AutoNetworkedField]
    public string Frame = "frame";

    [DataField]
    public LocId BaseName = "vg-canvas-small";

    [DataField]
    public LocId BaseDesc = "vg-canvas-desc";

    /// <summary>The item this is when taken down, or the structure it becomes when hung.</summary>
    [DataField(required: true)]
    public EntProtoId Other;

    /// <summary>Whether this is the structure (hung on a wall or on an easel).</summary>
    [DataField]
    public bool Hung;

    /// <summary>vg13 pixel_x/pixel_y of a hung canvas: a tile toward the wall it hangs on.</summary>
    [DataField, AutoNetworkedField]
    public Vector2 HangOffset;

    /// <summary>The easel it rests on (vg13 lock_atom); draws the easel's holder over it.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Easel;
}

/// <summary>vg13 /obj/structure/easel: holds one canvas.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgEaselComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Canvas;

    /// <summary>vg13 rest_default_y and holder_default_y, for a small canvas.</summary>
    [DataField]
    public int RestY = 10;

    [DataField]
    public int HolderY = 24;

    /// <summary>vg13 rest_sprite_height: how much of the rest shows under the canvas.</summary>
    [DataField]
    public int RestHeight = 2;
}

/// <summary>vg13 /obj/item/palette: paint colours kept to pick from and mix.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgPaletteComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<VgPaletteColor> Colors = new();
}

[DataDefinition, Serializable, NetSerializable]
public partial record struct VgPaletteColor
{
    [DataField]
    public Color Color;

    [DataField]
    public VgPaintLight Light;

    [DataField]
    public List<string> Components;

    public VgPaletteColor(Color color, VgPaintLight light, List<string> components)
    {
        Color = color;
        Light = light;
        Components = components;
    }
}

/// <summary>
///     Something that draws on a canvas that isn't a brush, a crayon or hair dye: vg13's pens (colour_rgb).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPaintUtensilComponent : Component
{
    [DataField]
    public Color Color = Color.Black;

    [DataField]
    public string Component = "pen ink";
}

/// <summary>vg13 /datum/painting_utensil: what the painter can paint with right now.</summary>
[Serializable, NetSerializable]
public sealed class VgPaintUtensil
{
    public List<VgPaletteColor> Palette = new();
    public float MinStrength;
    public float MaxStrength = 1;
    public Color? BaseColor;
    public VgPaintLight Light;
    public List<string> Components = new();
}

[Serializable, NetSerializable]
public enum VgCanvasUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgPaletteUiKey : byte
{
    Key,
}

/// <summary>The server tells the painter what they're painting with (vg13 canvas_init_inputs).</summary>
[Serializable, NetSerializable]
public sealed class VgCanvasUtensilMessage(VgPaintUtensil utensil) : BoundUserInterfaceMessage
{
    public readonly VgPaintUtensil Utensil = utensil;
}

/// <summary>vg13 Topic(): the painter saves their work.</summary>
[Serializable, NetSerializable]
public sealed class VgCanvasSubmitMessage(List<Color> bitmap, List<Color> nanomap, string title, string author, string description)
    : BoundUserInterfaceMessage
{
    public readonly List<Color> Bitmap = bitmap;
    public readonly List<Color> Nanomap = nanomap;
    public readonly string Title = title;
    public readonly string Author = author;
    public readonly string Description = description;
}

/// <summary>vg13 Topic() newcolor: picking a colour in the painting window puts it on the brush.</summary>
[Serializable, NetSerializable]
public sealed class VgCanvasPickColorMessage(Color color, VgPaintLight light) : BoundUserInterfaceMessage
{
    public readonly Color Color = color;
    public readonly VgPaintLight Light = light;
}

[Serializable, NetSerializable]
public sealed class VgPaletteApplyMessage(int index, float strength) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
    public readonly float Strength = strength;
}

[Serializable, NetSerializable]
public sealed class VgPaletteDuplicateMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

[Serializable, NetSerializable]
public sealed class VgPaletteDeleteMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

[Serializable, NetSerializable]
public sealed class VgPaletteWashMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed partial class VgCanvasSubmitDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Pouring a container over a canvas, covering it with a roller, cleaning it with soap, unframing it.</summary>
[Serializable, NetSerializable]
public sealed partial class VgCanvasWorkDoAfterEvent : DoAfterEvent
{
    [DataField]
    public VgCanvasWork Work;

    private VgCanvasWorkDoAfterEvent()
    {
    }

    public VgCanvasWorkDoAfterEvent(VgCanvasWork work)
    {
        Work = work;
    }

    public override DoAfterEvent Clone() => new VgCanvasWorkDoAfterEvent(Work);
}

[Serializable, NetSerializable]
public enum VgCanvasWork : byte
{
    Pour,
    Roll,
    Soap,
    Unframe,
}

[Serializable, NetSerializable]
public sealed partial class VgPaletteWashDoAfterEvent : SimpleDoAfterEvent;
