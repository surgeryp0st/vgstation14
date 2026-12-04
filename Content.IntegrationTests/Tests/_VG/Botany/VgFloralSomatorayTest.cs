using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Nutrition;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 floral_somatoray.dm (VgFloralSomatoraySystem).</summary>
public sealed class VgFloralSomatorayTest : InteractionTest
{
    [Test]
    public async Task CyclesGeneGroups()
    {
        var ray = SEntMan.GetEntity(await PlaceInHands("VgFloralSomatoray"));
        var comp = SEntMan.GetComponent<VgFloralSomatorayComponent>(ray);
        Assert.That(comp.Mode, Is.EqualTo(VgPlantGene.Phytochemistry));
        await UseInHand();
        Assert.That(comp.Mode, Is.EqualTo(VgPlantGene.Morphology));
        for (var i = 0; i < 7; i++)
            await UseInHand();
        Assert.That(comp.Mode, Is.EqualTo(VgPlantGene.Phytochemistry), "wraps around after the eighth");
    }

    [Test]
    public async Task NourishesPlantPeople()
    {
        await SpawnTarget("MobDiona");
        var diona = SEntMan.GetEntity(Target!.Value);
        var nutrition = SEntMan.System<VgNutritionSystem>();
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<VgNutritionComponent>(diona);
            comp.Nutrition = 100;
        });

        await InteractUsing("VgFloralSomatoray");
        Assert.That(nutrition.GetNutrition(diona), Is.GreaterThanOrEqualTo(129f).And.LessThanOrEqualTo(130f));
    }
}
