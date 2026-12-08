using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Cleaning;

/// <summary>
///     vg13 /obj/effect/decal/cleanable (iscleanaway()): mess on the floor that a wet mop or space cleaner takes away.
///     Blood, vomit and the like also get on the feet of whoever walks through them (vg13 Crossed()), and leave
///     footprints after (see <see cref="VgTracksComponent"/>).
/// </summary>
[RegisterComponent]
public sealed partial class VgCleanableComponent : Component
{
    /// <summary>
    ///     vg13 amount: how much mess is left to get on feet that walk through it, one less each time (0 = none).
    /// </summary>
    [DataField]
    public int Amount;

    /// <summary>
    ///     vg13 basecolor: the colour it is drawn in (its <see cref="ColorLayer"/>) and tracks in.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#A10808");

    /// <summary>
    ///     The sprite layer (a <c>RandomSprite</c> layer) drawn in <see cref="Color"/>, or none.
    /// </summary>
    [DataField]
    public string? ColorLayer;

    /// <summary>
    ///     vg13 counts_as_blood and transfers_dna: blood, whose DNA goes with it onto feet and into the mess it soaks up.
    /// </summary>
    [DataField]
    public bool Blood;

    /// <summary>
    ///     vg13 absorbs_types: a new one of these soaks up the ones of these kinds already on its tile, adding up their
    ///     <see cref="Amount"/>.
    /// </summary>
    [DataField]
    public List<EntProtoId> Absorbs = new();

    /// <summary>
    ///     vg13 DNA in blood_DNA, carried onto feet and into footprints.
    /// </summary>
    [ViewVariables]
    public HashSet<string> Dna = new();
}
