using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen.SmartFridge;

/// <summary>
///     vg13 /obj/machinery/smartfridge (kitchen/smartfridge.dm): a refrigerated store that takes what it accepts and keeps
///     it in piles by name, on four shelves, vended 1, 5, 10, 25 or all at a time. Server logic in VgSmartFridgeSystem.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgSmartFridgeComponent : Component
{
    [DataField]
    public string Container = "vg_smartfridge";

    /// <summary>vg13 accepted_types: things with one of these components...</summary>
    [DataField]
    public EntityWhitelist? Accept;

    /// <summary>...or whose prototype is, or is parented on, one of these (istype()).</summary>
    [DataField]
    public List<EntProtoId> AcceptParents = new();

    /// <summary>vg13 max_contained_allowed: the summed w_class it holds (the minifridge's 11); unset, only vg13's 999 items.</summary>
    [DataField]
    public int? MaxContained;

    [DataField]
    public int MaxItems = 999;

    /// <summary>vg13 source_temperature (4 C) and thermal_energy_transfer() (-75 a machinery tick).</summary>
    [DataField]
    public float Temperature = 277.15f;

    [DataField]
    public float Energy = -75;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan NextTick;

    /// <summary>What a mapped one starts with (vg13 /condiments, /bloodbank/filled).</summary>
    [DataField]
    public Dictionary<EntProtoId, int> StartingItems = new();

    [DataField, AutoNetworkedField]
    public List<VgFridgePile> Piles = new();

    /// <summary>The window's "% full".</summary>
    [DataField, AutoNetworkedField]
    public int Fullness;

    [DataField, AutoNetworkedField]
    public bool Broken;

    /// <summary>vg13 emagged: access no longer checked (toggled by each emag).</summary>
    [DataField]
    public bool Emagged;

    /// <summary>vg13 cached_total: the summed w_class held.</summary>
    [ViewVariables]
    public int Total;
}

/// <summary>vg13 /datum/fridge_pile.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VgFridgePile
{
    [DataField] public string Name = string.Empty;
    [DataField] public int Amount;
    /// <summary>1 to 4, starting on 2.</summary>
    [DataField] public int Shelf = 2;
    /// <summary>The prototype of one of the pile, for its icon (vg13 mini_icon).</summary>
    [DataField] public string? Icon;
}

[Serializable, NetSerializable]
public enum VgSmartFridgeUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgSmartFridgeVendMessage(string pile, int amount) : BoundUserInterfaceMessage
{
    public readonly string Pile = pile;
    public readonly int Amount = amount;
}

[Serializable, NetSerializable]
public sealed class VgSmartFridgeShelfMessage(string pile, bool up) : BoundUserInterfaceMessage
{
    public readonly string Pile = pile;
    public readonly bool Up = up;
}

[Serializable, NetSerializable]
public enum VgSmartFridgeVisuals : byte
{
    Broken,
    Deny,
}
