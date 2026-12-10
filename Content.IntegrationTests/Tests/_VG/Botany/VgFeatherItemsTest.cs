using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Construction;
using Content.Shared._VG.Construction;
using Content.Shared.Stacks;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 feather recipes (stack recipes): what feathers make, in their colour.</summary>
public sealed class VgFeatherItemsTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SixBrownFeathersMakeABrownCoat()
    {
        await AddAtmosphere();
        await PlaceInHands("VgFeatherBrown", 6);
        var stack = HandSys.GetActiveItem((ToServer(Player), Hands))!.Value;
        var recipe = ProtoMan.Index<VgStackRecipesPrototype>("VgFeatherBrown").Recipes.First(r => r.Title == "feather coat");
        await Server.WaitPost(() => SEntMan.System<VgStackRecipeSystem>()
            .Build((stack, SEntMan.GetComponent<StackComponent>(stack)), SPlayer, recipe, 1));
        await RunSeconds(6);
        await FindEntity("VgClothingOuterFeatherCoatBrown");
    }

    [Test]
    public void WhiteFeathersMakeOnlyWhiteThings()
    {
        var results = ProtoMan.Index<VgStackRecipesPrototype>("VgFeatherWhite").Recipes
            .Select(r => r.Result?.Id).Where(r => r != null).ToList();
        Assert.That(results, Does.Contain("VgFeatherQuillWhite"));
        Assert.That(results, Has.All.EndsWith("White"));
    }
}
