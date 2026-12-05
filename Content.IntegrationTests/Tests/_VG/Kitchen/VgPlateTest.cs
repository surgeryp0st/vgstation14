using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 plates (VgPlateSystem).</summary>
public sealed class VgPlateTest : InteractionTest
{
    private string NameOf(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityName;

    [Test]
    public async Task StackAndServe()
    {
        await SpawnTarget("VgTrashPlateCleanStack");
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgPlateComponent>(uid);
        var sys = SEntMan.System<VgPlateSystem>();
        Assert.That(sys.Count((uid, comp)), Is.EqualTo(10));
        Assert.That(NameOf(uid), Is.EqualTo("plates"));
        Assert.That(comp.Stacked, Has.Count.EqualTo(9));

        // A full stack won't take another.
        await InteractUsing("VgTrashPlate");
        Assert.That(sys.Count((uid, comp)), Is.EqualTo(10));

        // Food on a stack takes the top plate and goes in your hands.
        await InteractUsing("VgFoodCheesewedge");
        await RunTicks(1);
        Assert.That(sys.Count((uid, comp)), Is.EqualTo(9));
        var dish = SEntMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityPrototype?.ID == "VgFoodCustomizableFullycustom").Owner;
        Assert.That(NameOf(dish), Is.EqualTo("cheese wedge"));
        Assert.That(SEntMan.Deleted(uid), Is.False);

        // The top plate comes off.
        EntityUid? top = null;
        await Server.WaitPost(() => top = sys.TakeTop((uid, comp), null));
        Assert.That(top, Is.Not.Null);
        Assert.That(sys.Count((uid, comp)), Is.EqualTo(8));
        Assert.That(SEntMan.GetComponent<VgPlateComponent>(top!.Value).Clean);
    }

    [Test]
    public async Task SoapCleans()
    {
        await SpawnTarget("VgTrashPlate");
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgPlateComponent>(uid);
        Assert.That(comp.Clean, Is.False);
        await InteractUsing("Soap");
        Assert.That(comp.Clean);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(uid).EntityDescription, Is.EqualTo("Clean enough to eat on, probably."));

        // The SS14 plates are vg13's clean plates.
        await Server.WaitPost(() =>
        {
            var plate = SEntMan.SpawnEntity("FoodPlate", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.GetComponent<VgPlateComponent>(plate).Clean);
        });
    }

    [Test]
    public async Task SpaceCleanerCleans()
    {
        await SpawnTarget("VgTrashPlate");
        var uid = STarget!.Value;
        var comp = SEntMan.GetComponent<VgPlateComponent>(uid);
        Assert.That(comp.Clean, Is.False);
        await Server.WaitPost(() => SEntMan.System<Content.Shared.Chemistry.ReactiveSystem>().ReactionEntity(uid,
            Content.Shared.Chemistry.ReactionMethod.Touch,
            new Content.Shared.Chemistry.Reagent.ReagentQuantity("SpaceCleaner", Content.Shared.FixedPoint.FixedPoint2.New(5))));
        Assert.That(comp.Clean);
    }
}
