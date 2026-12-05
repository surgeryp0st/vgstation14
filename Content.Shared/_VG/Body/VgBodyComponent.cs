using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Shared._VG.Body;

/// <summary>
///     A vg13-style body: external limbs that take damage, get wounds, break and fall off.
///     The mob's brute/burn in <see cref="Content.Shared.Damage.DamageableComponent"/> is the sum of its organic limbs.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgBodyComponent : Component
{
    [DataField(required: true)]
    public ProtoId<VgBodyPrototype> Prototype;

    /// <summary>
    ///     The limbs. Predicted, so the client deep-copies them out of each server state.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, VgLimb> Limbs = new();

    /// <summary>
    ///     Internal organs by id. Predicted like the limbs, so deep-copied out of server states.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, VgOrgan> Organs = new();

    /// <summary>
    ///     vg13 brainloss: brain damage, separate from health (and from the brain organ's own damage).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BrainLoss;

    /// <summary>
    ///     Total wounds over all limbs; more wounds make existing ones easier to tear open.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int NumberWounds;

    /// <summary>
    ///     Damage multipliers from the species (vg13 species brute_mod/burn_mod). Only weaknesses (above 1) spill over.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BruteModifier = 1f;

    [DataField, AutoNetworkedField]
    public float BurnModifier = 1f;

    /// <summary>
    ///     Whether the mob has blood to bleed. Set by the server, which owns the bloodstream until vg13 blood is ported.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool HasBlood = true;

    /// <summary>
    ///     vg13 pale: low on blood.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Pale;

    /// <summary>
    ///     vg13 op_stage.eyes: how far eye surgery has got (0 none, 1 corneas cut, 2 lifted, 3 mended).
    /// </summary>
    [DataField, AutoNetworkedField]
    public int EyesStage;

    /// <summary>
    ///     vg13 op_stage.face: how far face surgery has got (0 none, 1 cut open, 2 vocal cords mended, 3 skin pulled
    ///     back in place).
    /// </summary>
    [DataField, AutoNetworkedField]
    public int FaceStage;

    /// <summary>
    ///     vg13 M_HUSK: burnt (or drained) to a husk: no hair, a husk's colour, "Unknown", no cloning.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Husk;

    /// <summary>
    ///     vg13 used_weapon WPN_LOW_BODY_TEMP: set while the cold's burn is applied, so a face it burns away is
    ///     frostbite. Server-side and momentary.
    /// </summary>
    [ViewVariables]
    public bool TakingColdDamage;

    /// <summary>
    ///     vg13 pulse: how fast the heart beats, worked out by the server every 5 Life() ticks (handle_pulse()).
    /// </summary>
    [DataField, AutoNetworkedField]
    public VgPulse Pulse = VgPulse.Normal;

    /// <summary>
    ///     vg13 life_tick when <see cref="Pulse"/> was read, for get_pulse()'s wobble.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PulseTick;

    /// <summary>
    ///     vg13 tod: the station time of death, cleared when revived.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? TimeOfDeath;
}

/// <summary>
///     vg13 PULSE_NONE to PULSE_THREADY.
/// </summary>
public enum VgPulse : byte
{
    None,
    TooSlow,
    Slow,
    Normal,
    Fast,
    TooFast,
    Thready,
}

/// <summary>
///     Limb layout for a species, vg13's species/create_organs().
/// </summary>
[Prototype]
public sealed partial class VgBodyPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<VgLimb> Limbs = new();

    /// <summary>
    ///     vg13 species has_organ.
    /// </summary>
    [DataField]
    public List<VgOrgan> Organs = new();
}
