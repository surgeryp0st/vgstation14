#nullable enable
using System.Linq;
using Content.Server._VG.Machines;
using Content.Server._VG.VGUI;
using Content.Shared._VG.VGUI;
using Content.Shared._VG.Machines;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 requests consoles (requests_console.dm): departments are listed by what they take; a high priority message,
///     verified and stamped, lands on every console of the target department and lights it up; only a head's ID
///     authorises an announcement.
/// </summary>
[TestFixture]
public sealed class VgRequestsConsoleTest
{
    [Test]
    public async Task SendsToTheDepartment()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid bar = default, medbay = default, medbay2 = default, user = default;
        await server.WaitPost(() =>
        {
            var power = entMan.System<SharedPowerReceiverSystem>();
            EntityUid Console(string dept, int type, float x)
            {
                var uid = entMan.SpawnEntity("VgRequestsConsole", new EntityCoordinates(map.Grid, x, 0.5f));
                var comp = entMan.GetComponent<VgRequestsConsoleComponent>(uid);
                comp.Department = dept;
                comp.DepartmentType = type;
                power.SetNeedsPower(uid, false);
                return uid;
            }
            bar = Console("Bar", 0, 0.5f);
            medbay = Console("Medbay", 1, 1.5f);
            medbay2 = Console("Medbay", 1, 2.5f);
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var system = entMan.System<VgRequestsConsoleSystem>();
            Assert.That(system.Departments(VgRequestsScreen.Assistance), Is.EquivalentTo(new[] { "Medbay" }));
            Assert.That(system.Departments(VgRequestsScreen.Supplies), Is.Empty);

            // The window (requests_console.vgui): pick the department, type into the prompt, land on authentication.
            var comp = entMan.GetComponent<VgRequestsConsoleComponent>(bar);
            void Click(string action, params (string, string)[] args)
            {
                var ev = new VgUiActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(bar, ref ev);
            }
            Click("screen", ("screen", "assistance"));
            var vgui = entMan.System<VgUiSystem>();
            Assert.That(vgui.GetData(bar, user).Get("departments").Items!.Select(d => d.AsText()), Is.EquivalentTo(new[] { "Medbay" }));
            Click("prompt", ("to", "Medbay"), ("high", "1"));
            Assert.That(vgui.GetData(bar, user).Get("prompt").Truthy, Is.True, "the input box is open for this user");
            Assert.That(vgui.GetData(bar, bar).Get("prompt").Truthy, Is.False, "and only for them");
            Click("write", ("text", "we need a <b>doctor</b>"));
            Assert.That(comp.Screen, Is.EqualTo(VgRequestsScreen.Authentication));
            Assert.That(comp.Message, Is.EqualTo("we need a bdoctor/b"), "tags are stripped, as vg13's sanitize");
            comp.Message = "we need a doctor";
            Assert.That(comp.Dpt, Is.EqualTo(VgRequestsConsoleSystem.Ckey("Medbay")));
            Assert.That(comp.Priority, Is.EqualTo(2));
            var coords = entMan.GetComponent<TransformComponent>(bar).Coordinates;
            var id = entMan.SpawnEntity("CaptainIDCard", coords);
            var stamp = entMan.SpawnEntity("RubberStampApproved", coords);
            entMan.EventBus.RaiseLocalEvent(bar, new InteractUsingEvent(user, id, bar, coords));
            entMan.EventBus.RaiseLocalEvent(bar, new InteractUsingEvent(user, stamp, bar, coords));
            Assert.That(comp.MsgVerified, Does.Contain("Verified by"));
            Assert.That(comp.MsgStamped, Does.Contain("Stamped with the"));

            system.Send((bar, comp), user);
            Assert.That(comp.Screen, Is.EqualTo(VgRequestsScreen.Sent));
            Assert.That(comp.Messages, Has.Count.EqualTo(1));
            foreach (var target in new[] { medbay, medbay2 })
            {
                var other = entMan.GetComponent<VgRequestsConsoleComponent>(target);
                Assert.That(other.NewMessagePriority, Is.EqualTo(2));
                Assert.That(other.Messages, Has.Count.EqualTo(1));
                Assert.That(other.Messages[0].High, Is.True);
                Assert.That(other.Messages[0].ReplyTo, Is.EqualTo("Bar"));
                Assert.That(other.Messages[0].Html, Does.Contain("we need a doctor").And.Contain("Verified by"));
                Assert.That(other.Beeps, Is.EqualTo(3));
            }

            // Nobody's called that.
            comp.Dpt = "nowhere";
            comp.Message = "hello?";
            system.Send((bar, comp), user);
            Assert.That(comp.Screen, Is.EqualTo(VgRequestsScreen.Failed));
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<VgRequestsConsoleComponent>(medbay).Beeps, Is.EqualTo(0)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnnouncementNeedsAHead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            var console = entMan.SpawnEntity("VgRequestsConsole", coords);
            var user = entMan.SpawnEntity(null, coords);
            var comp = entMan.GetComponent<VgRequestsConsoleComponent>(console);
            comp.AnnouncementConsole = true;
            comp.Screen = VgRequestsScreen.Announcement;

            var assistant = entMan.SpawnEntity("PassengerIDCard", coords);
            entMan.EventBus.RaiseLocalEvent(console, new InteractUsingEvent(user, assistant, console, coords));
            Assert.That(comp.AnnounceAuth, Is.False);

            var captain = entMan.SpawnEntity("CaptainIDCard", coords);
            entMan.EventBus.RaiseLocalEvent(console, new InteractUsingEvent(user, captain, console, coords));
            Assert.That(comp.AnnounceAuth, Is.True);

            entMan.System<VgRequestsConsoleSystem>().MakeAnnouncement((console, comp), "all hands", user);
            Assert.That(comp.AnnounceAuth, Is.False);
            Assert.That(comp.Screen, Is.EqualTo(VgRequestsScreen.Main));
        });

        await pair.CleanReturnAsync();
    }
}
