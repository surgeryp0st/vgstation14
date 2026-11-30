using Robust.Shared.GameStates;

namespace Content.Shared._VG.Body;

/// <summary>
///     vg13 /obj/item/organ/internal: an internal organ outside a body. It keeps the organ's state from the body it
///     came out of, and dies after a while unless it's kept somewhere safe.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgOrganItemComponent : Component
{
    /// <summary>
    ///     vg13 organ_tag: which organ this is (heart, lungs, ...).
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public string Organ = string.Empty;

    /// <summary>
    ///     vg13 organ_data: the organ as it was in the body. Organs that never were in one take the body's template.
    /// </summary>
    [DataField, AutoNetworkedField]
    public VgOrgan? Data;

    /// <summary>
    ///     vg13 health: Process() ticks left before the organ dies. A dead organ can't be transplanted.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Health = 100;

    /// <summary>
    ///     vg13 stabilized: it doesn't die (organs that have been transplanted once are).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Stabilized;

    /// <summary>
    ///     When it next loses health, on vg13's 2 s object processing.
    /// </summary>
    [DataField]
    public TimeSpan NextDecay;
}
