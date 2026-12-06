using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Genetics;

/// <summary>
///     vg13's /datum/dna (dna2.dm): the unique identity (appearance) and structural enzyme (gene) blocks, each a value
///     of 0 to 4095 shown as three hex digits, the unique enzymes (a hash of the owner's real name) and blood type.
///     Genes are on or off by the value of their SE block, which block holds which gene being picked each round.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgDnaComponent : Component
{
    /// <summary>vg13 UI: hair, beard and eye colours, skin tone, gender, beard and hair style.</summary>
    [DataField, AutoNetworkedField]
    public List<int> UI = new();

    /// <summary>vg13 SE: one block per gene (block <see cref="VgDna.MonkeyBlock"/> is the monkey gene).</summary>
    [DataField, AutoNetworkedField]
    public List<int> SE = new();

    /// <summary>vg13 unique_enzymes: md5 of the real name.</summary>
    [DataField, AutoNetworkedField]
    public string UniqueEnzymes = string.Empty;

    [DataField, AutoNetworkedField]
    public string BloodType = "A+";

    [DataField, AutoNetworkedField]
    public string RealName = string.Empty;

    [DataField, AutoNetworkedField]
    public string Species = "Human";

    /// <summary>
    ///     vg13 monkey greaterform: the species a monkey (or kobold) with DNA becomes when its monkey block turns off.
    /// </summary>
    [DataField]
    public string? GreaterForm;

    /// <summary>vg13 dormant_genes: blocks turned on but not yet active (they wake with a shiver).</summary>
    [DataField]
    public HashSet<int> DormantGenes = new();

    /// <summary>vg13 M.active_genes.</summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<VgGenePrototype>> ActiveGenes = new();

    /// <summary>vg13 M.mutations (M_HULK, M_CLUMSY, ...), by name.</summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> Mutations = new();

    /// <summary>vg13 last_appearance_mutation: mutagen changes the identity at most once a second.</summary>
    [ViewVariables]
    public TimeSpan? LastAppearanceMutation;

    /// <summary>The actions active genes granted, to take away when they turn off.</summary>
    [DataField]
    public Dictionary<EntProtoId, EntityUid> GrantedActions = new();

    /// <summary>
    ///     Components each active gene added, so losing the gene takes away only those and not one the mob had
    ///     anyway (a Grey's own telepathy).
    /// </summary>
    [ViewVariables]
    public Dictionary<string, List<string>> GrantedComponents = new();

    /// <summary>vg13 farsight's active: the view two tiles wider.</summary>
    [DataField]
    public bool Farsight;

    /// <summary>Whether the x-ray gene has turned the eye's walls and darkness off.</summary>
    [DataField]
    public bool XRaySight;

    /// <summary>vg13 times_cloned.</summary>
    [DataField]
    public int TimesCloned;

    /// <summary>Whether the blocks have been set up yet (vg13 ready_dna()).</summary>
    [DataField]
    public bool Ready;
}
