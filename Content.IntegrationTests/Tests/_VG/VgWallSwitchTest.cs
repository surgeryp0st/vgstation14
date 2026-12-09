#nullable enable
using System.Linq;
using Content.Server._VG.Areas;
using Content.Server._VG.WallMount;
using Content.Shared._VG.Security;
using Content.Shared._VG.WallMount;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 wall controls: a door control opens and shuts the blast doors with its id_tag (and refuses without access),
///     a bolt control bolts the airlock with its id_tag in range, a light switch turns the lights of its area off and on,
///     and a mapped random poster keeps where it's drawn on the wall.
/// </summary>
[TestFixture]
public sealed class VgWallSwitchTest
{
    [Test]
    public async Task DoorControl()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid button = default, bolts = default, blast = default, other = default, airlock = default, user = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= 15; x++)
            for (var y = -1; y <= 2; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            var power = entMan.System<SharedPowerReceiverSystem>();
            EntityUid Spawn(string proto, float x, float y)
            {
                var uid = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x, y));
                power.SetNeedsPower(uid, false);
                return uid;
            }

            button = Spawn("VgDoorControl", 0.5f, 1.5f);
            entMan.GetComponent<VgDoorControlComponent>(button).IdTag = "art1";
            blast = Spawn("VgBlastDoor", 2.5f, 0.5f);
            entMan.EnsureComponent<VgIdTagComponent>(blast).IdTag = "art1";
            other = Spawn("VgShutters", 3.5f, 0.5f);
            entMan.EnsureComponent<VgIdTagComponent>(other).IdTag = "kitchen";

            bolts = Spawn("VgDoorControl", 0.5f, 2.5f);
            var comp = entMan.GetComponent<VgDoorControlComponent>(bolts);
            comp.IdTag = "Dorm1";
            comp.NormalDoorControl = true;
            comp.SpecialFunctions = VgDoorControlSystem.Bolts;
            airlock = Spawn("AirlockGlass", 5.5f, 0.5f);
            entMan.EnsureComponent<VgIdTagComponent>(airlock).IdTag = "Dorm1";

            user = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 1.5f, 1.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ev = new InteractHandEvent(user, button);
            entMan.EventBus.RaiseLocalEvent(button, ev);
            Assert.That(ev.Handled, Is.True);
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(blast).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<DoorComponent>(other).State, Is.EqualTo(DoorState.Closed), "other id_tag");

            // vg13 open_layer BELOW_TABLE_LAYER: open, they're drawn under the windows and grilles over them.
            var shutters = entMan.GetComponent<DoorComponent>(other);
            Assert.That(entMan.GetComponent<DoorComponent>(blast).OpenDrawDepth, Is.EqualTo((int) Content.Shared.DrawDepth.DrawDepth.HighFloorObjects));
            Assert.That(shutters.OpenDrawDepth, Is.EqualTo((int) Content.Shared.DrawDepth.DrawDepth.HighFloorObjects));
            var preopen = entMan.SpawnEntity("VgShuttersOpen", new EntityCoordinates(map.Grid, 8.5f, 0.5f));
            Assert.That(entMan.GetComponent<DoorComponent>(preopen).State, Is.EqualTo(DoorState.Open), "still starts open");
            Assert.That(entMan.GetComponent<DoorComponent>(preopen).OpenDrawDepth, Is.EqualTo((int) Content.Shared.DrawDepth.DrawDepth.HighFloorObjects));

            entMan.EventBus.RaiseLocalEvent(button, new InteractHandEvent(user, button));
            entMan.EventBus.RaiseLocalEvent(bolts, new InteractHandEvent(user, bolts));
            Assert.That(entMan.GetComponent<DoorBoltComponent>(airlock).BoltsDown, Is.True, "bolted");
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(blast).State, Is.EqualTo(DoorState.Closed), "shut again");
            Assert.That(entMan.GetComponent<DoorComponent>(airlock).State, Is.EqualTo(DoorState.Closed), "bolts only");

            // Out of range (vg13 range = 10): the bolt control leaves it alone.
            entMan.System<SharedTransformSystem>().SetCoordinates(airlock, new EntityCoordinates(map.Grid, 14.5f, 0.5f));
            entMan.EventBus.RaiseLocalEvent(bolts, new InteractHandEvent(user, bolts));
            Assert.That(entMan.GetComponent<DoorBoltComponent>(airlock).BoltsDown, Is.True, "out of range");

            // A button with access the user lacks does nothing.
            entMan.System<Content.Shared.Access.Systems.AccessReaderSystem>().TryAddAccess((button, entMan.GetComponent<AccessReaderComponent>(button)), "Captain");
            entMan.EventBus.RaiseLocalEvent(button, new InteractHandEvent(user, button));
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(blast).State, Is.EqualTo(DoorState.Closed), "access denied");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LightSwitchAndPoster()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid lightSwitch = default, other = default, near = default, far = default, poster = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 8; x++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), plating);

            // Tiles 0-3 are the art room, 4-7 the hallway.
            const string yaml = """
                width: 8
                areas:
                - path: /area
                  name: Space
                - path: /area/art
                  name: Art Room
                - path: /area/hallway
                  name: Hallway
                tiles: 1*4 2*4
                """;
            var node = (MappingDataNode) DataNodeParser.ParseYamlStream(new System.IO.StringReader(yaml)).First().Root;
            var areas = server.ResolveDependency<ISerializationManager>().Read<VgAreaMapComponent>(node, notNullableOverride: true);
            entMan.AddComponent(map.Grid, areas);

            var power = entMan.System<SharedPowerReceiverSystem>();
            EntityUid Spawn(string proto, float x)
            {
                var uid = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x, 0.5f));
                power.SetNeedsPower(uid, false);
                return uid;
            }
            lightSwitch = Spawn("VgLightSwitch", 0.5f);
            other = Spawn("VgLightSwitch", 3.5f);
            near = Spawn("VgLightFixture", 1.5f);
            far = Spawn("VgLightFixture", 5.5f);

            poster = entMan.SpawnEntity("VgPosterRandom", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<MetaDataComponent>(lightSwitch).EntityName, Is.EqualTo("Art Room light switch"));
            Assert.That(entMan.GetComponent<PoweredLightComponent>(near).On, Is.True);

            entMan.EventBus.RaiseLocalEvent(lightSwitch, new InteractHandEvent(lightSwitch, lightSwitch));
            Assert.That(entMan.GetComponent<PoweredLightComponent>(near).On, Is.False, "the area's light");
            Assert.That(entMan.GetComponent<PoweredLightComponent>(far).On, Is.True, "another area's light");
            Assert.That(entMan.GetComponent<VgLightSwitchComponent>(other).On, Is.False, "the area's other switch");

            // A light put up while the switch is off stays off.
            var late = entMan.SpawnEntity("VgLightFixture", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            Assert.That(entMan.GetComponent<PoweredLightComponent>(late).On, Is.False);

            entMan.EventBus.RaiseLocalEvent(other, new InteractHandEvent(other, other));
            Assert.That(entMan.GetComponent<PoweredLightComponent>(near).On, Is.True);
            Assert.That(entMan.GetComponent<PoweredLightComponent>(late).On, Is.True);

            Assert.That(entMan.Deleted(poster), Is.True, "the random poster became a design");
        });

        // The design keeps the map's wall offset.
        await server.WaitPost(() =>
        {
            var marker = entMan.CreateEntityUninitialized("VgPosterRandom", new EntityCoordinates(map.Grid, 6.5f, 0.5f));
            entMan.AddComponent<Content.Shared._VG.WallMount.VgPixelOffsetComponent>(marker).Pixels = new System.Numerics.Vector2(0, -32);
            entMan.InitializeAndStartEntity(marker, doMapInit: true);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var found = false;
            var query = entMan.EntityQueryEnumerator<Content.Shared._VG.WallMount.VgPixelOffsetComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out var offset, out var meta))
            {
                if (meta.EntityPrototype?.ID is not { } id || !id.StartsWith("VgPoster"))
                    continue;
                found = true;
                Assert.That(offset.Pixels, Is.EqualTo(new System.Numerics.Vector2(0, -32)));
            }
            Assert.That(found, Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
