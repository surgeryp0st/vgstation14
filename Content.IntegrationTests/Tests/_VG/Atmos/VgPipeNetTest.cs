using Content.Server._VG.Atmos.Pipes;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG.Atmos;

/// <summary>
///     vg13's pipe networks: pipes joined end to end on one layer share one pipeline of their summed volume, other
///     layers and sides that don't face back stay apart, and a removed pipe lets its share of the air out.
/// </summary>
[TestFixture]
[TestOf(typeof(VgPipeNetSystem))]
public sealed class VgPipeNetTest
{
    [Test]
    public async Task PipesJoinIntoPipelines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var nets = entMan.System<VgPipeNetSystem>();
        EntityUid a = default, b = default, bend = default, manifold = default, otherLayer = default, apart = default, cap = default;

        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            var plating = new Tile(server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 8; x++)
            for (var y = 0; y < 5; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            EntityUid Spawn(string proto, int x, int y, int dir)
            {
                var uid = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f));
                entMan.System<SharedTransformSystem>().SetLocalRotation(uid, VgPipes.ToAngle(dir));
                return uid;
            }

            // (1,1)-(2,1) straight east-west, (3,1) a bend to the north, (3,2) a manifold lacking east, capped west.
            a = Spawn("VgAtmosPipe", 1, 1, VgPipes.East);
            b = Spawn("VgAtmosPipe", 2, 1, VgPipes.East);
            bend = Spawn("VgAtmosPipe", 3, 1, VgPipes.North | VgPipes.West);
            manifold = Spawn("VgAtmosPipeManifold", 3, 2, VgPipes.East);
            cap = Spawn("VgAtmosPipeCap", 2, 2, VgPipes.East);
            // The same run one layer up doesn't join; nor does a pipe whose side doesn't face back.
            otherLayer = Spawn("VgAtmosPipe", 0, 1, VgPipes.East);
            entMan.GetComponent<VgAtmosComponent>(otherLayer).Layer = 4;
            apart = Spawn("VgAtmosPipe", 3, 3, VgPipes.East);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var line = nets.Line(a);
            Assert.That(line, Is.Not.Null);
            Assert.That(nets.Line(b), Is.SameAs(line));
            Assert.That(nets.Line(bend), Is.SameAs(line));
            Assert.That(nets.Line(manifold), Is.SameAs(line));
            Assert.That(line!.Air.Volume, Is.EqualTo(70 * 3 + 105).Within(0.01f));
            Assert.That(nets.Line(otherLayer), Is.Not.SameAs(line));
            Assert.That(nets.Line(apart), Is.Not.SameAs(line));

            // The cap is a device on the pipeline's network.
            var net = nets.Net(cap, 0);
            Assert.That(net, Is.Not.Null);
            Assert.That(net!.Lines, Does.Contain(line));

            var comp = entMan.GetComponent<VgAtmosComponent>(manifold);
            Assert.That(comp.Connected, Is.EqualTo(VgPipes.South | VgPipes.West));

            line.Air.AdjustMoles(Gas.Oxygen, 100);
            line.Air.Temperature = Atmospherics.T20C;
            nets.TouchPipe(a);
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            // The network evened out with the cap's port.
            var cap0 = entMan.GetComponent<VgAtmosComponent>(cap).Air[0];
            var line = nets.Line(a)!;
            Assert.That(cap0.Pressure, Is.EqualTo(line.Air.Pressure).Within(0.1f));
            Assert.That(cap0.TotalMoles + line.Air.TotalMoles, Is.EqualTo(100).Within(0.01f));

            // A pipe taken out lets its share out and the rest rejoin as two pipelines.
            entMan.System<SharedTransformSystem>().Unanchor(b);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(nets.Line(b), Is.Null);
            Assert.That(nets.Line(a), Is.Not.SameAs(nets.Line(bend)));
            Assert.That(nets.Line(a)!.Air.Volume, Is.EqualTo(70).Within(0.01f));
            var left = nets.Line(a)!.Air.TotalMoles + nets.Line(bend)!.Air.TotalMoles +
                       entMan.GetComponent<VgAtmosComponent>(cap).Air[0].TotalMoles;
            Assert.That(left, Is.LessThan(100f));
            Assert.That(left, Is.GreaterThan(70f));
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>vg13 pipe icons on the client: intact when both ends connect, exposed with stubs otherwise, loose as a fitting.</summary>
public sealed class VgPipeDrawTest : Content.IntegrationTests.Tests.Interaction.InteractionTest
{
    private EntityCoordinates At(int x, int y = 0)
    {
        return MapData.GridCoords.Offset(new System.Numerics.Vector2(x + 0.5f, y + 0.5f));
    }

    private (string? State, bool Visible) Layer(EntityUid server, string key)
    {
        var uid = ToClient(server);
        var sprites = CEntMan.System<Robust.Client.GameObjects.SpriteSystem>();
        var sprite = CEntMan.GetComponent<Robust.Client.GameObjects.SpriteComponent>(uid);
        if (!sprites.LayerMapTryGet((uid, sprite), key, out var index, false))
            return (null, false);
        var layer = sprite[index];
        return (layer.RsiState.Name, layer.Visible);
    }

    [Test]
    public async Task PipesDrawAsVg13()
    {
        for (var x = 1; x <= 3; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x)), MapData.Grid);

        EntityUid end = default, middle = default, bend = default;
        await Server.WaitPost(() =>
        {
            var xform = SEntMan.System<SharedTransformSystem>();
            end = SEntMan.SpawnEntity("VgAtmosPipeScrubbers", At(1));
            xform.SetLocalRotation(end, VgPipes.ToAngle(VgPipes.East));
            middle = SEntMan.SpawnEntity("VgAtmosPipe", At(2));
            xform.SetLocalRotation(middle, VgPipes.ToAngle(VgPipes.East));
            bend = SEntMan.SpawnEntity("VgAtmosPipe", At(3));
            xform.SetLocalRotation(bend, VgPipes.ToAngle(VgPipes.North | VgPipes.West));
        });
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            Assert.That(Layer(middle, "vgPipeBase"), Is.EqualTo(("intact_e", true)));
            Assert.That(Layer(middle, "vgPipeE").Visible, Is.False);
            Assert.That(Layer(end, "vgPipeBase"), Is.EqualTo(("exposed_e", true)));
            Assert.That(Layer(end, "vgPipeW"), Is.EqualTo(("ex_w", true)));
            Assert.That(Layer(end, "vgPipeE"), Is.EqualTo(("con_e", true)));
            Assert.That(Layer(bend, "vgPipeBase"), Is.EqualTo(("exposed_nw", true)));
            Assert.That(Layer(bend, "vgPipeW"), Is.EqualTo(("con_w", true)));
            Assert.That(Layer(bend, "vgPipeN"), Is.EqualTo(("ex_n", true)));
            Assert.That(Layer(bend, "vgPipeItem").Visible, Is.False);
        });

        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().Unanchor(bend));
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Layer(bend, "vgPipeItem"), Is.EqualTo(("simple_nw", true)));
            Assert.That(Layer(bend, "vgPipeBase").Visible, Is.False);
            Assert.That(Layer(middle, "vgPipeE"), Is.EqualTo(("ex_e", true)));
        });
    }
}
