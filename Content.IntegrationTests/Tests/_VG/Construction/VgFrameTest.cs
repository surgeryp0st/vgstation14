using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Construction.Components;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Machines;
using Content.Shared.Construction.Components;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's machine and computer frames by real clicks: a machine frame takes cables, a board and the board's parts,
///     and a screwdriver makes the machine with them; its hatch open, a crowbar takes it back to a wired frame with
///     the board and parts on the floor. A computer frame is wrenched down, takes a board, is screwed, wired and
///     glazed, and a screwdriver connects the monitor; a screwdriver on the computer gives the frame back.
/// </summary>
public sealed class VgFrameTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private int Count(string proto)
    {
        return SEntMan.AllEntities<MetaDataComponent>()
            .Count(e => e.Comp.EntityPrototype?.ID == proto && !SEntMan.IsQueuedForDeletion(e));
    }

    private EntityUid Only(string proto)
    {
        return SEntMan.AllEntities<MetaDataComponent>()
            .First(e => e.Comp.EntityPrototype?.ID == proto && !SEntMan.IsQueuedForDeletion(e)).Owner;
    }

    private bool OnFloor(string proto)
    {
        var containers = SEntMan.System<SharedContainerSystem>();
        return SEntMan.AllEntities<MetaDataComponent>().Any(e =>
            e.Comp.EntityPrototype?.ID == proto && !SEntMan.IsQueuedForDeletion(e) && !containers.IsEntityInContainer(e));
    }

    [Test]
    public async Task MachineFrame()
    {
        await AddAtmosphere();
        await SpawnTarget("VgMachineFrame");
        var frame = SEntMan.GetEntity(Target!.Value);

        await InteractUsing(Cable, 5);
        Assert.That(SEntMan.GetComponent<VgMachineFrameComponent>(frame).State, Is.EqualTo(2), "wired");

        await InteractUsing("VgIsolationCentrifugeMachineCircuitboard");
        Assert.That(SEntMan.GetComponent<VgMachineFrameComponent>(frame).State, Is.EqualTo(3), "board in");

        await InteractUsing(Screw);
        Assert.That(Count("VgIsolationCentrifuge"), Is.Zero, "not without its parts");

        await InteractUsing(Glass, 5);
        await InteractUsing(Cable, 5);
        await InteractUsing("VgManipulator");
        await InteractUsing("VgManipulator");
        await InteractUsing(Screw);
        Assert.That(Count("VgMachineFrame"), Is.Zero);
        Assert.That(Count("VgIsolationCentrifuge"), Is.EqualTo(1));

        var machine = Only("VgIsolationCentrifuge");
        var comp = SEntMan.GetComponent<MachineComponent>(machine);
        Assert.That(comp.BoardContainer.ContainedEntities, Has.Count.EqualTo(1));
        Assert.That(comp.PartContainer.ContainedEntities.Count(e => SEntMan.HasComponent<VgStockPartComponent>(e)), Is.EqualTo(2),
            "the frame's two manipulators");
        Assert.That(comp.PartContainer.ContainedEntities.Where(e => SEntMan.HasComponent<StackComponent>(e))
            .Sum(e => SEntMan.GetComponent<StackComponent>(e).Count), Is.EqualTo(2), "one glass, one cable");

        // vg13: the hatch, then a crowbar for 4 s.
        Target = SEntMan.GetNetEntity(machine);
        await InteractUsing(Pry);
        Assert.That(Count("VgIsolationCentrifuge"), Is.EqualTo(1), "not with the hatch shut");
        await InteractUsing(Screw);
        await InteractUsing(Pry);
        Assert.That(Count("VgIsolationCentrifuge"), Is.Zero);
        Assert.That(SEntMan.GetComponent<VgMachineFrameComponent>(Only("VgMachineFrame")).State, Is.EqualTo(2));
        Assert.That(OnFloor("VgIsolationCentrifugeMachineCircuitboard"));
        Assert.That(OnFloor("VgManipulator"));

        // Back to sheets.
        Target = SEntMan.GetNetEntity(Only("VgMachineFrame"));
        await InteractUsing(Cut);
        await InteractUsing(Wrench);
        Assert.That(Count("VgMachineFrame"), Is.Zero);
    }

    [Test]
    public async Task ComputerFrame()
    {
        await AddAtmosphere();
        await SpawnTarget("VgComputerFrame");
        var frame = SEntMan.GetEntity(Target!.Value);

        await InteractUsing("VgCloningConsoleComputerCircuitboard");
        Assert.That(SEntMan.GetComponent<VgComputerFrameComponent>(frame).State, Is.Zero, "loose frames take no board");

        await InteractUsing(Wrench);
        Assert.That(SEntMan.GetComponent<TransformComponent>(frame).Anchored);
        await InteractUsing("VgIsolationCentrifugeMachineCircuitboard");
        Assert.That(OnFloor("VgIsolationCentrifugeMachineCircuitboard") ||
                    SEntMan.System<SharedContainerSystem>().IsEntityInContainer(Only("VgIsolationCentrifugeMachineCircuitboard")),
            "a machine board doesn't go in");
        await InteractUsing("VgCloningConsoleComputerCircuitboard");
        await InteractUsing(Screw);
        await InteractUsing(Cable, 5);
        await InteractUsing(Glass, 2);
        Assert.That(SEntMan.GetComponent<VgComputerFrameComponent>(frame).State, Is.EqualTo(4));
        await InteractUsing(Screw);
        Assert.That(Count("VgComputerFrame"), Is.Zero);
        Assert.That(Count("VgCloningConsole"), Is.EqualTo(1));

        var computer = Only("VgCloningConsole");
        var boards = SEntMan.System<SharedContainerSystem>().GetContainer(computer, "board");
        Assert.That(boards.ContainedEntities, Has.Count.EqualTo(1));
        Assert.That(SEntMan.HasComponent<ComputerBoardComponent>(boards.ContainedEntities[0]));

        Target = SEntMan.GetNetEntity(computer);
        await InteractUsing(Screw);
        Assert.That(Count("VgCloningConsole"), Is.Zero);
        Assert.That(SEntMan.GetComponent<VgComputerFrameComponent>(Only("VgComputerFrame")).State, Is.EqualTo(4),
            "the monitor disconnected, glass and all");
    }

    /// <summary>A wrecked machine leaves vg13's wired frame with its board and parts, not SS14's graph frame.</summary>
    [Test]
    public async Task WreckedMachine()
    {
        await AddAtmosphere();
        await SpawnTarget("VgIsolationCentrifuge");
        var machine = SEntMan.GetEntity(Target!.Value);
        await Server.WaitPost(() =>
        {
            var damage = new Content.Shared.Damage.DamageSpecifier(ProtoMan.Index<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Brute"), 200);
            SEntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().TryChangeDamage(machine, damage, true);
        });
        await RunTicks(5);
        Assert.That(Count("VgIsolationCentrifuge"), Is.Zero);
        Assert.That(Count("VgMachineFrame"), Is.EqualTo(1));
        Assert.That(OnFloor("VgIsolationCentrifugeMachineCircuitboard"));
    }
}
