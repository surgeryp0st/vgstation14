namespace Content.Server._VG.Economy;

/// <summary>What a card payment is waiting on from the payer (vg13 charge_flow's prompts).</summary>
public enum VgCardPrompt : byte
{
    None,
    Pin,
    WalletChoice,
}

/// <summary>
/// vg13's EFTPOS scanner (<c>/obj/item/device/eftpos</c>, code/modules/Economy/EFTPOS.dm): a handheld card reader.
/// Its holder sets a purpose and a value and locks the transaction in; the customer swipes their ID and the money
/// goes to the linked account. Unlocking it for the next sale takes the access code.
/// </summary>
[RegisterComponent, Access(typeof(VgEftposSystem))]
public sealed partial class VgEftposComponent : Component
{
    /// <summary>vg13's machine_id: "Station EFTPOS #3".</summary>
    [ViewVariables]
    public string MachineId = string.Empty;

    [DataField]
    public string EftposName = "Default EFTPOS scanner";

    [ViewVariables]
    public bool Locked;

    [ViewVariables]
    public bool Paid;

    [DataField]
    public int Amount;

    [DataField]
    public string Purpose = "Default charge";

    /// <summary>Random at spawn; printed on the reference paper that comes with the scanner.</summary>
    [ViewVariables]
    public int AccessCode;

    /// <summary>The account paid into: the station's until someone links another.</summary>
    [ViewVariables]
    public int LinkedAccount;

    [ViewVariables]
    public EntityUid? PendingCard;

    [ViewVariables]
    public VgCardPrompt Prompt;
}
