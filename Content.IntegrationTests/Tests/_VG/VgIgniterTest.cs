#nullable enable
using Content.Server._VG.Atmos;
using Content.Shared._VG.Atmos;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using System;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 ignition switches (igniter.dm): a press turns its igniters on or off and sparks its mounted igniters, then
///     the switch stays pressed for 5 s. A mounted igniter sparks at most every 5 s and not while disconnected.
/// </summary>
[TestFixture]
public sealed class VgIgniterTest
{
    [Test]
    public async Task SwitchTogglesAndSparks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid button = default, igniter = default, other = default, sparker = default, user = default;
        await server.WaitPost(() =>
        {
            button = entMan.SpawnEntity("VgIgnitionSwitch", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            igniter = entMan.SpawnEntity("VgIgniter", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            other = entMan.SpawnEntity("VgIgniter", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            sparker = entMan.SpawnEntity("VgSparker", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
            var power = entMan.System<SharedPowerReceiverSystem>();
            foreach (var uid in new[] { button, igniter, other, sparker })
            {
                power.SetNeedsPower(uid, false);
            }
            entMan.GetComponent<VgIgnitionSwitchComponent>(button).IdTag = "Incinerator";
            var ign = entMan.GetComponent<VgIgniterComponent>(igniter);
            ign.IdTag = "Incinerator";
            ign.On = false;
            entMan.GetComponent<VgSparkerComponent>(sparker).IdTag = "Incinerator";
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ev = new InteractHandEvent(user, button);
            entMan.EventBus.RaiseLocalEvent(button, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(entMan.GetComponent<VgIgniterComponent>(igniter).On, Is.True);
            // An igniter with another id_tag is left alone.
            Assert.That(entMan.GetComponent<VgIgniterComponent>(other).On, Is.True);
            Assert.That(entMan.GetComponent<VgSparkerComponent>(sparker).FlickEnd, Is.Not.Null);
            Assert.That(entMan.GetComponent<VgIgnitionSwitchComponent>(button).ActiveUntil, Is.Not.Null);

            // Still pressed: nothing happens.
            entMan.System<VgIgniterSystem>().Press((button, entMan.GetComponent<VgIgnitionSwitchComponent>(button)));
            Assert.That(entMan.GetComponent<VgIgniterComponent>(igniter).On, Is.True);
        });

        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgIgniterSystem>();
            var spark = entMan.GetComponent<VgSparkerComponent>(sparker);
            Assert.That(entMan.GetComponent<VgIgnitionSwitchComponent>(button).ActiveUntil, Is.Null);
            sys.Press((button, entMan.GetComponent<VgIgnitionSwitchComponent>(button)));
            Assert.That(entMan.GetComponent<VgIgniterComponent>(igniter).On, Is.False);

            // It just sparked; and a disconnected one doesn't.
            Assert.That(sys.Spark((sparker, spark)), Is.False);
            spark.Disabled = true;
            spark.LastSpark = TimeSpan.MinValue;
            Assert.That(sys.Spark((sparker, spark)), Is.False);
            spark.Disabled = false;
            Assert.That(sys.Spark((sparker, spark)), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
