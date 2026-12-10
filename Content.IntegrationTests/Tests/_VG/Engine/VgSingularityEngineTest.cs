// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using System.Collections.Generic;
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
    private EntityCoordinates At(int x, int y = 0)
    {
        return MapData.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f));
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

    /// <summary>A generator charged to 200 turns into a singularity.</summary>
    [Test]
    public async Task GeneratorMakesSingularity()
    {
        EntityUid gen = default;
        await Server.WaitPost(() =>
        {
            gen = SEntMan.SpawnEntity("VgSingularityGenerator", At(10));
            SEntMan.GetComponent<VgSingularityGeneratorComponent>(gen).Energy = 150;
        });
        await RunSeconds(3);
        Assert.That(SEntMan.EntityExists(gen), "a generator under 200 stays");

        await Server.WaitPost(() => SEntMan.GetComponent<VgSingularityGeneratorComponent>(gen).Energy = 200);
        await RunSeconds(3);
        Assert.That(SEntMan.EntityExists(gen), Is.False);
        var sings = SEntMan.EntityQuery<VgSingularityComponent>().ToList();
        Assert.That(sings, Has.Count.EqualTo(1));
        Assert.That(sings[0].CurrentSize, Is.EqualTo(1));
    }

    /// <summary>A singularity eats what's on its tile and its floor, and pulls what's within reach a step closer.</summary>
    [Test]
    public async Task SingularityEatsAndPulls()
    {
        for (var x = 5; x <= 16; x++)
            await SetTile(Plating, Tile(x), MapData.Grid);

        EntityUid sing = default, near = default, far = default;
        await Server.WaitPost(() =>
        {
            near = SEntMan.SpawnEntity("SheetSteel1", At(10));
            far = SEntMan.SpawnEntity("SheetSteel1", At(13));
            sing = SEntMan.SpawnEntity("VgSingularity", At(10));
            SEntMan.GetComponent<VgSingularityComponent>(sing).Energy = 150;
        });
        await RunSeconds(3);

        var comp = SEntMan.GetComponent<VgSingularityComponent>(sing);
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.EntityExists(near), Is.False, "eaten");
            Assert.That(comp.Energy, Is.GreaterThanOrEqualTo(150 + 2 + 2), "a sheet and the floor");
            Assert.That(SEntMan.GetComponent<TransformComponent>(far).LocalPosition.X, Is.LessThan(13.5f - 0.5f), "pulled closer");
        });
        var grid = SEntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(MapData.Grid);
        var tile = SEntMan.System<SharedMapSystem>().GetTileRef(MapData.Grid, grid, new Vector2i(10, 0));
        Assert.That(tile.Tile.IsEmpty, "its floor is gone");
    }

    /// <summary>
    ///     A size 3 singularity ringed by containment fields two tiles out stays where it is; with the fields gone,
    ///     it wanders. It grows and shrinks with its energy.
    /// </summary>
    [Test]
    public async Task FieldsHoldTheSingularity()
    {
        for (var x = 5; x <= 15; x++)
        for (var y = -5; y <= 5; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x, y)), MapData.Grid);

        EntityUid sing = default;
        var fields = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
            {
                if (Math.Max(Math.Abs(x), Math.Abs(y)) != 2)
                    continue;
                var field = SEntMan.SpawnEntity("VgContainmentField", At(10 + x, y));
                fields.Add(field);
            }
            sing = SEntMan.SpawnEntity("VgSingularity", At(10));
            var comp = SEntMan.GetComponent<VgSingularityComponent>(sing);
            comp.Energy = 300;
        });
        await RunSeconds(3);
        var c = SEntMan.GetComponent<VgSingularityComponent>(sing);
        Assert.That(c.CurrentSize, Is.EqualTo(3), "300 energy is size 3");

        var xformSys = SEntMan.System<SharedTransformSystem>();
        var start = xformSys.GetWorldPosition(sing);
        await RunSeconds(20);
        Assert.That(SEntMan.EntityExists(sing));
        Assert.That(xformSys.GetWorldPosition(sing), Is.EqualTo(start), "held by the fields");

        await Server.WaitPost(() =>
        {
            foreach (var field in fields)
                SEntMan.DeleteEntity(field);
        });
        await RunSeconds(20);
        Assert.That(xformSys.GetWorldPosition(sing), Is.Not.EqualTo(start), "free, it wanders");

        await Server.WaitPost(() => c.Energy = 100);
        await RunSeconds(3);
        Assert.That(c.CurrentSize, Is.EqualTo(1));
    }

    /// <summary>A particle accelerator part is bolted, wired and closed, and taken back apart, with vg13's tools.</summary>
    [Test]
    public async Task ParticleAcceleratorPartBuilds()
    {
        await SpawnTarget("VgParticleAcceleratorEndCap");
        var part = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgParticleAcceleratorPartComponent>(part);

        await InteractUsing(Wrench);
        Assert.That(comp.Construction, Is.EqualTo(1));
        Assert.That(SEntMan.GetComponent<TransformComponent>(part).Anchored);
        await InteractUsing("VgCableCoil", 5);
        Assert.That(comp.Construction, Is.EqualTo(2));
        await InteractUsing(Screw);
        Assert.That(comp.Construction, Is.EqualTo(3));
        await InteractUsing(Screw);
        Assert.That(comp.Construction, Is.EqualTo(2));
        await InteractUsing(Cut);
        Assert.That(comp.Construction, Is.EqualTo(1));
        await InteractUsing(Wrench);
        Assert.That(comp.Construction, Is.EqualTo(0));
        Assert.That(SEntMan.GetComponent<TransformComponent>(part).Anchored, Is.False);
    }

    /// <summary>
    ///     An assembled accelerator facing south, scanned and switched on, fires particles from its centre emitter that
    ///     charge the singularity generator in front of it until it becomes a singularity, which the particles feed.
    /// </summary>
    [Test]
    public async Task ParticleAcceleratorMakesSingularity()
    {
        for (var x = 3; x <= 7; x++)
        for (var y = -12; y <= 2; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x, y)), MapData.Grid);

        EntityUid control = default, gen = default;
        await Server.WaitPost(() =>
        {
            EntityUid Part(string proto, int x, int y)
            {
                var uid = SEntMan.SpawnEntity(proto, At(x, y));
                SEntMan.System<SharedTransformSystem>().AnchorEntity(uid);
                SEntMan.GetComponent<VgParticleAcceleratorPartComponent>(uid).Construction = 3;
                return uid;
            }

            Part("VgParticleAcceleratorEndCap", 5, 1);
            Part("VgParticleAcceleratorFuelChamber", 5, 0);
            Part("VgParticleAcceleratorPowerBox", 5, -1);
            Part("VgParticleAcceleratorEmitterCenter", 5, -2);
            Part("VgParticleAcceleratorEmitterLeft", 4, -2);
            Part("VgParticleAcceleratorEmitterRight", 6, -2);
            control = Part("VgParticleAcceleratorControlBox", 4, 0);
            SEntMan.System<Content.Server.Power.EntitySystems.PowerReceiverSystem>().SetNeedsPower(control, false);
            gen = SEntMan.SpawnEntity("VgSingularityGenerator", At(5, -6));
        });
        await RunTicks(5);

        var pa = SEntMan.System<VgParticleAcceleratorSystem>();
        var comp = SEntMan.GetComponent<VgParticleAcceleratorControlComponent>(control);
        await Server.WaitPost(() => Assert.That(pa.Scan((control, comp)), "all six parts found"));
        Assert.That(comp.Connected, Has.Count.EqualTo(6));

        await Server.WaitPost(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(control, new VgParticleAcceleratorMessage(VgParticleAcceleratorAction.StrengthUp)
                { Actor = SPlayer });
            SEntMan.EventBus.RaiseLocalEvent(control, new VgParticleAcceleratorMessage(VgParticleAcceleratorAction.TogglePower)
                { Actor = SPlayer });
        });
        Assert.That(comp.Active);
        Assert.That(comp.Strength, Is.EqualTo(1));

        // 20 energy a particle at most every 6 s: the generator needs ten.
        await RunSeconds(70);
        Assert.That(SEntMan.EntityExists(gen), Is.False, "the generator became a singularity");
        var sing = SEntMan.EntityQuery<VgSingularityComponent>().Single();
        var energy = sing.Energy;
        await RunSeconds(13);
        Assert.That(sing.Energy, Is.GreaterThan(energy - 2), "particles feed it faster than it loses energy");
    }

    /// <summary>
    ///     A collector bolted down, given a plasma tank and switched on turns a singularity's pulses into power on its
    ///     wire, burns its plasma, can't be unbolted with the tank in, and gives the tank up to a crowbar.
    /// </summary>
    [Test]
    public async Task RadCollectorMakesPower()
    {
        await SpawnTarget("VgRadCollector");
        var collector = SEntMan.GetEntity(Target!.Value);
        await InteractUsing(Wrench);
        Assert.That(SEntMan.GetComponent<TransformComponent>(collector).Anchored);

        await InteractUsing("PlasmaTankFilled");
        var tank = SEntMan.GetComponent<Robust.Shared.Containers.ContainerManagerComponent>(collector)
            .Containers[VgRadCollectorComponent.TankSlot].ContainedEntities.Single();
        var plasma = SEntMan.GetComponent<Content.Shared.Atmos.Components.GasTankComponent>(tank).Air
            .GetMoles(Content.Shared.Atmos.Gas.Plasma);

        await InteractUsing(Wrench);
        Assert.That(SEntMan.GetComponent<TransformComponent>(collector).Anchored, "can't be unbolted with a tank in");

        await DeleteHeldEntity();
        await Interact();
        var comp = SEntMan.GetComponent<VgRadCollectorComponent>(collector);
        Assert.That(comp.Active);

        await Server.WaitPost(() => SEntMan.System<VgRadCollectorSystem>()
            .Pulse(SEntMan.System<SharedTransformSystem>().GetMapCoordinates(collector), 300, 15));
        Assert.That(comp.LastPower, Is.EqualTo(plasma * 300 * 3.5f).Within(1f));
        // One machine tick puts it on the wire.
        await RunSeconds(2);
        var supplier = SEntMan.GetComponent<Content.Server.Power.Components.PowerSupplierComponent>(collector);
        Assert.Multiple(() =>
        {
            Assert.That(comp.TotalLastCycle, Is.EqualTo(plasma * 300 * 3.5f).Within(1f));
            Assert.That(supplier.MaxSupply, Is.EqualTo(comp.TotalLastCycle));
            Assert.That(SEntMan.GetComponent<Content.Shared.Atmos.Components.GasTankComponent>(tank).Air
                .GetMoles(Content.Shared.Atmos.Gas.Plasma), Is.LessThan(plasma), "burns plasma");
        });

        await InteractUsing(Pry);
        Assert.That(SEntMan.GetComponent<Robust.Shared.Containers.ContainerManagerComponent>(collector)
            .Containers[VgRadCollectorComponent.TankSlot].ContainedEntities, Is.Empty);
        Assert.That(comp.Active, Is.False);
    }
}
