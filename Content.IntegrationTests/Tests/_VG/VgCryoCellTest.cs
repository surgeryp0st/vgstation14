using Content.Server._VG.Medical;
using Content.Shared._VG.Body;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Status;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Temperature.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's cryo cell: it needs a pipe, chills its occupant asleep, heals them, drips its beaker into them, and warms
///     them through the regulation cycle on the way out.
/// </summary>
[TestFixture]
[TestOf(typeof(VgCryoCellSystem))]
public sealed class VgCryoCellTest
{
    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, EntityUid Cell, EntityUid Grid)> Setup(bool pipe)
    {
        var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var grid = map.Grid.Owner;
        var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);

        EntityUid cell = default;
        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            for (var x = 0; x <= 2; x++)
            for (var y = 0; y <= 2; y++)
            {
                mapSys.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), plating);
            }

            cell = entMan.SpawnEntity("VgCryoCell", new EntityCoordinates(grid, 1.5f, 1.5f));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(cell, false);
            if (pipe)
                entMan.SpawnEntity("GasPipeStraight", new EntityCoordinates(grid, 1.5f, 0.5f));
        });
        await server.WaitRunTicks(5);
        return (pair, cell, grid);
    }

    [Test]
    public async Task NeedsAPipe()
    {
        var (pair, cell, _) = await Setup(false);
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var cells = entMan.System<VgCryoCellSystem>();
            var ent = (cell, entMan.GetComponent<VgCryoCellComponent>(cell));
            var human = entMan.SpawnEntity("MobHuman", entMan.GetComponent<TransformComponent>(cell).Coordinates);
            Assert.That(cells.Connected(ent), Is.False);
            Assert.That(cells.PutMob(ent, human, null), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChillsHealsAndWarmsOnTheWayOut()
    {
        var (pair, cell, grid) = await Setup(true);
        var server = pair.Server;
        var entMan = server.EntMan;

        EntityUid human = default;
        EntityUid beaker = default;
        await server.WaitAssertion(() =>
        {
            var cells = entMan.System<VgCryoCellSystem>();
            var ent = (cell, entMan.GetComponent<VgCryoCellComponent>(cell));
            Assert.That(cells.Connected(ent));

            // A cold mix, as a freezer would give it.
            var air = cells.Air(cell)!;
            air.Clear();
            air.AdjustMoles(Gas.Oxygen, 60);
            air.Temperature = 80;

            human = entMan.SpawnEntity("MobHuman", entMan.GetComponent<TransformComponent>(cell).Coordinates);
            var damageable = entMan.System<DamageableSystem>();
            var brute = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 30);
            damageable.TryChangeDamage(human, brute.WithVgZone(VgLimbs.Chest), true);
            var toxin = new DamageSpecifier();
            toxin.DamageDict["Toxin"] = 20;
            damageable.TryChangeDamage(human, toxin, true);

            Assert.That(cells.PutMob(ent, human, null));
            Assert.That(cells.Occupant(cell), Is.EqualTo(human));
            Assert.That(entMan.HasComponent<VgInsideCryoCellComponent>(human));

            beaker = entMan.SpawnEntity("Beaker", entMan.GetComponent<TransformComponent>(cell).Coordinates);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var solution, out _));
            solutions.TryAddSolution(solution!.Value, new Solution("cryoxadone", FixedPoint2.New(10)));
            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(beaker, containers.GetContainer(cell, VgCryoCellComponent.BeakerContainerId)));

            cells.SetOn(ent, true);
        });

        // Three process() cycles.
        await server.WaitRunTicks(pair.SecondsToTicks((3 * 60 + 10) / 30f));

        await server.WaitAssertion(() =>
        {
            var cells = entMan.System<VgCryoCellSystem>();
            var damage = entMan.System<DamageableSystem>().GetAllDamage(human).DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TemperatureComponent>(human).Temperature, Is.LessThan(170));
                Assert.That(entMan.System<VgStatusSystem>().IsAsleep(human));
                Assert.That(damage["Brute"].Float(), Is.LessThan(30));
                Assert.That(damage["Toxin"].Float(), Is.LessThan(20));
                Assert.That(cells.Monitor(human), Does.StartWith("moverlay_health_"));
                // The beaker drips until a unit of cryoxadone is in them.
                Assert.That(cells.BeakerVolume(cell), Is.LessThan(10).And.GreaterThan(0));
            });

            var ent = (cell, entMan.GetComponent<VgCryoCellComponent>(cell));
            Assert.That(cells.GoOut(ent, null));
            Assert.That(ent.Item2.Ejecting);
            Assert.That(cells.Occupant(cell), Is.EqualTo(human));
        });

        // The 4 second regulation cycle.
        await server.WaitRunTicks(pair.SecondsToTicks((4 * 30 + 10) / 30f));

        await server.WaitAssertion(() =>
        {
            var cells = entMan.System<VgCryoCellSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(cells.Occupant(cell), Is.Null);
                Assert.That(entMan.HasComponent<VgInsideCryoCellComponent>(human), Is.False);
                Assert.That(entMan.GetComponent<TemperatureComponent>(human).Temperature,
                    Is.GreaterThanOrEqualTo(Atmospherics.T0C + 34.5f - 0.01f));
                // Out on the tile south of the cell.
                var coords = entMan.GetComponent<TransformComponent>(human).Coordinates;
                Assert.That(coords.EntityId, Is.EqualTo(grid));
                Assert.That(coords.Position.Y, Is.EqualTo(0.5f).Within(0.01f));
            });
        });

        await pair.CleanReturnAsync();
    }
}
