#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Construction;
using Content.Server._VG.Furniture;
using Content.Shared._VG.Furniture;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 coat rack (coatrack.dm): one coat and one hat from its lists; a hand takes the coat, then the hat.</summary>
public sealed class VgCoatRackTest : InteractionTest
{
    [Test]
    public async Task HangsCoatAndHat()
    {
        await SpawnTarget("VgCoatRack");
        var rack = SEntMan.GetEntity(Target!.Value);
        var sys = SEntMan.System<VgCoatRackSystem>();

        // A coat it doesn't take stays in hand.
        await InteractUsing("ClothingOuterVest");
        Assert.That(sys.Suit(rack), Is.Null);
        await DeleteHeldEntity();

        await InteractUsing("ClothingOuterCoatDetective");
        await InteractUsing("ClothingHeadHatFedoraBrown");
        Assert.That(sys.Suit(rack), Is.Not.Null);
        Assert.That(sys.Hat(rack), Is.Not.Null);
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.Null);

        // A second coat doesn't fit.
        await InteractUsing("ClothingOuterCoatLab");
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.Not.Null);
        await DeleteHeldEntity();

        // The coat comes off first, into the empty hand, then the hat.
        var suit = sys.Suit(rack);
        await Interact();
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.EqualTo(suit));
        Assert.That(sys.Suit(rack), Is.Null);
        Assert.That(sys.Hat(rack), Is.Not.Null);
        await DeleteHeldEntity();
        await Interact();
        Assert.That(sys.Hat(rack), Is.Null);
    }

    [Test]
    public async Task FullDropsItsClothesWhenDismantled()
    {
        await SpawnTarget("VgCoatRackFull");
        var rack = SEntMan.GetEntity(Target!.Value);
        var sys = SEntMan.System<VgCoatRackSystem>();
        EntityUid? suit = null, hat = null;
        await Server.WaitAssertion(() =>
        {
            suit = sys.Suit(rack);
            hat = sys.Hat(rack);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(suit!.Value).EntityPrototype!.ID, Is.EqualTo("ClothingOuterCoatDetective"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(hat!.Value).EntityPrototype!.ID, Is.EqualTo("ClothingHeadHatFedoraBrown"));
            SEntMan.System<VgWrenchDismantleSystem>().Dismantle((rack, SEntMan.GetComponent<VgWrenchDismantleComponent>(rack)));
        });
        await RunTicks(5);
        Assert.That(SEntMan.Deleted(rack), Is.True);
        Assert.That(SEntMan.Deleted(suit), Is.False);
        Assert.That(SEntMan.Deleted(hat), Is.False);
    }
}
