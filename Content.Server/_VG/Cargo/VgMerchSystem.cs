// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Server.Chat.Managers;
using Content.Server.Holiday;
using Content.Shared._VG.Cargo;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Robust.Server.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Cargo;

/// <summary>
///     vg13's merch computer and Central Command's store (code/game/machinery/computer/store.dm,
///     code/modules/store): what's bought is charged to the buyer's ID card and beamed onto the computer's tile.
/// </summary>
public sealed class VgMerchSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private HolidaySystem _holiday = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    /// <summary>Sold so far this round, for the items with stock.</summary>
    public readonly Dictionary<string, int> Sold = new();

    private int _computers;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => { Sold.Clear(); _computers = 0; });
        SubscribeLocalEvent<VgMerchComputerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgMerchComputerComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgMerchComputerComponent, VgNanoActionEvent>(OnAction);
        SubscribeLocalEvent<VgMerchComputerComponent, VgMerchBuyDoAfterEvent>(OnBuy);
    }

    private void OnMapInit(Entity<VgMerchComputerComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.MachineId = $"{_economy.StationName()} Merch Computer #{_computers++:D4}";
    }

    /// <summary>How many are left: -1 for unlimited.</summary>
    public int Stock(VgStoreItemPrototype item) =>
        item.Stock < 0 ? -1 : Math.Max(0, item.Stock - Sold.GetValueOrDefault(item.ID));

    /// <summary>vg13's available_to_user(): holiday items only on their holiday.</summary>
    public bool Available(VgStoreItemPrototype item) =>
        item.Holiday == null || _holiday.IsCurrentlyHoliday(item.Holiday);

    private void OnData(Entity<VgMerchComputerComponent> ent, ref VgNanoDataEvent args)
    {
        var items = _proto.EnumeratePrototypes<VgStoreItemPrototype>().Where(Available).ToList();
        var categories = new List<object>();
        foreach (var category in VgStoreItemPrototype.Categories.Concat(items.Select(i => i.Category)).Distinct())
        {
            var list = items.Where(i => i.Category == category).OrderBy(i => i.Name).Select(i => (object) new Dictionary<string, object>
            {
                ["id"] = i.ID,
                ["name"] = i.Name,
                ["cost"] = i.Cost,
                ["desc"] = i.Description,
                ["stock"] = Stock(i),
                ["proto"] = i.Entity.Id,
            }).ToList();
            if (list.Count > 0)
                categories.Add(new Dictionary<string, object> { ["name"] = category, ["items"] = list });
        }

        args.Data = new Dictionary<string, object>
        {
            ["categories"] = categories,
            ["dispensing"] = ent.Comp.Dispensing,
        };
    }

    private void OnAction(Entity<VgMerchComputerComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action != "buy" || !args.Args.TryGetValue("item", out var id) || !_proto.TryIndex<VgStoreItemPrototype>(id, out var item))
            return;

        var user = args.Actor;
        if (ent.Comp.Dispensing)
        {
            Tell(user, ent, Loc.GetString("vg-merch-busy"));
            return;
        }

        int? pin = args.TryGetInt("pin", out var p) ? p : null;
        ent.Comp.Dispensing = true;
        _audio.PlayPvs(ent.Comp.Typing, ent);
        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VgMerchBuyDoAfterEvent(item.ID, pin), ent, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        if (!started)
            ent.Comp.Dispensing = false;
    }

    private void OnBuy(Entity<VgMerchComputerComponent> ent, ref VgMerchBuyDoAfterEvent args)
    {
        ent.Comp.Dispensing = false;
        if (!_proto.TryIndex<VgStoreItemPrototype>(args.Item, out var item))
            return;
        var user = args.User;
        if (args.Cancelled)
        {
            Tell(user, ent, Loc.GetString("vg-merch-fail-checkout", ("item", item.Name)));
            return;
        }

        if (PlaceOrder(ent, user, item, args.Pin))
            Tell(user, ent, Loc.GetString("vg-merch-done", ("item", item.Name)));
        else
        {
            _audio.PlayPvs(ent.Comp.Alert, ent);
            Tell(user, ent, Loc.GetString("vg-merch-cant-charge"));
        }

        _nano.Update(ent);
    }

    /// <summary>vg13's PlaceOrder(): charged to the buyer's card and delivered.</summary>
    public bool PlaceOrder(Entity<VgMerchComputerComponent> ent, EntityUid user, VgStoreItemPrototype item, int? pin)
    {
        if (Stock(item) == 0)
        {
            Tell(user, ent, Loc.GetString("vg-merch-sold-out"));
            return false;
        }
        if (!Available(item))
        {
            Tell(user, ent, Loc.GetString("vg-merch-unavailable"));
            return false;
        }
        if (_economy.GetCard(user) is not { } card)
            return false;

        var messages = new List<string>();
        var result = _economy.TryChargeCard(card, null, item.Cost, _economy.Vendor, $"Purchase of {item.Name}", ent.Comp.MachineId, pin, true, messages);
        foreach (var line in messages)
            Tell(user, ent, line);
        if (result == VgChargeResult.NeedPin)
            Tell(user, ent, Loc.GetString("vg-merch-need-pin"));
        if (result != VgChargeResult.Success)
            return false;

        Deliver(ent, item);
        if (item.Stock >= 0)
            Sold[item.ID] = Sold.GetValueOrDefault(item.ID) + 1;
        return true;
    }

    /// <summary>vg13's deliver(): beamed in on the computer's tile.</summary>
    public EntityUid Deliver(EntityUid computer, VgStoreItemPrototype item)
    {
        var thing = Spawn(item.Entity, Transform(computer).Coordinates);
        if (TryComp<VgMerchComputerComponent>(computer, out var comp))
            _audio.PlayPvs(comp.Beam, computer);
        return thing;
    }

    private void Tell(EntityUid user, EntityUid computer, string text)
    {
        if (TryComp<ActorComponent>(user, out var actor))
        {
            var message = $"{Name(computer)}: {text}";
            _chat.ChatMessageToOne(ChatChannel.Server, message, Robust.Shared.Utility.FormattedMessage.EscapeText(message), computer, false,
                actor.PlayerSession.Channel);
        }
    }
}
