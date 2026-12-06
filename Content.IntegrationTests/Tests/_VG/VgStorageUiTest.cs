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

    /// <summary>
    ///     E on a toolbox on the floor while another one you hold is open: the floor one opens in its place (vg13 shows
    ///     one storage at a time). It used to close both.
    /// </summary>
    [Test]
    public async Task OpeningASecondToolboxSwapsToIt()
    {
        var held = await PlaceInHands("ToolboxMechanical");
        await SpawnTarget("ToolboxMechanical");
        var floor = Target!.Value;
        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<UseDelayComponent>(ToServer(held));
            SEntMan.RemoveComponent<UseDelayComponent>(STarget!.Value);
        });
        await RunTicks(5);

        await PressKey(ContentKeyFunctions.ActivateItemInWorld, cursorEntity: held);
        await RunTicks(10);
        Assert.That(Ui.OpenStorage?.Owner, Is.EqualTo(CEntMan.GetEntity(held)), "the held toolbox opened");

        await PressKey(ContentKeyFunctions.ActivateItemInWorld, cursorEntity: floor);
        await RunTicks(20);
        await Server.WaitAssertion(() =>
        {
            var uis = Server.System<SharedUserInterfaceSystem>();
            Assert.That(uis.IsUiOpen(ToServer(floor), StorageComponent.StorageUiKey.Key, SPlayer), "the floor toolbox is open on the server");
            Assert.That(uis.IsUiOpen(ToServer(held), StorageComponent.StorageUiKey.Key, SPlayer), Is.False, "the held one closed");
        });
        Assert.That(Ui.OpenStorage?.Owner, Is.EqualTo(CEntMan.GetEntity(floor)), "and it's shown");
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

    [Test]
    public async Task NumberedContentsAndTheXtraBox()
    {
        // An ore bag shows ore of one kind in one box, with how much.
        await SpawnTarget("OreBag");
        var bag = Target!.Value;
        await Server.WaitPost(() => SEntMan.RemoveComponent<UseDelayComponent>(STarget!.Value));
        await Server.WaitPost(() =>
        {
            var storage = Server.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            for (var i = 0; i < 3; i++)
            {
                var ore = SEntMan.SpawnEntity("SteelOre1", SEntMan.GetComponent<TransformComponent>(STarget!.Value).Coordinates);
                Assert.That(storage.Insert(STarget!.Value, ore, out _, playSound: false));
            }
        });
        await RunTicks(5);
        await Activate();
        await RunTicks(5);
        var pieces = Ui.Controls.OfType<VgStorageUIController.VgStorageItem>().ToList();
        Assert.That(pieces, Has.Count.EqualTo(1), "one box for the ore");
        Assert.That(pieces[0].Children.OfType<Robust.Client.UserInterface.Controls.Label>().Single().Text, Is.EqualTo("3"));
        await Activate();

        // Seven small things in a backpack: a full row, but room for more, so the xtra box takes the next.
        await SpawnTarget("ClothingBackpack");
        var backpack = Target!.Value;
        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<UseDelayComponent>(STarget!.Value);
            var storage = Server.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            for (var i = 0; i < 7; i++)
            {
                var thing = SEntMan.SpawnEntity("Crowbar", SEntMan.GetComponent<TransformComponent>(STarget!.Value).Coordinates);
                Assert.That(storage.Insert(STarget!.Value, thing, out _, playSound: false));
            }
        });
        await RunTicks(5);
        await Activate();
        await RunTicks(5);
        Assert.That(Ui.OpenStorage?.Owner, Is.EqualTo(CEntMan.GetEntity(backpack)));
        var xtra = Ui.Controls.OfType<VgScreenButton>().Last();
        Assert.That(xtra.ToolTip, Does.Contain("normal-sized"), "room for a medium thing");
        var crowbar = await PlaceInHands("Crowbar");
        await RunTicks(5);
        await ClickControl(xtra);
        await RunTicks(10);
        Assert.That(Holder(crowbar), Is.EqualTo(ToServer(backpack)), "the xtra box stores it");
    }
}
