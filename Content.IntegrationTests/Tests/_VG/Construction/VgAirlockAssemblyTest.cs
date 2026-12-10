using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Construction;
using Content.Shared.Access.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's airlock assemblies by real clicks: wrenched down, wired, electronics, reinforced glass, and a screwdriver
///     makes a glass airlock with those electronics. Welded, its panel open and unpowered, a crowbar takes it back to a
///     wired window assembly with the electronics on the floor; a welder takes the glass out, then the assembly apart.
/// </summary>
public sealed class VgAirlockAssemblyTest : InteractionTest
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

    [Test]
    public async Task BuildAndRevert()
    {
        await AddAtmosphere();
        await SpawnTarget("VgAirlockAssembly");
        var assembly = SEntMan.GetEntity(Target!.Value);

        await InteractUsing(Cable);
        Assert.That(SEntMan.GetComponent<VgAirlockAssemblyComponent>(assembly).State, Is.Zero, "not wired loose");
        await InteractUsing(Wrench);
        Assert.That(SEntMan.GetComponent<TransformComponent>(assembly).Anchored);
        await InteractUsing(Cable);
        Assert.That(SEntMan.GetComponent<VgAirlockAssemblyComponent>(assembly).State, Is.EqualTo(1));
        await InteractUsing("DoorElectronics");
        Assert.That(SEntMan.GetComponent<VgAirlockAssemblyComponent>(assembly).State, Is.EqualTo(2));
        await InteractUsing(RGlass);
        Assert.That(SEntMan.GetComponent<VgAirlockAssemblyComponent>(assembly).Plating, Is.EqualTo("glass"));
        await InteractUsing(Screw);
        Assert.That(Count("VgAirlockAssembly"), Is.Zero);
        Assert.That(Count("VgAirlockGlass"), Is.EqualTo(1));

        var door = Only("VgAirlockGlass");
        var board = SEntMan.System<SharedContainerSystem>().GetContainer(door, "board");
        Assert.That(board.ContainedEntities, Has.Count.EqualTo(1), "the assembly's electronics, not a second set");
        Assert.That(SEntMan.HasComponent<AccessReaderComponent>(board.ContainedEntities[0]));

        // vg13: a crowbar does nothing to a working door but SS14's prying.
        Target = SEntMan.GetNetEntity(door);
        await InteractUsing(Weld);
        Assert.That(SEntMan.System<WeldableSystem>().IsWelded(door));
        await InteractUsing(Pry);
        Assert.That(Count("VgAirlockGlass"), Is.EqualTo(1), "not with the panel shut");
        await InteractUsing(Screw);
        await InteractUsing(Pry);
        Assert.That(Count("VgAirlockGlass"), Is.Zero);
        var reverted = Only("VgAirlockAssembly");
        var comp = SEntMan.GetComponent<VgAirlockAssemblyComponent>(reverted);
        Assert.That(comp.State, Is.EqualTo(1));
        Assert.That(comp.Plating, Is.EqualTo("glass"));
        Assert.That(Count("VgCircuitboardAirlock") + Count("DoorElectronics"), Is.EqualTo(1), "electronics on the floor");

        Target = SEntMan.GetNetEntity(reverted);
        await InteractUsing(Weld);
        Assert.That(comp.Plating, Is.Null);
        await InteractUsing(Cut);
        await InteractUsing(Wrench);
        await InteractUsing(Weld);
        Assert.That(Count("VgAirlockAssembly"), Is.Zero);
    }

    /// <summary>Two mineral sheets make a mineral airlock; a maintenance assembly takes no glass.</summary>
    [Test]
    public async Task MineralAndNoGlass()
    {
        await AddAtmosphere();
        await SpawnTarget("VgAirlockAssemblyMaintenance");
        var maint = SEntMan.GetEntity(Target!.Value);
        await InteractUsing(RGlass);
        Assert.That(SEntMan.GetComponent<VgAirlockAssemblyComponent>(maint).Plating, Is.Null);

        await SpawnTarget("VgAirlockAssembly");
        var assembly = SEntMan.GetEntity(Target!.Value);
        await InteractUsing(Wrench);
        await InteractUsing(Cable);
        await InteractUsing("DoorElectronics");
        await InteractUsing("Gold", 2);
        Assert.That(SEntMan.GetComponent<VgAirlockAssemblyComponent>(assembly).Plating, Is.EqualTo("Gold"));
        await InteractUsing(Screw);
        Assert.That(Count("VgAirlockGold"), Is.EqualTo(1));
    }
}
