#nullable enable
using System.Linq;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server._VG.Atmos;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Disposal.Tube;
using Content.Server.NodeContainer;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Server.Power.SMES;
using Robust.Server.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;
using Content.Shared.NodeContainer;
using Content.Shared._VG.Atmos.Pipes;
using Robust.Shared.EntitySerialization.Systems;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>Loads a map made by Tools/_VG/dmm2map and checks that its cables and pipes joined up.</summary>
[TestFixture]
public sealed class VgConvertedMapTest
{
    private static bool Joined(Node node) => node.NodeGroup is BaseNodeGroup { NodeCount: > 1 };

    /// <summary>The converted maps. Only Box (tgstation) is checked unless VG_ALL_MAPS=1 (the user, 2026-12-08: the rest
    ///     took too long).</summary>
    private static readonly string[] AllMaps = ["line", "metaclub", "tgstation", "bagelstation", "defficiency", "dorfstation", "horizon", "junglestation", "lampreystation", "lowfatbagel", "nervestation", "odyssey", "packedstation", "roidstation", "snaxi", "synergy", "tgstation-sec", "tgstation-snow", "theseus", "waystation", "wheelstation", "xoq"];

    private static string[] Maps => System.Environment.GetEnvironmentVariable("VG_ALL_MAPS") == "1" ? AllMaps : ["tgstation"];

    [Test]
    [TestCaseSource(nameof(Maps))]
    public async Task ConvertedMapIsWired(string map)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        if (!server.ResolveDependency<IResourceManager>().ContentFileExists(new ResPath($"/Maps/_VG/{map}.yml")))
            Assert.Ignore($"{map}.yml has not been converted");
        var entMan = server.EntMan;
        var mapLoader = entMan.System<MapLoaderSystem>();
        var mapSys = entMan.System<SharedMapSystem>();

        await server.WaitPost(() =>
        {
            // Initialized: a loaded map is paused otherwise, and the queries below skip paused entities.
            var options = Robust.Shared.EntitySerialization.DeserializationOptions.Default with { InitializeMaps = true };
            Assert.That(mapLoader.TryLoadMap(new Robust.Shared.Utility.ResPath($"Maps/_VG/{map}.yml"), out _, out _, options));
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            int Count<T>(System.Func<NodeContainerComponent, bool> wired, out int total) where T : IComponent
            {
                total = 0;
                var ok = 0;
                foreach (var (_, nodes) in entMan.EntityQuery<T, NodeContainerComponent>())
                {
                    total++;
                    if (wired(nodes))
                        ok++;
                }

                return ok;
            }

            // Maps with outposts and asteroids have separate floor islands whose machines nothing powers, so the
            // thresholds are not 100%.
            var smesWired = Count<SmesComponent>(n => Joined(n.Nodes["input"]) && Joined(n.Nodes["output"]), out var smes);
            // vg13 APCs feed their area, not a wire: only their input joins a network.
            var apcsWired = Count<ApcComponent>(n => Joined(n.Nodes["input"]), out var apcs);
            // vg13's pipes: a vent with a pipe on its port; a pump, valve or filter with something on every port.
            var nets = entMan.System<Content.Server._VG.Atmos.Pipes.VgPipeNetSystem>();
            var vents = 0;
            var ventsWired = 0;
            var ventQuery = entMan.EntityQueryEnumerator<VgVentPumpComponent, VgAtmosComponent>();
            while (ventQuery.MoveNext(out _, out var atmos))
            {
                vents++;
                if (atmos.Links.Count > 0)
                    ventsWired++;
            }

            var receivers = 0;
            var receiversPowered = 0;
            foreach (var recv in entMan.EntityQuery<ExtensionCableReceiverComponent>())
            {
                receivers++;
                if (recv.Provider != null)
                    receiversPowered++;
            }

            var subs = 0;
            var subsBridging = 0;
            var devices = 0;
            var devicesWired = 0;
            foreach (var (meta, nodes) in entMan.EntityQuery<MetaDataComponent, NodeContainerComponent>())
            {
                switch (meta.EntityPrototype?.ID)
                {
                    case "SubstationBasic":
                        subs++;
                        if (nodes.Nodes.Values.All(Joined))
                            subsBridging++;
                        break;
                }
            }
            var atmosQuery = entMan.EntityQueryEnumerator<VgAtmosComponent>();
            while (atmosQuery.MoveNext(out var uid, out var atmos))
            {
                if (!entMan.HasComponent<VgGasPumpComponent>(uid) && !entMan.HasComponent<VgVolumePumpComponent>(uid) &&
                    !entMan.HasComponent<VgValveComponent>(uid) && !entMan.HasComponent<VgGasFilterComponent>(uid))
                    continue;
                devices++;
                if (atmos.Links.Select(l => l.Port).Distinct().Count() == nets.Ports(uid, atmos).Length)
                    devicesWired++;
            }

            // Every end of a disposal pipe, apart from trunks' bin side, should have a pipe waiting that takes it.
            var disposal = entMan.System<DisposalTubeSystem>();
            var tubes = 0;
            var tubesConnected = 0;
            foreach (var (tube, _) in entMan.EntityQuery<DisposalTubeComponent, MetaDataComponent>())
            {
                tubes++;
                var exits = disposal.GetTubeConnectableDirections((tube.Owner, tube));
                if (exits.All(d => disposal.GetTubeInDirection((tube.Owner, tube), d) != null))
                    tubesConnected++;
            }

            var tanks = 0;
            var tanksFull = 0;
            var tankQuery = entMan.EntityQueryEnumerator<VgPipeTankComponent, VgAtmosComponent>();
            while (tankQuery.MoveNext(out var tankUid, out var tank, out var tankAtmos))
            {
                if (tank.Gases.Count == 0)
                    continue;
                tanks++;
                // The tank's share after its network evens out with the pipes it feeds.
                if (tankAtmos.Air[0].Pressure > 1000 || nets.Net(tankUid, 0)?.Gases.Any(g => g.Pressure > 1000) == true)
                    tanksFull++;
            }

            TestContext.Out.WriteLine($"{map}: disposal pipes {tubesConnected}/{tubes}, filled tanks {tanksFull}/{tanks}");
            TestContext.Out.WriteLine($"{map}: SMES {smesWired}/{smes}, substations {subsBridging}/{subs}, APCs {apcsWired}/{apcs}, " +
                                      $"machines on an APC network {receiversPowered}/{receivers}, vents {ventsWired}/{vents}, " +
                                      $"pumps/valves/filters {devicesWired}/{devices}");
            Assert.Multiple(() =>
            {
                Assert.That(smesWired, Is.GreaterThanOrEqualTo(smes * 0.75), "SMES terminal and output");
                Assert.That(subsBridging, Is.GreaterThanOrEqualTo(subs * 0.75), "substations bridge HV and MV");
                Assert.That(apcsWired, Is.GreaterThanOrEqualTo(apcs * 0.75), "APC input");
                Assert.That(receiversPowered, Is.GreaterThanOrEqualTo(receivers * 0.75), "machines reach an APC");
                Assert.That(ventsWired, Is.GreaterThanOrEqualTo(vents * 0.75), "vents are on a pipe network");
                Assert.That(tubesConnected, Is.GreaterThanOrEqualTo(tubes * 0.75), "disposal pipes join up");
                Assert.That(tanksFull, Is.GreaterThanOrEqualTo(tanks * 0.75), "pressure tanks start full");
                Assert.That(devicesWired, Is.GreaterThanOrEqualTo(devices * 0.75), "pumps and valves sit in a pipe line");
            });
        });

        await pair.CleanReturnAsync();
    }
}
