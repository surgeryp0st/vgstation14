using System.Linq;
using Content.Server._VG.Chat;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Server.Hands.Systems;
using Content.Server.VendingMachines;
using Content.Server.VendingMachines.Components;
using Content.Shared.Labels.Components;
using Content.Shared.Electrocution;
using Content.Server.Vocalization.Components;
using Content.Shared.Random.Helpers;
using Content.Server.Vocalization.Systems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Vending;
using Content.Shared.Access.Components;
using Content.Shared.Chat;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using Content.Shared.Wires;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Vending;

/// <summary>
/// vg13's vending machines (<c>code/game/machinery/vending.dm</c>) on top of SS14's: the NanoUI window laid out
/// like vg13's, prices paid in cash (with change) or by card through vg13's charge_flow (PIN and wallet prompts
/// in the window), the coin slot and premium stock, and the speaker switch. Money goes to the vendor account.
/// SS14's VendingMachineSystem still keeps the stock and does the ejecting, contraband wire, emag and restocking.
/// </summary>
public sealed partial class VgVendingSystem : EntitySystem
{
    [Dependency] private VendingMachineSystem _vending = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgCashSystem _cash = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Robust.Shared.Timing.IGameTiming _timing = default!;
    [Dependency] private Content.Server.Electrocution.ElectrocutionSystem _electrocution = default!;
    [Dependency] private Content.Server.Chat.Systems.ChatSystem _speech = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private Content.Shared.Examine.ExamineSystemShared _examine = default!;
    [Dependency] private Content.Server.Power.EntitySystems.PowerReceiverSystem _power = default!;

    /// <summary>vg13 BASE_SLOGAN_CHANCE: 40%, less 5% for each tile to the nearest customer.</summary>
    private const float BaseSloganChance = 0.40f;

    public const string CoinContainer = "vg_coin";

    private static readonly SoundSpecifier Chime = new SoundPathSpecifier("/Audio/Machines/chime.ogg");
    private static readonly SoundSpecifier Alert = new SoundPathSpecifier("/Audio/Machines/buzz-sigh.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgVendingComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgVendingComponent, AfterActivatableUIOpenEvent>(OnOpened);
        SubscribeLocalEvent<VgVendingComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgVendingComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgVendingComponent, VgNanoActionEvent>(OnAction);
        SubscribeLocalEvent<VgVendingComponent, TryVocalizeEvent>(OnTryVocalize);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgVendingComponent, VendingMachineComponent>();
        while (query.MoveNext(out var uid, out var vg, out var vend))
        {
            if (vg.ElectrifiedUntil is { } until && now >= until)
                Unelectrify((uid, vg));

            // vg13's process(), every 2 seconds: with the firing wire cut, a 2% chance to throw something.
            if (now < vg.NextShot)
                continue;
            vg.NextShot = now + TimeSpan.FromSeconds(2);
            if (HasComp<VendingMachineShootComponent>(uid) && _vending.VgCanVend((uid, vend, null)) && _random.Prob(0.02f))
                _vending.EjectRandom((uid, vend, null), true);

            TrySlogan((uid, vg), now);
        }
    }

    public bool IsElectrified(EntityUid uid) => TryComp<ElectrifiedComponent>(uid, out var e) && e.Enabled;

    /// <summary>The shock wire: for <paramref name="time"/>, or until mended when null.</summary>
    public void Electrify(Entity<VgVendingComponent> ent, TimeSpan? time)
    {
        if (!TryComp<ElectrifiedComponent>(ent, out var electrified))
            return;
        // A cut wire stays live; a pulse doesn't shorten that.
        if (time != null && electrified.Enabled && ent.Comp.ElectrifiedUntil == null)
            return;
        ent.Comp.ElectrifiedUntil = time == null ? null : _timing.CurTime + time;
        _electrocution.SetElectrified((ent.Owner, electrified), true);
    }

    public void Unelectrify(Entity<VgVendingComponent> ent)
    {
        ent.Comp.ElectrifiedUntil = null;
        if (TryComp<ElectrifiedComponent>(ent, out var electrified))
            _electrocution.SetElectrified((ent.Owner, electrified), false);
    }

    /// <summary>vg13's speaker switch.</summary>
    // vg13's machines pitch on their own schedule (TrySlogan), not SS14's random one.
    private void OnTryVocalize(Entity<VgVendingComponent> ent, ref TryVocalizeEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>
    ///     vg13 process(): once slogan_delay has passed, pitch to the nearest human player in view, a 40% chance less
    ///     5% a tile, said out loud so it's in chat.
    /// </summary>
    private void TrySlogan(Entity<VgVendingComponent> ent, TimeSpan now)
    {
        var datasetId = ent.Comp.Slogans ?? (ent.Comp.VgListed ? null : CompOrNull<DatasetVocalizerComponent>(ent)?.Dataset);
        if (ent.Comp.Silenced || now < ent.Comp.LastSlogan + ent.Comp.SloganDelay
            || datasetId == null
            || !_proto.TryIndex(datasetId.Value, out var dataset) || dataset.Values.Count == 0
            || !_power.IsPowered(ent))
            return;

        var pos = _transform.GetWorldPosition(ent);
        var targetDist = int.MaxValue;
        foreach (var human in _lookup.GetEntitiesInRange<Robust.Shared.Player.ActorComponent>(Transform(ent).Coordinates, 7.5f))
        {
            if (!HasComp<Content.Shared.Humanoid.HumanoidProfileComponent>(human)
                || !_examine.InRangeUnOccluded(ent.Owner, human.Owner, 7.5f, e => e == ent.Owner))
                continue;
            var delta = _transform.GetWorldPosition(human) - pos;
            var dist = (int) MathF.Round(MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Y)));
            targetDist = Math.Min(targetDist, dist);
        }
        if (targetDist == int.MaxValue || !_random.Prob(Math.Max(0f, BaseSloganChance - targetDist * 0.05f)))
            return;

        _speech.TrySendInGameICMessage(ent, _random.Pick(dataset),
            Content.Shared.Chat.InGameICChatType.Speak, Content.Shared.Chat.ChatTransmitRange.Normal);
        ent.Comp.LastSlogan = now;
    }

    private void OnMapInit(Entity<VgVendingComponent> ent, ref MapInitEvent args)
    {
        // vg13's prices, premium stock, ads and slogans for this machine, when they're listed.
        if (MetaData(ent).EntityPrototype is { } proto && _proto.TryIndex<VgVendingPrototype>(proto.ID, out var vg))
        {
            ent.Comp.Prices = new(vg.Prices);
            ent.Comp.Premium = new(vg.Premium);
            ent.Comp.Ads = new(vg.Ads);
            ent.Comp.Slogans = vg.Slogans;
            ent.Comp.VgListed = true;
        }

        _container.EnsureContainer<ContainerSlot>(ent, CoinContainer);
        // vg13 New(): the first pitch comes at a random point within slogan_delay.
        ent.Comp.LastSlogan = _timing.CurTime + _random.Next(ent.Comp.SloganDelay);
        foreach (var (id, amount) in ent.Comp.Premium)
        {
            if (_proto.HasIndex<EntityPrototype>(id))
                ent.Comp.PremiumStock[id] = amount;
        }
    }

    private void OnOpened(Entity<VgVendingComponent> ent, ref AfterActivatableUIOpenEvent args)
    {
        // vg13 picks an ad each time the window is drawn.
        ent.Comp.Ad = ent.Comp.Ads.Count > 0 ? Loc.GetString(_random.Pick(ent.Comp.Ads)) : null;
        _nano.Update(ent);
    }

    #region Window

    public sealed record VendProduct(string Id, string Source, string Name, EntProtoId Proto, int Amount, int Price);

    public sealed record VendCategory(string Name, List<VendProduct> Products);

    public sealed record VendData(
        string Name,
        string? Ad,
        bool HasPremium,
        string? Coin,
        List<VendCategory> Categories,
        List<VendProduct> Contraband,
        List<VendProduct> Premium,
        bool Paying,
        string SelectedName,
        int SelectedPrice,
        int CreditsHeld,
        string Prompt,
        int WalletBalance,
        bool PanelOpen,
        bool HasSpeaker,
        bool Silenced);

    private void OnData(Entity<VgVendingComponent> ent, ref VgNanoDataEvent args)
    {
        if (!TryComp<VendingMachineComponent>(ent, out var vend))
            return;

        var categories = new List<VendCategory>();
        var listed = new HashSet<string>();
        if (_proto.TryIndex(vend.PackPrototypeId, out var pack))
        {
            foreach (var category in pack.Categories)
            {
                var products = new List<VendProduct>();
                foreach (var id in category.StartingInventory.Keys)
                {
                    if (vend.Inventory.TryGetValue(id, out var entry) && listed.Add(id))
                        products.Add(Product(ent, entry, VgVendSource.Regular));
                }
                if (products.Count > 0)
                    categories.Add(new VendCategory(pack.Categories.Count > 1 ? Loc.GetString(category.Name) : string.Empty, products));
            }
        }
        // Stock that isn't in the pack (restocked or added by hand).
        var rest = vend.Inventory.Values.Where(e => !listed.Contains(e.ID)).Select(e => Product(ent, e, VgVendSource.Regular)).ToList();
        if (rest.Count > 0)
            categories.Insert(0, new VendCategory(string.Empty, rest));

        var contraband = new List<VendProduct>();
        if (vend.Contraband)
            contraband.AddRange(vend.ContrabandInventory.Values.Select(e => Product(ent, e, VgVendSource.Contraband)));
        if (_emag.CheckFlag(ent, EmagType.Interaction))
            contraband.AddRange(vend.EmaggedInventory.Values.Select(e => Product(ent, e, VgVendSource.Emagged)));

        var coin = GetCoin(ent);
        var premium = coin == null
            ? new List<VendProduct>()
            : ent.Comp.PremiumStock.Select(p => new VendProduct(p.Key, nameof(VgVendSource.Premium), ProtoName(p.Key), p.Key, (int) p.Value, 0)).ToList();

        var card = ent.Comp.PendingCard;
        args.Data = new VendData(
            Name(ent),
            ent.Comp.Ad,
            ent.Comp.Premium.Count > 0,
            coin is { } c ? Name(c) : null,
            categories,
            contraband,
            premium,
            ent.Comp.Selected != null,
            ent.Comp.Selected is { } sel ? ProtoName(sel) : string.Empty,
            ent.Comp.SelectedPrice,
            ent.Comp.CreditsHeld,
            ent.Comp.Prompt.ToString(),
            card != null && !TerminatingOrDeleted(card) ? _economy.GetWallet(card.Value).Money : 0,
            TryComp<WiresPanelComponent>(ent, out var panel) && panel.Open,
            HasComp<DatasetVocalizerComponent>(ent),
            ent.Comp.Silenced);
    }

    private VendProduct Product(Entity<VgVendingComponent> ent, VendingMachineInventoryEntry entry, VgVendSource source) =>
        new(entry.ID, source.ToString(), ProtoName(entry.ID), entry.ID, (int) entry.Amount, PriceOf(ent, entry.ID));

    /// <summary>The item's name as it shows in the world: SS14's labelled bottles and jugs read "bottle (Toxin)".</summary>
    private string ProtoName(string id)
    {
        if (!_proto.TryIndex<EntityPrototype>(id, out var proto))
            return id;
        if (proto.TryGetComponent<LabelComponent>(out var label, EntityManager.ComponentFactory) && label.LocalizedLabel is { } loc)
            return Loc.GetString("comp-label-format", ("baseName", proto.Name), ("label", Loc.GetString(loc)));
        return proto.Name;
    }

    public int PriceOf(Entity<VgVendingComponent> ent, string id) =>
        ent.Comp.Prices.TryGetValue(id, out var price) ? price : ent.Comp.DefaultPrice;

    private void OnAction(Entity<VgVendingComponent> ent, ref VgNanoActionEvent args)
    {
        var user = args.Actor;
        switch (args.Action)
        {
            case "vend" when args.TryGetString("id", out var id) && args.TryGetString("source", out var source)
                             && Enum.TryParse<VgVendSource>(source, out var src):
                TrySelect(ent, user, id, src);
                break;

            case "pay" when ent.Comp.Selected != null:
                if (GetCard(user) is { } card)
                    PayWithCard(ent, user, card, null, null);
                else
                    Say(user, "vg-vend-present-id");
                break;

            case "pin" when ent.Comp.Prompt == VgVendPrompt.Pin && ent.Comp.PendingCard is { } pinCard:
                if (args.TryGetInt("value", out var pin))
                    PayWithCard(ent, user, pinCard, pin, null);
                break;

            case "wallet" when ent.Comp.Prompt == VgVendPrompt.WalletChoice && ent.Comp.PendingCard is { } walletCard
                               && args.TryGetBool("value", out var spend):
                PayWithCard(ent, user, walletCard, null, spend);
                break;

            case "cancel":
                Cancel(ent);
                break;

            case "remove_coin":
                RemoveCoin(ent, user);
                break;

            case "togglevoice" when TryComp<WiresPanelComponent>(ent, out var panel) && panel.Open:
                ent.Comp.Silenced = !ent.Comp.Silenced;
                break;
        }
        _nano.Update(ent);
    }

    #endregion

    #region Buying

    /// <summary>vg13's vend link: free items vend at once, priced ones go to the pay screen.</summary>
    public void TrySelect(Entity<VgVendingComponent> ent, EntityUid user, string id, VgVendSource source)
    {
        if (!TryComp<VendingMachineComponent>(ent, out var vend) || ent.Comp.Selected != null)
            return;
        if (!_vending.VgCanVend((ent.Owner, vend, null)))
        {
            Say(user, "vg-vend-busy", ("machine", ent.Owner));
            return;
        }
        if (!_vending.IsAuthorized(ent, user, vend))
            return;

        if (source == VgVendSource.Premium)
        {
            if (!ent.Comp.PremiumStock.TryGetValue(id, out var left) || left == 0)
                return;
            if (GetCoin(ent) is not { } coin)
            {
                Say(user, "vg-vend-need-coin");
                return;
            }
            if (!_vending.VgEject((ent.Owner, vend, null), id, user))
                return;
            ent.Comp.PremiumStock[id] = left - 1;
            QueueDel(coin); // vg13 swallows it (into the coinbox, when there is one)
            Whirr(ent);
            return;
        }

        var entry = source switch
        {
            VgVendSource.Contraband when vend.Contraband => vend.ContrabandInventory.GetValueOrDefault(id),
            VgVendSource.Emagged when _emag.CheckFlag(ent, EmagType.Interaction) => vend.EmaggedInventory.GetValueOrDefault(id),
            VgVendSource.Regular => vend.Inventory.GetValueOrDefault(id),
            _ => null,
        };
        if (entry == null || entry.Amount == 0)
            return;

        var price = PriceOf(ent, id);
        if (IsSilicon(user))
        {
            // vg13: silicons can take free items, and nothing else.
            if (price > 0)
            {
                Say(user, "vg-vend-silicon");
                return;
            }
        }

        if (price <= 0)
        {
            Vend(ent, vend, id, source, user);
            return;
        }

        ent.Comp.Selected = id;
        ent.Comp.SelectedSource = source;
        ent.Comp.SelectedPrice = price;
        ent.Comp.Prompt = VgVendPrompt.None;
        ent.Comp.PendingCard = null;
    }

    private void Vend(Entity<VgVendingComponent> ent, VendingMachineComponent vend, string id, VgVendSource source, EntityUid user)
    {
        var type = source switch
        {
            VgVendSource.Contraband => InventoryType.Contraband,
            VgVendSource.Emagged => InventoryType.Emagged,
            _ => InventoryType.Regular,
        };
        _vending.TryEjectVendorItem(ent, type, id, false, user, vend);
        Whirr(ent);
    }

    private void Whirr(EntityUid machine)
    {
        _popup.Visible(machine, VgHtml.ToMarkup(Loc.GetString("vg-vend-whirr", ("machine", machine))), null, null, PopupType.Small);
    }

    /// <summary>Vends the selected item now that it's paid for.</summary>
    private void Complete(Entity<VgVendingComponent> ent, EntityUid user)
    {
        var id = ent.Comp.Selected!;
        var source = ent.Comp.SelectedSource;
        Clear(ent);
        if (TryComp<VendingMachineComponent>(ent, out var vend))
            Vend(ent, vend, id, source, user);
    }

    private void Clear(Entity<VgVendingComponent> ent)
    {
        ent.Comp.Selected = null;
        ent.Comp.SelectedPrice = 0;
        ent.Comp.Prompt = VgVendPrompt.None;
        ent.Comp.PendingCard = null;
    }

    /// <summary>vg13's cancel_buying: the cash put in comes back out.</summary>
    public void Cancel(Entity<VgVendingComponent> ent)
    {
        DispenseChange(ent, ent.Comp.CreditsHeld);
        ent.Comp.CreditsHeld = 0;
        Clear(ent);
    }

    private void DispenseChange(EntityUid machine, int amount)
    {
        if (amount > 0)
            _cash.DispenseCash(amount, Transform(machine).Coordinates);
    }

    /// <summary>vg13's pay_with_cash: change comes out once the price is covered.</summary>
    public void PayWithCash(Entity<VgVendingComponent> ent, EntityUid user, EntityUid cash)
    {
        if (ent.Comp.Selected == null)
            return;
        _popup.Visible(user, VgHtml.ToMarkup(Loc.GetString("vg-vend-insert-cash", ("user", user), ("machine", ent.Owner))), null, null, PopupType.Small);
        ent.Comp.CreditsHeld += _cash.GetWorth(cash);
        QueueDel(cash);
        if (ent.Comp.CreditsHeld < ent.Comp.SelectedPrice)
            return;

        var paid = ent.Comp.SelectedPrice;
        if (_economy.Vendor is { } vendor)
        {
            vendor.Money += paid;
            _economy.Log(vendor, $"Purchase of {ProtoName(ent.Comp.Selected)}", paid, Name(ent), Name(user));
        }
        ent.Comp.CreditsHeld -= paid;
        DispenseChange(ent, ent.Comp.CreditsHeld);
        ent.Comp.CreditsHeld = 0;
        Complete(ent, user);
    }

    /// <summary>vg13's scan_card through charge_flow, asking for the PIN or the wallet choice in the window.</summary>
    public void PayWithCard(Entity<VgVendingComponent> ent, EntityUid user, EntityUid card, int? pin, bool? spendWallet)
    {
        if (ent.Comp.Selected is not { } id)
            return;

        var messages = new List<string>();
        var owed = ent.Comp.SelectedPrice - ent.Comp.CreditsHeld;
        var result = _economy.TryChargeCard(card, null, owed, _economy.Vendor, $"Purchase of {ProtoName(id)}", Name(ent), pin, spendWallet, messages);
        foreach (var line in messages)
        {
            _chat.ToOne(user, FormattedMessageEscape(line), ChatChannel.Server, ent);
        }

        switch (result)
        {
            case VgChargeResult.Success:
                _audio.PlayPvs(Chime, ent);
                _popup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-vend-chimes", ("machine", ent.Owner))), null, null, PopupType.Small);
                if (ent.Comp.CreditsHeld > 0 && _economy.Vendor is { } vendor)
                {
                    vendor.Money += ent.Comp.CreditsHeld;
                    _economy.Log(vendor, $"Partial purchase of {ProtoName(id)}", ent.Comp.CreditsHeld, Name(ent), Name(user));
                    ent.Comp.CreditsHeld = 0;
                }
                Complete(ent, user);
                break;
            case VgChargeResult.NeedPin:
                ent.Comp.PendingCard = card;
                ent.Comp.Prompt = VgVendPrompt.Pin;
                break;
            case VgChargeResult.NeedWalletChoice:
                ent.Comp.PendingCard = card;
                ent.Comp.Prompt = VgVendPrompt.WalletChoice;
                break;
            default:
                ent.Comp.PendingCard = null;
                ent.Comp.Prompt = VgVendPrompt.None;
                _audio.PlayPvs(Alert, ent);
                _popup.Visible(ent, VgHtml.ToMarkup(Loc.GetString("vg-vend-buzzes", ("machine", ent.Owner))), null, null, PopupType.Small);
                break;
        }
    }

    private static string FormattedMessageEscape(string text) => Robust.Shared.Utility.FormattedMessage.EscapeText(text);

    #endregion

    #region Items

    private void OnInteractUsing(Entity<VgVendingComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<VgCashComponent>(args.Used))
        {
            if (ent.Comp.Selected == null)
                return;
            args.Handled = true;
            PayWithCash(ent, args.User, args.Used);
            _nano.Update(ent);
            return;
        }

        if (TakesCoin(args.Used) && ent.Comp.Premium.Count > 0)
        {
            args.Handled = true;
            if (GetCoin(ent) is { } coin)
            {
                Say(args.User, "vg-vend-coin-already", ("coin", coin));
                return;
            }
            var slot = _container.EnsureContainer<ContainerSlot>(ent, CoinContainer);
            if (_container.Insert(args.Used, slot))
                Say(args.User, "vg-vend-coin-inserted", ("coin", args.Used), ("machine", ent.Owner));
            _nano.Update(ent);
            return;
        }

        // Swiping a card pays for what's selected.
        if (ent.Comp.Selected != null && CardOf(args.Used) is { } card)
        {
            args.Handled = true;
            _popup.Visible(args.User, VgHtml.ToMarkup(Loc.GetString("vg-vend-swipe", ("user", args.User), ("machine", ent.Owner))), null, null, PopupType.Small);
            PayWithCard(ent, args.User, card, null, null);
            _nano.Update(ent);
        }
    }

    /// <summary>vg13 accepted_coins: coins, and Choco-Coins.</summary>
    public bool TakesCoin(EntityUid item) => HasComp<VgCoinComponent>(item) || HasComp<VgCoinSlotTokenComponent>(item);

    private void RemoveCoin(Entity<VgVendingComponent> ent, EntityUid user)
    {
        if (GetCoin(ent) is not { } coin)
        {
            Say(user, "vg-vend-no-coin");
            return;
        }
        _container.TryRemoveFromContainer(coin);
        _hands.PickupOrDrop(user, coin);
        Say(user, "vg-vend-coin-removed", ("coin", coin), ("machine", ent.Owner));
    }

    private EntityUid? GetCoin(EntityUid machine) =>
        _container.TryGetContainer(machine, CoinContainer, out var slot) && slot.ContainedEntities.Count > 0 ? slot.ContainedEntities[0] : null;

    /// <summary>The ID card an item is or holds (a PDA's).</summary>
    private EntityUid? CardOf(EntityUid item)
    {
        if (HasComp<IdCardComponent>(item))
            return item;
        return TryComp<PdaComponent>(item, out var pda) ? pda.ContainedId : null;
    }

    /// <summary>vg13's get_card: the card in the active hand, else the worn one.</summary>
    private EntityUid? GetCard(EntityUid user)
    {
        if (_hands.GetActiveItem(user) is { } held && CardOf(held) is { } heldCard)
            return heldCard;
        return _inventory.TryGetSlotEntity(user, "id", out var worn) ? CardOf(worn.Value) : null;
    }

    private bool IsSilicon(EntityUid user) => HasComp<BorgChassisComponent>(user) || HasComp<StationAiHeldComponent>(user);

    private void Say(EntityUid user, string loc, params (string, object)[] args)
    {
        _chat.ToOne(user, VgHtml.ToMarkup(Loc.GetString(loc, args)), ChatChannel.Server);
    }

    #endregion
}
