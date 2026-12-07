using System.Linq;
using Content.Server._VG.Chat;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Server._VG.Vending;
using Content.Server.Hands.Systems;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.PDA;
using Content.Shared._VG.Vending;
using Content.Shared.Chat;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.PDA;

/// <summary>
///     vg13's PDA terminal (pda_terminal.dm): the applications a PDA doesn't have yet, each for its price, and a new
///     PDA for $100. Also the desk bells that ring the Ringer application.
/// </summary>
public sealed partial class VgPdaTerminalSystem : EntitySystem
{
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _receiver = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPdaSystem _pda = default!;
    [Dependency] private VgVendingSystem _vending = default!;

    public const string NewPda = "new_pda";

    /// <summary>vg13: "Purchase a new PDA (100$)".</summary>
    public const int NewPdaPrice = 100;

    private static readonly SoundSpecifier Notify = new SoundPathSpecifier("/Audio/_VG/Machines/notify.ogg");
    private static readonly TimeSpan BellCooldown = TimeSpan.FromSeconds(0.5);

    private int _terminals;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPdaTerminalComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgPdaTerminalComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgPdaTerminalComponent, VgNanoActionEvent>(OnAction);
        SubscribeLocalEvent<VgPdaTerminalComponent, VgNanoStatusEvent>(OnStatus);
        SubscribeLocalEvent<VgPdaTerminalComponent, EntInsertedIntoContainerMessage>(OnSlotChanged);
        SubscribeLocalEvent<VgPdaTerminalComponent, EntRemovedFromContainerMessage>(OnSlotChanged);
        SubscribeLocalEvent<VgDeskBellComponent, ActivateInWorldEvent>((uid, comp, _) => Ring((uid, comp)));
        SubscribeLocalEvent<VgDeskBellComponent, UseInHandEvent>((uid, comp, _) => Ring((uid, comp)));
    }

    private void OnMapInit(Entity<VgPdaTerminalComponent> ent, ref MapInitEvent args)
    {
        _terminals++;
        ent.Comp.MachineId = $"{_economy.StationName()} PDA Terminal #{_terminals:D4}";
    }

    /// <summary>The PDA in the terminal.</summary>
    public Entity<VgPdaComponent>? PdaOf(Entity<VgPdaTerminalComponent> ent)
    {
        if (_slots.GetItemOrNull(ent.Owner, ent.Comp.Slot) is { } item && TryComp<VgPdaComponent>(item, out var pda))
            return (item, pda);
        return null;
    }

    private void OnSlotChanged<T>(Entity<VgPdaTerminalComponent> ent, ref T args)
    {
        ent.Comp.Pending = null;
        ent.Comp.PendingCard = null;
        ent.Comp.Prompt = VgVendPrompt.None;
        _appearance.SetData(ent, VgPdaTerminalVisuals.HasPda, PdaOf(ent) != null);
        _nano.Update(ent);
    }

    private void OnStatus(Entity<VgPdaTerminalComponent> ent, ref VgNanoStatusEvent args)
    {
        // vg13 attack_hand(): an unpowered terminal only gives the PDA back (the slot's eject does that here).
        if (!_receiver.IsPowered(ent.Owner))
            args.Status = VgNanoStatus.Close;
    }

    /// <summary>vg13 format_apps(): what can be bought and isn't on the PDA yet.</summary>
    public List<string> Available(VgPdaComponent pda)
    {
        return VgPdaSystem.AppInfo.Where(a => a.Value.Price != null && !pda.Apps.Contains(a.Key)).Select(a => a.Key).ToList();
    }

    private void OnData(Entity<VgPdaTerminalComponent> ent, ref VgNanoDataEvent args)
    {
        var pda = PdaOf(ent);
        var data = new Dictionary<string, object?>
        {
            ["hasPda"] = pda != null,
            ["pdaName"] = pda is { } held ? Name(held) : "-----",
            // The owner is read off the card when first asked for.
            ["pdaOwner"] = pda is { } owned && _pda.HasOwner(owned) ? owned.Comp.Owner : "Unknown",
            ["apps"] = pda is { } p
                ? Available(p.Comp).Select(id => (object?) new Dictionary<string, object?>
                {
                    ["id"] = id,
                    ["name"] = $"{VgPdaSystem.AppInfo[id].Name} ({(VgPdaSystem.AppInfo[id].Price is > 0 and var price ? $"{price}$" : "free")})",
                    ["desc"] = VgPdaSystem.AppInfo[id].Desc,
                }).ToList()
                : new List<object?>(),
            ["newPdaPrice"] = NewPdaPrice,
            ["prompt"] = ent.Comp.Prompt.ToString(),
            ["walletBalance"] = ent.Comp.PendingCard is { } card && !TerminatingOrDeleted(card) ? _economy.GetWallet(card).Money : 0,
        };
        args.Data = data;
    }

    private void OnAction(Entity<VgPdaTerminalComponent> ent, ref VgNanoActionEvent args)
    {
        var user = args.Actor;
        if (!_receiver.IsPowered(ent.Owner))
            return;

        switch (args.Action)
        {
            case "pda":
                // vg13 "pda_device": out to the hands, or the one in hand goes in.
                if (!_slots.TryGetSlot(ent.Owner, ent.Comp.Slot, out var slot))
                    break;
                if (slot.HasItem)
                    _slots.TryEjectToHands(ent, slot, user);
                else
                    _slots.TryInsertFromHand(ent, slot, user);
                break;

            case "purchase" when args.TryGetString("id", out var app):
                Purchase(ent, user, app, null, null, null);
                break;

            case "new_pda":
                Purchase(ent, user, NewPda, null, null, null);
                break;

            case "pin" when ent.Comp.Prompt == VgVendPrompt.Pin && ent.Comp.Pending is { } pending && args.TryGetInt("value", out var pin):
                Purchase(ent, user, pending, ent.Comp.PendingCard, pin, null);
                break;

            case "wallet" when ent.Comp.Prompt == VgVendPrompt.WalletChoice && ent.Comp.Pending is { } pending
                               && args.TryGetBool("value", out var spend):
                Purchase(ent, user, pending, ent.Comp.PendingCard, null, spend);
                break;

            case "cancel":
                ent.Comp.Pending = null;
                ent.Comp.PendingCard = null;
                ent.Comp.Prompt = VgVendPrompt.None;
                break;
        }
    }

    private void Tell(EntityUid user, EntityUid source, string cssClass, string text)
    {
        _chat.ToOne(user, $"<span class='{cssClass}'>{text}</span>", ChatChannel.Notifications, source);
    }

    /// <summary>vg13 "purchase" and "new_pda", through connect_account() and scan_card().</summary>
    public void Purchase(Entity<VgPdaTerminalComponent> ent, EntityUid user, string what, EntityUid? card, int? pin, bool? spendWallet)
    {
        var comp = ent.Comp;
        var pda = PdaOf(ent);
        int price;
        string purpose;
        if (what == NewPda)
        {
            price = NewPdaPrice;
            purpose = "Purchase of a new PDA";
        }
        else
        {
            if (pda is not { } target || !VgPdaSystem.AppInfo.TryGetValue(what, out var info) || info.Price is not { } appPrice
                || target.Comp.Apps.Contains(what))
                return;
            price = appPrice;
            purpose = $"Purchase of {info.Name}";
        }

        // vg13: the buyer's card (in hand or worn), else the one in the PDA.
        card ??= _vending.GetCard(user) ?? (pda is { } inside ? _pda.IdOf(inside)?.Owner : null);
        comp.Pending = null;
        comp.PendingCard = null;
        comp.Prompt = VgVendPrompt.None;
        if (card is not { } paying || TerminatingOrDeleted(paying))
        {
            Tell(user, ent, "warning", "No ID detected. Cannot proceed with the purchase.");
            return;
        }

        var messages = new List<string>();
        var result = price <= 0
            ? VgChargeResult.Success
            : _economy.TryChargeCard(paying, null, price, _economy.Vendor, purpose, comp.MachineId, pin, spendWallet, messages);
        foreach (var line in messages)
        {
            _chat.ToOne(user, FormattedMessage.EscapeText(line), ChatChannel.Notifications, ent);
        }

        switch (result)
        {
            case VgChargeResult.Success:
                if (what == NewPda)
                {
                    Tell(user, ent, "notice", "Enjoy your new PDA!");
                    // vg13: "inserting mandatory hidden feature."
                    Spawn(_random.Prob(0.1f) ? "ClearPDA" : "VgPda", Transform(ent).Coordinates);
                }
                else if (pda is { } target)
                {
                    _pda.Install(target, what);
                    Tell(user, target, "notice", "Application successfully downloaded!");
                }
                break;

            case VgChargeResult.NeedPin:
                comp.Pending = what;
                comp.PendingCard = paying;
                comp.Prompt = VgVendPrompt.Pin;
                break;

            case VgChargeResult.NeedWalletChoice:
                comp.Pending = what;
                comp.PendingCard = paying;
                comp.Prompt = VgVendPrompt.WalletChoice;
                break;
        }
        _nano.Update(ent);
    }

    /// <summary>
    ///     vg13 /obj/item/device/deskbell/ring(): every PDA with an owner whose Ringer is on and set to the bell's
    ///     frequency chimes and shows the bell's name.
    /// </summary>
    public void Ring(Entity<VgDeskBellComponent> bell)
    {
        if (bell.Comp.LastRing != TimeSpan.Zero && _timing.CurTime < bell.Comp.LastRing + BellCooldown)
            return;
        bell.Comp.LastRing = _timing.CurTime;

        var query = EntityQueryEnumerator<VgPdaComponent>();
        while (query.MoveNext(out var uid, out var pda))
        {
            if (pda.Hidden || !pda.Apps.Contains(VgPdaSystem.Ringer) || !pda.RingerOn || pda.RingerFrequency != bell.Comp.Frequency
                || !_pda.HasOwner((uid, pda)))
                continue;
            _audio.PlayPvs(Notify, uid);
            _popup.PopupEntity($"*{Name(bell)}*", _pda.Holder(uid) ?? uid);
        }
    }
}
