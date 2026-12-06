#nullable enable
using System.Collections.Generic;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 station fixtures on SS14 counterparts (station_objects.yml): each one draws vg13's icon state from vg13's
///     sprite, with no SS14 fill layer left on top.
/// </summary>
[TestFixture]
public sealed class VgStationObjectsTest
{
    private static readonly (string Proto, string State)[] Objects =
    {
        ("VgWaterTank", "watertank"), ("VgFuelTank", "weldtank"), ("VgGirder", "girder"),
        ("VgGirderReinforced", "reinforced"), ("VgSink", "sink"), ("VgMirror", "mirror"),
        ("VgPlasticFlaps", "plasticflaps"), ("VgPlasticFlapsAirtight", "plasticflaps"),
        ("VgFilingCabinet", "filingcabinet"), ("VgChestDrawer", "chestdrawer"), ("VgBeerKeg", "beertank"),
        ("VgUrinal", "urinal"), ("VgFlasherButton", "launcherbtt"),
        ("VgDoorTimer", "frame"), ("VgStatusDisplay", "frame"),
        ("VgHolosignMorgue", "base"), ("VgHolosignSwitch", "light-p"), ("VgTankDispenser", "dispenser"), ("VgIgniter", "igniter0"),
        ("VgSparker", "migniter-p"), ("VgIgnitionSwitch", "launcherbtt"), ("VgDriverButton", "launcherbtt"),
        ("VgMassDriver", "mass_driver"), ("VgTableDoorWood", "wooddoor_closed"), ("VgMorgueDoor", "door_closed"), ("VgDeepFryer", "fryer_off"), ("VgPainting", "blank_old"), ("VgStackLifter", "fitnesslifter"), ("VgPortablePump", "psiphon_0"), ("VgPhotocopier", "bigscanner"), ("VgRequestsConsole", "req_comp_off"), ("VgPepperTank", "peppertank"), ("VgAccessButton", "access_button_standby"), ("VgShieldWallGen", "Shield_Gen"),
        ("VgLinenBin", "linenbin-full"),
    };

    [Test]
    public async Task DrawnWithVg13Icons()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        var spawned = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= Objects.Length * 2; x++)
            for (var y = -1; y <= 1; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            for (var i = 0; i < Objects.Length; i++)
                spawned.Add(entMan.SpawnEntity(Objects[i].Proto, new EntityCoordinates(map.Grid, i * 2 + 0.5f, 0.5f)));
        });
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            for (var i = 0; i < Objects.Length; i++)
            {
                var sprite = pair.Client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(spawned[i]));
                var layer = sprite[0];
                Assert.That(layer.RsiState.Name, Is.EqualTo(Objects[i].State), Objects[i].Proto);
                Assert.That(layer.ActualRsi?.Path.ToString(), Does.Contain("_VG/obj/"), Objects[i].Proto);
                Assert.That(layer.ActualRsi!.TryGetState(Objects[i].State, out _), Is.True, Objects[i].Proto);
            }
        });

        await pair.CleanReturnAsync();
    }
}
