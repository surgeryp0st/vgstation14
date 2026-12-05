using Content.IntegrationTests.Tests.Interaction;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 feather recipes: what feathers make, in their colour.</summary>
public sealed class VgFeatherItemsTest : InteractionTest
{
    [Test]
    public async Task SixBrownFeathersMakeABrownCoat()
    {
        await PlaceInHands("VgFeatherBrown", 6);
        await CraftItem("VgClothingOuterFeatherCoatBrown");
        await FindEntity("VgClothingOuterFeatherCoatBrown");
    }

    [Test]
    public async Task WhiteFeathersWontMakeABrownQuill()
    {
        await PlaceInHands("VgFeatherWhite", 1);
        await CraftItem("VgFeatherQuillBrown", shouldSucceed: false);
        await CraftItem("VgFeatherQuillWhite");
        await FindEntity("VgFeatherQuillWhite");
    }
}
