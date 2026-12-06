using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Crafting;

/// <summary>
///     vg13 create_in_hands(): using one of these items on this one turns both into something new, in the user's
///     hands. A stack gives up <see cref="VgCombineEntry.Amount"/>; anything else is used up.
/// </summary>
[RegisterComponent]
public sealed partial class VgCombineComponent : Component
{
    [DataField(required: true)]
    public List<VgCombineEntry> Entries = new();
}

[DataDefinition]
public sealed partial class VgCombineEntry
{
    /// <summary>The item used, by id (its children count too)...</summary>
    [DataField]
    public EntProtoId? Used;

    /// <summary>...or by tag.</summary>
    [DataField]
    public ProtoId<TagPrototype>? Tag;

    [DataField]
    public int Amount = 1;

    [DataField(required: true)]
    public EntProtoId Result;

    [DataField]
    public LocId? Message;
}
