// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Disease;
using Content.Server._VG.Disease.Virology;
using Content.Server._VG.Genetics;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Cargo;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Genetics;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles.Jobs;
using Content.Shared.Stacks;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Prototypes;
using Content.Shared.Tag;
using Robust.Server.Audio;
using Robust.Shared.Audio;

namespace Content.Server._VG.Cargo;

/// <summary>One of Central Command's orders as posted (vg13's <c>/datum/centcomm_order</c>).</summary>
public sealed class VgCentcommOrder
{
    public int Id;
    public VgCentcommOrderPrototype Proto = default!;

    /// <summary>How many are wanted; <see cref="int.MaxValue"/> for vg13's INFINITY.</summary>
    public int Requested;
    public int Fulfilled;

    /// <summary>vg13's per_unit left_to_check: brought this trip, not paid yet.</summary>
    public int LeftToCheck;

    /// <summary>The flat worth, or what a per-unit order pays a unit.</summary>
    public int Worth;

    public string? Reagent;
    public string? Antigen;
    public int Stage;

    /// <summary>The GNA disks' symptoms already taken.</summary>
    public readonly HashSet<string> Effects = new();

    public string ItemName = string.Empty;
    public string Requirements = string.Empty;

    public string Department => Proto.Department ?? string.Empty;
    public bool Infinite => Requested == int.MaxValue;
    public int StillWanted => Infinite ? int.MaxValue : Math.Max(0, Requested - Fulfilled);
}

public sealed partial class VgSupplySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgDiseaseSystem _disease = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    public static readonly TimeSpan OrderDelayMin = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan OrderDelayMax = TimeSpan.FromMinutes(40);
    private static readonly SoundSpecifier TwoBeep = new SoundPathSpecifier("/Audio/_VG/Machines/twobeep.ogg");
    private static readonly SoundSpecifier Info = new SoundPathSpecifier("/Audio/_VG/Machines/info.ogg");

    /// <summary>vg13's current_centcomm_order_id.</summary>
    public int CentcommOrderId = 124901;

    public readonly List<VgCentcommOrder> CentcommOrders = new();

    private bool _ordersStarted;
    private TimeSpan _nextCentcommOrder;

    private void ResetCentcomm()
    {
        CentcommOrders.Clear();
        CentcommOrderId = 124901;
        _ordersStarted = false;
    }

    /// <summary>vg13's supply subsystem Initialize() and the round start's create_random_orders(3).</summary>
    public void StartCentcommOrders()
    {
        if (_ordersStarted)
            return;
        _ordersStarted = true;
        AddCentcommOrder(CreateCentcommOrder("VgOrderPlasma"));
        var all = OrderPrototypes().Where(p => !p.Hidden).ToList();
        for (var i = 0; i < 3 && all.Count > 0; i++)
        {
            var proto = PickFromGroups(all);
            all.RemoveAll(p => SameKind(p, proto));
            AddCentcommOrder(CreateCentcommOrder(proto.ID));
        }

        _nextCentcommOrder = _timing.CurTime + RandomTime(OrderDelayMin, OrderDelayMax);
    }

    private TimeSpan RandomTime(TimeSpan min, TimeSpan max) =>
        TimeSpan.FromSeconds(_random.NextDouble(min.TotalSeconds, Math.Max(min.TotalSeconds, max.TotalSeconds)));

    private IEnumerable<VgCentcommOrderPrototype> OrderPrototypes() =>
        _proto.EnumeratePrototypes<VgCentcommOrderPrototype>();

    private static bool SameKind(VgCentcommOrderPrototype a, VgCentcommOrderPrototype b) =>
        a.ID == b.ID || a.Group != null && a.Group == b.Group;

    /// <summary>A vg13 order type picked at random: orders in one group count as one.</summary>
    private VgCentcommOrderPrototype PickFromGroups(List<VgCentcommOrderPrototype> list)
    {
        var kinds = list.GroupBy(p => p.Group ?? p.ID).ToList();
        return _random.Pick(_random.Pick(kinds).ToList());
    }

    /// <summary>vg13's fire(): more orders every 20 to 40 minutes, one more for every ten crew.</summary>
    private void UpdateCentcomm()
    {
        if (!_ordersStarted || _timing.CurTime < _nextCentcommOrder)
            return;

        var crew = CrewCount();
        for (var i = 0; i < 1 + crew / 10; i++)
        {
            if (WeightedOrder() is { } proto)
                AddCentcommOrder(CreateCentcommOrder(proto.ID));
        }

        // Fewer than one order for every five crew: the next comes sooner, otherwise later.
        var delta = CentcommOrders.Count - (1 + crew / 5);
        var max = OrderDelayMax - TimeSpan.FromMinutes(5 * delta);
        if (max < OrderDelayMin)
            max = OrderDelayMin;
        _nextCentcommOrder = _timing.CurTime + RandomTime(OrderDelayMin, max);
    }

    /// <summary>The crew on the manifest: living players with a job.</summary>
    private int CrewCount() => CrewByDepartment().Values.Sum();

    /// <summary>vg13's get_dept_pop(): players in each department (Cargo counts only its miners).</summary>
    private Dictionary<string, int> CrewByDepartment()
    {
        var result = new Dictionary<string, int>();
        var query = EntityQueryEnumerator<ActorComponent, MindContainerComponent>();
        while (query.MoveNext(out var uid, out _, out var mindContainer))
        {
            if (mindContainer.Mind is not { } mind || _mobState.IsDead(uid) || !_jobs.MindTryGetJobId(mind, out var job) || job == null)
                continue;
            string dept;
            if (job == "SalvageSpecialist")
                dept = "Cargo";
            else if (_jobs.TryGetDepartment(job.Value, out var department))
                dept = department.ID;
            else
                continue;
            result[dept] = result.GetValueOrDefault(dept) + 1;
        }

        return result;
    }

    /// <summary>vg13's get_weighted_order(): a department by weight, then one of its orders not already posted.</summary>
    public VgCentcommOrderPrototype? WeightedOrder()
    {
        var pop = CrewByDepartment();
        var weights = new Dictionary<string, int> { ["Cargo"] = 3, ["Civilian"] = 5, ["Medical"] = 5, ["Science"] = 5, ["Engineering"] = 5 };
        foreach (var dept in weights.Keys.ToList())
        {
            // vg13: departments with no employees are very unlikely to get an order, and the more orders a department
            // has, the less likely another.
            var weight = pop.GetValueOrDefault(dept) < 1 ? 1 : weights[dept];
            weights[dept] = Math.Max(1, weight - CentcommOrders.Count(o => o.Department == dept));
        }

        var roll = _random.Next(weights.Values.Sum());
        var chosen = weights.First(w => (roll -= w.Value) < 0).Key;
        var orders = OrderPrototypes()
            .Where(p => !p.Hidden && p.Department == chosen && !CentcommOrders.Any(o => SameKind(o.Proto, p)))
            .ToList();
        return orders.Count == 0 ? null : PickFromGroups(orders);
    }

    /// <summary>vg13's order New(): the amounts, worth and whatever it picks.</summary>
    public VgCentcommOrder CreateCentcommOrder(string id)
    {
        var proto = _proto.Index<VgCentcommOrderPrototype>(id);
        var order = new VgCentcommOrder
        {
            Id = CentcommOrderId++,
            Proto = proto,
            Requested = proto.Infinite ? int.MaxValue : _random.Next(proto.Min, proto.Max + 1),
        };

        var amount = order.Infinite ? 1 : order.Requested;
        order.Worth = proto.PerUnit ? proto.UnitPrice : proto.Worth + proto.WorthEach * amount;

        if (proto.Reagents.Count > 0 && _random.Prob(proto.ReagentChance))
        {
            order.Reagent = _random.Pick(proto.Reagents);
            if (!proto.PerUnit)
                order.Worth += proto.ReagentBonus;
        }

        switch (proto.Check)
        {
            case VgOrderCheck.Vaccine:
            {
                // vg13: the rarer the antigen, the more it's worth.
                var difficulty = _random.Next(4);
                var family = (VgAntigenFamily) difficulty;
                order.Antigen = _random.Pick(VgAntigens.Family(family).ToList());
                order.Worth = 200 << difficulty;
                break;
            }
            case VgOrderCheck.GnaDisk:
                order.Stage = _random.Next(1, 5);
                break;
        }

        var reagentName = order.Reagent != null && _proto.TryIndex<ReagentPrototype>(order.Reagent, out var reagent)
            ? reagent.LocalizedName
            : order.Reagent ?? string.Empty;
        order.ItemName = Fill(proto.ItemName ?? DefaultItemName(proto), order, reagentName);
        order.Requirements = order.Reagent == null && proto.Check == VgOrderCheck.Reagent
            ? string.Empty
            : Fill(proto.Requirements ?? string.Empty, order, reagentName);
        return order;
    }

    private string DefaultItemName(VgCentcommOrderPrototype proto) =>
        proto.Entities.Count > 0 && _proto.TryIndex<EntityPrototype>(proto.Entities[0], out var ent) ? ent.Name : "item";

    private static string Fill(string text, VgCentcommOrder order, string reagent) => text
        .Replace("{reagent}", reagent)
        .Replace("{antigen}", order.Antigen ?? string.Empty)
        .Replace("{stage}", order.Stage.ToString());

    /// <summary>vg13's <c>add_centcomm_order()</c>: posted, and announced on the supply consoles.</summary>
    public void AddCentcommOrder(VgCentcommOrder order)
    {
        CentcommOrders.Add(order);
        UpdateConsoles();
        if (order.Proto.Silent)
            return;

        var query = EntityQueryEnumerator<VgSupplyConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (!console.Approves)
                continue;
            if (console.PrintRequests)
                PrintCentcommForm(order, uid);
            ConsoleSay(uid, Loc.GetString("vg-centcomm-new"), TwoBeep);
        }
    }

    private void ConsoleSay(EntityUid console, string message, SoundSpecifier? sound)
    {
        _chat.TrySendInGameICMessage(console, message, InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        if (sound != null)
            _audio.PlayPvs(sound, console);
    }

    /// <summary>vg13's <c>getRequestsByName()</c>.</summary>
    public string RequestsText(VgCentcommOrder order) =>
        $"{order.ItemName}, amount: {(order.Infinite ? "Just keep it comin'" : order.Requested.ToString())}";

    public string FulfilledText(VgCentcommOrder order) =>
        order.Fulfilled > 0 ? $"{order.ItemName}, amount: {order.Fulfilled}" : string.Empty;

    /// <summary>vg13's worth as shown: credits, or credits a unit.</summary>
    public string WorthText(VgCentcommOrder order)
    {
        var unit = order.Proto.Entities.Count > 0 && _proto.TryIndex<EntityPrototype>(order.Proto.Entities[0], out var ent)
            ? ent.Name
            : "unit";
        return order.Proto.PerUnit ? $"{order.Worth}$ per {unit}" : order.Worth.ToString();
    }

    public string AccountName(VgCentcommOrder order) =>
        order.Proto.Department ?? _economy.StationName();

    /// <summary>vg13's <c>generate_form()</c>: the request on paper.</summary>
    public EntityUid PrintCentcommForm(VgCentcommOrder order, EntityUid at)
    {
        var html = $"<h3>Central Command supply requisition form</h3><hr>INDEX: #{order.Id}<br>" +
                   $"REQUESTED BY: {VgHtml.Escape(order.Proto.Orderer)}<br>" +
                   $"MUST BE IN CRATE(S): {(order.Proto.MustBeInCrate ? "YES" : "NO")}<br>REQUESTED ITEMS:<br>" +
                   $"<ul><li>{VgHtml.Escape(RequestsText(order))}</li></ul>" +
                   (order.Requirements.Length > 0 ? $"<i>{VgHtml.Escape(order.Requirements)}</i><br>" : "") +
                   $"WORTH: {VgHtml.Escape(WorthText(order))} credits TO {VgHtml.Escape(AccountName(order))}";
        var paper = Spawn("Paper", _transform.GetMoverCoordinates(at));
        _meta.SetEntityName(paper, $"External order form - {order.Proto.Orderer} order number {order.Id}");
        _paper.SetContent(paper, VgHtml.ToMarkup(html));
        return paper;
    }

    #region Shipping

    /// <summary>vg13's <c>SellObjToOrders()</c>: the first order wanting it takes it (per-unit orders last).</summary>
    public bool SellObjToOrders(EntityUid uid, bool inCrate)
    {
        foreach (var order in CentcommOrders.OrderBy(o => o.Proto.PerUnit))
        {
            if (CheckShuttleObject(order, uid, inCrate))
                return true;
        }

        return false;
    }

    /// <summary>vg13's <c>CheckShuttleObject()</c>.</summary>
    public bool CheckShuttleObject(VgCentcommOrder order, EntityUid uid, bool inCrate)
    {
        if (order.Proto.MustBeInCrate && !inCrate)
            return false;
        if (!Wants(order.Proto, uid))
            return false;
        var amount = TryComp<StackComponent>(uid, out var stack) ? stack.Count : 1;
        // Don't claim what other orders may want.
        if (!order.Proto.PerUnit && order.Fulfilled >= order.Requested)
            return false;
        if (!ExtraChecks(order, uid))
            return false;
        if (order.Proto.PerUnit)
            order.LeftToCheck += amount;
        else
            order.Fulfilled += amount;
        return true;
    }

    /// <summary>Whether something is the kind of thing an order asks for.</summary>
    public bool Wants(VgCentcommOrderPrototype proto, EntityUid uid)
    {
        if (proto.Tags.Count > 0 && _tags.HasAnyTag(uid, proto.Tags))
            return true;
        if (MetaData(uid).EntityPrototype is not { } ent)
            return false;
        return proto.Entities.Count > 0 &&
               _proto.EnumerateParents<EntityPrototype>(ent.ID, includeSelf: true).Any(p => proto.Entities.Contains(p.ID));
    }

    /// <summary>vg13's ExtraChecks().</summary>
    public bool ExtraChecks(VgCentcommOrder order, EntityUid uid)
    {
        switch (order.Proto.Check)
        {
            case VgOrderCheck.FreshOrgan:
                return !HasComp<RottingComponent>(uid);
            case VgOrderCheck.ColdPlasma:
            {
                if (!TryComp<GasCanisterComponent>(uid, out var canister))
                    return false;
                var air = canister.Air;
                var only = Enumerable.Range(0, Atmospherics.TotalNumberOfGases)
                    .All(g => g == (int) Gas.Plasma ? air.GetMoles(g) > 0 : air.GetMoles(g) <= 0);
                return only && air.Temperature < 2 && air.Pressure > 1000;
            }
            case VgOrderCheck.Vaccine:
                return Reagents(uid).Any(r => r.Reagent.Prototype == VgDiseaseSystem.Vaccine &&
                    r.Reagent.Data?.OfType<VgVaccineData>().Any(d => d.Antigens.Contains(order.Antigen ?? "")) == true);
            case VgOrderCheck.HarmfulDisease:
                return Pathogens(uid).Any(d => d.Strength >= 80 && d.TotalBadness() >= 13);
            case VgOrderCheck.BeneficialDisease:
                return Pathogens(uid).Any(d => d.TotalBadness() <= 2);
            case VgOrderCheck.GnaDisk:
            {
                if (!TryComp<VgGnaDiskComponent>(uid, out var disk))
                    return false;
                var effect = disk.Effect;
                if (effect == null || effect.Stage != order.Stage || order.Effects.Contains(effect.Id))
                    return false;
                order.Effects.Add(effect.Id);
                return true;
            }
            case VgOrderCheck.CleanSe:
            {
                if (!TryComp<VgDnaInjectorComponent>(uid, out var injector) || injector.Block != 0 || injector.Record is not { } record ||
                    (record.Types & VgDnaBuffer.SE) == 0)
                    return false;
                return record.SE.All(v => v < VgDna.Default.OnLower);
            }
            case VgOrderCheck.SeBlock:
            {
                var block = order.Proto.Gene != null ? _genetics.GetBlock(order.Proto.Gene) : 0;
                if (block <= 0 || !TryComp<VgDnaInjectorComponent>(uid, out var injector) || injector.Block != block ||
                    injector.Record is not { } record || (record.Types & VgDnaBuffer.SE) == 0)
                    return false;
                return block - 1 < record.SE.Count && record.SE[block - 1] >= _genetics.GetBounds(block).OnLower;
            }
            case VgOrderCheck.Reagent:
                return order.Reagent == null || Reagents(uid).Any(r => r.Reagent.Prototype == order.Reagent);
            default:
                return true;
        }
    }

    private IEnumerable<ReagentQuantity> Reagents(EntityUid uid)
    {
        foreach (var (_, soln) in _solutions.EnumerateSolutions((uid, null)))
        {
            foreach (var quantity in soln.Comp.Solution.Contents)
                yield return quantity;
        }
    }

    private IEnumerable<VgDisease> Pathogens(EntityUid uid)
    {
        foreach (var (_, soln) in _solutions.EnumerateSolutions((uid, null)))
        {
            foreach (var disease in _disease.BloodPathogens(soln.Comp.Solution).Values)
                yield return disease;
        }
    }

    /// <summary>vg13's sell() "PAY UP": per-unit orders are paid for what came, the rest once complete.</summary>
    private void PayCentcommOrders()
    {
        foreach (var order in CentcommOrders.ToArray())
        {
            bool complete;
            if (order.Proto.PerUnit)
            {
                var pay = order.LeftToCheck * order.Worth;
                order.Fulfilled += order.LeftToCheck;
                order.LeftToCheck = 0;
                complete = !order.Infinite && order.Fulfilled >= order.Requested;
                if (pay > 0)
                    PayOrder(order, pay, complete ? "Complete payment for per-unit order" : "Partial payment for per-unit order",
                        "Contribution for partial order");
            }
            else
            {
                complete = order.Fulfilled >= order.Requested;
                if (complete)
                    PayOrder(order, order.Worth, "Payment for order", "Contribution for order");
            }

            if (!complete)
                continue;

            CentcommOrders.Remove(order);
            var ev = new VgCentcommOrderFulfilledEvent(order);
            RaiseLocalEvent(ref ev);
            var consoles = EntityQueryEnumerator<VgSupplyConsoleComponent>();
            while (consoles.MoveNext(out var uid, out var console))
            {
                if (console.Approves)
                    ConsoleSay(uid, Loc.GetString("vg-centcomm-fulfilled"), Info);
            }
        }

        UpdateConsoles();
    }

    /// <summary>vg13's Pay(): the department is paid, and Cargo gets a tenth of another department's pay.</summary>
    private void PayOrder(VgCentcommOrder order, int amount, string purpose, string contribution)
    {
        var account = order.Proto.Department != null ? _economy.GetDepartment(order.Proto.Department) : _economy.Station;
        if (account != null)
        {
            account.Money += amount;
            _economy.Log(account, $"{purpose} #{order.Id}", amount, "", order.Proto.Orderer);
        }

        if (order.Proto.CargoContribution > 0 && order.Proto.Department != "Cargo" && _economy.GetDepartment("Cargo") is { } cargo)
        {
            var cut = (int) Math.Round(amount * order.Proto.CargoContribution);
            cargo.Money += cut;
            _economy.Log(cargo, $"{contribution} #{order.Id}", cut, "", order.Proto.Orderer);
        }
    }

    #endregion
}

/// <summary>Raised when the supply shuttle fills one of Central Command's orders.</summary>
[ByRefEvent]
public record struct VgCentcommOrderFulfilledEvent(VgCentcommOrder Order);
