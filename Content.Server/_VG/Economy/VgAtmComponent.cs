namespace Content.Server._VG.Economy;

/// <summary>vg13's ATM (<c>/obj/machinery/atm</c>). The card goes in the <c>atm_card</c> item slot.</summary>
[RegisterComponent, Access(typeof(VgAtmSystem))]
public sealed partial class VgAtmComponent : Component
{
    public const string CardSlot = "atm_card";

    /// <summary>vg13's machine_id: "Station ATM #0001".</summary>
    [ViewVariables]
    public string MachineId = string.Empty;

    /// <summary>The account logged in, or 0.</summary>
    [ViewVariables]
    public int Account;

    [ViewVariables]
    public VgAtmScreen Screen;

    [ViewVariables]
    public int IncorrectTries;

    [ViewVariables]
    public int PreviousAccount;

    /// <summary>Locked down after too many wrong PINs on one account, until this time.</summary>
    [ViewVariables]
    public TimeSpan LockedUntil;

    /// <summary>A login lasts until this time (vg13: 120 machine ticks).</summary>
    [ViewVariables]
    public TimeSpan LoginUntil;

    [ViewVariables]
    public TimeSpan NextPrint;

    [DataField]
    public int MaxPinAttempts = 3;

    [DataField]
    public TimeSpan LoginTime = TimeSpan.FromSeconds(240);

    [DataField]
    public TimeSpan LockdownTime = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(10);

    /// <summary>vg13 caps one withdrawal "to prevent crashes".</summary>
    [DataField]
    public int MaxWithdrawal = 10000;
}

public enum VgAtmScreen : byte
{
    Main = 0,
    Security = 1,
    Transfer = 2,
    Log = 3,
}
