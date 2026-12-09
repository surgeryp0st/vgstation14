// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Cargo;

/// <summary>
///     One of vg13's Central Command orders (code/datums/centcomm_orders/*.dm): something Central Command asks the
///     station to ship, paid to a department's account when the supply shuttle brings it. VgSupplySystem makes them.
/// </summary>
[Prototype("vgCentcommOrder")]
public sealed partial class VgCentcommOrderPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>vg13's acct_by_string: the department account paid; the station's when null.</summary>
    [DataField]
    public string? Department;

    /// <summary>vg13's name: who orders it.</summary>
    [DataField]
    public string Orderer = "Central Command";

    /// <summary>Orders that were one vg13 type with several dishes or flavours: picked as one.</summary>
    [DataField]
    public string? Group;

    /// <summary>What's wanted: these entities or their children ...</summary>
    [DataField]
    public List<EntProtoId> Entities = new();

    /// <summary>... or anything with one of these tags.</summary>
    [DataField]
    public List<ProtoId<TagPrototype>> Tags = new();

    [DataField]
    public int Min = 1;

    [DataField]
    public int Max = 1;

    /// <summary>vg13's INFINITY: "Just keep it comin'".</summary>
    [DataField]
    public bool Infinite;

    /// <summary>vg13's name_override; <c>{reagent}</c> is the flavour picked.</summary>
    [DataField]
    public string? ItemName;

    /// <summary>A flat price for the whole order.</summary>
    [DataField]
    public int Worth;

    /// <summary>vg13's <c>worth = N * amount</c>.</summary>
    [DataField]
    public int WorthEach;

    /// <summary>vg13's per_unit orders: paid by the unit as they come, partial shipments too.</summary>
    [DataField]
    public bool PerUnit;

    [DataField]
    public int UnitPrice;

    [DataField]
    public bool MustBeInCrate = true;

    /// <summary>No announcement (vg13's standing plasma order).</summary>
    [DataField]
    public bool Silent;

    /// <summary>Never picked at random (vg13's supermatter order, made by its artifact).</summary>
    [DataField]
    public bool Hidden;

    /// <summary>vg13's extra_requirements; <c>{reagent}</c>, <c>{antigen}</c> and <c>{stage}</c> are filled in.</summary>
    [DataField]
    public string? Requirements;

    /// <summary>What vg13's ExtraChecks() looks at (VgSupplySystem.Centcomm.cs).</summary>
    [DataField]
    public VgOrderCheck Check;

    /// <summary>The gene a <see cref="VgOrderCheck.SeBlock"/> injector must turn on (a vgGene block name).</summary>
    [DataField]
    public string? Gene;

    /// <summary>A <see cref="VgOrderCheck.Reagent"/> order picks one of these that the item must hold.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    /// <summary>How likely the order asks for a reagent at all (vg13's food sauce: 60%).</summary>
    [DataField]
    public float ReagentChance = 1f;

    /// <summary>Added to the worth when a reagent is asked for (vg13: the sauce is worth 100 more).</summary>
    [DataField]
    public int ReagentBonus;

    /// <summary>vg13's cargo_contribution: Cargo's cut of what another department is paid.</summary>
    [DataField]
    public float CargoContribution = 0.1f;
}

public enum VgOrderCheck : byte
{
    None,
    /// <summary>An organ that hasn't rotted.</summary>
    FreshOrgan,
    /// <summary>A canister of nothing but plasma, over 1000 kPa and under 2 K.</summary>
    ColdPlasma,
    /// <summary>Vaccine against a picked antigen.</summary>
    Vaccine,
    /// <summary>Blood carrying a pathogen of strength 80+ and total effect danger 13+.</summary>
    HarmfulDisease,
    /// <summary>Blood carrying a pathogen of total effect danger 2 or less.</summary>
    BeneficialDisease,
    /// <summary>GNA disks with different symptoms of a picked stage.</summary>
    GnaDisk,
    /// <summary>A whole-SE injector with no power turned on.</summary>
    CleanSe,
    /// <summary>A block injector turning <see cref="VgCentcommOrderPrototype.Gene"/> on.</summary>
    SeBlock,
    /// <summary>Holding the reagent picked from <see cref="VgCentcommOrderPrototype.Reagents"/>.</summary>
    Reagent,
}
