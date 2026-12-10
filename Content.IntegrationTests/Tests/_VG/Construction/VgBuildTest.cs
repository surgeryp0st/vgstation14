using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Robotics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's staged builds, on the Ripley: its parts go on the chassis in any order, then every stage's step forward
///     by real clicks with the tools, sheets, cable and boards vg13 asks for; a step back gives back what the step it
///     undoes took; a stack short of the amount goes in and the step waits for the rest; the last step makes the
///     exosuit.
/// </summary>
public sealed class VgBuildTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private static readonly Dictionary<string, string> Tools = new()
    {
        ["Anchoring"] = Wrench, ["Screwing"] = Screw, ["Prying"] = Pry, ["Cutting"] = Cut, ["Welding"] = Weld,
    };

    private VgBuildComponent Build => SEntMan.GetComponent<VgBuildComponent>(STarget!.Value);

    private async Task Do(VgBuildStep step)
    {
        if (step.Tool is { } tool)
            await InteractUsing(Tools[tool]);
        else if (step.Stack is { } stack)
            await InteractUsing(stack.Id, step.Amount);
        else
            await InteractUsing(step.Item!.Value.Id, step.Amount);
    }

    private int Count(string proto)
    {
        return SEntMan.AllEntities<MetaDataComponent>()
            .Count(e => e.Comp.EntityPrototype?.ID == proto && !SEntMan.IsQueuedForDeletion(e));
    }

    [Test]
    public async Task BuildRipley()
    {
        await AddAtmosphere();
        await SpawnTarget("VgMechaChassisRipley");
        var proto = ProtoMan.Index<VgBuildPrototype>("VgMechaChassisRipley");
        Assert.That(proto.Parts, Has.Count.EqualTo(5));

        // The parts, last first: any order goes.
        foreach (var part in Enumerable.Reverse(proto.Parts))
            await InteractUsing(part.Id.Id);
        Assert.That(Build.Parts, Has.Count.EqualTo(5));
        await Server.WaitAssertion(() =>
        {
            var appearance = SEntMan.System<SharedAppearanceSystem>();
            Assert.That(appearance.TryGetData<string>(STarget!.Value, VgBuildVisuals.State, out var state) ? state : null,
                Is.EqualTo("ripley0"));
        });

        for (var s = 0; s < proto.Stages.Count; s++)
        {
            Assert.That(Build.Stage, Is.EqualTo(s));
            var next = proto.Stages[s].Next!;

            // Cable a bit at a time: four of ten, then the rest.
            if (next.Stack == "Cable")
            {
                await InteractUsing(next.Stack.Value.Id, 4);
                Assert.That(Build.Stage, Is.EqualTo(s), "four lengths aren't enough");
                Assert.That(Build.Progress, Is.EqualTo(4));
                await InteractUsing(next.Stack.Value.Id, next.Amount - 4);
                continue;
            }

            await Do(next);

            // Prying the central control module back out gives it back; then it goes in again.
            if (next.Item is { } board && board == "VgCircuitboardMechaRipleyMain")
            {
                Assert.That(Count(board), Is.Zero, "the board went in");
                await Do(proto.Stages[s + 1].Back!);
                Assert.That(Build.Stage, Is.EqualTo(s), "a step back");
                Assert.That(Count(board), Is.EqualTo(1), "the board comes back out");
                await Server.WaitPost(() => SEntMan.DeleteEntity(SEntMan.AllEntities<MetaDataComponent>()
                    .First(e => e.Comp.EntityPrototype?.ID == board).Owner));
                await Do(next);
            }
        }

        await RunTicks(2);
        Assert.That(SEntMan.Deleted(STarget!.Value) || SEntMan.IsQueuedForDeletion(STarget.Value), "the frame is gone");
        Assert.That(Count("VgMechWorkingRipley"), Is.EqualTo(1), "a Ripley stands where it was built");
    }
}
