using System.Linq;
using Content.Server._VG.Chat;
using Content.Server._VG.NanoUI;
using Content.Server.Hands.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared.Access.Components;
using Content.Shared.Chat;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._VG.Economy;

/// <summary>
/// vg13's ATM (<c>code/game/machinery/ATM.dm</c>) with a NanoUI window: log in with the worn ID (security level
/// zero) or an account number and PIN, withdraw, deposit cash, move money between the bank and the inserted ID's
/// virtual wallet, transfer to other accounts, read the log, change the security level and print a statement.
/// </summary>
public sealed partial class VgAtmSystem : EntitySystem
{
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgCashSystem _cash = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    private static readonly SoundSpecifier Polaroid = new SoundCollectionSpecifier("VgPolaroid");
    private static readonly SoundSpecifier BuzzTwo = new SoundPathSpecifier("/Audio/Machines/buzz-two.ogg");
    private static readonly SoundSpecifier BuzzSigh = new SoundPathSpecifier("/Audio/Machines/buzz-sigh.ogg");
    private static readonly SoundSpecifier TwoBeep = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
    private static readonly SoundSpecifier Chime = new SoundPathSpecifier("/Audio/Machines/chime.ogg");

    /// <summary>vg13's num_financial_terminals, for machine ids.</summary>
    private int _terminals;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _terminals = 0);
        SubscribeLocalEvent<VgAtmComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgAtmComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<VgAtmComponent, AfterActivatableUIOpenEvent>(OnOpened);
        SubscribeLocalEvent<VgAtmComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgAtmComponent, EntInsertedIntoContainerMessage>(OnCardInserted);
        SubscribeLocalEvent<VgAtmComponent, EntRemovedFromContainerMessage>(OnCardRemoved);
        SubscribeLocalEvent<VgAtmComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgAtmComponent, VgNanoActionEvent>(OnAction);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgAtmComponent>();
        while (query.MoveNext(out var uid, out var atm))
        {
            if (atm.Account != 0 && now >= atm.LoginUntil)
            {
                atm.Account = 0;
                _nano.Update(uid);
            }
            if (atm.IncorrectTries != 0 && atm.LockedUntil != TimeSpan.Zero && now >= atm.LockedUntil)
            {
                atm.IncorrectTries = 0;
                atm.LockedUntil = TimeSpan.Zero;
                _nano.Update(uid);
            }
        }
    }

    private void OnMapInit(Entity<VgAtmComponent> ent, ref MapInitEvent args)
    {
        _terminals++;
        ent.Comp.MachineId = $"{_economy.StationName()} ATM #{_terminals:D4}";
    }

    private void OnOpenAttempt(Entity<VgAtmComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!HasComp<BorgChassisComponent>(args.User) && !HasComp<StationAiHeldComponent>(args.User))
            return;
        Say(args.User, "vg-atm-silicon");
        args.Cancel();
    }

    /// <summary>vg13's scan_user: a worn ID whose account needs no PIN logs straight in.</summary>
    private void OnOpened(Entity<VgAtmComponent> ent, ref AfterActivatableUIOpenEvent args)
    {
        if (ent.Comp.Account != 0 || !TryGetWornId(args.User, out var id))
            return;
        if (_economy.GetCardAccount(id) is not { Security: VgAccountSecurity.AutoLogin } account)
            return;
        Login(ent, account);
        Say(args.User, "vg-atm-access-granted", ("owner", account.OwnerName));
        _nano.Update(ent);
    }

    private void OnInteractUsing(Entity<VgAtmComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<VgCashComponent>(args.Used, out var cash))
            return;
        if (GetAccount(ent) is not { Disabled: false } account)
            return;
        args.Handled = true;

        var amount = _cash.GetWorth((args.Used, cash));
        account.Money += amount;
        _economy.Log(account, "Credit deposit", amount, ent.Comp.MachineId, Name(args.User));
        _audio.PlayPvs(Polaroid, ent);
        Say(args.User, "vg-atm-deposit", ("amount", amount));
        QueueDel(args.Used);
        Touch(ent);
    }

    private void OnCardInserted(Entity<VgAtmComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != VgAtmComponent.CardSlot)
            return;
        // vg13 logs out when the card isn't the logged-in account's.
        if (ent.Comp.Account != 0 && (!TryComp<VgIdAccountComponent>(args.Entity, out var id) || id.AccountNumber != ent.Comp.Account))
            ent.Comp.Account = 0;
        _nano.Update(ent);
    }

    private void OnCardRemoved(Entity<VgAtmComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != VgAtmComponent.CardSlot)
            return;
        ent.Comp.Account = 0;
        _nano.Update(ent);
    }

    #region Window

    public sealed record AtmLogLine(string Date, string Time, string Target, string Purpose, int Amount, string Terminal);

    public sealed record AtmData(
        string MachineId,
        string Card,
        bool HasCard,
        bool CardIsId,
        bool LockedDown,
        bool LoggedIn,
        string Owner,
        int AccountNumber,
        int Balance,
        bool Disabled,
        int Security,
        int Screen,
        int Wallet,
        int WageRatio,
        List<AtmLogLine> Log);

    private void OnData(Entity<VgAtmComponent> ent, ref VgNanoDataEvent args)
    {
        var card = GetCard(ent);
        var account = GetAccount(ent);
        var wallet = card != null && account != null && HasComp<IdCardComponent>(card) ? _economy.GetWallet(card.Value).Money : 0;
        args.Data = new AtmData(
            ent.Comp.MachineId,
            card is { } c ? Name(c) : "------",
            card != null,
            card != null && HasComp<IdCardComponent>(card),
            IsLockedDown(ent),
            account != null,
            account?.OwnerName ?? string.Empty,
            account?.Number ?? 0,
            account?.Money ?? 0,
            account?.Disabled ?? false,
            (int) (account?.Security ?? 0),
            (int) ent.Comp.Screen,
            wallet,
            account?.WalletWageRatio ?? 0,
            account == null || ent.Comp.Screen != VgAtmScreen.Log
                ? new List<AtmLogLine>()
                : account.Log.Select(t => new AtmLogLine(t.Date, t.Time, t.Target, t.Purpose, t.Amount, t.SourceTerminal)).ToList());
    }

    private void OnAction(Entity<VgAtmComponent> ent, ref VgNanoActionEvent args)
    {
        var user = args.Actor;
        var account = GetAccount(ent);
        // vg13's CAN_INTERACT_WITH_ACCOUNT.
        var usable = account is { Disabled: false };

        switch (args.Action)
        {
            case "card":
                CardButton(ent, user);
                break;

            case "login":
                if (!IsLockedDown(ent))
                    AttemptLogin(ent, user, args);
                break;

            case "logout":
                ent.Comp.Account = 0;
                break;

            case "screen" when account != null && args.TryGetInt("value", out var screen):
                if (Enum.IsDefined(typeof(VgAtmScreen), (byte) Math.Clamp(screen, 0, 255)))
                    ent.Comp.Screen = (VgAtmScreen) screen;
                break;

            case "toggle" when account != null:
                account.Disabled = !account.Disabled;
                Say(user, account.Disabled ? "vg-atm-account-disabled" : "vg-atm-account-enabled");
                break;

            case "security" when account != null && args.TryGetInt("value", out var level):
                // A disabled account can't drop to level zero.
                account.Security = (VgAccountSecurity) Math.Clamp(level, account.Disabled ? 1 : 0, 2);
                break;

            case "wage" when account != null && args.TryGetInt("value", out var ratio):
                account.WalletWageRatio = Math.Clamp(ratio, 0, 100);
                break;

            case "withdraw" when usable && TryAmount(user, args, out var amount):
                Withdraw(ent, user, account!, amount);
                break;

            case "to_wallet" when usable && TryAmount(user, args, out var amount):
                MoveWallet(ent, user, account!, amount, true);
                break;

            case "from_wallet" when usable && TryAmount(user, args, out var amount):
                MoveWallet(ent, user, account!, amount, false);
                break;

            case "transfer" when usable && TryAmount(user, args, out var amount):
                Transfer(ent, user, account!, amount, args);
                break;

            case "statement" when usable:
                PrintStatement(ent, user, account!);
                break;
        }

        if (GetAccount(ent) != null)
            Touch(ent);
    }

    #endregion

    #region Actions

    /// <summary>vg13's insert_card link: ejects the card to the user's hand, or takes the ID in their hand.</summary>
    private void CardButton(Entity<VgAtmComponent> ent, EntityUid user)
    {
        if (!_slots.TryGetSlot(ent.Owner, VgAtmComponent.CardSlot, out var slot))
            return;
        if (slot.HasItem)
            _slots.TryEjectToHands(ent, slot, user, true);
        else
            _slots.TryInsertFromHand(ent, slot, user, true);
    }

    /// <summary>vg13's attempt_auth.</summary>
    private void AttemptLogin(Entity<VgAtmComponent> ent, EntityUid user, VgNanoActionEvent args)
    {
        var card = GetCard(ent);
        var cardNumber = card != null && TryComp<VgIdAccountComponent>(card, out var id) ? id.AccountNumber : 0;
        if (!args.TryGetInt("account", out var number) || number == 0)
            number = cardNumber;
        args.TryGetInt("pin", out var pin);

        var passed = card != null && cardNumber == number ? VgAccountSecurity.CardAndManualLogin : VgAccountSecurity.ManualLogin;
        var account = _economy.GetAccount(number);
        if (account != null && !account.Virtual && account.Security <= passed
            && (account.Security == VgAccountSecurity.AutoLogin || account.Pin == pin))
        {
            _audio.PlayPvs(TwoBeep, ent);
            Login(ent, account);
            Say(user, "vg-atm-access-granted", ("owner", account.OwnerName));
            ent.Comp.PreviousAccount = number;
            return;
        }

        ent.Comp.IncorrectTries++;
        if (ent.Comp.PreviousAccount == number)
        {
            if (ent.Comp.IncorrectTries > ent.Comp.MaxPinAttempts)
            {
                ent.Comp.LockedUntil = _timing.CurTime + ent.Comp.LockdownTime;
                _audio.PlayPvs(BuzzTwo, ent);
                if (account != null)
                    _economy.Log(account, "Unauthorised login attempt", 0, ent.Comp.MachineId);
            }
            else
            {
                Say(user, "vg-atm-wrong-pin-tries", ("left", ent.Comp.MaxPinAttempts - ent.Comp.IncorrectTries));
                _audio.PlayPvs(BuzzSigh, ent);
            }
        }
        else
        {
            Say(user, "vg-atm-wrong-pin");
            ent.Comp.IncorrectTries = 0;
        }
        ent.Comp.PreviousAccount = number;
    }

    private void Login(Entity<VgAtmComponent> ent, VgMoneyAccount account)
    {
        ent.Comp.Account = account.Number;
        ent.Comp.Screen = VgAtmScreen.Main;
        ent.Comp.LoginUntil = _timing.CurTime + ent.Comp.LoginTime;
        _economy.Log(account, "Remote terminal access", 0, ent.Comp.MachineId);
    }

    /// <summary>vg13's withdrawal and withdraw_arbitrary_sum.</summary>
    private void Withdraw(Entity<VgAtmComponent> ent, EntityUid user, VgMoneyAccount account, int amount)
    {
        if (amount > account.Money)
        {
            Say(user, "vg-atm-not-enough");
            return;
        }
        _audio.PlayPvs(Chime, ent);
        if (amount > ent.Comp.MaxWithdrawal)
        {
            Say(user, "vg-atm-withdraw-limit", ("max", ent.Comp.MaxWithdrawal));
            amount = ent.Comp.MaxWithdrawal;
        }
        account.Money -= amount;
        _economy.Log(account, "Credit withdrawal", -amount, ent.Comp.MachineId, Name(user));

        // vg13: into a worn wallet as cash, into a worn PDA's or ID's virtual wallet, or cash in hand.
        if (_inventory.TryGetSlotEntity(user, "id", out var worn))
        {
            if (TryComp<PdaComponent>(worn, out var pda))
            {
                if (pda.ContainedId is { } pdaId)
                {
                    AddToWallet(pdaId, amount, user, ent);
                    _audio.PlayPvs(Polaroid, worn.Value);
                    Say(user, "vg-atm-to-virtual-wallet");
                    return;
                }
            }
            else if (HasComp<IdCardComponent>(worn))
            {
                AddToWallet(worn.Value, amount, user, ent);
                Say(user, "vg-atm-to-virtual-wallet");
                return;
            }
            else if (TryComp<StorageComponent>(worn, out var wallet))
            {
                foreach (var chip in _cash.DispenseCash(amount, Transform(user).Coordinates))
                {
                    if (!_storage.Insert(worn.Value, chip, out _, user, wallet, playSound: false))
                        _hands.PickupOrDrop(user, chip);
                }
                Say(user, "vg-atm-to-physical-wallet");
                return;
            }
        }

        foreach (var chip in _cash.DispenseCash(amount, Transform(user).Coordinates))
        {
            _hands.PickupOrDrop(user, chip);
        }
    }

    /// <summary>vg13's add_to_virtual_wallet.</summary>
    private void AddToWallet(EntityUid card, int amount, EntityUid user, EntityUid source)
    {
        var wallet = _economy.GetWallet(card);
        wallet.Money += amount;
        _economy.Log(wallet, "Currency deposit", amount, Name(source), Name(user));
    }

    /// <summary>vg13's withdraw_to_wallet and deposit_from_wallet.</summary>
    private void MoveWallet(Entity<VgAtmComponent> ent, EntityUid user, VgMoneyAccount account, int amount, bool toWallet)
    {
        if (GetCard(ent) is not { } card || !HasComp<IdCardComponent>(card))
        {
            Say(user, toWallet ? "vg-atm-need-id-to" : "vg-atm-need-id-from");
            return;
        }

        var wallet = _economy.GetWallet(card);
        var from = toWallet ? account : wallet;
        if (amount > from.Money)
        {
            Say(user, "vg-atm-not-enough");
            return;
        }

        var to = toWallet ? wallet : account;
        from.Money -= amount;
        to.Money += amount;
        var purpose = toWallet ? "Credit transfer to wallet" : "Credit transfer from wallet";
        _economy.Log(account, purpose, toWallet ? -amount : amount, ent.Comp.MachineId, wallet.OwnerName);
        _economy.Log(wallet, purpose, toWallet ? amount : -amount, ent.Comp.MachineId, account.OwnerName);
    }

    /// <summary>vg13's transfer, through charge_to_account.</summary>
    private void Transfer(Entity<VgAtmComponent> ent, EntityUid user, VgMoneyAccount account, int amount, VgNanoActionEvent args)
    {
        if (amount > account.Money)
        {
            Say(user, "vg-atm-not-enough");
            return;
        }

        args.TryGetInt("target", out var targetNumber);
        var purpose = args.TryGetString("purpose", out var p) && p.Trim().Length > 0 ? p.Trim() : "Funds transfer";
        if (purpose.Length > 256)
            purpose = purpose[..256];

        var target = _economy.GetAccount(targetNumber);
        if (target == null || target.Virtual || target.Disabled || target.Number == account.Number)
        {
            Say(user, "vg-atm-transfer-failed");
            return;
        }

        account.Money -= amount;
        target.Money += amount;
        _economy.Log(target, purpose, amount, ent.Comp.MachineId, account.OwnerName);
        _economy.Log(account, purpose, -amount, ent.Comp.MachineId, $"Account #{targetNumber}");
        Say(user, "vg-atm-transfer-done");
    }

    /// <summary>vg13's balance_statement: a stamped paper.</summary>
    private void PrintStatement(Entity<VgAtmComponent> ent, EntityUid user, VgMoneyAccount account)
    {
        if (_timing.CurTime < ent.Comp.NextPrint)
        {
            Say(user, "vg-atm-print-error", ("atm", ent.Owner));
            return;
        }
        ent.Comp.NextPrint = _timing.CurTime + ent.Comp.PrintDelay;

        var paper = Spawn("Paper", Transform(ent).Coordinates);
        _meta.SetEntityName(paper, Loc.GetString("vg-atm-statement-name", ("owner", account.OwnerName)));
        _paper.SetContent(paper, Loc.GetString("vg-atm-statement",
            ("owner", account.OwnerName),
            ("number", account.Number),
            ("balance", VgEconomySystem.FormatMoney(account.Money)),
            ("time", _economy.TimeString()),
            ("date", VgEconomySystem.DateString()),
            ("terminal", ent.Comp.MachineId)));
        if (TryComp<PaperComponent>(paper, out var paperComp))
        {
            _paper.TryStamp((paper, paperComp),
                new StampDisplayInfo { StampedName = Loc.GetString("vg-atm-stamp"), StampedColor = Color.FromHex("#006600") },
                "paper_stamp-centcom");
        }
        _audio.PlayPvs(Polaroid, ent);
        _hands.PickupOrDrop(user, paper);
    }

    #endregion

    #region Helpers

    private EntityUid? GetCard(Entity<VgAtmComponent> ent) => _slots.GetItemOrNull(ent.Owner, VgAtmComponent.CardSlot);

    private VgMoneyAccount? GetAccount(Entity<VgAtmComponent> ent) => _economy.GetAccount(ent.Comp.Account);

    private bool IsLockedDown(Entity<VgAtmComponent> ent) => ent.Comp.LockedUntil > _timing.CurTime;

    /// <summary>Any use keeps the login alive.</summary>
    private void Touch(Entity<VgAtmComponent> ent)
    {
        ent.Comp.LoginUntil = _timing.CurTime + ent.Comp.LoginTime;
        _nano.Update(ent);
    }

    private bool TryGetWornId(EntityUid user, out EntityUid id)
    {
        id = default;
        if (!_inventory.TryGetSlotEntity(user, "id", out var worn))
            return false;
        if (TryComp<PdaComponent>(worn, out var pda))
        {
            if (pda.ContainedId is not { } contained)
                return false;
            id = contained;
            return true;
        }
        id = worn.Value;
        return HasComp<IdCardComponent>(worn);
    }

    private bool TryAmount(EntityUid user, VgNanoActionEvent args, out int amount)
    {
        if (args.TryGetInt("value", out amount) && amount > 0)
            return true;
        Say(user, "vg-atm-bad-amount");
        return false;
    }

    private void Say(EntityUid user, string loc, params (string, object)[] args)
    {
        _chat.ToOne(user, VgHtml.ToMarkup(Loc.GetString(loc, args)), ChatChannel.Server);
    }

    #endregion
}
