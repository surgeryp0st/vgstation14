#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Fire;
using Content.Shared.Atmos;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 ZAS: a burning room is one zone with one mixture, so a fire heats and pressurises the whole room evenly,
///     and a door keeps the next room out of it.
/// </summary>
[TestFixture]
public sealed class VgFireZoneTest
{
    /// <summary>
    ///     Two sealed rooms of plating side by side, x 0..6 and 8..14, with an airlock at (7, 3) between them.
    /// </summary>
    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, EntityUid Grid)> Rooms()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        // The fuel tank's explosion can break the floor under it, which vents the room into space.
        server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.ExplosionCanCreateVacuum, false);
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        await server.WaitPost(() =>
        {
            var mapSys = server.System<SharedMapSystem>();
            for (var x = -1; x <= 15; x++)
            for (var y = -1; y <= 7; y++)
            {
                mapSys.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), plating);
                var wall = x is -1 or 15 || y is -1 or 7 || x == 7 && y != 3;
                if (wall)
                    server.EntMan.SpawnEntity("WallReinforced", new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
            }

            server.EntMan.SpawnEntity("Airlock", new EntityCoordinates(grid, 7.5f, 3.5f));
            var grav = server.EntMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            grav.Inherent = true;
            grav.Enabled = true;
        });
        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            var atmos = server.System<AtmosphereSystem>();
            for (var x = 0; x <= 14; x++)
            for (var y = 0; y <= 6; y++)
            {
                if (atmos.GetTileMixture(grid, null, new Vector2i(x, y), true) is not { } air)
                    continue;
                air.Clear();
                air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
                air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
                air.Temperature = Atmospherics.T20C;
            }
        });
        return (pair, grid);
    }

    private static (float Min, float Max) Pressures(AtmosphereSystem atmos, EntityUid grid, int fromX, int toX)
    {
        var min = float.MaxValue;
        var max = 0f;
        for (var x = fromX; x <= toX; x++)
        for (var y = 0; y <= 6; y++)
        {
            if (atmos.GetTileMixture(grid, null, new Vector2i(x, y)) is not { } air)
                continue;
            min = MathF.Min(min, air.Pressure);
            max = MathF.Max(max, air.Pressure);
        }

        return (min, max);
    }

    [Test]
    public async Task ABurningRoomHeatsEvenlyBehindADoor()
    {
        var (pair, grid) = await Rooms();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();
        EntityUid bystander = default;

        await server.WaitPost(() =>
        {
            var tank = entMan.SpawnEntity("WeldingFuelTankFull", new EntityCoordinates(grid, 3.5f, 3.5f));
            var user = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 2.5f, 3.5f));
            bystander = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 5.5f, 5.5f));
            var welder = entMan.SpawnEntity("Welder", new EntityCoordinates(grid, 2.5f, 3.5f));
            entMan.System<ItemToggleSystem>().TryActivate(welder, user, predicted: false, showPopup: false);
            entMan.EventBus.RaiseLocalEvent(tank, new InteractUsingEvent(user, welder, tank, new EntityCoordinates(grid, 3.5f, 3.5f)));
        });

        var hottest = 0f;
        for (var s = 0; s < 15; s++)
        {
            await server.WaitRunTicks(pair.SecondsToTicks(1));
            await server.WaitAssertion(() =>
            {
                var fires = entMan.EntityQuery<VgFireComponent>().Count();
                var (min, max) = Pressures(atmos, grid, 0, 6);
                hottest = MathF.Max(hottest, max);
                TestContext.Out.WriteLine($"t={s + 1}s fires={fires} burning room {min:F0}-{max:F0} kPa, next room {Pressures(atmos, grid, 8, 14).Min:F0}-{Pressures(atmos, grid, 8, 14).Max:F0} kPa");

                // One zone: a fire doesn't leave its own tile far above the rest of the room for long.
                if (fires > 0)
                    Assert.That(max - min, Is.LessThan(60f), $"the burning room is one zone at {s + 1}s");
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(hottest, Is.GreaterThan(Atmospherics.OneAtmosphere + 5), "the fire did heat the room");
            var (min, max) = Pressures(atmos, grid, 8, 14);
            Assert.That(max, Is.LessThan(Atmospherics.OneAtmosphere + 5), "the room behind the door kept its own air");
            Assert.That(min, Is.GreaterThan(Atmospherics.OneAtmosphere - 5));

            var pos = entMan.GetComponent<TransformComponent>(bystander).LocalPosition;
            Assert.That(pos.X, Is.InRange(0f, 7f), $"the bystander is still in the room: {pos}");
        });

        await pair.CleanReturnAsync();
    }
}
