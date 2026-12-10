using System.Linq;
using System.Numerics;
using Content.Server._VG.Cargo;
using Content.Server._VG.Economy;
using Content.Shared._VG.Cargo;
using Content.Shared.Paper;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's supply shuttle and consoles (VgSupplySystem).</summary>
[TestFixture]
public sealed class VgSupplyTest
{
    /// <summary>Every generated pack names things that exist and makes its crate.</summary>
    [Test]
    public async Task EveryPackSpawns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var supply = entMan.System<VgSupplySystem>();
            var packs = server.ProtoMan.EnumeratePrototypes<VgSupplyPackPrototype>().ToList();
            Assert.That(packs, Has.Count.GreaterThan(100));
            foreach (var pack in packs)
            {
                var crate = supply.SpawnOrder(new VgSupplyOrder { Number = 1, Pack = pack.ID, OrderedBy = "Tester" }, map.GridCoords);
                Assert.That(crate, Is.Not.Null, pack.ID);
                Assert.That(entMan.HasComponent<EntityStorageComponent>(crate!.Value) || entMan.HasComponent<VgLargeCrateComponent>(crate.Value),
                    $"{pack.ID}'s container holds things");
                entMan.DeleteEntity(crate.Value);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     Order, approve (paid by the orderer, a fifth to Cargo), call the shuttle (it docks at the station's dock
    ///     with the crate and its manifest), return it (the crate is recycled and the stamped slip pays).
    /// </summary>
    [Test]
    public async Task OrderApproveDeliverAndSell()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var supply = entMan.System<VgSupplySystem>();
            var eco = entMan.System<VgEconomySystem>();
            var xforms = entMan.System<SharedTransformSystem>();
            eco.EnsureSetup();
            var cargo = eco.GetDepartment("Cargo")!;
            var cargoStart = cargo.Money;

            var dock = entMan.SpawnEntity("VgSupplyDock", map.GridCoords);
            xforms.SetLocalRotation(dock, Angle.FromDegrees(90));

            var pack = server.ProtoMan.EnumeratePrototypes<VgSupplyPackPrototype>()
                .First(p => !p.Contraband && !p.Hidden && p.Holiday == null && p.Contains.Count > 0 && p.Random == 0 && p.Selection.Count == 0
                            && server.ProtoMan.Index(p.Container).TryGetComponent<EntityStorageComponent>(out _, server.EntMan.ComponentFactory));
            var buyer = eco.CreateAccount("Test Person", pack.Cost * 3);
            eco.Log(buyer, "test", 0, "test");

            var orders = supply.Order(pack.ID, 2, buyer, "Test Person", "", "for science");
            Assert.That(orders, Has.Count.EqualTo(2));
            Assert.That(supply.Requests, Has.Count.EqualTo(2), "needs approval by default");
            Assert.That(supply.Pending(buyer.Number), Is.EqualTo(pack.Cost * 2));

            Assert.That(supply.Confirm(orders[0], out var error), Is.True, error);
            Assert.That(buyer.Money, Is.EqualTo(pack.Cost * 2));
            Assert.That(cargo.Money, Is.EqualTo(cargoStart + (int) System.Math.Round(pack.Cost * 0.2)), "the order tax");
            supply.Requests.Remove(orders[1]);

            // The shuttle is bought for at Central Command, then jumps to the dock.
            var shuttle = supply.EnsureShuttle();
            Assert.That(shuttle, Is.Not.Null);
            Assert.That(supply.CanMove(out var reason), Is.True, reason);
            supply.Buy();
            Assert.That(supply.Shopping, Is.Empty);
            supply.Send();
            Assert.That(supply.AtStation);
            // vg13 moves the shuttle's turfs into the station: docked, it is part of the dock's grid.
            Assert.That(supply.Docked);
            Assert.That(entMan.Deleted(shuttle!.Value), "the shuttle's own grid merged into the station's");
            Assert.That(supply.Shuttle, Is.EqualTo(entMan.GetComponent<TransformComponent>(dock).GridUid));
            shuttle = supply.Shuttle;

            var port = supply.Contents(shuttle!.Value).First(u => entMan.HasComponent<VgShuttlePortComponent>(u));
            var (dockPos, dockRot) = xforms.GetWorldPositionRotation(dock);
            var (portPos, portRot) = xforms.GetWorldPositionRotation(port);
            Assert.That(entMan.GetComponent<TransformComponent>(shuttle.Value).MapUid, Is.EqualTo(map.MapUid));
            Assert.That(Vector2.Distance(portPos, dockPos + dockRot.GetCardinalDir().ToVec()), Is.LessThan(0.01f), "the port is in front of the dock");
            Assert.That(portRot.EqualsApprox(dockRot + System.Math.PI, 0.01), $"the port faces the dock: {portRot} vs {dockRot}");

            var crate = supply.Contents(shuttle.Value).Single(u => entMan.HasComponent<EntityStorageComponent>(u) && !entMan.GetComponent<TransformComponent>(u).Anchored);
            Assert.That(entMan.GetComponent<MetaDataComponent>(crate).EntityName, Does.Contain("for science"));
            var storage = entMan.GetComponent<EntityStorageComponent>(crate);
            var slip = storage.Contents.ContainedEntities.Single(u => entMan.HasComponent<VgSupplyManifestComponent>(u));
            Assert.That(storage.Contents.ContainedEntities, Has.Count.EqualTo(pack.Contains.Count + 1));

            // Stamped and sent back: the crate is recycled and the slip pays.
            entMan.System<PaperSystem>().TryStamp((slip, entMan.GetComponent<PaperComponent>(slip)),
                new StampDisplayInfo { StampedName = "Quartermaster", StampedColor = Color.Brown }, "paper_stamp-qm");
            var beforeSale = cargo.Money;
            supply.Sell();
            supply.Send();
            Assert.That(supply.AtStation, Is.False);
            Assert.That(cargo.Money, Is.EqualTo(beforeSale + VgSupplySystem.CreditsPerCrate + VgSupplySystem.CreditsPerSlip));
            Assert.That(supply.Docked, Is.False);
            Assert.That(entMan.GetComponent<TransformComponent>(supply.Shuttle!.Value).MapUid, Is.Not.EqualTo(map.MapUid));
            Assert.That(supply.Contents(supply.Shuttle.Value).Any(u => entMan.HasComponent<VgShuttlePortComponent>(u)), "its fittings went with it");
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var supply = server.EntMan.System<VgSupplySystem>();
            Assert.That(supply.Contents(supply.Shuttle!.Value).Count(u => server.EntMan.HasComponent<EntityStorageComponent>(u)
                && !server.EntMan.GetComponent<TransformComponent>(u).Anchored), Is.Zero, "sold");

            // It docks and leaves again on the grid it went home on.
            supply.Send();
            Assert.That(supply.AtStation && supply.Docked, "docked a second time");
            supply.Send();
            Assert.That(supply.AtStation || supply.Docked, Is.False, "and left again");

            // Nobody rides the supply shuttle.
            var mob = server.EntMan.SpawnEntity("MobHuman", new EntityCoordinates(supply.Shuttle.Value, Vector2.Zero));
            var mindSys = server.EntMan.System<Content.Server.Mind.MindSystem>();
            mindSys.TransferTo(mindSys.CreateMind(null, "rider"), mob);
            Assert.That(supply.CanMove(out var reason), Is.False);
            Assert.That(reason, Is.EqualTo("vg-supply-forbidden"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A large crate pried open leaves its wood and lets out what it holds.</summary>
    [Test]
    public async Task LargeCratePriesOpen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var crate = entMan.SpawnEntity("VgLargeCrateChick", map.GridCoords);
            entMan.System<VgSupplySystem>().PryOpen((crate, entMan.GetComponent<VgLargeCrateComponent>(crate)), null);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var lookup = entMan.System<EntityLookupSystem>();
            var near = lookup.GetEntitiesInRange(map.GridCoords, 1f).Select(u => entMan.GetComponent<MetaDataComponent>(u).EntityPrototype?.ID).ToList();
            Assert.That(near.Count(id => id == "MobChicken"), Is.EqualTo(5));
            Assert.That(near, Does.Contain("MaterialWoodPlank1"));
            Assert.That(near, Does.Not.Contain("VgLargeCrateChick"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Both consoles' windows draw on the client with no template errors, the catalogue open on a pack.</summary>
    [TestCase("VgSupplyConsole")]
    [TestCase("VgOrderConsole")]
    [TestCase("VgMerchComputer")]
    public async Task ConsoleWindowDraws(string proto)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid console = default;

        await server.WaitPost(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            console = entMan.SpawnEntity(proto, map.GridCoords);
            entMan.System<SharedUserInterfaceSystem>().OpenUi(console, Content.Shared._VG.NanoUI.VgNanoUiKey.Key, user);
        });

        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var cConsole = client.EntMan.GetEntity(entMan.GetNetEntity(console));
            Assert.That(client.EntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(cConsole, Content.Shared._VG.NanoUI.VgNanoUiKey.Key,
                out Content.Client._VG.NanoUI.VgNanoBoundUserInterface? bui), "the console's window opened");
            var view = bui!.Window!.View;
            Assert.That(view.Errors, Is.Empty);
            view.SetLocal("pack", Content.Shared._VG.NanoUI.VgNanoValue.Of("VgSupplyMining"));
            Assert.That(view.Errors, Is.Empty);
            view.SetLocal("search", Content.Shared._VG.NanoUI.VgNanoValue.Of("crate"));
            view.SetLocal("sort", Content.Shared._VG.NanoUI.VgNanoValue.Of("cd"));
            Assert.That(view.Errors, Is.Empty);
            view.SetLocal("screen", Content.Shared._VG.NanoUI.VgNanoValue.Of("centcomm"));
            Assert.That(view.Errors, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every Central Command order makes a posting whose wanted things exist.</summary>
    [Test]
    public async Task EveryCentcommOrderCreates()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var supply = server.EntMan.System<VgSupplySystem>();
            var protos = server.ProtoMan.EnumeratePrototypes<VgCentcommOrderPrototype>().ToList();
            Assert.That(protos, Has.Count.GreaterThan(20));
            foreach (var proto in protos)
            {
                Assert.That(proto.Entities.Count + proto.Tags.Count, Is.GreaterThan(0), proto.ID);
                foreach (var ent in proto.Entities)
                    Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(ent) || server.ProtoMan.HasMapping<EntityPrototype>(ent), $"{proto.ID}: {ent}");
                foreach (var reagent in proto.Reagents)
                    Assert.That(server.ProtoMan.HasIndex<Content.Shared.Chemistry.Reagent.ReagentPrototype>(reagent), $"{proto.ID}: {reagent}");
                if (proto.Gene != null)
                    Assert.That(server.EntMan.System<Content.Server._VG.Genetics.VgGeneticsSystem>().GetBlock(proto.Gene), Is.GreaterThan(0), proto.ID);

                var order = supply.CreateCentcommOrder(proto.ID);
                Assert.That(order.Worth, Is.GreaterThan(0), proto.ID);
                Assert.That(order.Requested, Is.GreaterThan(0), proto.ID);
                Assert.That(order.ItemName, Does.Not.Contain("{"), proto.ID);
                Assert.That(order.Requirements, Does.Not.Contain("{"), proto.ID);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     An order is filled by what the shuttle takes back in a crate: the department is paid, Cargo gets a tenth,
    ///     and the order is gone. Loose items don't count for orders that want a crate.
    /// </summary>
    [Test]
    public async Task CentcommOrderPaysWhenShipped()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var supply = entMan.System<VgSupplySystem>();
            var eco = entMan.System<VgEconomySystem>();
            eco.EnsureSetup();
            supply.CentcommOrders.Clear();
            supply.Forwards.Clear();
            supply.ForwardingOn = false;
            var civilian = eco.GetDepartment("Civilian")!;
            var cargo = eco.GetDepartment("Cargo")!;

            var order = supply.CreateCentcommOrder("VgOrderSalmon");
            order.Requested = 2;
            order.Worth = 260;
            supply.AddCentcommOrder(order);

            var shuttle = supply.EnsureShuttle()!.Value;
            var at = new EntityCoordinates(shuttle, Vector2.Zero);
            var crate = entMan.SpawnEntity("VgCrate", at);
            var storage = entMan.System<Content.Shared.Storage.EntitySystems.SharedEntityStorageSystem>();
            storage.Insert(entMan.SpawnEntity("VgFoodSalmonmeat", at), crate);
            entMan.SpawnEntity("VgFoodSalmonmeat", at); // loose: not counted

            var civStart = civilian.Money;
            var cargoStart = cargo.Money;
            supply.Sell();
            Assert.That(order.Fulfilled, Is.EqualTo(1));
            Assert.That(supply.CentcommOrders, Does.Contain(order), "half filled");
            Assert.That(civilian.Money, Is.EqualTo(civStart));

            crate = entMan.SpawnEntity("VgCrate", at);
            storage.Insert(entMan.SpawnEntity("VgFoodSalmonmeat", at), crate);
            supply.Sell();
            Assert.That(supply.CentcommOrders, Does.Not.Contain(order));
            Assert.That(civilian.Money, Is.EqualTo(civStart + 260));
            Assert.That(cargo.Money, Is.EqualTo(cargoStart + 26 + 2 * VgSupplySystem.CreditsPerCrate),
                string.Join("; ", cargo.Log.TakeLast(6).Select(l => l.ToString())));

            // Per-unit orders pay for what comes, and the standing plasma order never ends.
            var plasma = supply.CreateCentcommOrder("VgOrderPlasma");
            supply.AddCentcommOrder(plasma);
            crate = entMan.SpawnEntity("VgCrate", at);
            var sheets = entMan.SpawnEntity("SheetPlasma", at);
            entMan.System<Content.Server.Stack.StackSystem>().SetCount(sheets, 10);
            storage.Insert(sheets, crate);
            var stationStart = eco.Station!.Money;
            supply.Sell();
            Assert.That(eco.Station.Money, Is.EqualTo(stationStart + 20));
            Assert.That(supply.CentcommOrders, Does.Contain(plasma));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     Forwarding: a weighed crate with its stamped manifest goes back untouched and pays; one never weighed docks
    ///     half its worth; the shuttle brings forwards when forwarding is on.
    /// </summary>
    [Test]
    public async Task CargoForwarding()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var supply = entMan.System<VgSupplySystem>();
            var eco = entMan.System<VgEconomySystem>();
            var paperSys = entMan.System<PaperSystem>();
            eco.EnsureSetup();
            supply.CentcommOrders.Clear();
            supply.Forwards.Clear();
            supply.ForwardingOn = false;
            var cargo = eco.GetDepartment("Cargo")!;
            var shuttle = supply.EnsureShuttle()!.Value;
            var at = new EntityCoordinates(shuttle, Vector2.Zero);

            var good = new VgCargoForward { Name = "Good", Contains = { "VgFoodSalmonmeat", "VgFoodSalmonmeat" }, Worth = 100 };
            var bad = new VgCargoForward { Name = "Bad", Contains = { "VgFoodSalmonmeat" }, Worth = 60 };
            supply.SpawnForward(good, at, 2);
            supply.SpawnForward(bad, at, 2);
            Assert.That(supply.Forwards, Has.Count.EqualTo(2));
            Assert.That(entMan.GetComponent<EntityStorageComponent>(good.Crate!.Value).Contents.ContainedEntities, Has.Count.EqualTo(2));

            // The weigher prints the weight onto the manifest.
            var weigher = entMan.SpawnEntity("VgCrateWeigher", map.GridCoords);
            supply.Weigh(weigher, entMan.GetComponent<VgCrateWeigherComponent>(weigher), good.Crate.Value, good.Manifest!.Value);
            Assert.That(good.Weighed);
            var paper = entMan.GetComponent<PaperComponent>(good.Manifest.Value);
            Assert.That(paper.Content, Does.Contain("Total object weight: 10kg"));
            entMan.System<SharedTransformSystem>().SetCoordinates(good.Manifest.Value, at);
            foreach (var manifest in new[] { good.Manifest.Value, bad.Manifest!.Value })
            {
                paperSys.TryStamp((manifest, entMan.GetComponent<PaperComponent>(manifest)),
                    new StampDisplayInfo { StampedName = "Quartermaster", StampedColor = Color.Brown }, "paper_stamp-qm");
            }

            Assert.That(supply.UnfinishedForwards(), Is.True, "the bad one isn't weighed");
            var start = cargo.Money;
            supply.Sell();
            Assert.That(supply.Forwards, Is.Empty);
            Assert.That(cargo.Money, Is.EqualTo(start + 100 - 30), "forwards are neither sold nor recycled");

            supply.ForwardingOn = true;
            supply.ForwardAmountOverride = 3;
            supply.Buy();
            Assert.That(supply.Forwards, Is.Not.Empty);
            Assert.That(supply.Forwards.All(f => f.Crate != null && f.Manifest != null));
            supply.Forwards.Clear();
            supply.ForwardingOn = false;
            supply.ForwardAmountOverride = null;
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A recharge pack refills its machine, leaves cardboard, and only fits its own machine.</summary>
    [Test]
    public async Task VendomatPackRefills()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var packs = entMan.System<VgVendomatPackSystem>();
            var vending = entMan.System<Content.Shared.VendingMachines.SharedVendingMachineSystem>();
            var machine = entMan.SpawnEntity("VendingMachineBooze", map.GridCoords);
            var comp = entMan.GetComponent<Content.Shared.VendingMachines.Components.VendingMachineComponent>(machine);
            var full = vending.GetAllInventory(machine, comp).Sum(e => e.Amount);
            Assert.That(full, Is.GreaterThan(0));
            foreach (var entry in comp.Inventory.Values)
                entry.Amount = 0;

            var pack = entMan.SpawnEntity("VgVendomatPackBoozeomat", map.GridCoords);
            var packComp = entMan.GetComponent<VgVendomatPackComponent>(pack);
            Assert.That(packs.Fits(packComp, machine));
            Assert.That(packs.Fits(entMan.GetComponent<VgVendomatPackComponent>(entMan.SpawnEntity("VgVendomatPackCoffee", map.GridCoords)), machine), Is.False);

            packs.Refill((machine, comp), pack, packComp);
            Assert.That(vending.GetAllInventory(machine, comp).Sum(e => e.Amount), Is.EqualTo(full));
            Assert.That(entMan.Deleted(pack) || entMan.IsQueuedForDeletion(pack));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every store item exists, and the merch computer beams what it sells onto its tile.</summary>
    [Test]
    public async Task MerchComputerSells()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var merch = entMan.System<VgMerchSystem>();
            var items = server.ProtoMan.EnumeratePrototypes<VgStoreItemPrototype>().ToList();
            Assert.That(items, Has.Count.GreaterThan(5));
            var computer = entMan.SpawnEntity("VgMerchComputer", map.GridCoords);
            foreach (var item in items)
            {
                Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(item.Entity), item.ID);
                Assert.That(VgStoreItemPrototype.Categories, Does.Contain(item.Category), item.ID);
                var thing = merch.Deliver(computer, item);
                Assert.That(entMan.GetComponent<MetaDataComponent>(thing).EntityPrototype!.ID, Is.EqualTo(item.Entity.Id));
                entMan.DeleteEntity(thing);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The instrument packs SS14 kept make crates that hold instruments.</summary>
    [Test]
    public async Task InstrumentPacksHoldInstruments()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var crates = new System.Collections.Generic.List<EntityUid>();

        await server.WaitAssertion(() =>
        {
            var supply = server.EntMan.System<VgSupplySystem>();
            foreach (var pack in server.ProtoMan.EnumeratePrototypes<VgSupplyPackPrototype>().Where(p => p.ID.StartsWith("VgSupplyInstrument")))
                crates.Add(supply.SpawnOrder(new VgSupplyOrder { Number = 1, Pack = pack.ID, OrderedBy = "Tester" }, map.GridCoords)!.Value);
            Assert.That(crates, Has.Count.EqualTo(20));
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            foreach (var crate in crates)
            {
                var inside = entMan.TryGetComponent<EntityStorageComponent>(crate, out var storage)
                    ? storage.Contents.ContainedEntities
                    : entMan.System<SharedContainerSystem>().GetContainer(crate, VgLargeCrateComponent.ContainerId).ContainedEntities;
                Assert.That(inside.Any(e => entMan.HasComponent<Content.Server.Instruments.InstrumentComponent>(e)),
                    entMan.GetComponent<MetaDataComponent>(crate).EntityName);
            }
        });

        await pair.CleanReturnAsync();
    }
}

