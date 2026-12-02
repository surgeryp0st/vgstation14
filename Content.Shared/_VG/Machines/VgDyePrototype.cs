using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Machines;

/// <summary>
///     A vg13 dye colour (a crayon's colourName) for the washing machine: what each kind of clothing washed with that
///     crayon turns into. vg13 finds the first clothing type with the same _color; these are the SS14 counterparts.
///     A kind left out stays as it is.
/// </summary>
[Prototype("vgDye")]
public sealed partial class VgDyePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     Crayons of this colour (children count too).
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Crayons = new();

    [DataField] public EntProtoId? Jumpsuit;
    [DataField] public EntProtoId? Gloves;
    [DataField] public EntProtoId? Shoes;
    [DataField] public EntProtoId? Bedsheet;
    [DataField] public EntProtoId? Cap;
}
