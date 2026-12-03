using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Decor;

/// <summary>
///     vg13 /obj/structure/painting (paintings.dm): a hung painting. Its icon state is the picture, which gives it its
///     name and description (update_painting()); a random one picks from vg13's available_paintings when it's made.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPaintingComponent : Component
{
    [DataField]
    public string Paint = "blank_old";

    /// <summary>vg13 /obj/structure/painting/random: pick a picture at round start.</summary>
    [DataField]
    public bool Random;

    /// <summary>vg13 available_paintings.</summary>
    public static readonly string[] Available =
    {
        "duck", "mario", "gradius", "kudzu", "dwarf", "xenolisa", "bottles", "aymao", "flowey", "sunset", "Flowereater",
        "Sadclown", "hospital", "prophecy", "Mime", "wizard", "bland", "Blu", "Kate", "jmwt0", "jmwt1", "jmwt2", "jmwt3",
        "jmwt4",
    };

    /// <summary>Pictures update_painting() names; any other is a blank painting.</summary>
    public static readonly HashSet<string> Named = new(Available) { "narsie", "monkey", "justice", "anatomy", "daddy", "carp" };
}

[Serializable, NetSerializable]
public enum VgPaintingVisuals : byte
{
    Paint,
}
