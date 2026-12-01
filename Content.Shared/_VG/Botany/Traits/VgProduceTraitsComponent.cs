using Robust.Shared.GameStates;

namespace Content.Shared._VG.Botany.Traits;

/// <summary>
/// Added to produce when a plant with /vg/ traits spawns it. Holds the produce-side behaviour
/// (thorns, stingers, splattering, teleporting) so it does not need to re-read the plant snapshot.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(VgPlantTraitSystem))]
public sealed partial class VgProduceTraitsComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Thorny;

    [DataField, AutoNetworkedField]
    public float ThornDamage = 5f;

    [DataField, AutoNetworkedField]
    public bool Stinging;

    /// <summary>
    /// Null when the produce is not juicy.
    /// </summary>
    [DataField, AutoNetworkedField]
    public VgJuicyMode? Juicy;

    [DataField, AutoNetworkedField]
    public bool Teleporting;

    /// <summary>
    /// Potency of the produce. Stingers break off as they are used, lowering it (/vg/ behaviour).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Potency = 1f;

    /// <summary>
    /// The user that picked up thorny produce and should drop it next tick.
    /// </summary>
    [ViewVariables]
    public EntityUid? PendingDrop;
}
