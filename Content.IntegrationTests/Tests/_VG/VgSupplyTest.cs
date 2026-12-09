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
            Assert.That(entMan.GetComponent<TransformComponent>(shuttle.Value).MapUid, Is.Not.EqualTo(map.MapUid));
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var supply = server.EntMan.System<VgSupplySystem>();
            Assert.That(supply.Contents(supply.Shuttle!.Value).Count(u => server.EntMan.HasComponent<EntityStorageComponent>(u)
                && !server.EntMan.GetComponent<TransformComponent>(u).Anchored), Is.Zero, "sold");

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
}
