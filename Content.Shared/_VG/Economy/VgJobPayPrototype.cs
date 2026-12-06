using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Economy;

/// <summary>
/// vg13's pay for a job (<c>/datum/job/wage_payout</c> and <c>department</c>), keyed by SS14 job id.
/// Jobs without one get vg13's default wage of 50 in the Civilian department.
/// </summary>
[Prototype("vgJobPay")]
public sealed partial class VgJobPayPrototype : IPrototype
{
    /// <summary>The SS14 job this applies to.</summary>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Paid every payday, scaled by the payroll modifier.</summary>
    [DataField]
    public int Wage = 50;

    /// <summary>One of vg13's station departments: Command, Medical, Engineering, Science, Security, Cargo, Civilian.</summary>
    [DataField]
    public string Department = "Civilian";

    /// <summary>vg13's <c>no_starting_money</c>: no account or money at all.</summary>
    [DataField]
    public bool NoStartingMoney;
}

/// <summary>
/// The money accounts tied to an ID card: the bank account number written on it (vg13's
/// <c>associated_account_number</c>) and its virtual wallet. The accounts themselves live on the server.
/// </summary>
[RegisterComponent]
public sealed partial class VgIdAccountComponent : Component
{
    [DataField]
    public int AccountNumber;

    [DataField]
    public int WalletNumber;
}
