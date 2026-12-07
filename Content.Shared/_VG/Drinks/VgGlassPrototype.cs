// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Drinks;

/// <summary>
///     What a reagent makes of vg13's drinking glass and mug when it is most of what's in them: vg13's glass_icon_state,
///     glass_name, glass_desc and mug_* on /datum/reagent. The id is the reagent's.
/// </summary>
[Prototype("vgGlass")]
public sealed partial class VgGlassPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>State in the glass's RSI; none for a plain glass tinted with the drink.</summary>
    [DataField]
    public string? State;

    /// <summary>vg13 glass_name; none for "glass of (reagent)".</summary>
    [DataField]
    public string? Name;

    /// <summary>vg13 glass_desc; none for the reagent's description.</summary>
    [DataField]
    public string? Desc;

    /// <summary>The in-hand sprite for it, where vg13 drew one.</summary>
    [DataField]
    public string? Held;

    [DataField]
    public string? MugState;

    [DataField]
    public string? MugName;

    [DataField]
    public string? MugDesc;
}
