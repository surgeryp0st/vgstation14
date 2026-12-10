// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.Components;
using Content.Shared._VG.Engine;
using Content.Shared._VG.NanoUI;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG.Engine;

/// <summary>
///     vg13's PACMAN: bolted down with a wrench and fed plasma sheets by hand, switched on from its panel it puts
///     5000 W × output on its wire, burning a sheet every 40 ticks at output 1, and heats up; it can't be unbolted
///     while it runs.
/// </summary>
public sealed class VgPacmanTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task PacmanMakesPower()
    {
        await AddAtmosphere();
        var at = MapData.GridCoords.Offset(new Vector2(1.5f, 0.5f));
        await SetTile(Plating, SEntMan.GetNetCoordinates(at), MapData.Grid);

        EntityUid gen = default;
        await Server.WaitPost(() => gen = SEntMan.SpawnEntity("VgPacman", at));
        await RunTicks(2);
        var comp = SEntMan.GetComponent<VgPacmanComponent>(gen);
        Assert.Multiple(() =>
        {
            Assert.That(comp.MaxSheets, Is.EqualTo(50), "a basic matter bin holds 50");
            Assert.That(comp.PowerGen, Is.EqualTo(5000f));
        });

        Target = SEntMan.GetNetEntity(gen);
        await InteractUsing("Wrench");
        Assert.That(SEntMan.GetComponent<TransformComponent>(gen).Anchored, "the wrench bolts it down");

        await DeleteHeldEntity();
        await InteractUsing("SheetPlasma", 10);
        Assert.That(comp.Sheets, Is.EqualTo(10));

        await DeleteHeldEntity();
        await Interact();
        Assert.That(IsUiOpen(VgNanoUiKey.Key), "a hand on it opens its panel");

        await Server.WaitPost(() =>
        {
            var ev = new VgNanoActionEvent(SPlayer, "enable", new Dictionary<string, string>());
            SEntMan.EventBus.RaiseLocalEvent(gen, ref ev);
        });
        Assert.That(comp.Active);

        await RunSeconds(5);
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.GetComponent<PowerSupplierComponent>(gen).MaxSupply, Is.EqualTo(5000f));
            Assert.That(comp.Sheets, Is.EqualTo(9), "a sheet goes in the burner");
            Assert.That(comp.SheetLeft, Is.LessThan(1f));
            Assert.That(comp.Heat, Is.GreaterThan(0f));
        });

        await InteractUsing("Wrench");
        Assert.That(SEntMan.GetComponent<TransformComponent>(gen).Anchored, "not unbolted while it runs");
    }
}
