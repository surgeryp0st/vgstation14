#nullable enable
using Content.Client.Chemistry.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Chemistry;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Chemistry;

public sealed class DispenserTest : InteractionTest
{
    private static readonly EntProtoId ChemDispenser = "ChemDispenser";
    private static readonly EntProtoId Beaker = "Beaker";

    [Test]
    [Description("Checks that a beaker can be inserted and ejected from a dispenser.")]
    public async Task InsertEjectBuiTest()
    {
        await SpawnTarget(ChemDispenser);
        ToggleNeedPower();

        // Insert beaker
        await InteractUsing(Beaker);
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);

        // Open BUI
        await Interact();

        // Eject beaker via BUI.
        var ev = new Content.Shared._VG.VGUI.VgUiActionMessage("ejectBeaker", new()); // VG: vg13's dispenser window (VGUI)
        await SendBui(Content.Shared._VG.VGUI.VgUiKey.Key, ev); // VG

        // Beaker is back in the player's hands
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Not.Null);
        AssertPrototype(Beaker, FromServer(HandSys.GetActiveItem((SPlayer, Hands))));

        // Re-insert the beaker
        await Interact();
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);

        // Re-eject using the button directly instead of sending a BUI event. This test is really just a test of the
        // bui/window helper methods.
        await SendBui(Content.Shared._VG.VGUI.VgUiKey.Key, ev); // VG: vg13's dispenser window has no XAML button to click
        await RunTicks(5);
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Not.Null);
        AssertPrototype(Beaker, FromServer(HandSys.GetActiveItem((SPlayer, Hands))));
    }
}
