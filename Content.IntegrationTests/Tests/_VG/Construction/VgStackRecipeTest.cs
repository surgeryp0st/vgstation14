using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Construction;
using Content.Shared._VG.Construction;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's stack recipes: metal in hand makes wall girders on the user's tile after vg13's 5 s, using two sheets;
///     a second girder can't go on the same tile; rods come two to a sheet, five at a time.
/// </summary>
public sealed class VgStackRecipeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private VgStackRecipe Recipe(string title)
    {
        return ProtoMan.Index<VgStackRecipesPrototype>("Steel").Recipes.First(r => r.Title == title);
    }

    private int Count(string proto)
    {
        return SEntMan.AllEntities<MetaDataComponent>()
            .Count(e => e.Comp.EntityPrototype?.ID == proto && !SEntMan.IsQueuedForDeletion(e));
    }

    [Test]
    public async Task GirderAndRods()
    {
        await AddAtmosphere();
        await PlaceInHands(Steel, 20);
        var stack = HandSys.GetActiveItem((ToServer(Player), Hands))!.Value;
        var system = SEntMan.System<VgStackRecipeSystem>();

        await Server.WaitPost(() =>
            system.Build((stack, SEntMan.GetComponent<StackComponent>(stack)), SPlayer, Recipe("wall girders"), 1));
        await RunSeconds(6);
        Assert.That(Count("VgGirder"), Is.EqualTo(1), "a girder after 5 s");
        Assert.That(SEntMan.GetComponent<StackComponent>(stack).Count, Is.EqualTo(18));

        await Server.WaitPost(() =>
            system.Build((stack, SEntMan.GetComponent<StackComponent>(stack)), SPlayer, Recipe("wall girders"), 1));
        await RunSeconds(6);
        Assert.That(Count("VgGirder"), Is.EqualTo(1), "one per turf");
        Assert.That(SEntMan.GetComponent<StackComponent>(stack).Count, Is.EqualTo(18));

        await Server.WaitPost(() =>
            system.Build((stack, SEntMan.GetComponent<StackComponent>(stack)), SPlayer, Recipe("metal rod"), 5));
        await RunTicks(2);
        Assert.That(SEntMan.GetComponent<StackComponent>(stack).Count, Is.EqualTo(13), "five sheets");
        var rods = SEntMan.AllEntities<StackComponent>().Where(s => s.Comp.StackTypeId == "MetalRod").Sum(s => s.Comp.Count);
        Assert.That(rods, Is.EqualTo(10), "two rods a sheet");
    }
}
