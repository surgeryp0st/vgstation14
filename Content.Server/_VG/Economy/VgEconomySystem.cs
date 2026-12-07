using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Economy;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Events;
using Content.Shared.PDA;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Economy;

/// <summary>
/// vg13's economy (<c>code/modules/Economy</c>): money accounts, card payments and payroll. Accounts live here for
/// the round, as on vg13's central accounts database; ID cards carry the numbers (<see cref="VgIdAccountComponent"/>).
/// Payments don't prompt anyone: a machine calls <see cref="TryChargeCard"/> and, on
/// <see cref="VgChargeResult.NeedPin"/> or <see cref="VgChargeResult.NeedWalletChoice"/>, asks in its own window and
/// calls again with the answer.
/// </summary>
public sealed partial class VgEconomySystem : EntitySystem
{
    /// <summary>vg13's DEPARTMENT_START_FUNDS and DEPARTMENT_START_WAGE.</summary>
    public const int DepartmentStartFunds = 500;
    public const int DepartmentStartWage = 100;

    public static readonly string[] Departments = { "Command", "Medical", "Engineering", "Science", "Security", "Cargo", "Civilian" };

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;

    private readonly Dictionary<int, VgMoneyAccount> _accounts = new();
    private readonly Dictionary<string, VgMoneyAccount> _departments = new();
    private int _nextAccountNumber;

    /// <summary>vg13's station_allowance: what Nanotrasen sends before each payday (every wage plus 10%).</summary>
    public int StationAllowance;

    /// <summary>vg13's latejoiner_allowance, added to the allowance at the next payday.</summary>
    public int LatejoinerAllowance;

    /// <summary>vg13's station_funding (kept between paydays) and station_bonus (reset after one).</summary>
    public int StationFunding;
    public int StationBonus;

    /// <summary>vg13's payroll_modifier from the last payday.</summary>
    public double PayrollModifier = 1;

    private TimeSpan? _nextPayday;
    private bool _allowancePending;

    public VgMoneyAccount? Station { get; private set; }
    public VgMoneyAccount? Vendor { get; private set; }
    public IReadOnlyDictionary<string, VgMoneyAccount> DepartmentAccounts => _departments;
    public IEnumerable<VgMoneyAccount> Accounts => _accounts.Values;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawn);
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        _accounts.Clear();
        _departments.Clear();
        Station = null;
        Vendor = null;
        StationAllowance = LatejoinerAllowance = StationFunding = StationBonus = 0;
        PayrollModifier = 1;
        _nextPayday = null;
        _allowancePending = false;
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        EnsureSetup();
        // vg13's wageSetup: the first allowance goes out at round start, once the roundstart crew have accounts
        // (they spawn after this event), so it waits for the first update in the round.
        _allowancePending = true;
        _nextPayday = _timing.CurTime + TimeSpan.FromSeconds(_cfg.GetCVar(VgCCVars.WageInterval));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_allowancePending && _ticker.RunLevel == GameRunLevel.InRound)
        {
            _allowancePending = false;
            if (_cfg.GetCVar(VgCCVars.WagesEnabled))
                PayStationAllowance();
        }
        if (_nextPayday is not { } payday || _timing.CurTime < payday)
            return;
        _nextPayday = payday + TimeSpan.FromSeconds(Math.Max(10, _cfg.GetCVar(VgCCVars.WageInterval)));
        if (_cfg.GetCVar(VgCCVars.WagesEnabled))
            WagePayout();
    }

    #region Accounts

    /// <summary>Creates the station, department and vendor accounts if they don't exist yet (vg13's account_database/New).</summary>
    public void EnsureSetup()
    {
        if (Station != null)
            return;

        _nextAccountNumber = _random.Next(111111, 999999);
        Station = NewAccount($"{StationName()} Station Account", 0, log: false);
        Station.Number = UniqueNumber(() => _random.Next(11111, 99999));
        Log(Station, "Account creation", 0, "Biesel GalaxyNet Terminal #277", date: $"2nd April, {GameYear()}", time: "11:24");

        foreach (var department in Departments)
        {
            var account = NewAccount($"{department} Account", DepartmentStartFunds, log: false);
            account.Number = UniqueNumber(() => _random.Next(11111, 99999));
            account.WageGain = DepartmentStartWage;
            account.StationAccount = true;
            StationAllowance += DepartmentStartWage + DepartmentStartWage / 10; // 10% overhead
            Log(account, "Account creation", account.Money, "Biesel GalaxyNet Terminal #277", date: $"2nd April, {GameYear()}", time: "11:24");
            _departments[department] = account;
        }

        Vendor = CreateAccount("Vendor", 0, hidden: true, stationAccount: false);
    }

    /// <summary>vg13's create_account: a new account with a random PIN and a backdated creation entry.</summary>
    public VgMoneyAccount CreateAccount(string owner, int funds, int wage = 0, VgAccountSecurity security = VgAccountSecurity.ManualLogin,
        int walletRatio = 50, bool hidden = false, bool stationAccount = true)
    {
        var account = NewAccount(owner, funds, log: false);
        account.WageGain = wage;
        account.Security = security;
        account.WalletWageRatio = walletRatio;
        account.Hidden = hidden;
        account.StationAccount = stationAccount;
        account.Number = UniqueNumber(() => _random.Next(11111, 99999));

        // vg13 backdates new accounts to a day before the round, from a random GalaxyNet terminal.
        var now = DateTime.UtcNow;
        var date = $"{now.AddDays(-1).Day} {now:MMMM}, {GameYear()}";
        var time = $"{_random.Next(0, 24)}:{_random.Next(11, 60)}";
        Log(account, "Account creation", funds, $"NTGalaxyNet Terminal #{_random.Next(111, 1112):D4}", owner, date, time);
        return account;
    }

    /// <summary>vg13's update_virtual_wallet: an ID card's wallet, which needs no PIN.</summary>
    public VgMoneyAccount CreateVirtualWallet(string owner, int funds)
    {
        var wallet = NewAccount(owner, funds, log: false);
        wallet.Virtual = true;
        wallet.StationAccount = false;
        wallet.Number = UniqueNumber(() => _nextAccountNumber += _random.Next(1, 26));
        return wallet;
    }

    private VgMoneyAccount NewAccount(string owner, int funds, bool log)
    {
        var account = new VgMoneyAccount
        {
            OwnerName = owner,
            Money = funds,
            Pin = _random.Next(1111, 10000),
        };
        if (log)
            Log(account, "Account creation", funds, "Biesel GalaxyNet Terminal #277");
        return account;
    }

    private int UniqueNumber(Func<int> next)
    {
        int number;
        do
        {
            number = next();
        } while (number == 0 || _accounts.ContainsKey(number));
        return number;
    }

    private VgMoneyAccount Register(VgMoneyAccount account)
    {
        _accounts[account.Number] = account;
        return account;
    }

    public VgMoneyAccount? GetAccount(int number) => number != 0 && _accounts.TryGetValue(number, out var account) ? account : null;

    public VgMoneyAccount? GetDepartment(string department) => _departments.GetValueOrDefault(department);

    /// <summary>The bank account an ID card is tied to.</summary>
    public VgMoneyAccount? GetCardAccount(EntityUid card) =>
        TryComp<VgIdAccountComponent>(card, out var id) ? GetAccount(id.AccountNumber) : null;

    /// <summary>An ID card's virtual wallet, made empty if it has none yet (as vg13's update_virtual_wallet).</summary>
    public VgMoneyAccount GetWallet(EntityUid card)
    {
        var id = EnsureComp<VgIdAccountComponent>(card);
        if (GetAccount(id.WalletNumber) is { Virtual: true } wallet)
            return wallet;
        var name = TryComp<IdCardComponent>(card, out var idCard) ? idCard.FullName ?? Name(card) : Name(card);
        wallet = Register(CreateVirtualWallet(name, 0));
        id.WalletNumber = wallet.Number;
        return wallet;
    }

    /// <summary>Adds a line to an account's log (vg13's /datum/transaction/New).</summary>
    public void Log(VgMoneyAccount account, string purpose, int amount, string terminal, string? target = null, string? date = null, string? time = null)
    {
        account.Log.Add(new VgTransaction(target ?? account.OwnerName, purpose, amount, date ?? DateString(), time ?? TimeString(), terminal));
        Register(account);

        // vg13 /datum/transaction/New() send2PDAs: PDAs holding the account's ID are told (not for backdated lines).
        if (!account.Virtual && amount != 0 && date == null)
        {
            var ev = new VgTransactionLoggedEvent(account, amount, terminal);
            RaiseLocalEvent(ref ev);
        }
    }

    #endregion

    #region Payments

    /// <summary>
    /// vg13's money_account/charge: moves money to <paramref name="dest"/> (or out of the economy when null) and logs
    /// it on both sides. Fails when the account can't cover it, unless it pays itself.
    /// </summary>
    public bool Charge(VgMoneyAccount from, int amount, VgMoneyAccount? dest, string purpose, string terminal = "",
        string destName = "UNKNOWN", string authorizedName = "")
    {
        if (amount > from.Money && from.Number != dest?.Number)
            return false;

        from.Money -= amount;
        if (dest != null)
        {
            dest.Money += amount;
            var sourceName = from.OwnerName + (authorizedName.Length > 0 ? $" charged as {authorizedName}" : "");
            if (terminal.Length > 0)
                sourceName += $" (via {terminal})";
            Log(dest, purpose, amount, terminal, sourceName);
        }

        var targetName = (dest?.OwnerName ?? destName) + (authorizedName.Length > 0 ? $" as {authorizedName}" : "");
        if (terminal.Length > 0)
            targetName += $" (via {terminal})";
        Log(from, purpose, -amount, terminal, targetName);
        return true;
    }

    /// <summary>
    /// vg13's charge_flow: pays <paramref name="amount"/> to <paramref name="dest"/> with an ID card (its virtual
    /// wallet first, then its bank account) or, with no card, a typed <paramref name="accountNumber"/>.
    /// <paramref name="pin"/> and <paramref name="spendWalletFirst"/> answer vg13's prompts: leave them null and the
    /// result says when one is needed. <paramref name="messages"/> gets vg13's terminal messages for the user.
    /// </summary>
    public VgChargeResult TryChargeCard(EntityUid? card, int? accountNumber, int amount, VgMoneyAccount? dest, string purpose,
        string terminal, int? pin, bool? spendWalletFirst, List<string> messages)
    {
        if (dest == null)
        {
            messages.Add("No destination account.");
            return VgChargeResult.NoDestination;
        }
        if (dest.Disabled)
        {
            messages.Add("Destination account disabled.");
            return VgChargeResult.MerchantDisabled;
        }

        VgMoneyAccount? primary = null;
        VgMoneyAccount? secondary = null;
        var primaryAmount = amount;
        var secondaryAmount = 0;

        if (card is { } cardUid)
        {
            var wallet = GetWallet(cardUid);
            primary = wallet;
            if (wallet.Money < amount)
            {
                var bank = GetCardAccount(cardUid);
                if (bank == null || bank.Money + wallet.Money < amount)
                {
                    messages.Add("Not enough funds to process transaction.");
                    return VgChargeResult.NotEnoughFunds;
                }
                if (wallet.Money > 0)
                {
                    if (spendWalletFirst == null)
                        return VgChargeResult.NeedWalletChoice;
                    if (spendWalletFirst == true)
                    {
                        secondary = wallet;
                        secondaryAmount = wallet.Money;
                        primaryAmount -= secondaryAmount;
                        messages.Add($"Using remaining virtual wallet on {Name(cardUid)} with a balance of {FormatMoney(secondaryAmount)}.");
                    }
                }
                primary = bank;
            }
        }
        else
        {
            primary = accountNumber is { } number ? GetAccount(number) : null;
            if (primary == null || primary.Virtual)
            {
                messages.Add("Bad account/pin combination.");
                return VgChargeResult.BadAccountPin;
            }
        }

        if (primary.Virtual)
        {
            messages.Add($"Using virtual wallet to charge {FormatMoney(primaryAmount)}.");
        }
        else
        {
            messages.Add(card != null
                ? $"Using account associated with {Name(card.Value)} to charge {FormatMoney(primaryAmount)}..."
                : $"Using account {primary.Number} to charge {FormatMoney(primaryAmount)}...");
            var security = VerifySecurity(card, primary, pin, messages);
            if (security != VgChargeResult.Success)
                return security;
        }

        if (secondary == null && primaryAmount > primary.Money && primary.Number != dest.Number)
        {
            messages.Add("Not enough funds to process transaction.");
            return VgChargeResult.NotEnoughFunds;
        }

        if (secondary != null && !Charge(secondary, secondaryAmount, dest, purpose, terminal))
            return VgChargeResult.NotEnoughFunds;
        if (!Charge(primary, primaryAmount, dest, purpose, terminal))
        {
            if (secondary != null)
            {
                messages.Add("Refunding virtual wallet.");
                Charge(secondary, -secondaryAmount, dest, "Refund due to lack of funds on secondary payment", terminal);
            }
            messages.Add("Not enough funds in account.");
            return VgChargeResult.NotEnoughFunds;
        }

        if (secondary != null)
            messages.Add($"Remaining balance on virtual wallet, {secondary.FormatBalance()}.");
        messages.Add($"Remaining balance on {(primary.Virtual ? "virtual wallet" : "bank account")}, {primary.FormatBalance()}.");
        return VgChargeResult.Success;
    }

    /// <summary>vg13's charge_flow_verify_security: only the highest level asks for the card and the PIN.</summary>
    public VgChargeResult VerifySecurity(EntityUid? card, VgMoneyAccount account, int? pin, List<string> messages)
    {
        if (card != null && (!TryComp<VgIdAccountComponent>(card, out var id) || id.AccountNumber != account.Number))
        {
            messages.Add($"The account information on {Name(card.Value)} does not match the requested account.");
            return VgChargeResult.SecurityLevel;
        }
        if (account.Disabled)
        {
            messages.Add("Account disabled.");
            return VgChargeResult.AccountDisabled;
        }
        if (account.Security != VgAccountSecurity.CardAndManualLogin)
            return VgChargeResult.Success;
        if (card == null)
        {
            messages.Add("Card Not Present transactions are not allowed for this account.");
            return VgChargeResult.SecurityLevel;
        }
        if (pin == null)
            return VgChargeResult.NeedPin;
        if (pin != account.Pin)
        {
            messages.Add("Bad account/pin combination.");
            return VgChargeResult.BadAccountPin;
        }
        return VgChargeResult.Success;
    }

    #endregion

    #region Crew

    private void OnPlayerSpawn(PlayerSpawnCompleteEvent ev)
    {
        var pay = ev.JobId != null && _proto.TryIndex<VgJobPayPrototype>(ev.JobId, out var proto) ? proto : null;
        if (pay?.NoStartingMoney == true)
            return;
        EnsureSetup();

        var wage = pay?.Wage ?? 50;
        var bankFunds = _random.Next(100, 251);
        var walletFunds = _random.Next(100, 251);
        var name = ev.Profile.Name;
        var account = Register(CreateAccount(name, bankFunds, wage, VgAccountSecurity.AutoLogin));

        if (ev.LateJoin)
            LatejoinerAllowance += wage + wage / 10;
        else
            StationAllowance += wage + wage / 10;

        var lines = new List<string>();
        if (_idCard.TryFindIdCard(ev.Mob, out var idCard))
        {
            var id = EnsureComp<VgIdAccountComponent>(idCard);
            id.AccountNumber = account.Number;
            var wallet = GetWallet(idCard);
            wallet.OwnerName = name;
            wallet.Money = walletFunds;
        }
        else
        {
            // No ID to put a wallet on: it all goes in the bank.
            account.Money += walletFunds;
            walletFunds = 0;
        }

        lines.Add($"<span class='danger'>Your bank account number is: <span class='darknotice'>{account.Number}</span>, your bank account pin is: <span class='darknotice'>{account.Pin}</span></span>");
        lines.Add($"<span class='danger'>Your virtual wallet funds are: <span class='darknotice'>{FormatMoney(walletFunds)}</span>, your bank account funds are: <span class='darknotice'>{account.FormatBalance()}</span></span>");
        lines.Add($"<span class='danger'>Your bank account security level is set to: <span class='darknotice'>{SecurityName(account.Security)}</span></span>");

        // Heads are told their department's account too.
        if (pay != null && IsHead(ev.JobId!) && GetDepartment(pay.Department) is { } department)
            lines.Add($"<span class='danger'>Your department's account number is: <span class='darknotice'>{department.Number}</span>, its pin is: <span class='darknotice'>{department.Pin}</span>, its funds are: <span class='darknotice'>{department.FormatBalance()}</span></span>");

        foreach (var line in lines)
            _chatLines.ToOne(ev.Mob, VgHtml.ToMarkup(line), ChatChannel.Server);
    }

    private bool IsHead(string job) => job is "Captain" or "HeadOfPersonnel" or "ChiefEngineer" or "ChiefMedicalOfficer"
        or "ResearchDirector" or "HeadOfSecurity" or "Quartermaster";

    public static string SecurityName(VgAccountSecurity level) => level switch
    {
        VgAccountSecurity.AutoLogin => "Zero",
        VgAccountSecurity.ManualLogin => "One",
        _ => "Two",
    };

    #endregion

    #region Payroll

    /// <summary>vg13's stationAllowance: Nanotrasen funds the station account for the next payday.</summary>
    public void PayStationAllowance()
    {
        EnsureSetup();
        var total = StationAllowance + StationFunding + StationBonus;
        Station!.Money += total;
        StationBonus = 0;
        Log(Station, "Nanotrasen station allowance", total, "Nanotrasen Payroll Server");
    }

    /// <summary>
    /// vg13's wagePayout: everything in the station account is split over the station's wages (the payroll
    /// modifier), the ID-in-PDA share goes to virtual wallets, the crew is told, and the next allowance comes in.
    /// </summary>
    public void WagePayout()
    {
        EnsureSetup();
        var station = Station!;

        if (LatejoinerAllowance > 0)
        {
            StationAllowance += LatejoinerAllowance;
            station.Money += LatejoinerAllowance;
            Log(station, "Nanotrasen new employee allowance", LatejoinerAllowance, "Nanotrasen Payroll Server");
            LatejoinerAllowance = 0;
        }

        var requested = _accounts.Values.Where(a => a.StationAccount && a.WageGain > 0).Sum(a => a.WageGain);
        PayrollModifier = requested > 0 ? (double) station.Money / requested : 1;
        Log(station, "Employee and Department salaries", -station.Money, "Account Database");
        station.Money = 0;

        var wallets = WalletsInPdas();
        foreach (var account in _accounts.Values.ToList())
        {
            if (account == station || account.WageGain == 0 || account.Virtual)
                continue;
            if (!account.StationAccount)
            {
                // vg13: off-station accounts get their wage from nowhere.
                account.Money += account.WageGain;
                Log(account, "mysterious transaction", account.WageGain, "unknown");
                continue;
            }

            var wage = (int) Math.Round(account.WageGain * PayrollModifier, MidpointRounding.AwayFromZero);
            var left = wage;
            if (wallets.TryGetValue(account.Number, out var cardWallets) && cardWallets.Count > 0)
            {
                var share = (int) Math.Round(wage * (account.WalletWageRatio / 100.0 / cardWallets.Count), MidpointRounding.AwayFromZero);
                foreach (var wallet in cardWallets)
                {
                    left -= share;
                    wallet.Money += share;
                    if (share > 0)
                        Log(wallet, "Nanotrasen employee payroll", share, station.OwnerName);
                }
            }
            account.Money += left;
            if (left > 0)
                Log(account, "Nanotrasen employee payroll", left, station.OwnerName);
        }

        var change = (int) Math.Round(100 * PayrollModifier - 100, MidpointRounding.AwayFromZero);
        var message = PayrollModifier > 1.1
            ? $"Payroll has been processed. Thanks to the high productivity of the station staff, all wages have been increased by {change}%."
            : PayrollModifier < 1
                ? $"Payroll has been processed. Financial mismanagement has resulted in all wages being reduced by {change}%."
                : "Payroll has been processed. All eligible accounts have received their paycheck as a direct deposit.";
        _chat.DispatchGlobalAnnouncement(message, "Quarter-Hourly Salary", playSound: false);

        PayStationAllowance();
    }

    /// <summary>The virtual wallets of ID cards worn in PDAs, by the bank account the card is tied to.</summary>
    private Dictionary<int, List<VgMoneyAccount>> WalletsInPdas()
    {
        var result = new Dictionary<int, List<VgMoneyAccount>>();
        var query = EntityQueryEnumerator<VgIdAccountComponent>();
        while (query.MoveNext(out var uid, out var id))
        {
            if (id.AccountNumber == 0 || !_container.TryGetContainingContainer(uid, out var container) || !HasComp<PdaComponent>(container.Owner))
                continue;
            if (GetAccount(id.WalletNumber) is not { Virtual: true } wallet)
                continue;
            if (!result.TryGetValue(id.AccountNumber, out var list))
                result[id.AccountNumber] = list = new List<VgMoneyAccount>();
            list.Add(wallet);
        }
        return result;
    }

    #endregion

    #region Formatting

    /// <summary>vg13's num2septext with a dollar sign: $1,234.</summary>
    public static string FormatMoney(int amount) => (amount < 0 ? "-$" : "$") + Math.Abs(amount).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>vg13's game_year: this year plus 544.</summary>
    public static int GameYear() => DateTime.UtcNow.Year + 544;

    /// <summary>vg13's current_date_string: "5 December, 2570".</summary>
    public static string DateString() => $"{DateTime.UtcNow.Day} {DateTime.UtcNow:MMMM}, {GameYear()}";

    /// <summary>vg13's worldtime2text: station time, starting at 12:00.</summary>
    public string TimeString()
    {
        var time = _ticker.RoundDuration() + TimeSpan.FromHours(12);
        return $"{(int) time.TotalHours % 24:D2}:{time.Minutes:D2}";
    }

    public string StationName()
    {
        var query = EntityQueryEnumerator<Content.Shared.Station.Components.StationDataComponent>();
        return query.MoveNext(out var station, out _) ? Name(station) : "Space Station 13";
    }

    #endregion
}
