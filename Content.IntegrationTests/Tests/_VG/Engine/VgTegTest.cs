// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Atmos.Pipes;
using Content.Server.Power.Components;
using Content.Shared._VG.Engine;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG.Engine;

/// <summary>
///     vg13's thermoelectric generator: facing east between a circulator west of it facing north and one east of it
///     facing south, all bolted down, it links to them; hot gas through one and cold through the other makes power
///     on its wire and leaves the hot side cooler. A circulator unbolted unlinks it.
/// </summary>
public sealed class VgTegTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private EntityCoordinates At(int x, int y = 0)
    {
        return MapData.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f));
    }

    // vg13 binary ports: air1 the inlet behind, air2 the outlet ahead.
    private GasMixture Node(EntityUid uid, string name)
    {
        return SEntMan.GetComponent<VgAtmosComponent>(uid).Air[name == "inlet" ? 0 : 1];
    }

    [Test]
    public async Task TegMakesPower()
    {
        await AddAtmosphere();
        for (var x = 1; x <= 3; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x)), MapData.Grid);

        EntityUid teg = default, circ1 = default, circ2 = default;
        await Server.WaitPost(() =>
        {
            circ1 = SEntMan.SpawnEntity("VgCirculator", At(1));
            teg = SEntMan.SpawnEntity("VgTeg", At(2));
            circ2 = SEntMan.SpawnEntity("VgCirculator", At(3));
            var xforms = SEntMan.System<SharedTransformSystem>();
            xforms.SetLocalRotation(circ1, Direction.North.ToAngle());
            xforms.SetLocalRotation(teg, Direction.East.ToAngle());
            xforms.SetLocalRotation(circ2, Direction.South.ToAngle());
            // Bolted, circulators first, as a mapper would leave them.
            foreach (var uid in new[] { circ1, circ2, teg })
                xforms.AnchorEntity(uid);
            SEntMan.System<Content.Server._VG.Engine.VgTegSystem>()
                .Reconnect((teg, SEntMan.GetComponent<VgTegComponent>(teg)));
        });
        await RunTicks(5);

        var comp = SEntMan.GetComponent<VgTegComponent>(teg);
        Assert.That(comp.Circ1, Is.EqualTo(circ1));
        Assert.That(comp.Circ2, Is.EqualTo(circ2));

        await Server.WaitPost(() =>
        {
            var hot = Node(circ1, "inlet");
            hot.AdjustMoles(Gas.Nitrogen, 200);
            hot.Temperature = 1000;
            var cold = Node(circ2, "inlet");
            cold.AdjustMoles(Gas.Nitrogen, 200);
            cold.Temperature = 100;
        });
        await RunSeconds(3);

        var supplier = SEntMan.GetComponent<PowerSupplierComponent>(teg);
        Assert.Multiple(() =>
        {
            Assert.That(comp.LastGen, Is.GreaterThan(1000f));
            Assert.That(supplier.MaxSupply, Is.EqualTo(comp.LastGen));
            Assert.That(comp.LastGenLevel, Is.GreaterThan(0));
            Assert.That(Node(circ1, "outlet").TotalMoles, Is.GreaterThan(0), "gas passes through");
            Assert.That(Node(circ1, "outlet").Temperature, Is.LessThan(1000f), "the hot side cools");
            Assert.That(Node(circ2, "outlet").Temperature, Is.GreaterThan(100f), "the cold side warms");
        });

        // vg13's panel (TEG.tsx) opens and draws.
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, At(2, 1)));
        await RunTicks(2);
        Target = SEntMan.GetNetEntity(teg);
        await Interact();
        Assert.That(IsUiOpen(Content.Shared._VG.NanoUI.VgNanoUiKey.Key), "a hand on the generator opens its panel");
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var cUid = CEntMan.GetEntity(SEntMan.GetNetEntity(teg));
            Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(cUid,
                Content.Shared._VG.NanoUI.VgNanoUiKey.Key, out Content.Client._VG.NanoUI.VgNanoBoundUserInterface? bui));
            Assert.That(bui!.Window!.View.Errors, Is.Empty);
        });

        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().Unanchor(circ2));
        await RunTicks(5);
        Assert.That(comp.Circ1, Is.Null);
    }
}
