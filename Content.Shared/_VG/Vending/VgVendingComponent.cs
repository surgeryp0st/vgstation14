using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Vending;

/// <summary>
/// vg13's vending machine extras on top of SS14's <c>VendingMachineComponent</c> (which keeps the stock, ejecting,
/// contraband wire and emag): prices, the coin slot and its premium stock, the ad line, and vg13's pay screen.
/// The window is the NanoUI template <c>vending</c>.
/// </summary>
[RegisterComponent]
public sealed partial class VgVendingComponent : Component
{
    /// <summary>vg13's prices list: credits per item. Items not listed cost <see cref="DefaultPrice"/>.</summary>
    [DataField]
    public Dictionary<EntProtoId, int> Prices = new();

    /// <summary>vg13 sells anything without a price for free.</summary>
    [DataField]
    public int DefaultPrice;

    /// <summary>vg13's premium list: sold only with a coin in the slot, one coin per item.</summary>
    [DataField]
    public Dictionary<EntProtoId, uint> Premium = new();

    /// <summary>vg13's product_ads: one is shown at the top of the window.</summary>
    [DataField]
    public List<LocId> Ads = new();

    /// <summary>vg13 product_slogans, in place of the SS14 vocalizer's dataset.</summary>
    [DataField]
    public Robust.Shared.Prototypes.ProtoId<Content.Shared.Dataset.LocalizedDatasetPrototype>? Slogans;

    /// <summary>Set from a vgVending prototype: the machine says only vg13's slogans, none if it has none.</summary>
    [ViewVariables]
    public bool VgListed;

    /// <summary>Premium items left.</summary>
    [ViewVariables]
    public Dictionary<string, uint> PremiumStock = new();

    /// <summary>The ad shown this time the window was opened.</summary>
    [ViewVariables]
    public string? Ad;

    // vg13's currently_vending: the item being paid for, its price, and cash put in so far.
    [ViewVariables]
    public string? Selected;

    [ViewVariables]
    public VgVendSource SelectedSource;

    [ViewVariables]
    public int SelectedPrice;

    [ViewVariables]
    public int CreditsHeld;

    /// <summary>The card being charged while the window asks for a PIN or the wallet choice.</summary>
    [ViewVariables]
    public EntityUid? PendingCard;

    [ViewVariables]
    public VgVendPrompt Prompt;

    /// <summary>vg13's seconds_electrified from a pulsed shock wire: when it ends (null while not timed).</summary>
    [ViewVariables]
    public TimeSpan? ElectrifiedUntil;

    /// <summary>When vg13's process() next rolls to throw stock while the firing wire is cut.</summary>
    [ViewVariables]
    public TimeSpan NextShot;

    /// <summary>vg13 slogan_delay: at most one slogan this often.</summary>
    [DataField]
    public TimeSpan SloganDelay = TimeSpan.FromMinutes(2);

    /// <summary>vg13 last_slogan.</summary>
    [ViewVariables]
    public TimeSpan LastSlogan;

    /// <summary>vg13's shut_up: the speaker switch inside the panel.</summary>
    [DataField]
    public bool Silenced;
}

public enum VgVendSource : byte
{
    Regular,
    Contraband,
    Emagged,
    Premium,
}

public enum VgVendPrompt : byte
{
    None,
    Pin,
    WalletChoice,
}

/// <summary>Status light keys of vg13's vending wires.</summary>
[Serializable, NetSerializable]
public enum VgVendingWireKey : byte
{
    Firing,
    Contraband,
    Shock,
    IdScan,
}
