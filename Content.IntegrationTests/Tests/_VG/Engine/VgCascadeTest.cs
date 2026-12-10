// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Engine;
using Content.Shared._VG.Engine;
using Content.Shared.Parallax;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Engine;

/// <summary>
///     vg13's supermatter cascade: a supermatter exploding leaves a sea that spreads, turns space blue, stops shuttle
///     calls and opens a rift at the map's rift landmark that sends whoever is near to the rift beach; touching the sea
///     is the end.
/// </summary>
public sealed class VgCascadeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task CascadeSpreadsAndRiftSendsToBeach()
    {
        var seaAt = MapData.GridCoords.Offset(new Vector2(-4.5f, 0.5f));
        var exitAt = MapData.GridCoords.Offset(new Vector2(3.5f, 0.5f));
        await SetTile(Plating, SEntMan.GetNetCoordinates(seaAt), MapData.Grid);
        await SetTile(Plating, SEntMan.GetNetCoordinates(exitAt), MapData.Grid);

        var cascade = SEntMan.System<VgCascadeSystem>();
        EntityUid sm = default;
        await Server.WaitPost(() =>
        {
            SEntMan.SpawnEntity("VgCascadeExit", exitAt);
            sm = SEntMan.SpawnEntity("VgSupermatterShard", seaAt);
        });
        await RunTicks(1);
        await Server.WaitPost(() =>
            SEntMan.System<VgSupermatterSystem>().Detonate((sm, SEntMan.GetComponent<VgSupermatterComponent>(sm))));
        await RunTicks(1);

        Assert.Multiple(() =>
        {
            Assert.That(cascade.Active, "an exploding supermatter starts the cascade");
            Assert.That(Count<VgSupermatterSeaComponent>(), Is.EqualTo(1), "a sea tile where it was");
            Assert.That(Count<VgBluespaceRiftComponent>(), Is.EqualTo(1), "the rift opens at the landmark");
            Assert.That(Count<VgCascadeSafespawnComponent>(), Is.GreaterThan(0), "the rift beach is loaded");
            Assert.That(SEntMan.GetComponent<ParallaxComponent>(MapData.MapUid).Parallax, Is.EqualTo("VgCascade"));
            Assert.That(cascade.OnShuttleCall(SPlayer), Is.False, "no shuttle call today");
        });

        await RunSeconds(13);
        var beach = SEntMan.EntityQuery<VgCascadeSafespawnComponent>().Select(c => Transform(c.Owner).MapID).First();
        Assert.Multiple(() =>
        {
            Assert.That(Count<VgSupermatterSeaComponent>(), Is.GreaterThan(1), "the sea spreads");
            Assert.That(Transform(SPlayer).MapID, Is.EqualTo(beach), "the rift sends the player to the beach");
        });

        // Touching the sea: dust.
        var sea = SEntMan.EntityQuery<VgSupermatterSeaComponent>().First().Owner;
        var victim = default(EntityUid);
        await Server.WaitPost(() =>
        {
            victim = SEntMan.SpawnEntity("MobHuman", Transform(sea).Coordinates.Offset(new Vector2(0, 3)));
            SEntMan.EventBus.RaiseLocalEvent(sea, new Content.Shared.Interaction.ActivateInWorldEvent(victim, sea, true));
        });
        await RunTicks(2);
        Assert.That(SEntMan.Deleted(victim), "touching the sea turns you to ash");
    }

    private int Count<T>() where T : IComponent => SEntMan.EntityQuery<T>().Count();

    private TransformComponent Transform(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid);
}
