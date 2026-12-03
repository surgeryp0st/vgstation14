#nullable enable
using Content.Server._VG.Machines;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Security;
using Content.Shared.Interaction;
using Content.Shared.Morgue;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 holosigns (holosign.dm): the switch lights every sign with its id_tag and puts them out again; the morgue sign
///     lights while a morgue in its area holds someone who can still be cloned.
/// </summary>
[TestFixture]
public sealed class VgHolosignTest
{
    [Test]
    public async Task SwitchAndMorgue()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid button = default, surgery = default, virology = default, morgueSign = default, morgue = default, user = default;
        await server.WaitPost(() =>
        {
            var power = entMan.System<SharedPowerReceiverSystem>();
            EntityUid Spawn(string proto, float x)
            {
                var uid = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x, 0.5f));
                if (entMan.HasComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(uid))
                    power.SetNeedsPower(uid, false);
                return uid;
            }

            button = Spawn("VgHolosignSwitch", 0.5f);
            entMan.GetComponent<VgHolosignSwitchComponent>(button).IdTag = "surgery";
            surgery = Spawn("VgHolosignSurgery", 1.5f);
            virology = Spawn("VgHolosignVirology", 2.5f);
            morgueSign = Spawn("VgHolosignMorgue", 3.5f);
            entMan.AddComponent<VgIdTagComponent>(morgueSign).IdTag = "/area/medical/morgue";
            morgue = Spawn("Morgue", 4.5f);
            entMan.AddComponent<VgIdTagComponent>(morgue).IdTag = "/area/medical/morgue";
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ev = new InteractHandEvent(user, button);
            entMan.EventBus.RaiseLocalEvent(button, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(entMan.GetComponent<VgHolosignComponent>(surgery).Lit, Is.True);
            Assert.That(entMan.GetComponent<VgHolosignComponent>(virology).Lit, Is.False, "another tag");

            ev = new InteractHandEvent(user, button);
            entMan.EventBus.RaiseLocalEvent(button, ev);
            Assert.That(entMan.GetComponent<VgHolosignComponent>(surgery).Lit, Is.False);

            entMan.System<SharedAppearanceSystem>().SetData(morgue, MorgueVisuals.Contents, MorgueContents.HasSoul);
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<VgHolosignComponent>(morgueSign).Lit, Is.True, "someone to clone"));

        await server.WaitPost(() =>
            entMan.System<SharedAppearanceSystem>().SetData(morgue, MorgueVisuals.Contents, MorgueContents.Empty));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<VgHolosignComponent>(morgueSign).Lit, Is.False));

        await pair.CleanReturnAsync();
    }
}
