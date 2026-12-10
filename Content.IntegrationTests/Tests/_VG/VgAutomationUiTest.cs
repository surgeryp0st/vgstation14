// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Client._VG.Atmos;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Atmos;
using Content.Shared.Power.EntitySystems;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's atmospherics automations console panel: it opens on the burn chamber's console and shows its
///     automation; links add a statement and start it running.
/// </summary>
public sealed class VgAutomationUiTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task PanelOpensAndEdits()
    {
        await SpawnTarget("VgAutomationConsoleBurnChamber");
        var console = SEntMan.GetEntity(Target!.Value);
        await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(console, false));
        await RunTicks(5);

        await DeleteHeldEntity();
        await Interact();
        await RunTicks(10);
        Assert.That(IsUiOpen(VgAutomationUiKey.Key));
        Assert.That(GetWindow<VgAutomationWindow>().IsOpen);

        await SendBui(VgAutomationUiKey.Key, new VgAutomationMessage("add", 0, "", 0, "set_gas_pump_power"));
        await SendBui(VgAutomationUiKey.Key, new VgAutomationMessage("on"));
        await RunTicks(10);

        var comp = SEntMan.GetComponent<VgAutomationConsoleComponent>(console);
        Assert.That(comp.Automations, Has.Count.EqualTo(2));
        Assert.That(comp.On);
        var added = comp.Automations[1];
        await SendBui(VgAutomationUiKey.Key, new VgAutomationMessage("set", added.Id, "pump", 0, "p1"));
        await SendBui(VgAutomationUiKey.Key, new VgAutomationMessage("set", added.Id, "state", 0, "not a number"));
        await RunTicks(5);
        Assert.That(added.Var("pump"), Is.EqualTo("p1"));
        Assert.That(added.Var("state"), Is.EqualTo("0"), "a number setting takes only numbers");
    }
}
