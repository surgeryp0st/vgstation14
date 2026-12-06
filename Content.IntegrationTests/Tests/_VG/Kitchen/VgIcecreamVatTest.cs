using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 icecreamvat.dm (VgIcecreamVatSystem).</summary>
public sealed class VgIcecreamVatTest : InteractionTest
{
    [Test]
    public async Task MakesIceCream()
    {
        await SpawnTarget("VgIcecreamVat");
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgIcecreamVatComponent>(uid);
        var sys = SEntMan.System<VgIcecreamVatSystem>();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();

        Assert.That(solutions.TryGetSolution(uid, "vat", out _, out var vat));
        Assert.That(vat!.Volume.Float(), Is.EqualTo(6 * 51f));
        Assert.That(vat.GetTotalPrototypeQuantity("Cream").Float(), Is.EqualTo(51f));

        await Server.WaitPost(() =>
        {
            sys.Act((uid, comp), VgIcecreamVatAction.Cream, null, 0, null);
            sys.Act((uid, comp), VgIcecreamVatAction.Ice, null, 0, null);
            sys.Act((uid, comp), VgIcecreamVatAction.Cone, null, 0, null);
        });
        await RunTicks(1);

        var cone = SEntMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityPrototype?.ID == "VgFoodIcecreamIcecreamcone").Owner;
        var name = SEntMan.GetComponent<MetaDataComponent>(cone).EntityName;
        Assert.That(name, Does.EndWith("ice cream cone"));
        Assert.That(solutions.TryGetSolution(cone, "food", out _, out var food));
        // The 5 cream and 5 ice went in (and may have reacted with its sugar).
        Assert.That(food!.Volume.Float(), Is.GreaterThan(12f));
        Assert.That(vat.GetTotalPrototypeQuantity("Nutriment").Float(), Is.EqualTo(46f));
        Assert.That(solutions.TryGetSolution(uid, "to_add", out _, out var toAdd));
        Assert.That(toAdd!.Volume.Float(), Is.EqualTo(0f));

        // Sprinkles once.
        await Server.WaitPost(() =>
        {
            Assert.That(sys.AddSprinkles((uid, comp), cone, null));
            Assert.That(sys.AddSprinkles((uid, comp), cone, null), Is.False);
        });
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(cone).EntityName, Does.EndWith("with sprinkles"));
        Assert.That(SEntMan.HasComponent<VgIcecreamComponent>(cone));
    }
}
