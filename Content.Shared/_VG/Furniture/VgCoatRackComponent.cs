using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Furniture;

/// <summary>
///     vg13 /obj/structure/coatrack (coatrack.dm): holds one coat and one hat from its lists, shown on the rack; a hand
///     takes the coat first, then the hat.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgCoatRackComponent : Component
{
    public const string SuitContainer = "coatrack-suit";
    public const string HatContainer = "coatrack-hat";

    /// <summary>
    ///     vg13 allowed_suits, by entity id (children count too), with the coat's overlay state in coatrack.rsi
    ///     ("coat-" + its vg13 icon_state); an empty state shows nothing, as vg13 does for coats it has no sprite for.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, string> Suits = new();

    /// <summary>vg13 allowed_hats, by entity id (children count too).</summary>
    [DataField]
    public List<EntProtoId> Hats = new();

    /// <summary>vg13 /full: what it starts with.</summary>
    [DataField]
    public EntProtoId? StartingSuit;

    [DataField]
    public EntProtoId? StartingHat;

    [DataField]
    public SoundSpecifier Sound = new SoundCollectionSpecifier("storageRustle", AudioParams.Default.WithVariation(0.125f));
}

[Serializable, NetSerializable]
public enum VgCoatRackVisuals : byte
{
    /// <summary>The coat's overlay state, or empty.</summary>
    Suit,

    /// <summary>Whether a hat is on it; the client draws the one in the hat container.</summary>
    Hat,
}
