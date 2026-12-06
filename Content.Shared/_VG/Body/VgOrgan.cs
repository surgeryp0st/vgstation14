using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Body;

/// <summary>
///     An internal organ, vg13's /datum/organ/internal. Defined per species in a <see cref="VgBodyPrototype"/>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VgOrgan
{
    /// <summary>
    ///     vg13 organ_type: "heart", "lungs", "liver", "kidneys", "brain", "appendix", "eyes".
    /// </summary>
    [DataField(required: true)]
    public string Id = string.Empty;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    ///     The limb it sits in (vg13 parent_organ).
    /// </summary>
    [DataField(required: true)]
    public string Parent = string.Empty;

    [DataField]
    public float MinBruisedDamage = 10;

    [DataField]
    public float MinBrokenDamage = 30;

    /// <summary>
    ///     Losing it kills you (the brain).
    /// </summary>
    [DataField]
    public bool Vital;

    /// <summary>
    ///     vg13 robotic: 0 organic, 1 assisted (pacemaker etc.), 2 fully robotic.
    /// </summary>
    [DataField]
    public int Robotic;

    /// <summary>
    ///     Item the organ becomes when taken out.
    /// </summary>
    [DataField]
    public EntProtoId? RemovedPrototype;

    /// <summary>
    ///     vg13 /datum/organ/internal/kidney/filter, the robotic "toxin filters": heal toxin damage twice as often
    ///     whatever its amount, and filter toxins out of the blood every Life() tick.
    /// </summary>
    [DataField]
    public bool Filter;

    [DataField]
    public float Damage;

    [DataField]
    public float GermLevel;

    /// <summary>
    ///     vg13 ORGAN_CUT_AWAY: detached in surgery, ready to come out. It's still in the body but doesn't work.
    /// </summary>
    [DataField]
    public bool CutAway;

    public bool IsBruised => Damage >= MinBruisedDamage;
    public bool IsBroken => Damage >= MinBrokenDamage;

    public VgOrgan()
    {
    }

    public VgOrgan(VgOrgan other)
    {
        Id = other.Id;
        Name = other.Name;
        Parent = other.Parent;
        MinBruisedDamage = other.MinBruisedDamage;
        MinBrokenDamage = other.MinBrokenDamage;
        Vital = other.Vital;
        Robotic = other.Robotic;
        RemovedPrototype = other.RemovedPrototype;
        Filter = other.Filter;
        Damage = other.Damage;
        GermLevel = other.GermLevel;
        CutAway = other.CutAway;
    }
}

/// <summary>
///     vg13 organ_type names.
/// </summary>
public static class VgOrgans
{
    public const string Heart = "heart";
    public const string Lungs = "lungs";
    public const string Liver = "liver";
    public const string Kidneys = "kidneys";
    public const string Brain = "brain";
    public const string Appendix = "appendix";
    public const string Eyes = "eyes";
}
