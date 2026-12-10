// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._VG.Engine;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG.Engine;

/// <summary>
///     vg13's gas turbine: with the starter on, the compressor draws hot gas from the tile it faces, the turbine behind
///     it spins up, puts power on the wire and vents the gas ahead of it; the turbine's window and the control computer
///     with the compressor's ID tag switch the starter.
/// </summary>
public sealed class VgTurbineTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task TurbineBurnsHotGasForPower()
    {
        // Inlet, compressor (facing west), turbine (facing east), outlet.
        var inlet = MapData.GridCoords.Offset(new Vector2(-1.5f, 1.5f));
        var compressorAt = MapData.GridCoords.Offset(new Vector2(-0.5f, 1.5f));
        var turbineAt = MapData.GridCoords.Offset(new Vector2(0.5f, 1.5f));
        var outlet = MapData.GridCoords.Offset(new Vector2(1.5f, 1.5f));
        var computerAt = MapData.GridCoords.Offset(new Vector2(1.5f, 0.5f));
        foreach (var at in new[] { inlet, compressorAt, turbineAt, outlet, computerAt })
        {
            await SetTile(Plating, SEntMan.GetNetCoordinates(at), MapData.Grid);
        }
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<GridAtmosphereComponent>(MapData.Grid);
            SEntMan.EnsureComponent<GasTileOverlayComponent>(MapData.Grid);
        });
        await RunTicks(5);
        await AddAtmosphere();

        EntityUid compressor = default, turbine = default, computer = default;
        await Server.WaitPost(() =>
        {
            compressor = SEntMan.SpawnEntity("VgCompressor", compressorAt);
            turbine = SEntMan.SpawnEntity("VgTurbine", turbineAt);
            computer = SEntMan.SpawnEntity("VgTurbineComputer", computerAt);
            var xforms = SEntMan.System<SharedTransformSystem>();
            xforms.SetLocalRotation(compressor, Direction.West.ToAngle());
            xforms.SetLocalRotation(turbine, Direction.East.ToAngle());
            SEntMan.GetComponent<VgIdTagComponent>(compressor).IdTag = "turbine";
            SEntMan.GetComponent<VgIdTagComponent>(computer).IdTag = "turbine";
            var power = SEntMan.System<Content.Shared.Power.EntitySystems.SharedPowerReceiverSystem>();
            power.SetNeedsPower(compressor, false);
            power.SetNeedsPower(computer, false);
        });
        await RunTicks(2);

        var comp = SEntMan.GetComponent<VgCompressorComponent>(compressor);
        var turbineComp = SEntMan.GetComponent<VgTurbineComponent>(turbine);

        // The control computer with the compressor's ID tag switches the starter on.
        Target = SEntMan.GetNetEntity(computer);
        await Interact();
        Assert.That(IsUiOpen(VgNanoUiKey.Key), "the computer's window opens");
        await AssertDraws(computer);
        await Toggle(computer);
        Assert.That(comp.Starter, "the computer switches the starter on");

        // So does the turbine's own window, from next to it.
        Target = SEntMan.GetNetEntity(turbine);
        await Interact();
        Assert.That(IsUiOpen(VgNanoUiKey.Key), "a hand on the turbine opens its window");
        await AssertDraws(turbine);
        await Toggle(turbine);
        Assert.That(comp.Starter, Is.False, "the turbine's window switches it off");
        await Toggle(turbine);
        Assert.That(comp.Starter);

        // Hot gas on the inlet, kept there against the open map's air.
        var atmos = SEntMan.System<AtmosphereSystem>();
        float outletMoles = 0;
        for (var i = 0; i < 20; i++)
        {
            await Server.WaitPost(() =>
            {
                var air = atmos.GetTileMixture(MapData.Grid.Owner, null, new Vector2i(-2, 1), true)!;
                air.Clear();
                air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard * 5);
                air.Temperature = 1500;
            });
            await RunSeconds(1);
        }

        await Server.WaitPost(() =>
            outletMoles = atmos.GetTileMixture(MapData.Grid.Owner, null, new Vector2i(1, 1), false)!.TotalMoles);
        Assert.Multiple(() =>
        {
            Assert.That(comp.Rpm, Is.GreaterThan(1000f), "hot gas spins it past the starter's 1000 RPM");
            Assert.That(turbineComp.LastGen, Is.GreaterThan(100f));
            Assert.That(SEntMan.GetComponent<PowerSupplierComponent>(turbine).MaxSupply, Is.EqualTo(turbineComp.LastGen));
            Assert.That(outletMoles, Is.GreaterThan(0f), "it vents ahead of the turbine");
        });

        await Toggle(computer);
        Assert.That(comp.Starter, Is.False);
        await RunSeconds(3);
        Assert.That(SEntMan.GetComponent<PowerSupplierComponent>(turbine).MaxSupply, Is.EqualTo(0f));
    }

    private async Task AssertDraws(EntityUid uid)
    {
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var cUid = CEntMan.GetEntity(SEntMan.GetNetEntity(uid));
            Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(cUid, VgNanoUiKey.Key,
                out Content.Client._VG.NanoUI.VgNanoBoundUserInterface? bui));
            Assert.That(bui!.Window!.View.Errors, Is.Empty);
        });
    }

    private async Task Toggle(EntityUid uid)
    {
        await Server.WaitPost(() =>
        {
            var ev = new VgNanoActionEvent(SPlayer, "starter", new Dictionary<string, string>());
            SEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
        });
    }
}
