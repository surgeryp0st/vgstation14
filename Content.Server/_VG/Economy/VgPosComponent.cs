using Robust.Shared.Audio;

namespace Content.Server._VG.Economy;

/// <summary>
/// vg13's point of sale (<c>/obj/machinery/pos</c>, code/modules/Economy/POS.dm): a cash register. A cashier logs in
/// with an ID, keeps a list of products and prices, rings up an order (10% tax), and the customer pays in cash or
/// with their ID; the money goes to the linked account and two receipts are printed.
/// </summary>
[RegisterComponent, Access(typeof(VgPosSystem))]
public sealed partial class VgPosComponent : Component
{
    public const float TaxRate = 0.10f;

    [ViewVariables]
    public int Id;

    [ViewVariables]
    public int Sales;

    /// <summary>vg13 department: pays that department's account rather than the station's.</summary>
    [DataField]
    public string? Department;

    [ViewVariables]
    public EntityUid? LoggedIn;

    [ViewVariables]
    public int CreditsHeld;

    [ViewVariables]
    public int CreditsNeeded;

    [DataField]
    public List<VgPosLine> Products = new();

    [ViewVariables]
    public List<VgPosLine> Lines = new();

    [ViewVariables]
    public VgPosScreen Screen;

    [ViewVariables]
    public int LinkedAccount;

    [ViewVariables]
    public EntityUid? PendingCard;

    [ViewVariables]
    public VgCardPrompt Prompt;

    [DataField]
    public SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    [DataField]
    public SoundSpecifier Buzz = new SoundPathSpecifier("/Audio/Machines/buzz-sigh.ogg");
}

/// <summary>vg13 /line_item: a product (units unused) or a line of the order.</summary>
[DataDefinition]
public sealed partial class VgPosLine
{
    [DataField]
    public string Name = string.Empty;

    /// <summary>Per unit, in whole credits (this port's lowest denomination).</summary>
    [DataField]
    public int Price;

    [DataField]
    public float Units;
}

public enum VgPosScreen : byte
{
    Login = 0,
    Order = 1,
    Finalize = 2,
    Products = 3,
    Settings = 6,
}
