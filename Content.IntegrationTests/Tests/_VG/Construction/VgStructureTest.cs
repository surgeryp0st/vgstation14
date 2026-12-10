using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Construction;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's girders and walls by real clicks: two sheets on a girder make a wall, a welder slices it back to the
///     girder and two sheets; rods, a screwdriver and plasteel make a reinforced wall at d_state 4, plasteel finishes
///     it, and the tools take it down step by step to a reinforced girder and one plasteel sheet.
/// </summary>
public sealed class VgStructureTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private EntityUid Only(string proto)
    {
        var found = SEntMan.AllEntities<MetaDataComponent>()
            .Where(e => e.Comp.EntityPrototype?.ID == proto && !SEntMan.IsQueuedForDeletion(e))
            .Select(e => e.Owner).ToList();
        Assert.That(found, Has.Count.EqualTo(1), $"one {proto}");
        return found[0];
    }

    private int Sheets(string stack)
    {
        return SEntMan.AllEntities<StackComponent>()
            .Where(s => s.Comp.StackTypeId == stack && !SEntMan.IsQueuedForDeletion(s) &&
                        !SEntMan.System<SharedContainerSystem>().IsEntityInContainer(s))
            .Sum(s => s.Comp.Count);
    }

    private void Retarget(EntityUid uid)
    {
        Target = SEntMan.GetNetEntity(uid);
    }

    private int DState => SEntMan.GetComponent<VgWallComponent>(STarget!.Value).DState;

    [Test]
    public async Task PlainWall()
    {
        await AddAtmosphere();
        await SpawnTarget("VgGirder");
        await InteractUsing(Steel, 2);
        Retarget(Only("VgWall"));
        Assert.That(SEntMan.Deleted(SEntMan.GetEntity(Target)), Is.False);

        await InteractUsing(Weld);
        Retarget(Only("VgGirder"));
        Assert.That(Sheets("Steel"), Is.EqualTo(2), "two sheets back");

        // Wrench takes the girder apart.
        await InteractUsing(Wrench);
        Assert.That(SEntMan.AllEntities<VgGirderComponent>().Count(g => !SEntMan.IsQueuedForDeletion(g)), Is.Zero);
        Assert.That(Sheets("Steel"), Is.EqualTo(4));
    }

    [Test]
    public async Task ReinforcedWall()
    {
        await AddAtmosphere();
        await SpawnTarget("VgGirder");
        await InteractUsing(Rod, 2);
        Assert.That(SEntMan.GetComponent<VgGirderComponent>(STarget!.Value).State, Is.EqualTo(1));
        await InteractUsing(Screw);
        Assert.That(SEntMan.GetComponent<VgGirderComponent>(STarget!.Value).State, Is.EqualTo(2));
        await InteractUsing("Plasteel", 1);
        Retarget(Only("VgWallReinforced"));
        Assert.That(DState, Is.EqualTo(4), "the girder's plasteel is the inner cover");
        await InteractUsing("Plasteel", 1);
        Assert.That(DState, Is.EqualTo(0));

        await InteractUsing(Cut);
        Assert.That(DState, Is.EqualTo(1));
        await InteractUsing(Screw);
        Assert.That(DState, Is.EqualTo(2));
        await InteractUsing(Weld);
        Assert.That(DState, Is.EqualTo(3));
        await InteractUsing(Pry);
        Assert.That(DState, Is.EqualTo(4));
        Assert.That(Sheets("Plasteel"), Is.EqualTo(1), "the outer cover");
        await InteractUsing(Wrench);
        Assert.That(DState, Is.EqualTo(5));
        await InteractUsing(Wrench);
        Assert.That(DState, Is.EqualTo(4), "a wrench tightens them again");
        await InteractUsing(Wrench);
        await InteractUsing(Weld);
        Assert.That(DState, Is.EqualTo(6));
        await InteractUsing(Pry);
        var girder = Only("VgGirderReinforced");
        Assert.That(SEntMan.GetComponent<VgGirderComponent>(girder).State, Is.EqualTo(2));
        Assert.That(Sheets("Plasteel"), Is.EqualTo(2));
    }
}
