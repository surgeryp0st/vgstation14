// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Engine;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Engine;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG.Engine;

/// <summary>
///     vg13's supermatter: breathing hot oxygen it gains power, is damaged by the heat and gives back plasma and oxygen;
///     an item touched to it is dust and powers it; its monitoring computer with the same ID tag shows it; past its
///     explosion point it explodes, starting the supermatter cascade.
/// </summary>
public sealed class VgSupermatterTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SupermatterReactsAndExplodes()
    {
        var at = MapData.GridCoords.Offset(new Vector2(1.5f, 0.5f));
        var monitorAt = MapData.GridCoords.Offset(new Vector2(-0.5f, 0.5f));
        await SetTile(Plating, SEntMan.GetNetCoordinates(at), MapData.Grid);
        await SetTile(Plating, SEntMan.GetNetCoordinates(monitorAt), MapData.Grid);
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<GridAtmosphereComponent>(MapData.Grid);
            SEntMan.EnsureComponent<GasTileOverlayComponent>(MapData.Grid);
        });
        await RunTicks(5);
        await AddAtmosphere();

        EntityUid sm = default, monitor = default;
        var atmos = SEntMan.System<AtmosphereSystem>();
        await Server.WaitPost(() =>
        {
            sm = SEntMan.SpawnEntity("VgSupermatterShard", at);
            monitor = SEntMan.SpawnEntity("VgSupermatterMonitor", monitorAt);
            SEntMan.GetComponent<VgIdTagComponent>(sm).IdTag = "engine";
            SEntMan.GetComponent<VgIdTagComponent>(monitor).IdTag = "engine";
            SEntMan.System<Content.Shared.Power.EntitySystems.SharedPowerReceiverSystem>().SetNeedsPower(monitor, false);
        });
        await RunTicks(2);

        var comp = SEntMan.GetComponent<VgSupermatterComponent>(sm);
        // Hot oxygen on its tile, kept there against the open map's air.
        for (var i = 0; i < 300 && comp.Power <= 0; i++)
        {
            await Server.WaitPost(() =>
            {
                var air = atmos.GetContainingMixture(sm, excite: true)!;
                air.Clear();
                air.AdjustMoles(Gas.Oxygen, Atmospherics.MolesCellStandard * 10); // a shard breathes an eighth of it
                air.Temperature = 1100;
            });
            await RunTicks(1);
        }

        Assert.Multiple(() =>
        {
            Assert.That(comp.Power, Is.GreaterThan(0f), "hot oxygen powers it");
            Assert.That(comp.Damage, Is.GreaterThan(0f), "air over 800 K damages it");
            Assert.That(comp.LastOxygen, Is.GreaterThan(0.8f));
            Assert.That(comp.ThermalPower, Is.GreaterThan(0f), "it heats the air it breathes");
        });

        var power = comp.Power;
        Target = SEntMan.GetNetEntity(sm);
        var crowbar = await PlaceInHands("Crowbar");
        await Interact();
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.Deleted(SEntMan.GetEntity(crowbar)), "the crowbar is dust");
            Assert.That(comp.Power, Is.GreaterThanOrEqualTo(power + 200f - 1f));
        });

        Target = SEntMan.GetNetEntity(monitor);
        await Interact();
        Assert.That(IsUiOpen(VgNanoUiKey.Key), "the monitor's panel opens");
        Assert.That(SEntMan.System<VgSupermatterSystem>().SensorValue(monitor, "engine", "damage"), Is.EqualTo(comp.Damage));

        // Its explosion starts the cascade (VgCascadeTest), which needs somewhere for the rift.
        await Server.WaitPost(() => SEntMan.SpawnEntity("VgCascadeExit", MapData.GridCoords));
        await Server.WaitPost(() => comp.Damage = comp.ExplosionPoint + 1);
        await RunSeconds(3);
        Assert.That(SEntMan.Deleted(sm), "past its explosion point it explodes");
    }
}
