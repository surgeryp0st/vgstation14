#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._VG.UserInterface.Hud;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's right side of the screen (<see cref="VgStatusHudUIController"/>: internals, the health doll, screen
///     alerts) and its powers (<see cref="VgPowersUIController"/>: spell masters, action buttons), in place of SS14's
///     alert column and action bar.
/// </summary>
[TestFixture]
public sealed class VgStatusHudTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private IUserInterfaceManager UiManager => Client.ResolveDependency<IUserInterfaceManager>();

    private List<Control> HudControls()
    {
        var layout = UiManager.GetUIController<VgHudUIController>().Layout;
        Assert.That(layout, Is.Not.Null, "the vg HUD is up");
        return layout!.Children.ToList();
    }

    private static bool Tip(Control control, string start)
    {
        return control.Visible && control.ToolTip?.StartsWith(start) == true;
    }

    [Test]
    public async Task StatusIndicatorsAndAlerts()
    {
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var controls = HudControls();
            Assert.That(controls.OfType<VgScreenButton>().Any(b => b.Shown && b.ToolTip == "Health"), "the health doll");
            Assert.That(controls.OfType<VgScreenButton>().Any(b => b.Shown && b.ToolTip == "Internals"), "the internals button");
            Assert.That(UiManager.ActiveScreen?.GetWidget<AlertsUI>()?.Visible, Is.False, "SS14's alert column is hidden");
        });

        await Server.WaitPost(() => Server.System<AlertsSystem>().ShowAlert(SPlayer, "Cold", 3));
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(HudControls().OfType<VgActionButton>().Any(b => Tip(b, "Too Cold")), "vg13's cold alert");
        });

        await Server.WaitPost(() => Server.System<AlertsSystem>().ClearAlert(SPlayer, "Cold"));
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(HudControls().OfType<VgActionButton>().Any(b => Tip(b, "Too Cold")), Is.False, "and it goes");
        });
    }

    /// <summary>The test map is a vacuum: a breath of nothing is vg13's suffocation alert.</summary>
    [Test]
    public async Task SuffocatingInVacuum()
    {
        await RunSeconds(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(HudControls().OfType<VgActionButton>().Any(b => Tip(b, "Suffocating")), "vg13's breath alert");
        });
    }

    [Test]
    public async Task PowersGoInTheirSpellMaster()
    {
        await Server.WaitPost(() =>
        {
            var actions = Server.System<SharedActionsSystem>();
            actions.AddAction(SPlayer, "VgActionImmolate");
            actions.AddAction(SPlayer, "ActionVgToggleJetpackStabilization");
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var buttons = HudControls().OfType<VgActionButton>().ToList();
            Assert.That(buttons.Any(b => Tip(b, "Mutant Powers")), "the genetic powers' master");
            Assert.That(buttons.Any(b => Tip(b, "Incendiary Mitochondria")), "the power in its menu");
            Assert.That(buttons.Any(b => Tip(b, "Hide Buttons")), "the action buttons' hide toggle");
            Assert.That(UiManager.ActiveScreen?.GetWidget<ActionsBar>()?.Visible, Is.False, "SS14's action bar is hidden");
        });
    }

    /// <summary>Every action button shows something: the item's sprite, else the action's icon.</summary>
    [Test]
    public async Task ItemActionButtonsHaveIcons()
    {
        await Server.WaitPost(() =>
        {
            var inventory = Server.System<Content.Shared.Inventory.InventorySystem>();
            foreach (var (slot, id) in new[] { ("outerClothing", "ClothingOuterHardsuitEngineering"), ("shoes", "ClothingShoesBootsMag"),
                         ("back", "OxygenTankFilled"), ("suitstorage", "VgJetpack"), ("mask", "ClothingMaskBreath") })
            {
                var item = SEntMan.SpawnEntity(id, SEntMan.GetComponent<Robust.Shared.GameObjects.TransformComponent>(SPlayer).Coordinates);
                inventory.TryEquip(SPlayer, item, slot, force: true);
            }
        });
        await RunTicks(20);
        await Dump("worn");
        await Server.WaitPost(() =>
        {
            var job = Server.ProtoMan.Index<Content.Shared._VG.Jobs.VgJobPrototype>("Captain");
            SEntMan.System<Content.Server._VG.Jobs.VgJobSystem>().Equip(SPlayer, job.Outfit);
        });
        await RunTicks(20);
        await Dump("captain");
        await Server.WaitPost(() =>
        {
            var suit = Server.System<Content.Shared.Inventory.InventorySystem>().TryGetSlotEntity(SPlayer, "outerClothing", out var s) ? s!.Value : default;
            SEntMan.EventBus.RaiseLocalEvent(suit, new Content.Shared.Clothing.EntitySystems.ToggleClothingEvent { Performer = SPlayer });
        });
        await RunTicks(60);
        await Dump("helmet up");
        await Server.WaitPost(() =>
        {
            var inventory = Server.System<Content.Shared.Inventory.InventorySystem>();
            inventory.TryUnequip(SPlayer, "outerClothing", out var suit, force: true);
            inventory.TryEquip(SPlayer, suit!.Value, "outerClothing", force: true);
        });
        await RunTicks(20);
        await Dump("re-worn");
        EntityUid suit2 = default;
        await Server.WaitPost(() =>
        {
            var inventory = Server.System<Content.Shared.Inventory.InventorySystem>();
            inventory.TryUnequip(SPlayer, "outerClothing", out var old, force: true);
            SEntMan.DeleteEntity(old!.Value);
            suit2 = SEntMan.SpawnEntity("ClothingOuterHardsuitEngineering", SEntMan.GetComponent<Robust.Shared.GameObjects.TransformComponent>(SPlayer).Coordinates);
            Server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(SPlayer, suit2);
        });
        await RunTicks(20);
        await Dump("in hand");
        await Server.WaitPost(() => Server.System<Content.Shared.Inventory.InventorySystem>().TryEquip(SPlayer, suit2, "outerClothing", force: true));
        await RunTicks(20);
        await Dump("worn from hand");
        await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(suit2, new Content.Shared.Clothing.EntitySystems.ToggleClothingEvent { Performer = SPlayer }));
        await RunTicks(60);
        await Dump("its helmet up");
    }

    private async Task Dump(string when)
    {
        await Client.WaitAssertion(() =>
        {
            var actions = Client.System<Content.Client.Actions.ActionsSystem>().GetClientActions().Count();
            var buttons = HudControls().OfType<VgActionButton>()
                .Where(b => b.Visible && b.ToolTip?.StartsWith("Toggle") == true).ToList();
            Assert.That(buttons, Has.Count.EqualTo(actions), $"{when}: a button for each action, no more");
            foreach (var button in buttons)
            {
                Assert.That(button.Icon.Entity, Is.Not.Null, $"{when}: {button.ToolTip} has an icon");
            }
        });
    }
}
