using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Botany.Trays;
using Content.Shared.Atmos;
using Content.Shared.Botany.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.EntityEffects.Effects.Botany.PlantAttributes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>
/// /vg/station13 botany port, phase 2: tray lid and sealed air, gas tank, grow light; plus the /vg/ chemicals.
/// </summary>
public sealed class VgBotanyPhase2Test : InteractionTest
{
    private const string Tray = "HydroponicsTray";

    private async Task<(EntityUid Uid, VgTrayComponent Comp)> SpawnTray()
    {
        await AddAtmosphere();
        await SpawnTarget(Tray);
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        return (uid, SEntMan.GetComponent<VgTrayComponent>(uid));
    }

    [Test]
    public async Task ClosedLidBlocksPlanting()
    {
        var (uid, lid) = await SpawnTray();
        var trays = SEntMan.System<VgTraySystem>();

        await Server.WaitPost(() => trays.ToggleLid((uid, lid), SPlayer));
        Assert.That(lid.LidClosed);

        await InteractUsing("TomatoSeeds");
        Assert.That(SEntMan.GetComponent<PlantTrayComponent>(uid).PlantEntity, Is.Null, "Planting should be blocked by the closed lid");

        await Server.WaitPost(() => trays.ToggleLid((uid, lid), SPlayer));
        await InteractUsing("TomatoSeeds");
        Assert.That(SEntMan.GetComponent<PlantTrayComponent>(uid).PlantEntity, Is.Not.Null, "Planting should work with the lid open");
    }

    [Test]
    public async Task LidSealsAirAndTankTopsItUp()
    {
        var (uid, lid) = await SpawnTray();
        var trays = SEntMan.System<VgTraySystem>();

        // Closing seals in some of the room's air; opening gives it back.
        await Server.WaitPost(() => trays.ToggleLid((uid, lid), SPlayer));
        Assert.That(lid.Air, Is.Not.Null);
        Assert.That(lid.Air!.TotalMoles, Is.GreaterThan(0f));

        // Empty the sealed air, then insert an oxygen tank: it refills the tray to about one atmosphere.
        await Server.WaitPost(() =>
        {
            lid.Air!.Clear();
            var tank = SEntMan.SpawnEntity("OxygenTankFilled", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(uid, lid.TankSlotId, tank, null));
        });
        await RunTicks(100); // ~3 seconds at 30 ticks per second
        Assert.That(lid.Air!.Pressure, Is.EqualTo(Atmospherics.OneAtmosphere).Within(5f));
        Assert.That(lid.Air.GetMoles(Gas.Oxygen), Is.GreaterThan(0f));

        await Server.WaitPost(() => trays.ToggleLid((uid, lid), SPlayer));
        Assert.That(lid.Air, Is.Null);
    }

    [Test]
    public async Task GrowLightToggles()
    {
        var (uid, lid) = await SpawnTray();
        var trays = SEntMan.System<VgTraySystem>();
        var lights = SEntMan.System<SharedPointLightSystem>();
        Assert.That(lights.TryGetLight(uid, out var light));
        Assert.That(light!.Enabled, Is.False);

        await Server.WaitPost(() => trays.ToggleLight((uid, lid), SPlayer));
        Assert.That(light.Enabled);
        Assert.That(lid.LightOn);
    }

    /// <summary>
    /// /vg/: each "advanced" chemical mutates one gene group.
    /// </summary>
    [TestCase("Radium", "VgGeneMorphology")]
    [TestCase("Uranium", "VgGeneBioluminescence")]
    [TestCase("Bicaridine", "VgGeneEcology")]
    [TestCase("Opium", "VgGeneEcology")]
    [TestCase("Kelotane", "VgGeneEcophysiology")]
    [TestCase("TannicAcid", "VgGeneEcophysiology")]
    [TestCase("Clonexadone", "VgGeneEcophysiology")]
    [TestCase("Hyperzine", "VgGeneMetabolism")]
    [TestCase("Cocaine", "VgGeneMetabolism")]
    [TestCase("Creatine", "VgGeneDevelopment")]
    [TestCase("Dexalin", "VgGeneXenophysiology")]
    [TestCase("DexalinPlus", "VgGeneXenophysiology")]
    [TestCase("MetastableMutagen", "VgMetastableMutations")]
    public async Task AdvancedChemicalsTargetTheirGene(string reagent, string table)
    {
        var protos = Server.ResolveDependency<IPrototypeManager>();
        await Server.WaitAssertion(() =>
        {
            var proto = protos.Index<ReagentPrototype>(reagent);
            var tables = proto.PlantMetabolisms.OfType<PlantAdjustMutationLevel>().Select(e => e.MutationTable.Id).ToList();
            Assert.That(tables, Does.Contain(table));
        });
    }
}
