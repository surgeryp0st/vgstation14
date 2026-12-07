namespace Content.Server._VG.Economy;

/// <summary>vg13's account security levels (<c>__DEFINES/economy.dm</c>).</summary>
public enum VgAccountSecurity : byte
{
    /// <summary>Identified from the worn ID; only the account number is needed.</summary>
    AutoLogin = 0,

    /// <summary>Account number and PIN at terminals.</summary>
    ManualLogin = 1,

    /// <summary>The card must be present, and the PIN is asked for every payment.</summary>
    CardAndManualLogin = 2,
}

/// <summary>vg13's <c>/datum/money_account</c>.</summary>
public sealed class VgMoneyAccount
{
    public string OwnerName = string.Empty;
    public int Number;
    public int Pin;
    public int Money;
    public VgAccountSecurity Security = VgAccountSecurity.ManualLogin;

    /// <summary>An ID card's virtual wallet rather than a bank account: no PIN, no account database.</summary>
    public bool Virtual;

    /// <summary>Percent of a payday that goes to the virtual wallet of an ID worn in a PDA.</summary>
    public int WalletWageRatio = 50;

    /// <summary>Paid every payday.</summary>
    public int WageGain;

    public bool Disabled;

    /// <summary>Not listed in the accounts database.</summary>
    public bool Hidden;

    /// <summary>One of the station's accounts, paid from the station account on payday.</summary>
    public bool StationAccount;

    public readonly List<VgTransaction> Log = new();

    /// <summary>vg13's fmtBalance: $1,234.</summary>
    public string FormatBalance() => VgEconomySystem.FormatMoney(Money);
}

/// <summary>vg13's <c>/datum/transaction</c>: one line of an account's log.</summary>
public sealed record VgTransaction(string Target, string Purpose, int Amount, string Date, string Time, string SourceTerminal);

/// <summary>vg13's <c>CARD_CAPTURE_*</c> results of a card payment.</summary>
public enum VgChargeResult : byte
{
    Success,
    General,
    NotEnoughFunds,
    AccountDisabled,
    MerchantDisabled,
    BadAccountPin,
    SecurityLevel,
    NoDestination,

    /// <summary>The account needs its PIN: ask and try again with it.</summary>
    NeedPin,

    /// <summary>The virtual wallet can't cover it: ask whether to spend what's left in it first, and try again.</summary>
    NeedWalletChoice,
}

/// <summary>Raised (broadcast) when money moves on a bank account, for the PDAs that watch it.</summary>
[ByRefEvent]
public readonly record struct VgTransactionLoggedEvent(VgMoneyAccount Account, int Amount, string Terminal);
