using System.Linq;
using System.Text;
using Content.Server._VG.Chat;
using Content.Server._VG.NanoUI;
using Content.Server.Chat.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Utility;

namespace Content.Server._VG.Economy;

/// <summary>vg13's point of sale (code/modules/Economy/POS.dm) with a NanoUI window. See <see cref="VgPosComponent"/>.</summary>
public sealed class VgPosSystem : EntitySystem
{
    [Dependency] private ChatSystem _speech = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgCashSystem _cash = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    /// <summary>vg13: change comes in a box.</summary>
    private const string ChangeBox = "BoxCardboard";

    private int _nextId = 1;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _nextId = 1);
        SubscribeLocalEvent<VgPosComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgPosComponent, PowerChangedEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgPosComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgPosComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgPosComponent, VgNanoActionEvent>(OnAction);
    }

    private void OnMapInit(Entity<VgPosComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Id = _nextId++;
        UpdateIcon(ent);
    }

    /// <summary>The account sales go to: the linked one, else the department's, else the station's.</summary>
    public VgMoneyAccount? Linked(VgPosComponent comp)
    {
        if (_economy.GetAccount(comp.LinkedAccount) is { } linked)
            return linked;
        _economy.EnsureSetup();
        var account = comp.Department != null ? _economy.GetDepartment(comp.Department) : null;
        account ??= _economy.Station;
        comp.LinkedAccount = account?.Number ?? 0;
        return account;
    }

    private void UpdateIcon(Entity<VgPosComponent> ent)
    {
        var state = !_power.IsPowered(ent.Owner) ? VgPosState.Off : ent.Comp.LoggedIn != null ? VgPosState.Working : VgPosState.Standby;
        _appearance.SetData(ent, VgPosVisuals.State, state);
    }

    #region Order

    /// <summary>vg13 to_valid_subtotal: whole credits, and never rounded down to nothing.</summary>
    public static int Subtotal(VgPosComponent comp)
    {
        var total = comp.Lines.Sum(l => l.Units * l.Price);
        return total > 0 ? Math.Max(1, Whole(total)) : 0;
    }

    /// <summary>vg13 round_to_lowest_denomination, to this port's whole credits: halves go up.</summary>
    public static int Whole(float amount) => (int) MathF.Round(amount, MidpointRounding.AwayFromZero);

    public static int Taxes(int subtotal) => Whole(VgPosComponent.TaxRate * subtotal);

    public void AddProduct(Entity<VgPosComponent> ent, string name, int price)
    {
        name = name.Trim();
        if (name.Length == 0)
            return;
        ent.Comp.Products.Add(new VgPosLine { Name = name.Length > 48 ? name[..48] : name, Price = Math.Max(1, price) });
    }

    public void AddToOrder(Entity<VgPosComponent> ent, int product, float units)
    {
        if (product < 0 || product >= ent.Comp.Products.Count || units <= 0 || !float.IsFinite(units))
            return;
        var p = ent.Comp.Products[product];
        ent.Comp.Lines.Add(new VgPosLine { Name = p.Name, Price = p.Price, Units = MathF.Min(units, 10000) });
    }

    public void Finalize(Entity<VgPosComponent> ent)
    {
        var subtotal = Subtotal(ent.Comp);
        ent.Comp.CreditsNeeded = subtotal + Taxes(subtotal);
        Speak(ent, Loc.GetString("vg-pos-total", ("total", VgEconomySystem.FormatMoney(ent.Comp.CreditsNeeded))));
        ent.Comp.Screen = VgPosScreen.Finalize;
    }

    public void Reset(Entity<VgPosComponent> ent)
    {
        if (ent.Comp.CreditsHeld > 0)
        {
            Buzz(ent);
            DispenseChange(ent, ent.Comp.CreditsHeld);
            ent.Comp.CreditsHeld = 0;
        }
        NewOrder(ent);
    }

    private void NewOrder(Entity<VgPosComponent> ent)
    {
        ent.Comp.Lines.Clear();
        ent.Comp.CreditsNeeded = 0;
        ent.Comp.PendingCard = null;
        ent.Comp.Prompt = VgCardPrompt.None;
        ent.Comp.Screen = VgPosScreen.Order;
    }

    /// <summary>vg13 dispense_change(): a box of change beside the register.</summary>
    private void DispenseChange(Entity<VgPosComponent> ent, int amount)
    {
        if (amount <= 0)
            return;
        var coords = Transform(ent).Coordinates;
        var box = Spawn(ChangeBox, coords);
        _meta.SetEntityName(box, Loc.GetString("vg-pos-change-name"));
        _meta.SetEntityDescription(box, Loc.GetString("vg-pos-change-desc"));
        foreach (var chip in _cash.DispenseCash(amount, coords))
        {
            _storage.Insert(box, chip, out _, playSound: false);
        }
    }

    /// <summary>vg13 PrintReceipt(): the customer's and the cashier's copy.</summary>
    private void PrintReceipt(Entity<VgPosComponent> ent)
    {
        var comp = ent.Comp;
        var account = Linked(comp);
        var text = new StringBuilder();
        text.AppendLine(Loc.GetString("vg-pos-receipt-header",
            ("id", comp.Id),
            ("account", account?.OwnerName ?? "-"),
            ("cashier", comp.LoggedIn is { } cashier && !TerminatingOrDeleted(cashier) ? Name(cashier) : "-"),
            ("time", _economy.TimeString()),
            ("date", VgEconomySystem.DateString())));
        foreach (var line in comp.Lines)
        {
            text.AppendLine(Loc.GetString("vg-pos-receipt-line",
                ("name", FormattedMessage.EscapeText(line.Name)),
                ("units", line.Units.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)),
                ("price", VgEconomySystem.FormatMoney(line.Price)),
                ("total", VgEconomySystem.FormatMoney(Whole(line.Units * line.Price)))));
        }
        var subtotal = Subtotal(comp);
        text.Append(Loc.GetString("vg-pos-receipt-footer",
            ("subtotal", VgEconomySystem.FormatMoney(subtotal)),
            ("taxes", VgEconomySystem.FormatMoney(Taxes(subtotal))),
            ("total", VgEconomySystem.FormatMoney(subtotal + Taxes(subtotal)))));

        comp.Sales++;
        foreach (var name in new[] { "vg-pos-receipt-name", "vg-pos-receipt-name-cashier" })
        {
            var paper = Spawn("Paper", Transform(ent).Coordinates);
            _meta.SetEntityName(paper, Loc.GetString(name, ("id", comp.Id), ("sale", comp.Sales)));
            _paper.SetContent(paper, text.ToString());
        }
    }

    private void Complete(Entity<VgPosComponent> ent)
    {
        _audio.PlayPvs(ent.Comp.Beep, ent);
        _popup.Visible(ent, Loc.GetString("vg-pos-printing"), null, null, PopupType.Small);
        PrintReceipt(ent);
        NewOrder(ent);
    }

    #endregion

    #region Paying

    private void OnInteractUsing(Entity<VgPosComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_power.IsPowered(ent.Owner))
            return;
        var comp = ent.Comp;

        if (_economy.CardOf(args.Used) is { } card)
        {
            args.Handled = true;
            // vg13: any ID logs its holder in as the cashier.
            if (comp.LoggedIn == null || TerminatingOrDeleted(comp.LoggedIn.Value))
            {
                _popup.Visible(args.User, Loc.GetString("vg-pos-login", ("user", args.User)), Loc.GetString("vg-pos-login-self"), null, PopupType.Small);
                _audio.PlayPvs(comp.Beep, ent);
                comp.LoggedIn = args.User;
                comp.Screen = VgPosScreen.Order;
                UpdateIcon(ent);
                _nano.Open(ent, args.User);
            }
            else if (comp.Screen != VgPosScreen.Finalize)
                Buzz(ent);
            else
                PayWithCard(ent, args.User, card, null, null);
            _nano.Update(ent);
            return;
        }

        if (!TryComp<VgCashComponent>(args.Used, out var cash))
            return;
        args.Handled = true;
        if (Linked(comp) is not { } account)
        {
            Buzz(ent, "vg-pos-flash-no-account");
            return;
        }
        if (comp.LoggedIn == null || comp.Screen != VgPosScreen.Finalize)
        {
            Buzz(ent);
            return;
        }

        comp.CreditsHeld += _cash.GetWorth((args.Used, cash));
        QueueDel(args.Used);
        if (comp.CreditsHeld >= comp.CreditsNeeded)
        {
            var paid = comp.CreditsNeeded;
            account.Money += paid;
            _economy.Log(account, $"Purchase at POS #{comp.Id}.", paid, TerminalName(ent), Name(args.User));
            var change = comp.CreditsHeld - paid;
            comp.CreditsHeld = 0;
            Complete(ent);
            DispenseChange(ent, change);
        }
        else
        {
            Speak(ent, Loc.GetString("vg-pos-total-now", ("total", VgEconomySystem.FormatMoney(comp.CreditsNeeded - comp.CreditsHeld))));
        }
        _nano.Update(ent);
    }

    /// <summary>vg13 scan_card(): the rest of the total from the card, through charge_flow.</summary>
    public void PayWithCard(Entity<VgPosComponent> ent, EntityUid user, EntityUid card, int? pin, bool? spendWallet)
    {
        var comp = ent.Comp;
        if (comp.Screen != VgPosScreen.Finalize)
            return;
        var account = Linked(comp);
        var messages = new List<string>();
        var result = _economy.TryChargeCard(card, null, comp.CreditsNeeded - comp.CreditsHeld, account, "POS Purchase",
            TerminalName(ent), pin, spendWallet, messages);
        foreach (var line in messages)
        {
            _chat.ToOne(user, FormattedMessage.EscapeText(line), ChatChannel.Server, ent);
        }

        comp.PendingCard = null;
        comp.Prompt = VgCardPrompt.None;
        switch (result)
        {
            case VgChargeResult.Success:
                if (comp.CreditsHeld > 0 && account != null)
                {
                    account.Money += comp.CreditsHeld;
                    _economy.Log(account, "Cash Deposit", comp.CreditsHeld, TerminalName(ent), account.OwnerName);
                    comp.CreditsHeld = 0;
                }
                Complete(ent);
                break;
            case VgChargeResult.NeedPin:
                comp.PendingCard = card;
                comp.Prompt = VgCardPrompt.Pin;
                break;
            case VgChargeResult.NeedWalletChoice:
                comp.PendingCard = card;
                comp.Prompt = VgCardPrompt.WalletChoice;
                break;
            default:
                Buzz(ent, result switch
                {
                    VgChargeResult.NotEnoughFunds => "vg-pos-flash-funds",
                    VgChargeResult.AccountDisabled => "vg-pos-flash-disabled",
                    VgChargeResult.MerchantDisabled => "vg-pos-flash-merchant-disabled",
                    VgChargeResult.BadAccountPin => "vg-pos-flash-bad-pin",
                    VgChargeResult.SecurityLevel => "vg-pos-flash-security",
                    VgChargeResult.NoDestination => "vg-pos-flash-no-account",
                    _ => "vg-pos-flash-error",
                });
                break;
        }
    }

    private string TerminalName(Entity<VgPosComponent> ent) => $"POS#{ent.Comp.Id}";

    private void Buzz(Entity<VgPosComponent> ent, string? flash = null)
    {
        _audio.PlayPvs(ent.Comp.Buzz, ent);
        _popup.Visible(ent, flash == null
            ? Loc.GetString("vg-pos-buzzes")
            : Loc.GetString("vg-pos-buzzes-flash", ("text", Loc.GetString(flash))), null, null, PopupType.SmallCaution);
    }

    private void Speak(EntityUid uid, string text)
    {
        _speech.TrySendInGameICMessage(uid, text, InGameICChatType.Speak, ChatTransmitRange.Normal);
    }

    #endregion

    #region Window

    private static List<object?> LineData(List<VgPosLine> lines) => lines.Select((l, i) => (object?) new Dictionary<string, object?>
    {
        ["id"] = i,
        ["name"] = l.Name,
        ["price"] = l.Price,
        ["units"] = l.Units,
        ["total"] = Whole(l.Units * l.Price),
    }).ToList();

    private void OnData(Entity<VgPosComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        if (comp.LoggedIn is { } who && TerminatingOrDeleted(who))
        {
            comp.LoggedIn = null;
            comp.Screen = VgPosScreen.Login;
        }
        var account = Linked(comp);
        var subtotal = Subtotal(comp);
        args.Data = new Dictionary<string, object?>
        {
            ["id"] = comp.Id,
            ["screen"] = (int) (comp.LoggedIn == null ? VgPosScreen.Login : comp.Screen),
            ["cashier"] = comp.LoggedIn is { } cashier ? Name(cashier) : null,
            ["isCashier"] = comp.LoggedIn == args.Actor,
            ["account"] = account?.OwnerName,
            ["accountNumber"] = account?.Number ?? 0,
            ["area"] = Name(Transform(ent).GridUid ?? ent.Owner),
            ["time"] = _economy.TimeString(),
            ["date"] = VgEconomySystem.DateString(),
            ["products"] = LineData(comp.Products),
            ["lines"] = LineData(comp.Lines),
            ["subtotal"] = subtotal,
            ["taxes"] = Taxes(subtotal),
            ["total"] = subtotal + Taxes(subtotal),
            ["taxRate"] = (int) (VgPosComponent.TaxRate * 100),
            ["needed"] = comp.CreditsNeeded,
            ["held"] = comp.CreditsHeld,
            ["prompt"] = comp.Prompt.ToString(),
            ["walletBalance"] = comp.PendingCard is { } card && !TerminatingOrDeleted(card) ? _economy.GetWallet(card).Money : 0,
        };
    }

    private void OnAction(Entity<VgPosComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        var user = args.Actor;

        // The customer's side of a card payment: the PIN or the wallet choice of the card they swiped.
        switch (args.Action)
        {
            case "pin" when comp.Prompt == VgCardPrompt.Pin && comp.PendingCard is { } pinCard:
                if (args.TryGetInt("value", out var pin))
                    PayWithCard(ent, user, pinCard, pin, null);
                return;
            case "wallet" when comp.Prompt == VgCardPrompt.WalletChoice && comp.PendingCard is { } walletCard
                               && args.TryGetBool("value", out var spend):
                PayWithCard(ent, user, walletCard, null, spend);
                return;
            case "pay" when comp.Screen == VgPosScreen.Finalize:
                if (_economy.GetCard(user) is { } card)
                    PayWithCard(ent, user, card, null, null);
                return;
            // vg13: anyone at the register can log the cashier out.
            case "logout":
                comp.LoggedIn = null;
                comp.Screen = VgPosScreen.Login;
                UpdateIcon(ent);
                return;
        }

        if (comp.LoggedIn != user)
        {
            if (comp.LoggedIn is { } other)
                _chat.ToOne(user, VgHtml.ToMarkup(Loc.GetString("vg-pos-already-logged-in", ("name", Name(other)))), ChatChannel.Server);
            return;
        }

        args.TryGetInt("id", out var id);
        switch (args.Action)
        {
            case "screen" when args.TryGetInt("value", out var screen) && comp.Screen != VgPosScreen.Finalize
                               && screen is (int) VgPosScreen.Order or (int) VgPosScreen.Products or (int) VgPosScreen.Settings:
                comp.Screen = (VgPosScreen) screen;
                break;
            case "reset":
                Reset(ent);
                break;
            case "finalize" when comp.Screen == VgPosScreen.Order:
                Finalize(ent);
                break;
            case "add_product" when args.TryGetString("name", out var name):
                args.TryGetInt("price", out var price);
                AddProduct(ent, name, price);
                break;
            case "add_to_order" when comp.Screen == VgPosScreen.Order:
                if (!args.TryGetFloat("units", out var units))
                    units = 1;
                AddToOrder(ent, id, units);
                break;
            case "rm_product" when id >= 0 && id < comp.Products.Count:
                comp.Products.RemoveAt(id);
                break;
            case "remove_line" when comp.Screen == VgPosScreen.Order && id >= 0 && id < comp.Lines.Count:
                comp.Lines.RemoveAt(id);
                break;
            case "set_units" when comp.Screen == VgPosScreen.Order && id >= 0 && id < comp.Lines.Count
                                  && args.TryGetFloat("value", out var newUnits) && newUnits > 0 && float.IsFinite(newUnits):
                comp.Lines[id].Units = MathF.Min(newUnits, 10000);
                break;
            case "set_pname" when id >= 0 && id < comp.Products.Count && args.TryGetString("value", out var newName)
                                  && newName.Trim().Length > 0:
                newName = newName.Trim();
                comp.Products[id].Name = newName.Length > 48 ? newName[..48] : newName;
                break;
            case "set_price" when id >= 0 && id < comp.Products.Count && args.TryGetInt("value", out var newPrice) && newPrice > 0:
                comp.Products[id].Price = newPrice;
                break;
            case "payable" when args.TryGetInt("value", out var number):
                if (_economy.GetAccount(number) is { } account)
                    comp.LinkedAccount = account.Number;
                else
                    _chat.ToOne(user, VgHtml.ToMarkup(Loc.GetString("vg-pos-link-failed")), ChatChannel.Server);
                break;
        }
    }

    #endregion
}
