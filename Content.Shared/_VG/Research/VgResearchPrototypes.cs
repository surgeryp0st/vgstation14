using Content.Shared.Chemistry.Reagent;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Research;

/// <summary>vg13 /datum/tech: a tech path, levels 1 to its max, raised by the destructive analyzer.</summary>
[Prototype]
public sealed partial class VgTechPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    [DataField]
    public int MaxLevel = 1;

    /// <summary>vg13 goal_level: what counts as maxed for the research objective.</summary>
    [DataField]
    public int GoalLevel = 1;

    /// <summary>vg13 hidden_tech: not known from the start; only a disk adds it.</summary>
    [DataField]
    public bool Hidden;
}

/// <summary>Which fabricators build a design (vg13 build_type flags).</summary>
public enum VgBuildType : byte
{
    Imprinter,
    Protolathe,
    Autolathe,
    MechFab,
    PodFab,
    Flatpacker,
    GenFab,
    Ammolathe,
    MedalPrinter,
}

/// <summary>vg13 /datum/design: what a fabricator builds, from which materials, once the tech levels are reached.</summary>
[Prototype]
public sealed partial class VgDesignPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    [DataField]
    public HashSet<VgBuildType> Build = new();

    [DataField]
    public string Category = "Misc";

    [DataField]
    public Dictionary<ProtoId<VgTechPrototype>, int> ReqTech = new();

    /// <summary>Material cost in vg13 cm3 (3750 a metal sheet).</summary>
    [DataField]
    public Dictionary<ProtoId<VgResearchMaterialPrototype>, int> Materials = new();

    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, int> Reagents = new();

    [DataField]
    public int ReliabilityBase = 100;

    /// <summary>vg13 locked: built inside a lockbox.</summary>
    [DataField]
    public bool Locked;

    /// <summary>What it builds; null while vg13's item isn't ported (see <see cref="Missing"/>).</summary>
    [DataField]
    public EntProtoId? Result;

    /// <summary>vg13's build_path, for a design whose item isn't ported.</summary>
    [DataField]
    public string? Missing;

    /// <summary>vg13 MatTotal(): the sum of its material costs, which sets the build time.</summary>
    public int MaterialTotal()
    {
        var total = 0;
        foreach (var amount in Materials.Values)
        {
            total += amount;
        }
        foreach (var amount in Reagents.Values)
        {
            total += amount;
        }
        return total;
    }
}

/// <summary>
///     vg13 origin_tech and starting materials of an item, by entity id (inherited through parents, as vgClothing is):
///     what the destructive analyzer learns from it and gives back to the protolathe.
/// </summary>
[Prototype]
public sealed partial class VgOriginTechPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public Dictionary<ProtoId<VgTechPrototype>, int> Tech = new();

    [DataField]
    public Dictionary<ProtoId<VgResearchMaterialPrototype>, int> Materials = new();
}

/// <summary>vg13 /datum/material: a fabricator material, its sheets and how many cm3 one sheet holds.</summary>
[Prototype]
public sealed partial class VgResearchMaterialPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>vg13 processed_name.</summary>
    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public int CcPerSheet = 3750;

    /// <summary>The stack its sheets are; null for a material with no sheets here yet.</summary>
    [DataField]
    public ProtoId<StackPrototype>? Stack;

    /// <summary>vg13's protolathe overlay while sheets of it go in ("protolathe_[name]").</summary>
    [DataField]
    public string? Overlay;
}
