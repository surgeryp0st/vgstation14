// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Economy;
using Content.Shared._VG.Cargo;
using Content.Shared.Paper;
using Content.Shared._VG.Chat;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;

namespace Content.Server._VG.Cargo;

/// <summary>
///     vg13's supply consoles (<c>game/machinery/computer/cargo.dm</c>) on vg NanoUI (<c>supply_console.nano</c>,
///     <c>order_console.nano</c>), and its large crates.
/// </summary>
public sealed partial class VgSupplySystem
{
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    private void InitializeConsoles()
    {
        SubscribeLocalEvent<VgSupplyConsoleComponent, VgNanoDataEvent>(OnConsoleData);
        SubscribeLocalEvent<VgSupplyConsoleComponent, VgNanoActionEvent>(OnConsoleAction);
        SubscribeLocalEvent<VgSupplyConsoleComponent, GotEmaggedEvent>(OnEmagged);
    }

    /// <summary>Every open supply and order console sees the change.</summary>
    public void UpdateConsoles()
    {
        var query = EntityQueryEnumerator<VgSupplyConsoleComponent>();
        while (query.MoveNext(out var uid, out _))
            _nano.Update(uid);
    }

    /// <summary>vg13's <c>emag_act</c>: special supplies unlocked.</summary>
    private void OnEmagged(Entity<VgSupplyConsoleComponent> ent, ref GotEmaggedEvent args)
    {
        if (!ent.Comp.Approves || ent.Comp.Hacked)
            return;

        args.Handled = true;
        ent.Comp.Hacked = true;
        ent.Comp.Contraband = true;
        _popup.Self(args.UserUid, Loc.GetString("vg-supply-emagged"), null);
        _nano.Update(ent);
    }

    #region Accounts

    /// <summary>vg13's <c>get_account_info()</c>: who is at the console and which account pays.</summary>
    public sealed record AccountInfo(VgMoneyAccount Account, string IdName, string IdRank, string AuthorizedName, EntityUid? Card, bool Check);

    public AccountInfo? GetAccountInfo(EntityUid user, out string? error)
    {
        error = null;
        if (!_idCard.TryFindIdCard(user, out var id))
        {
            error = Loc.GetString("vg-supply-need-id");
            return null;
        }

        var name = id.Comp.FullName ?? Name(user);
        var rank = id.Comp.LocalizedJobTitle ?? string.Empty;
        if (Requisition)
        {
            return _economy.GetDepartment("Cargo") is { } cargo ? new AccountInfo(cargo, name, rank, string.Empty, null, false) : null;
        }

        if (_economy.GetCardAccount(id) is not { } account)
        {
            error = Loc.GetString("vg-supply-no-account", ("card", Name(id)));
            return null;
        }

        return new AccountInfo(account, name, rank, string.Empty, id, true);
    }

    /// <summary>vg13's <c>check_restriction()</c>: may this user approve orders and move the shuttle.</summary>
    public bool CheckRestriction(EntityUid user, Entity<VgSupplyConsoleComponent> console, int? pin)
    {
        var result = Restriction switch
        {
            0 => true,
            1 => _accessReader.IsAllowed(user, console),
            2 => _accessReader.IsAllowed(user, console) && HasComp<HumanoidProfileComponent>(user),
            3 => pin != null && _economy.GetDepartment("Cargo") is { } cargo && cargo.Pin == pin,
            _ => false,
        };

        if (!result && console.Comp.Contraband)
            result = true;
        if (!result)
            _popup.Self(user, Loc.GetString("vg-supply-rejected"), null);
        return result;
    }

    #endregion

    #region Data

    private static string Timer(TimeSpan left)
    {
        if (left < TimeSpan.Zero)
            return "Late";
        return $"{(int) left.TotalMinutes % 60:00}:{left.Seconds:00}";
    }

    private void OnConsoleData(Entity<VgSupplyConsoleComponent> ent, ref VgNanoDataEvent args)
    {
        var user = args.Actor;
        var info = GetAccountInfo(user, out var accountError);
        var access = _accessReader.FindAccessTags(user);

        var packs = new List<Dictionary<string, object>>();
        foreach (var pack in _proto.EnumeratePrototypes<VgSupplyPackPrototype>())
        {
            if (!Offered(pack, ent.Comp))
                continue;

            var needs = pack.Access.Count > 0 || pack.OneAccess.Count > 0;
            var levels = pack.Access.Count > 0 ? pack.Access : pack.OneAccess;
            var accessText = string.Join(pack.Access.Count > 0 ? ", " : " or ",
                levels.Select(l => _proto.TryIndex(l, out var level) ? Loc.GetString(level.GetAccessLevelName()) : l.Id));
            var hasAccess = !needs || (pack.Access.Count > 0
                ? pack.Access.All(a => access.Contains(a))
                : pack.OneAccess.Any(a => access.Contains(a)));

            var contents = pack.Random > 0
                ? new List<string> { Loc.GetString("vg-supply-random", ("count", pack.Random)) }
                : new List<string>();
            contents.AddRange(pack.Contains.Select(c => _proto.TryIndex(c, out var p) ? p.Name : c.Id));
            foreach (var set in pack.Selection)
                contents.Add(Loc.GetString("vg-supply-one-of", ("items", string.Join(", ", set.Select(c => _proto.TryIndex(c, out var p) ? p.Name : c.Id)))));

            packs.Add(new Dictionary<string, object>
            {
                ["id"] = pack.ID,
                ["name"] = pack.Name,
                ["group"] = pack.Group,
                ["cost"] = pack.Cost,
                ["desc"] = pack.Description,
                ["access"] = accessText,
                ["hasAccess"] = hasAccess,
                ["icon"] = (pack.Icon ?? pack.Contains.FirstOrDefault()).ToString() ?? string.Empty,
                ["container"] = pack.Container.ToString(),
                ["contents"] = contents,
                ["missing"] = pack.Missing,
            });
        }

        var idName = info?.IdName;
        var requests = Requests
            .Where(o => ent.Comp.Approves || o.OrderedBy == idName)
            .Select(o => new Dictionary<string, object>
            {
                ["ordernum"] = o.Number,
                ["supply_type"] = _proto.TryIndex(o.Pack, out var p) ? p.Name : o.Pack.Id,
                ["orderedby"] = o.OrderedBy,
                ["authorized_name"] = o.AuthorizedName,
                ["comment"] = o.Comment,
            }).ToList();
        var orders = Shopping
            .Where(o => ent.Comp.Approves || o.OrderedBy == idName)
            .Select(o => new Dictionary<string, object>
            {
                ["ordernum"] = o.Number,
                ["supply_type"] = _proto.TryIndex(o.Pack, out var p) ? p.Name : o.Pack.Id,
                ["orderedby"] = o.OrderedBy,
                ["authorized_name"] = o.AuthorizedName,
                ["comment"] = o.Comment,
            }).ToList();

        var data = new Dictionary<string, object>
        {
            ["approves"] = ent.Comp.Approves,
            ["hacked"] = ent.Comp.Contraband,
            ["groups"] = Groups.Where(g => packs.Any(p => (string) p["group"] == g)).ToList(),
            ["packs"] = packs,
            ["requests"] = requests,
            ["orders"] = orders,
            ["hasAccount"] = info != null,
            ["accountError"] = accountError ?? string.Empty,
            ["name_of_source_account"] = info?.Account.OwnerName ?? "Unknown",
            ["authorized_name"] = info?.AuthorizedName ?? string.Empty,
            ["money"] = info?.Account.FormatBalance() ?? "$0",
            ["needPin"] = info is { Check: true } && info.Account.Security == VgAccountSecurity.CardAndManualLogin,
            ["moving"] = Moving,
            ["at_station"] = AtStation,
            ["supply_shuttle_timer"] = Moving == 1 ? Timer(Eta - _timing.CurTime) : string.Empty,
            ["shuttle_bad_status"] = Shuttle == null || !CanMove(out _),
            ["show_permissions"] = ent.Comp.ShowPermissions,
            ["restriction"] = Restriction,
            ["requisition"] = Requisition,
            ["printccrequests"] = ent.Comp.PrintRequests,
            ["centcomm_orders"] = CentcommOrders.Select(o => (object) new Dictionary<string, object>
            {
                ["id"] = o.Id,
                ["requested"] = RequestsText(o),
                ["extra"] = o.Requirements,
                ["fulfilled"] = FulfilledText(o),
                ["name"] = o.Proto.Orderer,
                ["worth"] = o.Proto.PerUnit ? WorthText(o) : $"{o.Worth}$",
                ["to"] = AccountName(o),
            }).ToList(),
            ["forwarding"] = ForwardingOn,
            ["forwards"] = Forwards.Select(f =>
            {
                var left = f.Deadline - _timing.CurTime;
                if (left < TimeSpan.Zero)
                    left = TimeSpan.Zero;
                var stamped = f.Manifest is { } m && TryComp<PaperComponent>(m, out var paper) && paper.StampedBy.Count > 0;
                return (object) new Dictionary<string, object>
                {
                    ["name"] = f.Name,
                    ["origin_station_name"] = f.OriginStation,
                    ["origin_sender_name"] = f.Sender,
                    ["worth"] = $"{f.Worth}$",
                    ["mm"] = (int) left.TotalMinutes,
                    ["ss"] = left.Seconds,
                    ["weighed"] = f.Weighed ? "Yes" : "No",
                    ["stamped"] = stamped ? "Yes" : "No",
                };
            }).ToList(),
            ["are_forwards"] = Forwards.Count,
            ["forwards_unready"] = AtStation && UnfinishedForwards(),
            ["printordermanifests"] = ent.Comp.PrintOrderManifests,
            ["printshuttlemanifests"] = ent.Comp.PrintShuttleManifests,
            ["restriction_text"] = Restriction switch
            {
                0 => "None, Auto-Approve",
                1 => "Cargo Bay",
                2 => "Cargo Bay and Physical ID",
                _ => "Departmental Pin",
            },
        };

        var ev = new VgSupplyConsoleDataEvent(data);
        RaiseLocalEvent(ent, ref ev);
        args.Data = data;
    }

    #endregion

    #region Actions

    private void OnConsoleAction(Entity<VgSupplyConsoleComponent> ent, ref VgNanoActionEvent args)
    {
        var user = args.Actor;
        int? pin = args.TryGetInt("pin", out var p) ? p : null;
        switch (args.Action)
        {
            case "doorder":
                DoOrder(ent, user, ref args, pin);
                break;
            case "rreq" when args.TryGetInt("rreq", out var number):
            {
                var order = Requests.FirstOrDefault(o => o.Number == number);
                if (order == null)
                    break;
                if (ent.Comp.Approves ? !CheckRestriction(user, ent, pin) : GetAccountInfo(user, out _)?.IdName != order.OrderedBy)
                    break;
                Requests.Remove(order);
                UpdateConsoles();
                break;
            }
        }

        if (!ent.Comp.Approves)
            return;

        switch (args.Action)
        {
            case "forward":
                ForwardingOn = !ForwardingOn;
                UpdateConsoles();
                break;
            case "printreq" when args.TryGetInt("printreq", out var reqId):
            {
                if (!CheckRestriction(user, ent, pin) || _timing.CurTime < ent.Comp.NextPrint)
                    break;
                var request = CentcommOrders.FirstOrDefault(o => o.Id == reqId);
                if (request == null)
                    break;
                PrintCentcommForm(request, ent);
                ent.Comp.NextPrint = _timing.CurTime + TimeSpan.FromSeconds(1);
                ConsoleSay(ent, Loc.GetString("vg-supply-printed-request", ("id", request.Id)), null);
                break;
            }
            case "send":
                if (!CheckRestriction(user, ent, pin))
                    break;
                // vg13's check_forwards() warning.
                if (AtStation && Moving == 0 && UnfinishedForwards() && !(args.TryGetBool("confirm", out var sure) && sure))
                {
                    _popup.Self(user, Loc.GetString("vg-forward-unfinished"), null);
                    break;
                }
                if (!CallOrReturn(ent, out var sendError) && sendError != null)
                    _popup.Self(user, Loc.GetString(sendError), null);
                break;
            case "confirmorder" when args.TryGetInt("confirmorder", out var number):
            {
                if (!CheckRestriction(user, ent, pin))
                    break;
                var order = Requests.FirstOrDefault(o => o.Number == number);
                if (order == null)
                    break;
                if (!Confirm(order, out var error) && error != null)
                    _popup.Self(user, Loc.GetString(error, ("name", order.OrderedBy)), null);
                if (_proto.TryIndex(order.Pack, out var pack))
                {
                    var ev = new VgSupplyOrderConfirmedEvent(order, pack, user);
                    RaiseLocalEvent(ref ev);
                }
                UpdateConsoles();
                break;
            }
            case "permissions":
                // vg13 asks for the Cargo account's PIN to open the panel.
                if (!ent.Comp.ShowPermissions && (pin == null || _economy.GetDepartment("Cargo")?.Pin != pin))
                {
                    _popup.Self(user, Loc.GetString("vg-supply-rejected"), null);
                    break;
                }
                ent.Comp.ShowPermissions = !ent.Comp.ShowPermissions;
                break;
            case "access_restriction" when args.TryGetInt("value", out var value) && value is >= 0 and <= 3:
                if (CheckRestriction(user, ent, pin))
                {
                    Restriction = value;
                    UpdateConsoles();
                }
                break;
            case "requisition_status" when args.TryGetBool("value", out var on):
                if (CheckRestriction(user, ent, pin))
                {
                    Requisition = on;
                    UpdateConsoles();
                }
                break;
            case "access_ccrequests" when args.TryGetBool("value", out var on):
                if (CheckRestriction(user, ent, pin))
                    ent.Comp.PrintRequests = on;
                break;
            case "access_ordermanifests" when args.TryGetBool("value", out var on):
                if (CheckRestriction(user, ent, pin))
                    ent.Comp.PrintOrderManifests = on;
                break;
            case "access_shuttlemanifests" when args.TryGetBool("value", out var on):
                if (CheckRestriction(user, ent, pin))
                    ent.Comp.PrintShuttleManifests = on;
                break;
        }
    }

    /// <summary>vg13's Topic() doorder: requisition forms for one or more crates of a pack.</summary>
    private void DoOrder(Entity<VgSupplyConsoleComponent> ent, EntityUid user, ref VgNanoActionEvent args, int? pin)
    {
        if (_timing.CurTime < ent.Comp.NextRequest)
        {
            _popup.Visible(ent, Loc.GetString("vg-supply-cooldown", ("console", Name(ent))), null, null);
            return;
        }

        if (!args.TryGetString("pack", out var packId) || !_proto.TryIndex<VgSupplyPackPrototype>(packId, out var pack) ||
            !Offered(pack, ent.Comp))
        {
            return;
        }

        if (GetAccountInfo(user, out var error) is not { } info)
        {
            if (error != null)
                _popup.Self(user, error, null);
            return;
        }

        if (info.Check)
        {
            var messages = new List<string>();
            if (_economy.VerifySecurity(info.Card, info.Account, pin, messages) != VgChargeResult.Success)
            {
                _popup.Self(user, Loc.GetString("vg-supply-security"), null);
                return;
            }
        }

        var crates = args.TryGetInt("count", out var count) ? Math.Clamp(count, 1, 20) : 1;
        var pending = Pending(info.Account.Number);
        if (pack.Cost * crates + pending > info.Account.Money)
        {
            var max = pack.Cost > 0 ? (info.Account.Money - pending) / pack.Cost : 0;
            _popup.Self(user, max > 0
                ? Loc.GetString("vg-supply-afford-some", ("count", max))
                : Loc.GetString("vg-supply-afford-none"), null);
            return;
        }

        args.TryGetString("reason", out var reason);
        reason = (reason ?? string.Empty).Trim();
        if (reason.Length == 0)
        {
            _popup.Self(user, Loc.GetString("vg-supply-need-reason"), null);
            return;
        }
        if (reason.Length > MaxReason)
            reason = reason[..MaxReason];

        if (!ent.Comp.Approves || ent.Comp.PrintOrderManifests)
            PrintRequestForm(ent, info, pack, crates, reason);
        ent.Comp.NextRequest = _timing.CurTime + TimeSpan.FromSeconds(0.5);

        Order(pack.ID, crates, info.Account, info.IdName, info.AuthorizedName, reason);
    }

    #endregion

    #region Printing

    /// <summary>vg13's <c>/obj/item/weapon/paper/request_form</c>.</summary>
    private void PrintRequestForm(EntityUid console, AccountInfo info, VgSupplyPackPrototype pack, int crates, string reason)
    {
        var html = $"<h3>{VgHtml.Escape(_economy.StationName())} Supply Requisition Form</h3><hr>" +
                   $"INDEX: #{OrderNumber + 1}<br>REQUESTED BY: {VgHtml.Escape(info.IdName)}<br>" +
                   $"RANK: {VgHtml.Escape(info.IdRank)}<br>REASON: {VgHtml.Escape(reason)}<br>" +
                   $"SUPPLY CRATE TYPE: {VgHtml.Escape(pack.Name)}<br>NUMBER OF CRATES: {crates}<br>" +
                   $"ACCESS RESTRICTION: {VgHtml.Escape(string.Join(", ", pack.Access.Concat(pack.OneAccess).Select(a => _proto.TryIndex(a, out var l) ? Loc.GetString(l.GetAccessLevelName()) : a.Id)))}<br>" +
                   "CONTENTS:<br><ul>" +
                   string.Concat(pack.Contains.Select(c => $"<li>{VgHtml.Escape(_proto.TryIndex(c, out var e) ? e.Name : c.Id)}</li>")) +
                   "</ul><hr>STAMP BELOW TO APPROVE THIS REQUISITION:<br>";
        var paper = Spawn("Paper", _transform.GetMoverCoordinates(console));
        _meta.SetEntityName(paper, $"{pack.Name} Requisition Form - {info.IdName}, {info.IdRank}");
        _paper.SetContent(paper, VgHtml.ToMarkup(html));
    }

    /// <summary>vg13's shuttle order manifest, printed when the shuttle is called.</summary>
    private void PrintShuttleManifest(EntityUid console)
    {
        var time = _economy.TimeString();
        var html = $"<h3>{VgHtml.Escape(_economy.StationName())} Shuttle Manifest</h3>Order Placed: {time}";
        foreach (var order in Shopping)
        {
            var name = _proto.TryIndex(order.Pack, out var pack) ? pack.Name : order.Pack.Id;
            html += $"<hr><b>#{order.Number} - {VgHtml.Escape(name)}</b><br>FOR: {VgHtml.Escape(order.OrderedBy)}<br>" +
                    $"COMMENT: {VgHtml.Escape(order.Comment)}<br>";
        }

        html += "<hr><b>STAMP BELOW TO CONFIRM RECEIPT OF ALL CRATES:</b><br>";
        var paper = Spawn("Paper", _transform.GetMoverCoordinates(console));
        _meta.SetEntityName(paper, $"Shuttle Order Manifest - {time}");
        _paper.SetContent(paper, VgHtml.ToMarkup(html));
    }

    #endregion

    #region Large crates

    private void InitializeLargeCrates()
    {
        SubscribeLocalEvent<VgLargeCrateComponent, InteractUsingEvent>(OnLargeCrateInteractUsing);
        SubscribeLocalEvent<VgLargeCrateComponent, InteractHandEvent>(OnLargeCrateInteractHand);
    }

    private void OnLargeCrateInteractHand(Entity<VgLargeCrateComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        _popup.Self(args.User, Loc.GetString(ent.Comp.NeedTool), null);
    }

    /// <summary>vg13's largecrate attackby(): a crowbar pries it open.</summary>
    private void OnLargeCrateInteractUsing(Entity<VgLargeCrateComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var used = args.Used;
        if (!ent.Comp.Qualities.Any(q => _tool.HasQuality(used, q)))
        {
            _popup.Self(args.User, Loc.GetString(ent.Comp.NeedTool), null);
            return;
        }

        PryOpen(ent, args.User);
    }

    public void PryOpen(Entity<VgLargeCrateComponent> ent, EntityUid? user)
    {
        var coords = _transform.GetMoverCoordinates(ent);
        if (ent.Comp.Wood is { } wood)
            Spawn(wood, coords);
        if (_container.TryGetContainer(ent, VgLargeCrateComponent.ContainerId, out var container))
            _container.EmptyContainer(container, destination: coords);
        foreach (var spawn in ent.Comp.Spawn)
            Spawn(spawn, coords);

        if (user != null)
        {
            var name = VgHtml.Escape(Name(ent));
            var self = VgHtml.ToMarkup(Loc.GetString(ent.Comp.OpenSelf, ("crate", name)));
            if (ent.Comp.OpenOthers is { } others)
                _popup.Visible(user.Value,
                    VgHtml.ToMarkup(Loc.GetString(others, ("user", VgHtml.Escape(Identity.Name(user.Value, EntityManager))), ("crate", name))),
                    self, null);
            else
                _popup.Self(user.Value, self, null);
        }

        QueueDel(ent);
    }

    #endregion
}

/// <summary>Raised on a supply console while its window's data is made, for other systems' screens (CentComm orders).</summary>
[ByRefEvent]
public record struct VgSupplyConsoleDataEvent(Dictionary<string, object> Data);

/// <summary>vg13's <c>/datum/supply_packs/OnConfirmed</c>.</summary>
[ByRefEvent]
public record struct VgSupplyOrderConfirmedEvent(VgSupplyOrder Order, VgSupplyPackPrototype Pack, EntityUid User);
