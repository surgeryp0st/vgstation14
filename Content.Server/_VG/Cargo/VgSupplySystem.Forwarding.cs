// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Shared._VG.Cargo;
using Content.Shared._VG.Chat;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Cargo;

/// <summary>
///     A crate another station sent through, for Cargo to weigh, stamp and send on unopened (vg13's
///     <c>/datum/cargo_forwarding</c>, code/datums/cargo_forwarding.dm).
/// </summary>
public sealed class VgCargoForward
{
    public string Name = string.Empty;

    /// <summary>The account paid (or docked); vg13 makes every forward Cargo's.</summary>
    public string Department = "Cargo";

    public int Worth;
    public float CargoContribution = 0.1f;
    public string OriginStation = string.Empty;
    public string Sender = string.Empty;

    public string ContainerName = string.Empty;
    public EntProtoId Container = "VgCrate";
    public List<EntProtoId> Contains = new();
    public int Amount;
    public List<ProtoId<AccessLevelPrototype>> Access = new();
    public List<ProtoId<AccessLevelPrototype>> OneAccess = new();

    public EntityUid? Crate;
    public EntityUid? Manifest;
    public readonly HashSet<EntityUid> InitialContents = new();
    public bool Weighed;
    public TimeSpan Deadline;
}

public sealed partial class VgSupplySystem
{
    public static readonly TimeSpan ForwardDelayMin = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan ForwardDelayMax = TimeSpan.FromMinutes(15);

    /// <summary>vg13's forwarding_on, toggled on the supply console (off at round start, as vg13's config).</summary>
    public bool ForwardingOn;

    public readonly List<VgCargoForward> Forwards = new();

    private TimeSpan _nextForward;
    private readonly HashSet<EntityUid> _forwarded = new();

    /// <summary>For tests: how many crates the next shipment forwards, instead of vg13's roll.</summary>
    public int? ForwardAmountOverride;

    private void ResetForwarding()
    {
        ForwardingOn = false;
        Forwards.Clear();
        _nextForward = TimeSpan.Zero;
    }

    /// <summary>vg13's set_time_limit(): a forward not sent back in time is docked.</summary>
    private void UpdateForwarding()
    {
        foreach (var forward in Forwards.ToArray())
        {
            if (_timing.CurTime >= forward.Deadline)
                PayForward(forward, "Time ran out");
        }
    }

    public VgCargoForward? ForwardOf(EntityUid uid) =>
        Forwards.FirstOrDefault(f => f.Crate == uid || f.Manifest == uid);

    /// <summary>The forwarding half of vg13's buy(): some crates from other stations come along.</summary>
    private void BuyForwards(EntityUid shuttle, List<EntityCoordinates> clear)
    {
        if (!ForwardingOn || clear.Count == 0 || _timing.CurTime < _nextForward)
            return;

        var amount = ForwardAmountOverride ?? RollForwardAmount();
        if (amount <= 0)
            return;
        _nextForward = _timing.CurTime + RandomTime(ForwardDelayMin, ForwardDelayMax);

        for (var i = 0; i < amount && clear.Count > 0; i++)
        {
            var forward = NewForward();
            if (forward == null)
                continue;
            var j = _random.Next(clear.Count);
            var at = clear[j];
            clear.RemoveAt(j);
            SpawnForward(forward, at, amount);
        }

        UpdateConsoles();
    }

    /// <summary>vg13: up to one crate per cargo worker, times log10 of how rich Cargo is (starting funds: 1x).</summary>
    private int RollForwardAmount()
    {
        var cargomen = Math.Max(1, CrewByDepartment().GetValueOrDefault("Cargo"));
        var money = _economy.GetDepartment("Cargo")?.Money ?? 0;
        var multiplier = money <= 0 ? 0 : Math.Log10(money / (Economy.VgEconomySystem.DepartmentStartFunds / 10.0));
        var max = (int) Math.Round(cargomen * multiplier);
        return max <= 0 ? 0 : _random.Next(0, max + 1);
    }

    /// <summary>vg13's weighted pick of forward types (the go-kart, caged animals and old vendotron packs aren't ported).</summary>
    private VgCargoForward? NewForward()
    {
        var roll = _random.Next(750 + 150 + 40);
        var forward = roll < 750 ? ForwardFromPack() : roll < 900 ? ForwardFromOrder() : ForwardJanicart();
        if (forward == null)
            return null;

        // vg13: half the time from another station, otherwise from Central Command itself.
        forward.OriginStation = _random.Prob(0.5f) ? OtherStationName() : "Central Command";
        forward.Sender = RandomSender();
        // 7 to 17 minutes, two of them in transit.
        forward.Deadline = _timing.CurTime + TimeSpan.FromMinutes(_random.Next(7, 18));
        return forward;
    }

    private string OtherStationName()
    {
        var ours = _economy.StationName();
        for (var i = 0; i < 10; i++)
        {
            var name = $"NSS {_random.Pick(StationNames)}";
            if (name != ours)
                return name;
        }

        return "Central Command";
    }

    private static readonly string[] StationNames =
        { "Antares", "Arcturus", "Bellatrix", "Canopus", "Deneb", "Exodus", "Hyperion", "Meridian", "Nova", "Orion", "Polaris", "Vega" };

    private string RandomSender()
    {
        var names = _proto.TryIndex<Content.Shared.Dataset.LocalizedDatasetPrototype>("NamesFirst", out var first) &&
                    _proto.TryIndex<Content.Shared.Dataset.LocalizedDatasetPrototype>("NamesLast", out var last)
            ? $"{Loc.GetString(_random.Pick(first.Values))} {Loc.GetString(_random.Pick(last.Values))}"
            : "John Doe";
        return names;
    }

    /// <summary>vg13's <c>/datum/cargo_forwarding/from_supplypack</c>.</summary>
    private VgCargoForward? ForwardFromPack()
    {
        var packs = _proto.EnumeratePrototypes<VgSupplyPackPrototype>()
            .Where(p => p.Holiday == null || _holiday.IsCurrentlyHoliday(p.Holiday))
            .ToList();
        if (packs.Count == 0)
            return null;
        var pack = _random.Pick(packs);
        return new VgCargoForward
        {
            Name = pack.Name,
            Contains = pack.Random > 0
                ? Enumerable.Range(0, pack.Random).Select(_ => _random.Pick(pack.Contains)).ToList()
                : pack.Contains.Concat(pack.Selection.Count > 0 ? _random.Pick(pack.Selection) : new()).ToList(),
            Amount = pack.Amount ?? 0,
            Container = pack.Container,
            ContainerName = pack.ContainerName,
            Access = pack.Access,
            OneAccess = pack.OneAccess,
            Worth = pack.Cost,
        };
    }

    /// <summary>vg13's <c>/datum/cargo_forwarding/from_centcomm_order</c>: what one of the orders asks for.</summary>
    private VgCargoForward? ForwardFromOrder()
    {
        if (WeightedOrder() is not { } proto || proto.Entities.Count == 0)
            return null;
        var order = CreateCentcommOrder(proto.ID);
        CentcommOrderId--; // not posted
        var forward = new VgCargoForward
        {
            Name = order.ItemName,
            ContainerName = order.ItemName,
            Department = "Cargo",
        };

        if (proto.MustBeInCrate)
        {
            var (container, access) = proto.Department switch
            {
                "Engineering" => ("VgCrateSecureEngisec", "Engineering"),
                "Medical" => ("VgCrateSecureMedsec", "Medical"),
                "Science" => ("VgCrateSecureScisec", "Research"),
                _ => ("VgCrate", (string?) null),
            };
            forward.Container = container;
            if (access != null)
                forward.Access = new List<ProtoId<AccessLevelPrototype>> { access };
        }
        else
        {
            forward.Container = "VgLargeCrate";
        }

        var amount = order.Infinite ? 1 : order.Requested;
        var item = proto.Entities[0];
        var perStack = _proto.TryIndex<EntityPrototype>(item, out var ent) && ent.TryGetComponent<StackComponent>(out var stack, EntityManager.ComponentFactory) &&
                       _proto.TryIndex(stack.StackTypeId, out var stackType)
            ? stackType.MaxCount ?? 30
            : 1;
        var count = perStack > 1 ? (amount + perStack - 1) / perStack : amount;
        forward.Amount = perStack > 1 ? amount : 0;
        forward.Contains = Enumerable.Repeat(item, Math.Min(count, 30)).ToList();
        forward.Worth = proto.PerUnit ? order.Worth * amount : order.Worth;
        return forward;
    }

    private VgCargoForward ForwardJanicart() => new()
    {
        Name = "Janicart",
        ContainerName = "Janicart",
        Container = "VgLargeCrate",
        Contains = new() { "VgJanicart", "VehicleKeyJanicart" },
        Worth = 100,
    };

    /// <summary>The forward's crate and manifest on the shuttle (the end of vg13's buy()).</summary>
    public void SpawnForward(VgCargoForward forward, EntityCoordinates at, int shipment)
    {
        if (!_proto.HasIndex<EntityPrototype>(forward.Container))
            forward.Container = "VgCrate";
        var crate = Spawn(forward.Container, at);
        forward.Crate = crate;
        if (forward.ContainerName.Length > 0)
            _meta.SetEntityName(crate, forward.ContainerName);

        if ((forward.Access.Count > 0 || forward.OneAccess.Count > 0) && TryComp<AccessReaderComponent>(crate, out var reader))
        {
            var lists = forward.OneAccess.Count > 0
                ? forward.OneAccess.Select(one => new HashSet<ProtoId<AccessLevelPrototype>>(forward.Access) { one }).ToList()
                : new List<HashSet<ProtoId<AccessLevelPrototype>>> { new(forward.Access) };
            _accessReader.TrySetAccesses((crate, reader), lists);
        }

        var left = forward.Amount;
        foreach (var id in forward.Contains)
        {
            if (!_proto.HasIndex<EntityPrototype>(id))
                continue;
            var item = Spawn(id, at);
            if (left > 0 && TryComp<StackComponent>(item, out var stack))
            {
                var n = Math.Min(left, _stack.GetMaxCount(stack));
                _stack.SetCount(item, n, stack);
                left -= n;
            }

            PutIn(crate, item);
        }

        foreach (var thing in CrateContents(crate))
            forward.InitialContents.Add(thing);

        var html = new System.Text.StringBuilder();
        html.Append($"<h3>{VgHtml.Escape(CommandName())} Shipping Manifest for {VgHtml.Escape(forward.Sender)}'s Order</h3><hr><br>");
        html.Append($"Order #{_random.Next(1, 1001)}<br>Destination: {VgHtml.Escape(forward.OriginStation)}<br>");
        html.Append($"{shipment} PACKAGES IN THIS SHIPMENT<br>CONTENTS:<br><ul>");
        foreach (var thing in forward.InitialContents)
            html.Append($"<li>{VgHtml.Escape(Name(thing))}</li>");
        html.Append("</ul>");

        var manifest = Spawn("Paper", at);
        forward.Manifest = manifest;
        _meta.SetEntityName(manifest, $"Shipping Manifest for {forward.Sender}'s Order");
        _paper.SetContent(manifest, VgHtml.ToMarkup(html.ToString()));
        EnsureComp<VgSupplyManifestComponent>(manifest);
        Forwards.Add(forward);
    }

    private IEnumerable<EntityUid> CrateContents(EntityUid crate)
    {
        if (TryComp<EntityStorageComponent>(crate, out var storage))
            return storage.Contents.ContainedEntities;
        if (_container.TryGetContainer(crate, VgLargeCrateComponent.ContainerId, out var container))
            return container.ContainedEntities;
        return Array.Empty<EntityUid>();
    }

    /// <summary>
    ///     The forwarding half of vg13's sell(): each forward is checked (crate and stamped, weighed manifest aboard,
    ///     crate not broken into, nothing added or taken) and paid, or docked half its worth.
    /// </summary>
    private void SettleForwards(EntityUid shuttle)
    {
        _forwarded.Clear();
        foreach (var forward in Forwards)
        {
            if (forward.Crate is { } crate && Exists(crate) && Transform(crate).GridUid == shuttle)
                _forwarded.Add(crate);
            if (forward.Manifest is { } manifest && Exists(manifest) && Transform(manifest).GridUid == shuttle)
                _forwarded.Add(manifest);
        }

        foreach (var forward in Forwards.ToArray())
        {
            string? reason = null;
            if (forward.Crate is not { } crate || TerminatingOrDeleted(crate) || Transform(crate).GridUid != shuttle)
                reason = "Crate is missing";
            if (!forward.Weighed)
                reason = "Crate not weighed";
            if (forward.Manifest is not { } manifest || TerminatingOrDeleted(manifest) || Transform(manifest).GridUid != shuttle)
                reason = "Manifest is missing";
            else if (!TryComp<PaperComponent>(manifest, out var paper) || paper.StampedBy.Count == 0)
                reason = "Manifest was not stamped";

            if (forward.Crate is { } c && !TerminatingOrDeleted(c))
            {
                if (HasComp<Content.Shared.Emag.Components.EmaggedComponent>(c))
                    reason = "Crate broken into";
                var now = CrateContents(c).ToHashSet();
                var foreign = now.Where(e => !forward.InitialContents.Contains(e)).ToList();
                if (foreign.Count > 0)
                    reason = $"Foreign objects in crate ({string.Join(", ", foreign.Select(e => Name(e)))})";
                var missing = forward.InitialContents.Where(e => !now.Contains(e)).ToList();
                if (missing.Count > 0)
                    reason = $"{string.Join(", ", missing.Select(e => Exists(e) ? Name(e) : "something").ToList())} missing from crate";
            }

            PayForward(forward, reason);
        }
    }

    /// <summary>vg13's Pay(): the worth on success, half of it docked otherwise; Cargo hears either way.</summary>
    public void PayForward(VgCargoForward forward, string? reason)
    {
        if (!Forwards.Contains(forward))
            return;

        var worth = reason != null ? -forward.Worth / 2 : forward.Worth;
        if (_economy.GetDepartment(forward.Department) is { } account)
        {
            account.Money += worth;
            _economy.Log(account, $"{(reason != null ? "Deduction" : "Payment")} for cargo crate fowarding ({forward.Name})", worth, "", forward.Name);
        }

        if (forward.CargoContribution > 0 && forward.Department != "Cargo" && _economy.GetDepartment("Cargo") is { } cargo)
        {
            var cut = worth / 10;
            cargo.Money += cut;
            _economy.Log(cargo, $"{(reason != null ? "Deducted c" : "C")}ontribution for cargo crate fowarding ({forward.Name})", cut, "", forward.Name);
        }

        var message = reason != null
            ? Loc.GetString("vg-forward-failed", ("name", forward.Name), ("reason", reason))
            : Loc.GetString("vg-forward-done", ("name", forward.Name));
        var consoles = EntityQueryEnumerator<VgSupplyConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (console.Approves)
                ConsoleSay(uid, message, Info);
        }

        Forwards.Remove(forward);
        UpdateConsoles();
    }

    /// <summary>vg13's check_forwards(): forwards that would fail if the shuttle went back now.</summary>
    public bool UnfinishedForwards()
    {
        if (Shuttle is not { } shuttle)
            return false;
        foreach (var forward in Forwards)
        {
            if (forward.Crate is not { } crate || !Exists(crate) || Transform(crate).GridUid != shuttle || !forward.Weighed)
                return true;
            if (forward.Manifest is not { } manifest || !Exists(manifest) || Transform(manifest).GridUid != shuttle ||
                !TryComp<PaperComponent>(manifest, out var paper) || paper.StampedBy.Count == 0)
                return true;
        }

        return false;
    }
}
