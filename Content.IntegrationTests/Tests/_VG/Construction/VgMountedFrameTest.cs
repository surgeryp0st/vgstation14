using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.WallMount;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Construction;

/// <summary>
///     vg13's mountable frames by real clicks: a feather wreath used on the wall beside you hangs on it from your tile
///     and a crowbar pries it back off; an extinguisher cabinet frame makes an empty, open cabinet that a welder cuts
///     back to the frame, and a wrench takes the frame to metal.
/// </summary>
public sealed class VgMountedFrameTest : InteractionTest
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

    [Test]
    public async Task WreathAndCabinet()
    {
        await AddAtmosphere();
        await SpawnTarget("VgWall");
        var wall = Target;

        await InteractUsing("VgFeatherWreathBrown");
        Assert.That(Count("VgFeatherWreathBrown"), Is.Zero);
        Assert.That(Count("VgFeatherWreathMountedBrown"), Is.EqualTo(1));
        var wreath = Only("VgFeatherWreathMountedBrown");
        Assert.That(SEntMan.GetComponent<VgPixelOffsetComponent>(wreath).Pixels.Length(), Is.EqualTo(24f));

        await PlaceInHands("VgExtinguisherCabinetFrame");
        await Interact();
        Assert.That(Count("VgExtinguisherCabinetEmpty"), Is.Zero, "the wreath already hangs on that wall");

        Target = SEntMan.GetNetEntity(wreath);
        await InteractUsing(Pry);
        Assert.That(Count("VgFeatherWreathMountedBrown"), Is.Zero);
        Assert.That(Count("VgFeatherWreathBrown"), Is.EqualTo(1));

        Target = wall;
        await PlaceInHands("VgExtinguisherCabinetFrame");
        await Interact();
        Assert.That(Count("VgExtinguisherCabinetEmpty"), Is.EqualTo(1));

        Target = SEntMan.GetNetEntity(Only("VgExtinguisherCabinetEmpty"));
        await InteractUsing(Weld);
        Assert.That(Count("VgExtinguisherCabinetEmpty"), Is.Zero);
        Assert.That(Count("VgExtinguisherCabinetFrame"), Is.EqualTo(1));

        Target = SEntMan.GetNetEntity(Only("VgExtinguisherCabinetFrame"));
        await InteractUsing(Wrench);
        Assert.That(Count("VgExtinguisherCabinetFrame"), Is.Zero);
    }
}
