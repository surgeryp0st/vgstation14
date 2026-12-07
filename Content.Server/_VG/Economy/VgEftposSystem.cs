using Content.Server._VG.Chat;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.Chat;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Emag.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Server._VG.Economy;

/// <summary>vg13's EFTPOS scanner (code/modules/Economy/EFTPOS.dm) with a NanoUI window. See <see cref="VgEftposComponent"/>.</summary>
public sealed class VgEftposSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    private static readonly SoundSpecifier Chime = new SoundPathSpecifier("/Audio/Machines/chime.ogg");
    private static readonly SoundSpecifier Alert = new SoundPathSpecifier("/Audio/Machines/buzz-sigh.ogg");

    /// <summary>The parcel the access code comes in (vg13 /obj/item/delivery).</summary>
    private const string Parcel = "VgDelivery";

    private int _terminals;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _terminals = 0);
        SubscribeLocalEvent<VgEftposComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgEftposComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgEftposComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgEftposComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgEftposComponent, VgNanoActionEvent>(OnAction);
    }

    private void OnMapInit(Entity<VgEftposComponent> ent, ref MapInitEvent args)
    {
        _terminals++;
        ent.Comp.MachineId = $"{_economy.StationName()} EFTPOS #{_terminals}";
        ent.Comp.AccessCode = _random.Next(1111, 111112);
        // vg13: by default it pays the station account; whoever holds it can point it elsewhere.
        _economy.EnsureSetup();
        ent.Comp.LinkedAccount = _economy.Station?.Number ?? 0;
        PrintReference(ent);
    }

    /// <summary>vg13 print_reference(): the access code on a stamped paper, wrapped in a small parcel beside the scanner.</summary>
    public EntityUid PrintReference(Entity<VgEftposComponent> ent)
    {
        var coords = _transform.GetMoverCoordinates(ent);
        var paper = Spawn("Paper", coords);
        _meta.SetEntityName(paper, Loc.GetString("vg-eftpos-reference-name", ("name", ent.Comp.EftposName)));
        _paper.SetContent(paper, Loc.GetString("vg-eftpos-reference", ("name", ent.Comp.EftposName), ("code", ent.Comp.AccessCode)));
        if (TryComp<PaperComponent>(paper, out var paperComp))
        {
            _paper.TryStamp((paper, paperComp),
                new StampDisplayInfo { StampedName = Loc.GetString("vg-eftpos-stamp"), StampedColor = Color.FromHex("#006600") },
                "paper_stamp-centcom");
        }

        var parcel = Spawn(Parcel, coords);
        _meta.SetEntityName(parcel, Loc.GetString("vg-eftpos-parcel-name"));
        if (!_container.Insert(paper, _container.EnsureContainer<ContainerSlot>(parcel, "contents")))
            Del(parcel);
        return paper;
    }

    public VgMoneyAccount? Linked(VgEftposComponent comp) => _economy.GetAccount(comp.LinkedAccount);

    private void OnInteractUsing(Entity<VgEftposComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || _economy.CardOf(args.Used) is not { } card)
            return;
        args.Handled = true;
        if (Linked(ent.Comp) == null)
        {
            Say(args.User, "vg-eftpos-no-linked");
            return;
        }
        Charge(ent, args.User, card, null, null);
        _nano.Update(ent);
    }

    private void OnEmagged(Entity<VgEftposComponent> ent, ref GotEmaggedEvent args)
    {
        ent.Comp.AccessCode = 0;
        Say(args.UserUid, "vg-eftpos-code-reset");
        args.Handled = true;
    }

    /// <summary>vg13 charge_card(): pays the locked-in transaction with the card.</summary>
    public void Charge(Entity<VgEftposComponent> ent, EntityUid user, EntityUid card, int? pin, bool? spendWallet)
    {
        if (!ent.Comp.Locked || ent.Comp.Paid)
            return;

        var messages = new List<string>();
        var result = _economy.TryChargeCard(card, null, ent.Comp.Amount, Linked(ent.Comp), ent.Comp.Purpose,
            ent.Comp.EftposName, pin, spendWallet, messages);
        foreach (var line in messages)
        {
            _chat.ToOne(user, Robust.Shared.Utility.FormattedMessage.EscapeText(line), ChatChannel.Server, ent);
        }

        ent.Comp.PendingCard = null;
        ent.Comp.Prompt = VgCardPrompt.None;
        switch (result)
        {
            case VgChargeResult.Success:
                _audio.PlayPvs(Chime, ent);
                _popup.Visible(ent, Loc.GetString("vg-eftpos-chimes", ("machine", ent.Owner)), null, null, PopupType.Small);
                ent.Comp.Paid = true;
                break;
            case VgChargeResult.NeedPin:
                ent.Comp.PendingCard = card;
                ent.Comp.Prompt = VgCardPrompt.Pin;
                break;
            case VgChargeResult.NeedWalletChoice:
                ent.Comp.PendingCard = card;
                ent.Comp.Prompt = VgCardPrompt.WalletChoice;
                break;
            default:
                _audio.PlayPvs(Alert, ent);
                _popup.Visible(ent, Loc.GetString("vg-eftpos-buzzes", ("machine", ent.Owner)), null, null, PopupType.Small);
                break;
        }
    }

    private void OnData(Entity<VgEftposComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        args.Data = new Dictionary<string, object?>
        {
            ["name"] = comp.EftposName,
            ["machineId"] = comp.MachineId,
            ["locked"] = comp.Locked,
            ["paid"] = comp.Paid,
            ["amount"] = comp.Amount,
            ["purpose"] = comp.Purpose,
            ["account"] = Linked(comp)?.OwnerName,
            ["prompt"] = comp.Prompt.ToString(),
            ["walletBalance"] = comp.PendingCard is { } card && !TerminatingOrDeleted(card) ? _economy.GetWallet(card).Money : 0,
        };
    }

    private void OnAction(Entity<VgEftposComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        var user = args.Actor;
        args.TryGetInt("code", out var code);

        switch (args.Action)
        {
            case "purpose" when !comp.Locked && args.TryGetString("value", out var purpose):
                comp.Purpose = purpose.Length > 64 ? purpose[..64] : purpose;
                break;

            case "value" when !comp.Locked && args.TryGetInt("value", out var amount):
                if (amount < 0)
                    Say(user, "vg-eftpos-bad-amount");
                else
                    comp.Amount = amount;
                break;

            // vg13 attempt_account_access(): the account's number and its PIN.
            case "link" when !comp.Locked:
                args.TryGetInt("account", out var number);
                args.TryGetInt("pin", out var linkPin);
                if (_economy.GetAccount(number) is { } account && account.Pin == linkPin)
                    comp.LinkedAccount = account.Number;
                else
                    Say(user, "vg-eftpos-link-failed");
                break;

            case "lock" when !comp.Locked:
                if (Linked(comp) != null)
                    comp.Locked = true;
                else
                    Say(user, "vg-eftpos-no-account");
                break;

            case "unlock" when comp.Locked:
                if (code == comp.AccessCode)
                {
                    comp.Locked = false;
                    comp.Paid = false;
                    comp.PendingCard = null;
                    comp.Prompt = VgCardPrompt.None;
                }
                else
                    Say(user, "vg-eftpos-bad-code");
                break;

            case "change_code" when !comp.Locked:
                if (code != comp.AccessCode)
                    Say(user, "vg-eftpos-bad-code");
                else if (!args.TryGetInt("value", out var newCode) || newCode < 1000 || newCode > 999999)
                    Say(user, "vg-eftpos-invalid-code");
                else
                {
                    comp.AccessCode = newCode;
                    PrintReference(ent);
                }
                break;

            case "change_id" when !comp.Locked:
                if (code != comp.AccessCode)
                    Say(user, "vg-eftpos-bad-code");
                else if (args.TryGetString("value", out var name) && name.Trim().Length > 0)
                {
                    name = name.Trim();
                    comp.EftposName = (name.Length > 32 ? name[..32] : name) + " EFTPOS scanner";
                    PrintReference(ent);
                }
                break;

            case "scan" when comp.Locked && !comp.Paid:
                if (Linked(comp) == null)
                    Say(user, "vg-eftpos-no-linked");
                else if (_economy.GetCard(user) is { } card)
                    Charge(ent, user, card, null, null);
                else
                    Say(user, "vg-eftpos-present-id");
                break;

            case "pin" when comp.Prompt == VgCardPrompt.Pin && comp.PendingCard is { } pinCard:
                if (args.TryGetInt("value", out var pin))
                    Charge(ent, user, pinCard, pin, null);
                break;

            case "wallet" when comp.Prompt == VgCardPrompt.WalletChoice && comp.PendingCard is { } walletCard
                               && args.TryGetBool("value", out var spend):
                Charge(ent, user, walletCard, null, spend);
                break;

            // vg13: a head of personnel's or captain's card resets the access code.
            case "reset" when !comp.Locked:
                if (_economy.GetCard(user) is { } resetCard)
                {
                    var tags = _access.FindAccessTags(resetCard);
                    if (tags.Contains("HeadOfPersonnel") || tags.Contains("Captain") || tags.Contains("CentralCommand"))
                    {
                        comp.AccessCode = 0;
                        Say(user, "vg-eftpos-code-reset");
                    }
                }
                break;
        }
    }

    private void Say(EntityUid user, string loc)
    {
        _chat.ToOne(user, VgHtml.ToMarkup(Loc.GetString(loc)), ChatChannel.Server);
    }
}
