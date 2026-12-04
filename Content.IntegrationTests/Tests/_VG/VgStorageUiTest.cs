#nullable enable
using System.Linq;
using Content.Client._VG.UserInterface.Hud;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Input;
using Content.Shared.Storage;
using Content.Shared.Timing.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's storage row: clicking the boxes and items, and bags inside bags.</summary>
[TestFixture]
public sealed class VgStorageUiTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private VgStorageUIController Ui => Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>()
        .GetUIController<VgStorageUIController>();

    private VgStorageUIController.VgStorageItem ItemControl(NetEntity item)
    {
        var uid = CEntMan.GetEntity(item);
        var control = Ui.Controls.OfType<VgStorageUIController.VgStorageItem>().FirstOrDefault(c => c.Item == uid);
        Assert.That(control, Is.Not.Null, "the item is shown in the row");
        return control!;
    }

    private VgScreenButton FirstBox() => Ui.Controls.OfType<VgScreenButton>().First();

    private EntityUid? Holder(NetEntity item)
    {
        return Server.System<SharedContainerSystem>().TryGetContainingContainer((ToServer(item), null), out var container)
            ? container.Owner
            : null;
    }

    [Test]
    public async Task TakeOutOfABagAfterABagInsideIt([Values] bool worn)
    {
        await SpawnTarget("ClothingBackpack");
        var backpack = Target!.Value;
        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<UseDelayComponent>(STarget!.Value);
            if (worn)
                Assert.That(Server.System<Content.Shared.Inventory.InventorySystem>().TryEquip(SPlayer, STarget!.Value, "back", true, true));
        });
        await RunTicks(5);

        // Open the backpack and put a box in it.
        await Activate();
        Assert.That(Ui.OpenStorage?.Owner, Is.EqualTo(CEntMan.GetEntity(backpack)));
        var box = await PlaceInHands("BoxCardboard");
        await Server.WaitPost(() => Server.System<SharedContainerSystem>()
            .CleanContainer(SEntMan.GetComponent<StorageComponent>(ToServer(box)).Container));
        await RunTicks(2);
        await ClickControl(FirstBox());
        await RunTicks(10);
        Assert.That(Holder(box), Is.EqualTo(ToServer(backpack)));

        // E on the box opens it.
        await ClickControl(ItemControl(box), ContentKeyFunctions.ActivateItemInWorld);
        await RunTicks(10);
        Assert.That(Ui.OpenStorage?.Owner, Is.EqualTo(CEntMan.GetEntity(box)), "the box opens");

        // A crowbar into the box and out again.
        var crowbar = await PlaceInHands("Crowbar");
        await RunTicks(5);
        await ClickControl(FirstBox());
        await RunTicks(10);
        Assert.That(Holder(crowbar), Is.EqualTo(ToServer(box)));
        await ClickControl(ItemControl(crowbar), EngineKeyFunctions.UIClick);
        await RunTicks(10);
        Assert.That(Holder(crowbar), Is.EqualTo(SPlayer), "taken out of the box");

        // Close the box: back to the backpack. Put the crowbar in it, then take it out.
        await Client.WaitPost(() => Ui.OpenStorage!.Close());
        await RunTicks(10);
        Assert.That(Ui.OpenStorage?.Owner, Is.EqualTo(CEntMan.GetEntity(backpack)), "back to the backpack");
        await ClickControl(FirstBox());
        await RunTicks(10);
        Assert.That(Holder(crowbar), Is.EqualTo(ToServer(backpack)));
        await ClickControl(ItemControl(crowbar), EngineKeyFunctions.UIClick);
        await RunTicks(10);
        Assert.That(Holder(crowbar), Is.EqualTo(SPlayer), "taken out of the backpack");
    }
}
