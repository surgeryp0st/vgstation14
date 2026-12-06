using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Machines;

/// <summary>vg13 /obj/item/weapon/stock_parts: the part kinds machines' RefreshParts() read.</summary>
public enum VgPartKind : byte
{
    Capacitor,
    ScanningModule,
    Manipulator,
    MicroLaser,
    MatterBin,
    ConsoleScreen,
}

/// <summary>
///     vg13 /obj/item/weapon/stock_parts: a machine part of one kind and a rating (1 basic, 2 advanced, 3 super/phasic/
///     pico/ultra, 4 bluespace/femto/giga/ultra). Any rating fills a board's slot for its kind; the machine's
///     RefreshParts() then reads the ratings.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgStockPartComponent : Component
{
    [DataField(required: true)]
    public VgPartKind Kind;

    [DataField]
    public int Rating = 1;
}

/// <summary>
///     vg13 /obj/item/weapon/storage/bag/gadgets/part_replacer (RPED.dm): used on a machine with its panel open (any
///     machine, for the bluespace one), swaps each part for the best better one of its kind it holds; otherwise lists
///     the machine's parts.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPartReplacerComponent : Component
{
    /// <summary>vg13 bluespace: works through a closed panel.</summary>
    [DataField]
    public bool Bluespace;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_VG/Items/rped.ogg", AudioParams.Default.WithVolume(-4f).WithVariation(0.1f));
}

/// <summary>
///     vg13 RefreshParts(): raised on a machine whenever its parts change (built, mapped in, swapped by an RPED), so it
///     can work out its numbers from <c>VgMachinePartsSystem</c>'s ratings.
/// </summary>
[ByRefEvent]
public record struct VgRefreshPartsEvent;
