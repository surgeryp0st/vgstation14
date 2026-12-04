using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Toys;

/// <summary>
///     vg13 /obj/item/toy/balloon (toys.dm): a balloon in a random colour (a latex glove has none), blown up in hand
///     (with your breath) or on a gas tank (with its gas); see VgBalloonSystem.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgBalloonComponent : Component
{
    /// <summary>vg13 col; null for the uncoloured glove balloons.</summary>
    [DataField, AutoNetworkedField]
    public Color? Color;

    /// <summary>A random colour is picked at round start (vg13 New() with col set).</summary>
    [DataField]
    public bool RandomColor;

    /// <summary>vg13 inflated_type; null for a balloon that's already inflated.</summary>
    [DataField]
    public EntProtoId? Inflated;

    /// <summary>vg13 can_be_strung: cable ties a string on, making this.</summary>
    [DataField]
    public EntProtoId? Strung;

    /// <summary>vg13 volume, in litres.</summary>
    [DataField]
    public float Volume = 12f;
}
