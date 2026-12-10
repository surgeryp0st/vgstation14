// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using System.Numerics;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Server.Holiday;
using Content.Server.Paper;
using Content.Server.Shuttles.Systems;
using Content.Server.Stack;
using Content.Shared._VG.Cargo;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Cleaning;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Server.Nuke;
using Content.Shared.Nuke;
using Content.Shared.Paper;
using Content.Shared.Physics;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Fluids.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.Cargo;

/// <summary>One crate ordered (vg13's <c>/datum/supply_order</c>).</summary>
public sealed class VgSupplyOrder
{
    public int Number;
    public ProtoId<VgSupplyPackPrototype> Pack;
    public string OrderedBy = string.Empty;
    public string AuthorizedName = string.Empty;
    public int Account;
    public string Comment = string.Empty;
}

/// <summary>
///     vg13's supply shuttle subsystem (<c>controllers/subsystem/supply_shuttle.dm</c>): the orders, the shuttle that
///     brings them from Central Command (two minutes there and none back), what it sells when it leaves, and the money.
///     There is one supply shuttle a round, held here.
/// </summary>
public sealed partial class VgSupplySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private HolidaySystem _holiday = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;

    public static readonly ResPath ShuttlePath = new("/Maps/_VG/Shuttles/supply.yml");

    /// <summary>vg13's <c>movetime</c>: the trip from Central Command.</summary>
    public static readonly TimeSpan MoveTime = TimeSpan.FromMinutes(2);

    public const int CreditsPerSlip = 5;
    public const int CreditsPerCrate = 5;
    public const int MaxReason = 140;

    /// <summary>vg13's supply groups, in its order.</summary>
    public static readonly string[] Groups =
        { "Supplies", "Clothing", "Security", "Hospitality", "Engineering", "Cargo", "Medical", "Science", "Hydroponics", "Vending Machine packs" };

    public int OrderNumber;
    public readonly List<VgSupplyOrder> Requests = new();
    public readonly List<VgSupplyOrder> Shopping = new();

    /// <summary>vg13's <c>at_station</c>.</summary>
    public bool AtStation;

    /// <summary>vg13's <c>moving</c>: 1 on the way to the station, -1 leaving it.</summary>
    public int Moving;

    public TimeSpan Eta;

    /// <summary>vg13's <c>restriction</c>: who approves orders. 0 auto-approve, 1 cargo access, 2 cargo access and a body, 3 the Cargo PIN.</summary>
    public int Restriction = 1;

    /// <summary>vg13's <c>requisition</c>: the Cargo account pays for orders.</summary>
    public bool Requisition;

    public EntityUid? Shuttle { get; private set; }
    private EntityUid? _centcomMap;

    /// <summary>What the shuttle was built with: never sold.</summary>
    private readonly HashSet<EntityUid> _fittings = new();
    private bool _wantShuttle;
    private TimeSpan _nextWeigherCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<VgSupplyDockComponent, MapInitEvent>(OnDockInit);
        InitializeConsoles();
        InitializeLargeCrates();
        InitializeWeigher();
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        Requests.Clear();
        Shopping.Clear();
        AtStation = false;
        Moving = 0;
        Restriction = 1;
        Requisition = false;
        Shuttle = null;
        _centcomMap = null;
        _fittings.Clear();
        _wantShuttle = false;
        OrderNumber = 0;
        ResetCentcomm();
        ResetForwarding();
        ResetDocking();
    }

    private void OnDockInit(Entity<VgSupplyDockComponent> ent, ref MapInitEvent args)
    {
        // Loaded with the station; the shuttle is made on the next tick, outside the station's map init.
        _wantShuttle = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_wantShuttle)
        {
            _wantShuttle = false;
            EnsureShuttle();
            StartCentcommOrders();
        }

        UpdateCentcomm();
        UpdateForwarding();
        if (_timing.CurTime >= _nextWeigherCheck)
        {
            _nextWeigherCheck = _timing.CurTime + TimeSpan.FromSeconds(0.25);
            UpdateWeighers();
        }

        if (Moving == 1 && _timing.CurTime >= Eta)
            Send();
    }

    #region Shuttle

    /// <summary>Makes the supply shuttle at Central Command (its own map) if there is none yet.</summary>
    public EntityUid? EnsureShuttle()
    {
        if (Shuttle is { } existing && !TerminatingOrDeleted(existing))
            return existing;

        if (OrderNumber == 0)
            OrderNumber = _random.Next(1, 9000);

        _centcomMap = _map.CreateMap(out var mapId);
        _meta.SetEntityName(_centcomMap.Value, "Central Command supply dock");
        if (!_loader.TryLoadGrid(mapId, ShuttlePath, out var grid))
        {
            Log.Error($"Could not load the supply shuttle from {ShuttlePath}");
            return null;
        }

        Shuttle = grid.Value.Owner;
        EnsureComp<VgSupplyShuttleComponent>(Shuttle.Value);
        _fittings.Clear();
        _fittings.UnionWith(Contents(Shuttle.Value));
        // It docks by teleport, as in vg13: nothing about it is flown.
        _shuttle.Disable(Shuttle.Value);
        AtStation = false;
        Moving = 0;
        return Shuttle;
    }

    /// <summary>The station's supply dock, if there is one.</summary>
    public EntityUid? Dock()
    {
        var query = EntityQueryEnumerator<VgSupplyDockComponent>();
        return query.MoveNext(out var uid, out _) ? uid : null;
    }

    /// <summary>vg13's <c>send()</c>: the shuttle jumps to the station's dock, or back to Central Command.</summary>
    public void Send()
    {
        Moving = 0;
        if (EnsureShuttle() is not { } shuttle)
            return;

        if (!AtStation)
        {
            if (Dock() is not { } dock || !MoveToDock(shuttle, dock))
            {
                Log.Warning("The supply shuttle can't find the station's dock");
                return;
            }

            AtStation = true;
        }
        else
        {
            if (_centcomMap is not { } map || Undock(map) == null)
                return;
            AtStation = false;
        }

        UpdateConsoles();
    }

    /// <summary>
    ///     Puts the shuttle's docking port on the tile in front of <paramref name="dock"/>, facing it (vg13's
    ///     <c>move_to_dock</c>).
    /// </summary>
    public bool MoveToDock(EntityUid shuttle, EntityUid dock)
    {
        EntityUid? port = null;
        var query = EntityQueryEnumerator<VgShuttlePortComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == shuttle)
            {
                port = uid;
                break;
            }
        }

        if (port == null)
            return false;

        var dockXform = Transform(dock);
        if (dockXform.MapUid is not { } mapUid)
            return false;

        var (dockPos, dockRot) = _transform.GetWorldPositionRotation(dockXform);
        var portXform = Transform(port.Value);
        var portRot = portXform.LocalRotation;
        var portPos = portXform.LocalPosition;

        // The port faces the dock: its world facing is the dock's turned around.
        var gridRot = dockRot + Math.PI - portRot;
        var facing = dockRot.GetCardinalDir().ToVec();
        var target = dockPos + facing;
        var gridPos = target - gridRot.RotateVec(portPos);

        // vg13 moves the turfs into the station: the shuttle becomes part of the dock's grid.
        if (dockXform.GridUid is not { } station || station == shuttle)
            return false;
        MergeInto(shuttle, station, gridPos, gridRot.Reduced());
        return true;
    }

    /// <summary>
    ///     vg13's <c>can_move()</c>: no people (anything that ever had a player), the nuclear disk or a bomb on
    ///     board.
    /// </summary>
    public bool CanMove(out string? reason)
    {
        reason = null;
        if (Moving != 0)
            return false;
        if (Shuttle is not { } shuttle)
            return false;

        foreach (var uid in Contents(shuttle, deep: true))
        {
            if (TryComp<MindContainerComponent>(uid, out var mind) && (mind.HasMind || HasComp<ActorComponent>(uid)))
            {
                reason = "vg-supply-forbidden";
                return false;
            }

            if (HasComp<NukeDiskComponent>(uid) || HasComp<NukeComponent>(uid))
            {
                reason = "vg-supply-forbidden";
                return false;
            }
        }

        return true;
    }

    /// <summary>What's on the shuttle (its grid's children), and with <paramref name="deep"/> what they hold.</summary>
    public IEnumerable<EntityUid> Contents(EntityUid shuttle, bool deep = false)
    {
        var list = new List<EntityUid>();
        if (TerminatingOrDeleted(shuttle))
            return list;
        var children = Transform(shuttle).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            // Docked, the shuttle's tiles are some of the station's.
            if (Docked && !OnShuttle(shuttle, child))
                continue;
            list.Add(child);
            if (deep)
                AddContained(child, list);
        }

        return list;
    }

    private void AddContained(EntityUid uid, List<EntityUid> list)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return;
        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var inner in container.ContainedEntities)
            {
                list.Add(inner);
                AddContained(inner, list);
            }
        }
    }

    /// <summary>
    ///     The supply console's Call/Return button (vg13's Topic() send): returning sells and scrubs the shuttle and
    ///     sends it off at once; calling it buys the orders at Central Command and it arrives in two minutes.
    /// </summary>
    public bool CallOrReturn(EntityUid console, out string? error)
    {
        error = null;
        if (EnsureShuttle() == null)
        {
            error = "vg-supply-no-shuttle";
            return false;
        }

        if (!CanMove(out var reason))
        {
            error = reason ?? "vg-supply-moving";
            return false;
        }

        if (AtStation)
        {
            Moving = -1;
            Sell();
            Scrub();
            Send();
            return true;
        }

        Moving = 1;
        if (TryComp<VgSupplyConsoleComponent>(console, out var comp) && comp.PrintShuttleManifests)
            PrintShuttleManifest(console);
        Buy();
        Eta = _timing.CurTime + MoveTime;
        UpdateConsoles();
        return true;
    }

    /// <summary>vg13's <c>scrub()</c>: messes on the shuttle are gone when it comes back.</summary>
    public void Scrub()
    {
        if (Shuttle is not { } shuttle)
            return;
        foreach (var uid in Contents(shuttle))
        {
            if (HasComp<VgCleanableComponent>(uid) || HasComp<PuddleComponent>(uid))
                QueueDel(uid);
        }
    }

    #endregion

    #region Selling and buying

    private bool IsCrate(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;
        return _proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true).Any(p => p.ID == "CrateGeneric");
    }

    /// <summary>
    ///     vg13's <c>sell()</c>: everything loose on the shuttle goes to Central Command. Crates are recycled for
    ///     <see cref="CreditsPerCrate"/> each, and a stamped manifest in one pays <see cref="CreditsPerSlip"/>.
    /// </summary>
    public void Sell()
    {
        if (Shuttle is not { } shuttle)
            return;

        // vg13: forwards are checked first, and their crates and manifests go on, neither sold nor recycled.
        SettleForwards(shuttle);

        var cargo = _economy.GetDepartment("Cargo");
        var recycled = 0;
        foreach (var uid in Contents(shuttle))
        {
            if (EntityManager.IsQueuedForDeletion(uid))
                continue;
            var xform = Transform(uid);
            if (xform.Anchored || _fittings.Contains(uid))
                continue;

            if (_forwarded.Contains(uid))
            {
                QueueDel(uid);
                continue;
            }

            if (IsCrate(uid))
            {
                recycled++;
                var slipFound = false;
                if (TryComp<EntityStorageComponent>(uid, out var storage))
                {
                    foreach (var inner in storage.Contents.ContainedEntities.ToArray())
                    {
                        if (!slipFound && HasComp<VgSupplyManifestComponent>(inner) && TryComp<PaperComponent>(inner, out var paper) &&
                            paper.StampedBy.Count > 0)
                        {
                            slipFound = true;
                            if (cargo != null)
                            {
                                cargo.Money += CreditsPerSlip;
                                _economy.Log(cargo, $"Purchase confirmation (Stamped Slip) {Name(inner)}", CreditsPerSlip, "",
                                    "Central Command Administration");
                            }
                        }

                        SellObject(inner, true);
                        SellObjToOrders(inner, true);
                    }
                }
            }
            else
            {
                SellObject(uid, false);
                SellObjToOrders(uid, false);
            }

            QueueDel(uid);
        }

        PayCentcommOrders();

        if (recycled > 0 && cargo != null)
        {
            cargo.Money += CreditsPerCrate * recycled;
            _economy.Log(cargo, $"{recycled} recycled crate{(recycled > 1 ? "s" : "")}", CreditsPerCrate * recycled, "",
                "Central Command Recycling");
        }
    }

    /// <summary>vg13's <c>SellObjToOrders()</c>: Central Command's orders take what they asked for.</summary>
    private void SellObject(EntityUid uid, bool inCrate)
    {
        var ev = new VgSupplySellEvent(uid, inCrate);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>The tiles a crate can be put on: floor with nothing loose or in the way (vg13's <c>clear_turfs</c>).</summary>
    public List<EntityCoordinates> ClearTiles(EntityUid shuttle)
    {
        var list = new List<EntityCoordinates>();
        if (!TryComp<MapGridComponent>(shuttle, out var grid))
            return list;

        var loose = new HashSet<Vector2i>();
        foreach (var uid in Contents(shuttle))
        {
            var xform = Transform(uid);
            if (!xform.Anchored && !_fittings.Contains(uid))
                loose.Add(_map.TileIndicesFor(shuttle, grid, xform.Coordinates));
        }

        foreach (var tile in _map.GetAllTiles(shuttle, grid))
        {
            if (loose.Contains(tile.GridIndices) || _turf.IsTileBlocked(tile, CollisionGroup.Impassable))
                continue;
            list.Add(_map.GridTileToLocal(shuttle, grid, tile.GridIndices));
        }

        return list;
    }

    /// <summary>vg13's <c>buy()</c>: a crate on a clear tile of the shuttle for each confirmed order, with its manifest.</summary>
    public void Buy()
    {
        if (EnsureShuttle() is not { } shuttle)
            return;

        var clear = ClearTiles(shuttle);
        var count = Shopping.Count;
        foreach (var order in Shopping.ToArray())
        {
            if (clear.Count == 0)
                break;
            var i = _random.Next(clear.Count);
            var at = clear[i];
            clear.RemoveAt(i);
            SpawnOrder(order, at, count);
            Shopping.Remove(order);
        }

        BuyForwards(shuttle, clear);
    }

    /// <summary>The crate for one order, filled, named and locked as vg13's buy() does.</summary>
    public EntityUid? SpawnOrder(VgSupplyOrder order, EntityCoordinates at, int shipment = 1)
    {
        if (!_proto.TryIndex(order.Pack, out var pack))
            return null;

        var crate = Spawn(pack.Container, at);
        var name = pack.ContainerName + (order.Comment.Length > 0 ? $" ({order.Comment})" : "");
        if (name.Length > 0)
            _meta.SetEntityName(crate, name);

        if ((pack.Access.Count > 0 || pack.OneAccess.Count > 0) && TryComp<AccessReaderComponent>(crate, out var reader))
        {
            var lists = new List<HashSet<ProtoId<AccessLevelPrototype>>>();
            if (pack.OneAccess.Count > 0)
            {
                foreach (var one in pack.OneAccess)
                    lists.Add(new HashSet<ProtoId<AccessLevelPrototype>>(pack.Access) { one });
            }
            else
            {
                lists.Add(new HashSet<ProtoId<AccessLevelPrototype>>(pack.Access));
            }

            _accessReader.TrySetAccesses((crate, reader), lists);
        }

        var manifest = new System.Text.StringBuilder();
        manifest.Append($"<h3>{VgHtml.Escape(CommandName())} Shipping Manifest for {VgHtml.Escape(order.OrderedBy)}'s Order</h3><hr><br>");
        manifest.Append($"Order #{order.Number}<br>Destination: {VgHtml.Escape(_economy.StationName())}<br>");
        manifest.Append($"{shipment} PACKAGES IN THIS SHIPMENT<br>CONTENTS:<br><ul>");

        var contents = new List<EntProtoId>();
        if (pack.Random > 0)
        {
            for (var j = 0; j < pack.Random && pack.Contains.Count > 0; j++)
                contents.Add(_random.Pick(pack.Contains));
        }
        else
        {
            contents.AddRange(pack.Contains);
            if (pack.Selection.Count > 0)
                contents.AddRange(_random.Pick(pack.Selection));
        }

        foreach (var id in contents)
        {
            var item = Spawn(id, at);
            if (pack.Amount is { } amount && TryComp<StackComponent>(item, out var stack))
                _stack.SetCount(item, amount, stack);
            manifest.Append($"<li>{VgHtml.Escape(Name(item))}</li>");
            PutIn(crate, item);
        }

        manifest.Append("</ul><br>CHECK CONTENTS AND STAMP BELOW THE LINE TO CONFIRM RECEIPT OF GOODS<hr>");

        // vg13: "we are out of blanks for Form #44-D Ordering Illicit Drugs."
        if (!pack.Contraband)
        {
            var slip = Spawn("Paper", at);
            _meta.SetEntityName(slip, $"Shipping Manifest for {order.OrderedBy}'s Order");
            _paper.SetContent(slip, VgHtml.ToMarkup(manifest.ToString()));
            EnsureComp<VgSupplyManifestComponent>(slip);
            PutIn(crate, slip);
        }

        return crate;
    }

    private void PutIn(EntityUid crate, EntityUid item)
    {
        if (HasComp<EntityStorageComponent>(crate))
        {
            _storage.Insert(item, crate);
            return;
        }

        if (HasComp<VgLargeCrateComponent>(crate))
        {
            var container = _container.EnsureContainer<Container>(crate, VgLargeCrateComponent.ContainerId);
            _container.Insert(item, container);
        }
    }

    public static string CommandName() => "Central Command";

    #endregion

    #region Orders

    /// <summary>Whether a console offers a pack (vg13's hidden, contraband and holiday rules).</summary>
    public bool Offered(VgSupplyPackPrototype pack, VgSupplyConsoleComponent? console)
    {
        if (pack.Holiday != null && !_holiday.IsCurrentlyHoliday(pack.Holiday))
            return false;
        if (pack.Hidden)
            return console is { Approves: true, Hacked: true };
        if (pack.Contraband)
            return console is { Approves: true, Contraband: true };
        return true;
    }

    /// <summary>The money tied up in an account's requests.</summary>
    public int Pending(int account)
    {
        var total = 0;
        foreach (var order in Requests)
        {
            if (order.Account == account && _proto.TryIndex(order.Pack, out var pack))
                total += pack.Cost;
        }

        return total;
    }

    /// <summary>
    ///     vg13's <c>confirm_order()</c>: the order is paid for (by Cargo when requisitioning, otherwise by whoever
    ///     ordered it, a fifth of it to Cargo) and goes on the next shuttle.
    /// </summary>
    public bool Confirm(VgSupplyOrder order, out string? error)
    {
        error = null;
        if (!_proto.TryIndex(order.Pack, out var pack))
            return false;

        var cargo = _economy.GetDepartment("Cargo");
        var purpose = $"Supply Order #{order.Number} ({pack.Name})";
        if (Requisition)
        {
            if (cargo == null || cargo.Money < pack.Cost)
            {
                error = "vg-supply-department-broke";
                return false;
            }

            _economy.Charge(cargo, pack.Cost, null, purpose, "Supply shuttle console", "CentComm");
        }
        else
        {
            var account = _economy.GetAccount(order.Account);
            if (account == null || account.Money < pack.Cost)
            {
                error = "vg-supply-orderer-broke";
                return false;
            }

            var cargoShare = (int) Math.Round(pack.Cost * 0.2);
            _economy.Charge(account, pack.Cost - cargoShare, null, purpose, "Supply shuttle console", "CentComm");
            if (cargo != null)
                _economy.Charge(account, cargoShare, cargo, "Order Tax", "Supply shuttle console");
        }

        Requests.Remove(order);
        Shopping.Add(order);
        return true;
    }

    /// <summary>vg13's doorder: <paramref name="crates"/> requests for a pack, charged to <paramref name="account"/>.</summary>
    public List<VgSupplyOrder> Order(ProtoId<VgSupplyPackPrototype> pack, int crates, VgMoneyAccount account, string orderedBy,
        string authorizedName, string reason)
    {
        var made = new List<VgSupplyOrder>();
        for (var i = 0; i < crates; i++)
        {
            OrderNumber++;
            var order = new VgSupplyOrder
            {
                Number = OrderNumber,
                Pack = pack,
                OrderedBy = orderedBy,
                AuthorizedName = authorizedName,
                Account = account.Number,
                Comment = reason,
            };
            Requests.Add(order);
            made.Add(order);
            if (Restriction == 0)
                Confirm(order, out _);
        }

        UpdateConsoles();
        return made;
    }

    #endregion
}

/// <summary>A shipping manifest the supply shuttle put in a crate: stamped and sent back, it pays Cargo.</summary>
[RegisterComponent]
public sealed partial class VgSupplyManifestComponent : Component;

/// <summary>Raised for each thing the supply shuttle sells, before it's deleted (vg13's SellObjToOrders).</summary>
[ByRefEvent]
public record struct VgSupplySellEvent(EntityUid Item, bool InCrate);
