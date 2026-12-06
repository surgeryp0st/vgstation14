using Content.Shared._VG.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Genetics;

/// <summary>vg13 GENE_ flags.</summary>
[Flags]
public enum VgGeneFlags : byte
{
    None = 0,
    /// <summary>Activates on every mutation check, whatever its block says.</summary>
    AlwaysActivate = 1,
    /// <summary>Never given at random to a crew member (game-wrecking or job-specific).</summary>
    Unnatural = 2,
    /// <summary>Can't be deactivated.</summary>
    Natural = 4,
}

/// <summary>Which of vg13's gene kinds it is: what activation does.</summary>
public enum VgGeneKind : byte
{
    /// <summary>/datum/dna/gene/disability: always activates, one warning message.</summary>
    Disability,
    /// <summary>/datum/dna/gene/basic: activates on a probability roll, notice messages (with drugged variants).</summary>
    Basic,
}

/// <summary>
///     A vg13 gene (/datum/dna/gene): which named SE block turns it on, how it activates and what it gives. What a
///     mutation does is in the systems that check it; components listed here are added while the gene is active.
/// </summary>
[Prototype("vgGene")]
public sealed partial class VgGenePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public LocId? Desc;

    /// <summary>The block's name in vg13's setupgenetics() (BLIND, HULK, ...); its number is picked each round.</summary>
    [DataField(required: true)]
    public string Block = string.Empty;

    [DataField]
    public VgGeneFlags Flags;

    [DataField]
    public VgGeneKind Kind = VgGeneKind.Disability;

    /// <summary>vg13 genetype: good genes are powers, bad ones disabilities.</summary>
    [DataField]
    public bool Good;

    /// <summary>Basic genes: vg13 activation_prob, percent.</summary>
    [DataField]
    public float ActivationProb = 45;

    [DataField]
    public List<LocId> ActivationMessages = new();

    [DataField]
    public List<LocId> DeactivationMessages = new();

    /// <summary>vg13 M.mutations entry it gives (M_CLUMSY -> "clumsy").</summary>
    [DataField]
    public string? Mutation;

    /// <summary>vg13 disabilities/sdisabilities it gives, shared with character setup's handicaps.</summary>
    [DataField]
    public VgDisability Disability;

    /// <summary>Mutations that keep this gene from activating (vg13 can_activate() checks).</summary>
    [DataField]
    public List<string> BlockedBy = new();

    /// <summary>Disabilities that keep this gene from activating (vg13 farsight: not for the blind or nearsighted).</summary>
    [DataField]
    public VgDisability BlockedByDisability;

    /// <summary>
    ///     vg13 heat and cold resistance: a gene that keeps this one off when forced, and otherwise lowers its odds to
    ///     <see cref="RivalActivationProb"/>.
    /// </summary>
    [DataField]
    public string? RivalMutation;

    [DataField]
    public float RivalActivationProb = 5;

    /// <summary>Components added while active (removed when it deactivates).</summary>
    [DataField]
    public ComponentRegistry Components = new();

    /// <summary>vg13 grant_spell: actions given while the gene is active.</summary>
    [DataField]
    public List<EntProtoId> Actions = new();

    /// <summary>Status effects held for as long as the gene is active.</summary>
    [DataField]
    public List<EntProtoId> StatusEffects = new();

    /// <summary>vg13 speech_filter: rewrites what the mob says.</summary>
    [DataField]
    public ProtoId<VgSpeechFilterPrototype>? SpeechFilter;

    /// <summary>Species it can activate in (vg13 species checks such as CAN_BE_FAT); empty means any.</summary>
    [DataField]
    public List<string> Species = new();
}
