// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Wires;
using Content.Shared._VG.WallMount;
using Content.Server.Power.Components;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's air and fire alarm buildstages by real clicks: the frame on a wall, a board, five lengths of cable; then
///     wirecutters (the air alarm's only once every wire is cut), a crowbar and a wrench take it back to the frame.
/// </summary>
public sealed class VgWallBuildTest : InteractionTest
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

    [TestCase("VgFireAlarmFrame", "VgFireAlarmAssembly", "VgCircuitboardFireAlarm")]
    [TestCase("VgAirAlarmFrame", "VgAirAlarmAssembly", "VgCircuitboardAirAlarm")]
    public async Task BuildAndTakeApart(string frame, string assembly, string board)
    {
        await AddAtmosphere();
        await SpawnTarget("VgWall");

        await InteractUsing(frame);
        Assert.That(Count(assembly), Is.EqualTo(1));
        var alarm = Only(assembly);
        var build = SEntMan.GetComponent<VgWallBuildComponent>(alarm);
        Assert.That(build.Stage, Is.Zero);
        Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(alarm).PowerDisabled, Is.True);
        Target = SEntMan.GetNetEntity(alarm);

        await InteractUsing(Screw);
        Assert.That(SEntMan.GetComponent<WiresPanelComponent>(alarm).Open, Is.True, "the wires stay exposed");

        await InteractUsing(board);
        Assert.That(build.Stage, Is.EqualTo(1));
        await InteractUsing("VgCableCoil", 5);
        Assert.That(build.Stage, Is.EqualTo(2));
        Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(alarm).PowerDisabled, Is.False);

        if (build.CutSeconds <= 0)
        {
            await InteractUsing(Cut);
            Assert.That(build.Stage, Is.EqualTo(2), "wires still whole");
            await Server.WaitPost(() =>
            {
                foreach (var wire in SEntMan.GetComponent<WiresComponent>(alarm).WiresList)
                    wire.IsCut = true;
            });
        }

        await InteractUsing(Cut);
        Assert.That(build.Stage, Is.EqualTo(1));
        await InteractUsing(Pry);
        Assert.That(build.Stage, Is.Zero);
        Assert.That(Count(board), Is.EqualTo(1));
        await InteractUsing(Wrench);
        Assert.That(Count(assembly), Is.Zero);
        Assert.That(Count(frame), Is.EqualTo(1));
    }
}
