// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Engine;
using Content.Server.Power.Components;
using Content.Shared._VG.Engine;
using Content.Shared._VG.NanoUI;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG.Engine;

/// <summary>
///     vg13's antimatter engine: a wrench bolts the control unit down, a multitool deploys a packaged section beside it,
///     and a 3x3 block of sections beside it links up with one core in the middle. Switched on with a fuel jar it injects
///     2 units each 8 s for (2 / 1) × 2 × 20000 W; injecting far more than the core can take wears it down.
/// </summary>
public sealed class VgAntimatterTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private EntityCoordinates At(int x, int y = 0)
    {
        return MapData.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f));
    }

    [Test]
    public async Task AntimatterEngineMakesPower()
    {
        await AddAtmosphere();
        for (var x = 0; x <= 3; x++)
        {
            for (var y = -1; y <= 1; y++)
                await SetTile(Plating, SEntMan.GetNetCoordinates(At(x, y)), MapData.Grid);
        }

        EntityUid control = default, package = default;
        await Server.WaitPost(() =>
        {
            control = SEntMan.SpawnEntity("VgAmControlUnit", At(0));
            package = SEntMan.SpawnEntity("VgAmShieldingContainer", At(1));
            SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(control, false);
        });
        await RunTicks(2);

        Target = SEntMan.GetNetEntity(control);
        await InteractUsing("Wrench");
        Assert.That(SEntMan.GetComponent<TransformComponent>(control).Anchored, "the wrench bolts it down");

        await DeleteHeldEntity();
        await Interact();
        Assert.That(IsUiOpen(VgNanoUiKey.Key), "a hand on it opens its panel");

        Target = SEntMan.GetNetEntity(package);
        await InteractUsing("Multitool");
        await RunTicks(2);
        var comp = SEntMan.GetComponent<VgAmControlComponent>(control);
        Assert.That(SEntMan.Deleted(package), "the multitool deploys the package");
        Assert.That(comp.Shielding, Has.Count.EqualTo(1));

        EntityUid core = default, jar = default;
        var system = SEntMan.System<VgAntimatterSystem>();
        await Server.WaitPost(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            for (var x = 1; x <= 3; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 1 && y == 0)
                        continue;
                    var section = SEntMan.SpawnEntity("VgAmShielding", At(x, y));
                    if (!SEntMan.GetComponent<TransformComponent>(section).Anchored)
                        xforms.AnchorEntity(section);
                    if (x == 2 && y == 0)
                        core = section;
                }
            }
            system.Rebuild((control, comp));

            jar = SEntMan.SpawnEntity("VgAmContainment", At(0));
            var containers = SEntMan.System<SharedContainerSystem>();
            containers.Insert(jar, containers.EnsureContainer<ContainerSlot>(control, VgAmControlComponent.JarSlot));
            system.TogglePower((control, comp));
        });

        Assert.Multiple(() =>
        {
            Assert.That(comp.Shielding, Has.Count.EqualTo(9));
            Assert.That(comp.Cores, Is.EquivalentTo(new[] { core }));
            Assert.That(comp.CoreEfficiency, Is.EqualTo(1f));
            Assert.That(comp.Active);
        });

        await RunSeconds(9);
        var fuel = SEntMan.GetComponent<VgAmContainmentComponent>(jar);
        Assert.Multiple(() =>
        {
            Assert.That(fuel.Fuel, Is.EqualTo(998f));
            Assert.That(comp.StoredPower, Is.EqualTo(80000f));
            Assert.That(SEntMan.GetComponent<VgAmShieldingComponent>(core).Stability, Is.EqualTo(100f));
        });

        // 20 units into one core: (20 - 1) > 10, 20 damage a cycle.
        comp.FuelInjection = 20;
        await RunSeconds(8);
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.GetComponent<VgAmShieldingComponent>(core).Stability, Is.EqualTo(80f));
            Assert.That(comp.StoredPower, Is.EqualTo(20f * 20 * 20000));
            Assert.That(SEntMan.GetComponent<PowerSupplierComponent>(control).MaxSupply, Is.GreaterThan(0f));
        });
    }
}
