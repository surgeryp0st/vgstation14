// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Engine;
using Content.Server._VG.Power;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Power;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG.Engine;

/// <summary>
///     vg13's emitter and field generators: an emitter bolted and welded on a powered wire and switched on keeps a beam
///     on the field generator in front of it, which charges it; two switched-on generators in line throw fields
///     between them, and a field gone takes the others with it.
/// </summary>
public sealed class VgSingularityEngineTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    /// <summary>The grid tile x along from the player's (the target's is 1).</summary>
    private EntityCoordinates At(int x)
    {
        return MapData.GridCoords.Offset(new Vector2(x + 0.5f, 0.5f));
    }

    private NetCoordinates Tile(int x)
    {
        return SEntMan.GetNetCoordinates(At(x));
    }

    [Test]
    public async Task EmitterChargesFieldGenerator()
    {
        await AddAtmosphere();
        for (var x = 1; x <= 5; x++)
            await SetTile(Plating, Tile(x), MapData.Grid);
        await SpawnTarget("VgEmitter");
        var emitter = SEntMan.GetEntity(Target!.Value);
        EntityUid gen = default;
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<TransformComponent>(emitter).LocalRotation = Direction.East.ToAngle();
            var coords = At(1);
            var cable = SEntMan.SpawnEntity("VgCable", coords);
            SEntMan.System<SharedTransformSystem>().AttachToGridOrMap(cable);
            SEntMan.System<VgCableCoilSystem>().SetEnds((cable, SEntMan.GetComponent<VgCableComponent>(cable)), 0, 4);
            var debugGen = SEntMan.SpawnEntity("DebugGenerator", coords);
            SEntMan.System<SharedTransformSystem>().AttachToGridOrMap(debugGen);
            gen = SEntMan.SpawnEntity("VgFieldGenerator", At(4));
            SEntMan.System<SharedTransformSystem>().AttachToGridOrMap(gen);
            SEntMan.System<SharedTransformSystem>().AnchorEntity(gen);
        });

        await InteractUsing(Wrench);
        var wrench = SEntMan.GetComponent<VgWrenchableComponent>(emitter);
        Assert.That(wrench.State, Is.EqualTo(1));
        await InteractUsing(Weld);
        Assert.That(wrench.State, Is.EqualTo(2));

        await Activate();
        var comp = SEntMan.GetComponent<VgEmitterComponent>(emitter);
        Assert.That(comp.Active, Is.True);
        await Pair.RunSeconds(3);
        Assert.That(comp.Powered, Is.True, "a powered wire under it");
        Assert.That(comp.Target, Is.EqualTo(gen));
        Assert.That(comp.Beam, Has.Count.EqualTo(2), "a beam tile each between them");
        var genComp = SEntMan.GetComponent<VgFieldGeneratorComponent>(gen);
        Assert.That(genComp.Power, Is.GreaterThan(20f));

        await InteractUsing(Wrench);
        Assert.That(SEntMan.GetComponent<TransformComponent>(emitter).Anchored, Is.True, "welded and running");

        await Activate();
        Assert.That(comp.Active, Is.False);
        await RunTicks(5);
        Assert.That(comp.Beam, Is.Empty);
    }

    [Test]
    public async Task FieldGeneratorsThrowFields()
    {
        for (var x = 1; x <= 6; x++)
            await SetTile(Plating, Tile(x), MapData.Grid);
        EntityUid a = default, b = default;
        await Server.WaitPost(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            a = SEntMan.SpawnEntity("VgFieldGenerator", At(1));
            b = SEntMan.SpawnEntity("VgFieldGenerator", At(5));
            foreach (var g in new[] { a, b })
            {
                xforms.AttachToGridOrMap(g);
                xforms.AnchorEntity(g);
                SEntMan.GetComponent<VgWrenchableComponent>(g).State = 2;
                var gen = SEntMan.GetComponent<VgFieldGeneratorComponent>(g);
                gen.Power = 250;
                SEntMan.System<VgFieldGeneratorSystem>().TurnOn((g, gen));
            }
        });

        await Pair.RunSeconds(12);
        var genA = SEntMan.GetComponent<VgFieldGeneratorComponent>(a);
        var genB = SEntMan.GetComponent<VgFieldGeneratorComponent>(b);
        Assert.That(genA.Active, Is.EqualTo(2));
        Assert.That(genA.Fields, Has.Count.EqualTo(3));
        Assert.That(genB.Fields, Has.Count.EqualTo(3));
        Assert.That(genA.Connected, Does.Contain(b));
        Assert.That(genA.Power, Is.LessThan(250f), "the fields cost charge");

        await Server.WaitPost(() => SEntMan.DeleteEntity(genA.Fields.First()));
        await RunTicks(2);
        Assert.That(genA.Fields, Is.Empty);
        Assert.That(genB.Fields, Is.Empty);
        Assert.That(SEntMan.EntityQuery<VgContainmentFieldComponent>().Count(), Is.Zero);
    }
}
