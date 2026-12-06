using System;
using Content.Server.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgAnimalWanderTest
{
    [Test]
    public async Task ChickenWandersLikeVg13()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        EntityUid chicken = default;

        Vector2i Tile() => mapSys.TileIndicesFor(map.Grid, map.Grid.Comp, entMan.GetComponent<TransformComponent>(chicken).Coordinates);

        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -6; x <= 6; x++)
            for (var y = -6; y <= 6; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;
            var air = new Content.Shared.Atmos.GasMixture(2500) { Temperature = 293.15f };
            air.AdjustMoles(Content.Shared.Atmos.Gas.Oxygen, 21.8f);
            air.AdjustMoles(Content.Shared.Atmos.Gas.Nitrogen, 82.1f);
            entMan.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            chicken = entMan.SpawnEntity("MobChicken", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.System<NPCSystem>().WakeNPC(chicken);
        });

        // vg13 chickens step once every three Life() ticks: about ten steps in a minute, never a long walk.
        var moves = 0;
        var last = Vector2i.Zero;
        await server.WaitPost(() => last = Tile());
        for (var i = 0; i < 60; i++)
        {
            await pair.RunSeconds(1);
            await server.WaitPost(() =>
            {
                var tile = Tile();
                if (tile == last)
                    return;
                Assert.That((tile - last).X == 0 || (tile - last).Y == 0, "steps are cardinal");
                Assert.That(Math.Abs((tile - last).X) + Math.Abs((tile - last).Y), Is.EqualTo(1), "one tile at a time");
                moves++;
                last = tile;
            });
        }

        Assert.That(moves, Is.InRange(3, 12), "a chicken steps every 6 s or so");
        await pair.CleanReturnAsync();
    }
}
