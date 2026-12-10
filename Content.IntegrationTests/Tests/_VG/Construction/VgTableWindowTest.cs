using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Construction;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's tables, racks, grilles and windows by real clicks: parts make a table, a wrench takes it back to
///     parts and the parts to sheets; four rods make reinforced parts, whose table needs welding weak first; rods
///     make a grille that wirecutters cut back; a reinforced window comes out of its frame and welds into sheets.
/// </summary>
public sealed class VgTableWindowTest : InteractionTest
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

    private int Loose(string stack)
    {
        var containers = SEntMan.System<SharedContainerSystem>();
        return SEntMan.AllEntities<StackComponent>()
            .Where(s => s.Comp.StackTypeId == stack && !SEntMan.IsQueuedForDeletion(s) && !containers.IsEntityInContainer(s))
            .Sum(s => s.Comp.Count);
    }

    [Test]
    public async Task Tables()
    {
        await AddAtmosphere();
        await PlaceInHands("VgTableParts");
        await UseInHand();
        Assert.That(Count("VgTable"), Is.EqualTo(1));
        Target = SEntMan.GetNetEntity(Only("VgTable"));
        await InteractUsing(Wrench);
        Assert.That(Count("VgTable"), Is.Zero);
        Target = SEntMan.GetNetEntity(Only("VgTableParts"));
        await InteractUsing(Rod, 4);
        Assert.That(Count("VgTableParts"), Is.Zero);
        Assert.That(Count("VgTablePartsReinforced"), Is.EqualTo(1));

        // vg13 leaves the new parts at the user's feet.
        await Pickup(SEntMan.GetNetEntity(Only("VgTablePartsReinforced")));
        await UseInHand();
        Target = SEntMan.GetNetEntity(Only("VgTableReinforced"));
        await InteractUsing(Wrench);
        Assert.That(Count("VgTableReinforced"), Is.EqualTo(1), "a strong reinforced table can't be taken apart");
        await InteractUsing(Weld);
        Assert.That(SEntMan.GetComponent<VgTableComponent>(STarget!.Value).Weakened, Is.True);
        await InteractUsing(Wrench);
        Assert.That(Count("VgTableReinforced"), Is.Zero);
        Target = SEntMan.GetNetEntity(Only("VgTablePartsReinforced"));
        await InteractUsing(Wrench);
        Assert.That(Count("VgTablePartsReinforced"), Is.Zero);
        Assert.That(Loose("Steel"), Is.EqualTo(2));
        Assert.That(Loose("MetalRod"), Is.EqualTo(1));
    }

    [Test]
    public async Task GrilleAndWindow()
    {
        await AddAtmosphere();
        await PlaceInHands(Rod, 4);
        await UseInHand();
        await RunSeconds(2);
        Assert.That(Count("VgGrille"), Is.EqualTo(1));
        Target = SEntMan.GetNetEntity(Only("VgGrille"));
        await InteractUsing(Cut);
        Assert.That(Count("VgGrille"), Is.Zero);

        await SpawnTarget("VgWindowReinforcedDirectional");
        var window = () => SEntMan.GetComponent<VgWindowComponent>(STarget!.Value);
        Assert.That(window().DState, Is.EqualTo(3));
        await InteractUsing(Screw);
        await InteractUsing(Pry);
        await InteractUsing(Screw);
        Assert.That(window().DState, Is.EqualTo(0));
        Assert.That(SEntMan.GetComponent<TransformComponent>(STarget!.Value).Anchored, Is.False);
        await InteractUsing(Weld);
        Assert.That(Count("VgWindowReinforcedDirectional"), Is.Zero);
        Assert.That(Loose("ReinforcedGlass"), Is.EqualTo(1));
    }
}
