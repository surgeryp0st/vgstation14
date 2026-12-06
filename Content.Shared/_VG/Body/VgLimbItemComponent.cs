using Robust.Shared.GameStates;

namespace Content.Shared._VG.Body;

/// <summary>
///     vg13 /obj/item/organ/external: a severed limb. It keeps the limb as it was when it came off, along with what was
///     attached to it and the internal organs inside, so surgery can put it back on.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgLimbItemComponent : Component
{
    /// <summary>
    ///     vg13 part: the limb id this goes back on as (l_arm, head, ...).
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public string Limb = string.Empty;

    /// <summary>
    ///     The limb as it came off, wounds and damage included. Null for limbs that were never on a body, which go on
    ///     fresh.
    /// </summary>
    [DataField, AutoNetworkedField]
    public VgLimb? Data;

    /// <summary>
    ///     vg13 children: the limbs that came off with it (an arm's hand), as they were.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<VgLimb> Children = new();

    /// <summary>
    ///     vg13 internal_organs: the organs inside (a head's brain and eyes), as they were.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<VgOrgan> Organs = new();

    /// <summary>
    ///     vg13 species: whose limb it was. Slime people only take slime limbs back.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? Species;

    /// <summary>
    ///     vg13 brainmob's name: whose head this was, for the debraining messages.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? OwnerName;

    /// <summary>
    ///     vg13 brain_op_stage on a severed head: 0 whole, 1 cut open, 2 sawn open, 3 brain cut loose, 4 brain out.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int BrainOpStage;
}
