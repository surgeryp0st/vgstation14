// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.NanoUI;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG.Atmos;

/// <summary>
///     vg13's pipe dispenser makes loose pipes at its feet and takes them back; the RPD lays the selected pipe in the
///     selected direction on a tile next to its user, eats loose fittings and paints pipes; a meter fitting is wrenched
///     onto a pipe and off again.
/// </summary>
public sealed class VgPipeDispenserTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task DispenserAndRpdMakePipes()
    {
        var dispenserAt = MapData.GridCoords.Offset(new Vector2(1.5f, 0.5f));
        var buildAt = MapData.GridCoords.Offset(new Vector2(0.5f, 1.5f));
        var meterAt = MapData.GridCoords.Offset(new Vector2(-0.5f, 0.5f));
        foreach (var at in new[] { dispenserAt, buildAt, meterAt })
        {
            await SetTile(Plating, SEntMan.GetNetCoordinates(at), MapData.Grid);
        }

        // The dispenser: its window makes a straight pipe, loose, then waits a second before the next.
        await SpawnTarget("VgPipeDispenser", SEntMan.GetNetCoordinates(dispenserAt));
        var dispenser = STarget!.Value;
        await Interact();
        Assert.That(IsUiOpen(VgNanoUiKey.Key), "a hand on the dispenser opens its window");
        await AssertDraws(dispenser);

        await Act(dispenser, "make", ("cat", "0"), ("index", "0"));
        await Act(dispenser, "make", ("cat", "0"), ("index", "1"));
        await RunTicks(2);
        var straight = await Find("VgAtmosPipe", dispenserAt);
        Assert.That(straight, Is.Not.Null, "it makes a pipe at its feet");
        Assert.That(SEntMan.GetComponent<TransformComponent>(straight!.Value).Anchored, Is.False, "the pipe is loose");
        Assert.That(await Find("VgAtmosPipe", dispenserAt, straight), Is.Null, "it waits before making another");

        await RunSeconds(1.2f);
        await Act(dispenser, "make", ("cat", "0"), ("index", "1"));
        await RunTicks(2);
        var bend = await Find("VgAtmosPipe", dispenserAt, straight);
        Assert.That(bend, Is.Not.Null);
        Assert.That(VgPipes.FromAngle(SEntMan.GetComponent<TransformComponent>(bend!.Value).LocalRotation),
            Is.EqualTo(VgPipes.North | VgPipes.East), "vg13's bent pipe joins north and east");

        // A loose pipe goes back into it.
        await Pickup(SEntMan.GetNetEntity(straight.Value));
        Target = SEntMan.GetNetEntity(dispenser);
        await Interact();
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.Null, "the pipe goes back into the dispenser");

        // The RPD lays a south-east bend on the tile clicked.
        var rpd = SEntMan.GetEntity(await PlaceInHands("VgRpd"));
        await UseInHand();
        Assert.That(IsUiOpen(VgNanoUiKey.Key), "using the RPD opens its window");
        await AssertDraws(rpd);
        await Act(rpd, "select", ("key", "0:1"));
        await Act(rpd, "dir", ("dir", "6"));
        await Interact(null, SEntMan.GetNetCoordinates(buildAt));
        await RunSeconds(2.5f);
        var laid = await Find("VgAtmosPipe", buildAt);
        Assert.That(laid, Is.Not.Null, "the RPD lays the pipe");
        Assert.Multiple(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(laid!.Value);
            Assert.That(xform.Anchored, Is.False);
            Assert.That(VgPipes.FromAngle(xform.LocalRotation), Is.EqualTo(VgPipes.South | VgPipes.East), "south-east");
        });

        // Eat pipes takes it away again.
        await Act(rpd, "select", ("key", "eat"));
        await Interact(SEntMan.GetNetEntity(laid!.Value), SEntMan.GetNetCoordinates(buildAt));
        await RunSeconds(1);
        Assert.That(SEntMan.Deleted(laid.Value), "the RPD eats a loose pipe");

        // Paint pipes paints a pipe red.
        EntityUid pipe = default;
        await Server.WaitPost(() => pipe = SEntMan.SpawnEntity("VgAtmosPipe", meterAt));
        await RunTicks(2);
        await Act(rpd, "select", ("key", "paint"));
        await Act(rpd, "color", ("color", "red"));
        await Interact(SEntMan.GetNetEntity(pipe), SEntMan.GetNetCoordinates(meterAt));
        Assert.That(SEntMan.GetComponent<VgAtmosComponent>(pipe).Color, Is.EqualTo(Color.FromHex("#B70000")));

        // A meter fitting wrenched down on the pipe becomes a meter; unfastened, a fitting again.
        await Server.WaitPost(() => SEntMan.SpawnEntity("VgPipeMeter", meterAt));
        await RunTicks(2);
        Target = SEntMan.GetNetEntity((await Find("VgPipeMeter", meterAt))!.Value);
        await InteractUsing(Wrench);
        await RunTicks(2);
        var meter = await Find("VgMeter", meterAt);
        Assert.That(meter, Is.Not.Null, "a wrench fastens the meter to the pipe");
        Assert.That(await Find("VgPipeMeter", meterAt), Is.Null);
        Target = SEntMan.GetNetEntity(meter!.Value);
        await InteractUsing(Wrench);
        await RunSeconds(5);
        Assert.That(await Find("VgMeter", meterAt), Is.Null);
        Assert.That(await Find("VgPipeMeter", meterAt), Is.Not.Null, "a wrench unfastens the meter");
    }

    private async Task<EntityUid?> Find(string proto, EntityCoordinates at, EntityUid? except = null)
    {
        EntityUid? found = null;
        await Server.WaitPost(() =>
        {
            var map = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(at);
            found = SEntMan.System<EntityLookupSystem>()
                .GetEntitiesIntersecting(map.MapId, Box2.CenteredAround(map.Position, new Vector2(0.8f, 0.8f)))
                .Where(e => e != except && SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == proto)
                .Cast<EntityUid?>()
                .FirstOrDefault();
        });
        return found;
    }

    private async Task Act(EntityUid uid, string action, params (string, string)[] args)
    {
        await Server.WaitPost(() =>
        {
            var ev = new VgNanoActionEvent(SPlayer, action, args.ToDictionary(a => a.Item1, a => a.Item2));
            SEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
        });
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
}
