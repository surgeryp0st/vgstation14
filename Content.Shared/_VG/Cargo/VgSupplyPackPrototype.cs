// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Access;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Cargo;

/// <summary>
///     vg13's <c>/datum/supply_packs</c>: a crate the supply shuttle brings for an order. Generated from vg13 by
///     <c>Tools/_VG/cargo/gen_supply_packs.py</c>.
/// </summary>
[Prototype("vgSupplyPack")]
public sealed partial class VgSupplyPackPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>vg13's name, which is also how the consoles list it.</summary>
    [DataField(required: true)]
    public string Name = string.Empty;

    /// <summary>vg13's <c>containsdesc</c>, shown in the consoles.</summary>
    [DataField]
    public string Description = string.Empty;

    /// <summary>One of vg13's <c>all_supply_groups</c>.</summary>
    [DataField]
    public string Group = "Supplies";

    [DataField]
    public int Cost;

    /// <summary>vg13's <c>containertype</c>: the crate.</summary>
    [DataField(required: true)]
    public EntProtoId Container;

    /// <summary>vg13's <c>containername</c>: the crate's name.</summary>
    [DataField]
    public string ContainerName = string.Empty;

    /// <summary>What's in the crate.</summary>
    [DataField]
    public List<EntProtoId> Contains = new();

    /// <summary>vg13's <c>selection_from</c>: one of these sets is added.</summary>
    [DataField]
    public List<List<EntProtoId>> Selection = new();

    /// <summary>vg13's <c>/datum/supply_packs/randomised</c>: this many picks from <see cref="Contains"/> instead.</summary>
    [DataField]
    public int Random;

    /// <summary>vg13's <c>amount</c>: the size of each stack in the crate.</summary>
    [DataField]
    public int? Amount;

    /// <summary>vg13's <c>access</c>: a secure crate locked to all of these.</summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> Access = new();

    /// <summary>vg13's <c>one_access</c>: a secure crate locked to any one of these.</summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> OneAccess = new();

    /// <summary>Only on an emagged supply console.</summary>
    [DataField]
    public bool Hidden;

    /// <summary>Only on a supply console with contraband enabled on its board (or emagged).</summary>
    [DataField]
    public bool Contraband;

    /// <summary>vg13's <c>require_holiday</c>: only offered on that holiday (an SS14 holiday id).</summary>
    [DataField]
    public string? Holiday;

    /// <summary>vg13's <c>containsicon</c>: what the consoles show as its contents.</summary>
    [DataField]
    public EntProtoId? Icon;

    /// <summary>vg13's contents the port has no entity for, named in the consoles' manifest.</summary>
    [DataField]
    public List<string> Missing = new();
}
