// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Nodes;
using Content.Shared._VG.Power;
using Content.Shared.NodeContainer;
using Content.Shared.Power.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Power;

/// <summary>
///     vg13's APC by real clicks: a frame on the wall makes an open, empty APC; a board, ten lengths of cable, a
///     screwdriver and a cell make it work, a crowbar closes it; then it comes apart again in the reverse order, down
///     to the frame. Mapped APCs start with a cell and a terminal.
/// </summary>
public sealed class VgApcBuildTest : InteractionTest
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

    private bool InputEnabled(EntityUid apc)
    {
        return SEntMan.GetComponent<NodeContainerComponent>(apc).Nodes["input"] is CableDeviceNode { Enabled: true };
    }

    [Test]
    public async Task BuildAndTakeApart()
    {
        await AddAtmosphere();
        await SpawnTarget("VgWall");

        await InteractUsing("VgApcFrame");
        Assert.That(Count("VgAPCConstructed"), Is.EqualTo(1));
        var apc = Only("VgAPCConstructed");
        var build = SEntMan.GetComponent<VgApcBuildComponent>(apc);
        Assert.That((build.Cover, build.Electronics, build.Terminal), Is.EqualTo((1, 0, (EntityUid?) null)));
        Assert.That(InputEnabled(apc), Is.False, "no terminal, no power");
        Target = SEntMan.GetNetEntity(apc);

        await InteractUsing("VgCircuitboardPowerControl");
        Assert.That(build.Electronics, Is.EqualTo(1));

        await InteractUsing("VgCableCoil", 10);
        Assert.That(build.Terminal, Is.Not.Null);
        Assert.That(InputEnabled(apc), Is.True);

        await InteractUsing(Screw);
        Assert.That(build.Electronics, Is.EqualTo(2));

        await InteractUsing("VgCell");
        var cells = SEntMan.System<SharedContainerSystem>().GetContainer(apc, "cell");
        Assert.That(cells.ContainedEntities, Has.Count.EqualTo(1));
        Assert.That(SEntMan.GetComponent<BatteryComponent>(apc).MaxCharge, Is.EqualTo(500000f).Within(10f), "a 1000 unit cell");

        await InteractUsing(Pry);
        Assert.That(build.Cover, Is.Zero);
        await InteractUsing(Pry);
        Assert.That(build.Cover, Is.Zero, "the cover is locked");

        await Server.WaitPost(() => build.CoverLocked = false);
        await InteractUsing(Pry);
        Assert.That(build.Cover, Is.EqualTo(1));

        await Activate();
        Assert.That(cells.ContainedEntities, Is.Empty);
        Assert.That(SEntMan.GetComponent<BatteryComponent>(apc).MaxCharge, Is.EqualTo(1f));

        await InteractUsing(Screw);
        Assert.That(build.Electronics, Is.EqualTo(1));
        await InteractUsing(Cut);
        Assert.That(build.Terminal, Is.Null);
        Assert.That(Count("VgApcTerminal"), Is.Zero);
        await InteractUsing(Pry);
        Assert.That(build.Electronics, Is.Zero);
        await InteractUsing(Weld);
        Assert.That(Count("VgAPCConstructed"), Is.Zero);
        Assert.That(Count("VgApcFrame"), Is.EqualTo(1));
    }

    [Test]
    public async Task MappedApc()
    {
        await SpawnTarget("VgAPC");
        var apc = SEntMan.GetEntity(Target!.Value);
        var build = SEntMan.GetComponent<VgApcBuildComponent>(apc);
        Assert.That(build.Terminal, Is.Not.Null);
        Assert.That(InputEnabled(apc), Is.True);
        Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(apc, "cell").ContainedEntities, Has.Count.EqualTo(1));
        var battery = SEntMan.GetComponent<BatteryComponent>(apc);
        Assert.That(battery.MaxCharge, Is.EqualTo(1250000f).Within(10f));
    }
}
