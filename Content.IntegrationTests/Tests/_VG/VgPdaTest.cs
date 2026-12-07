using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Economy;
using Content.Server._VG.PDA;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.PDA;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.PDA;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's PDA (code/game/objects/items/devices/PDA/): owner, main menu, and the applications every PDA starts with.</summary>
[TestFixture]
public sealed class VgPdaTest
{
    private static void Do(IEntityManager entMan, EntityUid pda, EntityUid actor, string action, params (string, string)[] args)
    {
        var ev = new VgNanoActionEvent(actor, action, args.ToDictionary(a => a.Item1, a => a.Item2));
        entMan.EventBus.RaiseLocalEvent(pda, ref ev);
    }

    private static Dictionary<string, object> Data(IEntityManager entMan, EntityUid pda, EntityUid actor)
    {
        var ev = new VgNanoDataEvent(actor);
        entMan.EventBus.RaiseLocalEvent(pda, ref ev);
        return (Dictionary<string, object>) ev.Data!;
    }

    /// <summary>A job PDA whose ID card has a name on it, as after spawning into a job.</summary>
    private static EntityUid Pda(IEntityManager entMan, string proto, string name, Robust.Shared.Map.EntityCoordinates coords)
    {
        var pda = entMan.SpawnEntity(proto, coords);
        var id = entMan.GetComponent<PdaComponent>(pda).ContainedId!.Value;
        entMan.System<SharedIdCardSystem>().TryChangeFullName(id, name);
        return pda;
    }

    [Test]
    public async Task OwnerAndIdCards()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgPdaSystem>();
            var interact = entMan.System<SharedInteractionSystem>();
            var ids = entMan.System<SharedIdCardSystem>();
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);

            // A job's PDA is its holder's as soon as the card in it has a name.
            var job = Pda(entMan, "PassengerPDA", "Urist McHands", map.GridCoords);
            var jobComp = entMan.GetComponent<VgPdaComponent>(job);
            Assert.That(sys.HasOwner((job, jobComp)));
            Assert.That(jobComp.Owner, Is.EqualTo("Urist McHands"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(job).EntityName, Does.StartWith("PDA-Urist McHands ("));

            // The map's PDAs have no ID in them: nothing but the warning until a card is swiped, which stays in the hand.
            var blank = entMan.SpawnEntity("VgPdaSecurity", map.GridCoords);
            var comp = entMan.GetComponent<VgPdaComponent>(blank);
            var pda = entMan.GetComponent<PdaComponent>(blank);
            Assert.That(pda.ContainedId, Is.Null);
            Assert.That(Data(entMan, blank, user)["owner"], Is.Null);
            Do(entMan, blank, user, "app", ("id", VgPdaSystem.Messenger));
            Assert.That(comp.CurrentApp, Is.Null);

            var nameless = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            interact.InteractUsing(user, nameless, blank, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(comp.Owner, Is.Null, "a card with no name is rejected");
            Assert.That(pda.ContainedId, Is.Null);

            var card = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            ids.TryChangeFullName(card, "Ian Beepsky");
            interact.InteractUsing(user, card, blank, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(comp.Owner, Is.EqualTo("Ian Beepsky"));
            Assert.That(pda.ContainedId, Is.Null, "the first swipe only scans the card");
            Assert.That(Data(entMan, blank, user)["owner"], Is.EqualTo("Ian Beepsky"));

            // After that a card goes in, and its name doesn't change whose PDA it is.
            var other = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            ids.TryChangeFullName(other, "Someone Else");
            entMan.System<ItemSlotsSystem>().TryInsert(blank, pda.IdSlot, other, user);
            Assert.That(pda.ContainedId, Is.EqualTo(other));
            Assert.That(comp.Owner, Is.EqualTo("Ian Beepsky"));

            // Every application opens and has something to show.
            foreach (var app in comp.Apps.Where(a => VgPdaSystem.AppInfo[a].HasScreen))
            {
                Do(entMan, blank, user, "app", ("id", app));
                Assert.That(comp.CurrentApp, Is.EqualTo(app));
                Assert.That(Data(entMan, blank, user)["app"], Is.EqualTo(app));
                Do(entMan, blank, user, "return");
                Assert.That(comp.CurrentApp, Is.Null);
            }

            // The flashlight has no screen: it toggles.
            Do(entMan, blank, user, "app", ("id", VgPdaSystem.Light));
            Assert.That(pda.FlashlightOn);
            Assert.That(comp.CurrentApp, Is.Null);

            // Notekeeper and alarm.
            Do(entMan, blank, user, "app", ("id", VgPdaSystem.Notekeeper));
            Do(entMan, blank, user, "note", ("value", "Buy milk\nand eggs"));
            Assert.That(Data(entMan, blank, user)["note"], Is.EqualTo("Buy milk\nand eggs"));
            Do(entMan, blank, user, "return");
            Do(entMan, blank, user, "app", ("id", VgPdaSystem.Alarm));
            Do(entMan, blank, user, "setAlarm", ("value", "30"));
            Assert.That(comp.AlarmPending);
            Assert.That(comp.AlarmLast, Is.EqualTo(30));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MessagesMoneyAndPolls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid alice = default, bob = default, sec = default, user = default;

        await server.WaitPost(() =>
        {
            entMan.System<VgEconomySystem>().EnsureSetup();
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            alice = Pda(entMan, "PassengerPDA", "Alice", map.GridCoords);
            bob = Pda(entMan, "ClownPDA", "Bob", map.GridCoords);
            sec = Pda(entMan, "WardenPDA", "Carol", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgPdaSystem>();
            var eco = entMan.System<VgEconomySystem>();
            var aliceComp = entMan.GetComponent<VgPdaComponent>(alice);
            var bobComp = entMan.GetComponent<VgPdaComponent>(bob);
            var secComp = entMan.GetComponent<VgPdaComponent>(sec);
            Assert.That(bobComp.Ttone, Is.EqualTo("honk"), "vg13's clown PDA");

            // The messenger lists the other PDAs, and a message lands in both logs.
            Do(entMan, alice, user, "app", ("id", VgPdaSystem.Messenger));
            var listed = (List<object>) Data(entMan, alice, user)["pdas"];
            Assert.That(listed, Has.Count.EqualTo(2));
            var bobId = entMan.GetNetEntity(bob).Id.ToString();
            Do(entMan, alice, user, "message", ("target", bobId), ("value", "honk?"));
            Assert.That(aliceComp.Messages, Has.Count.EqualTo(1));
            Assert.That(bobComp.Messages, Has.Count.EqualTo(1));
            Assert.That(bobComp.Messages[0].Text, Is.EqualTo("honk?"));
            Assert.That(bobComp.Messages[0].ReplyTo, Is.EqualTo(alice));
            Assert.That(entMan.System<SharedAppearanceSystem>().TryGetData<bool>(bob, VgPdaVisuals.Alert, out var alert) && alert);

            // No spamming, and nothing reaches a PDA whose receiver is off.
            Do(entMan, alice, user, "message", ("target", bobId), ("value", "again"));
            Assert.That(bobComp.Messages, Has.Count.EqualTo(1));
            aliceComp.LastText = System.TimeSpan.Zero;
            bobComp.ReceiverOff = true;
            Do(entMan, alice, user, "message", ("target", bobId), ("value", "hello?"));
            Assert.That(bobComp.Messages, Has.Count.EqualTo(1));
            bobComp.ReceiverOff = false;

            // Money: from the virtual wallet of the ID in one PDA to the other's.
            var aliceWallet = eco.GetWallet(sys.IdOf(alice)!.Value);
            var bobWallet = eco.GetWallet(sys.IdOf(bob)!.Value);
            aliceWallet.Money = 100;
            var bobBefore = bobWallet.Money;
            Do(entMan, alice, user, "transfer", ("target", bobId), ("value", "40"));
            Assert.That(aliceWallet.Money, Is.EqualTo(60));
            Assert.That(bobWallet.Money, Is.EqualTo(bobBefore + 40));

            // With no ID in the other PDA, it waits there until one goes in.
            var bobPda = entMan.GetComponent<PdaComponent>(bob);
            var bobCard = bobPda.ContainedId!.Value;
            var slots = entMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(bob, bobPda.IdSlot, null, out _));
            Do(entMan, alice, user, "transfer", ("target", bobId), ("value", "1000"));
            Assert.That(aliceWallet.Money, Is.Zero, "no more than the wallet holds");
            Assert.That(bobComp.Incoming, Has.Count.EqualTo(1));
            Assert.That(slots.TryInsert(bob, bobPda.IdSlot, bobCard, null));
            Assert.That(bobComp.Incoming, Is.Empty);
            Assert.That(bobWallet.Money, Is.EqualTo(bobBefore + 100));

            // Cash used on a PDA goes into its ID's wallet, and the balance app prints it back out.
            entMan.System<SharedInteractionSystem>().InteractUsing(user, entMan.SpawnEntity("VgSpaceCash10", map.GridCoords), alice,
                map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(aliceWallet.Money, Is.EqualTo(10));
            Do(entMan, alice, user, "return");
            Do(entMan, alice, user, "app", ("id", VgPdaSystem.Balance));
            Assert.That(Data(entMan, alice, user)["wallet"], Is.EqualTo(10));
            Do(entMan, alice, user, "printCurrency", ("value", "4"));
            Assert.That(aliceWallet.Money, Is.EqualTo(6));

            // Department Messenger: only that department's PDAs get it; a poll's answers count once per PDA.
            Do(entMan, alice, user, "return");
            Do(entMan, alice, user, "app", ("id", VgPdaSystem.Multimessage));
            Do(entMan, alice, user, "togglePoll");
            aliceComp.LastText = System.TimeSpan.Zero;
            var bobMessages = bobComp.Messages.Count;
            Do(entMan, alice, user, "multicast", ("target", "Security"), ("value", "Lunch?"), ("option1", "Yes"), ("option2", "No"));
            Assert.That(bobComp.Messages, Has.Count.EqualTo(bobMessages));
            Assert.That(secComp.Messages, Has.Count.EqualTo(1));
            Assert.That(secComp.Messages[0].Options, Is.EquivalentTo(new[] { "Yes", "No" }));
            Assert.That(aliceComp.Polls["Lunch?"]["Yes"], Is.Zero);

            var aliceId = entMan.GetNetEntity(alice).Id.ToString();
            Do(entMan, sec, user, "app", ("id", VgPdaSystem.Messenger));
            Do(entMan, sec, user, "message", ("target", aliceId), ("value", "Yes"), ("poll", "Lunch?"));
            Assert.That(aliceComp.Polls["Lunch?"]["Yes"], Is.EqualTo(1));
            secComp.LastText = System.TimeSpan.Zero;
            Do(entMan, sec, user, "message", ("target", aliceId), ("value", "Yes"), ("poll", "Lunch?"));
            Assert.That(aliceComp.Polls["Lunch?"]["Yes"], Is.EqualTo(1));

            aliceComp.LastText = System.TimeSpan.Zero;
            Do(entMan, alice, user, "multicast", ("target", "Everyone"), ("value", "Hi all"));
            Assert.That(bobComp.Messages, Has.Count.EqualTo(bobMessages + 1));

            // A hidden PDA (vg13's syndicate ones) isn't listed.
            var syndi = Pda(entMan, "SyndiPDA", "Nobody", map.GridCoords);
            Assert.That(entMan.GetComponent<VgPdaComponent>(syndi).Hidden);
            Assert.That(sys.ViewablePdas().Select(p => p.Owner), Does.Not.Contain(syndi));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>vg13 PDA/cart/: default cartridges, eject and insert, the scanners, the viruses and the cartridge screens.</summary>
    [Test]
    public async Task Cartridges()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid user = default, alice = default, clown = default, medic = default, captain = default, syndi = default,
            hop = default, janitor = default, rd = default, chef = default, engineer = default, warden = default;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            alice = Pda(entMan, "PassengerPDA", "Alice", map.GridCoords);
            clown = Pda(entMan, "ClownPDA", "Bob", map.GridCoords);
            medic = Pda(entMan, "MedicalPDA", "Mia", map.GridCoords);
            captain = Pda(entMan, "CaptainPDA", "Cap", map.GridCoords);
            syndi = Pda(entMan, "SyndiPDA", "Nobody", map.GridCoords);
            hop = Pda(entMan, "HoPPDA", "Hank", map.GridCoords);
            janitor = Pda(entMan, "JanitorPDA", "Jan", map.GridCoords);
            rd = Pda(entMan, "RnDPDA", "Rita", map.GridCoords);
            chef = Pda(entMan, "ChefPDA", "Carl", map.GridCoords);
            engineer = Pda(entMan, "EngineerPDA", "Eve", map.GridCoords);
            warden = Pda(entMan, "WardenPDA", "Wes", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgPdaSystem>();
            var interact = entMan.System<SharedInteractionSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            VgPdaComponent Comp(EntityUid uid) => entMan.GetComponent<VgPdaComponent>(uid);
            List<string> Menu(EntityUid uid) => ((List<Dictionary<string, object>>) Data(entMan, uid, user)["categories"])
                .SelectMany(c => ((List<object>) c["apps"]).Select(a => (string) ((Dictionary<string, object>) a)["name"])).ToList();

            // A job's PDA comes with vg13's cartridge, whose applications join the menu; a plain PDA has none.
            Assert.That(sys.CartridgeOf(alice), Is.Null);
            Assert.That(Data(entMan, alice, user)["cartridge"], Is.Null);
            Assert.That(Data(entMan, clown, user)["cartridge"], Is.EqualTo("Honkworks 5.0"));
            Assert.That(Comp(clown).Apps, Does.Contain(VgPdaSystem.Honk).And.Contain(VgPdaSystem.VirusHonk));
            Assert.That(Menu(clown), Does.Contain("Honk Synthesizer").And.Not.Contain("Send Virus"));
            Assert.That(Menu(captain), Does.Contain("Set Status Display").And.Contain("Power Monitor").And.Contain("Enable Gas Scanner"));
            // Applications that are not ported yet are left out.
            Assert.That(Comp(janitor).Apps, Does.Contain(VgPdaSystem.Custodial).And.Not.Contain("janibot"));

            // The clown's virus: sent from the messenger's list, five charges, and the victim's PDA honks.
            Do(entMan, clown, user, "app", ("id", VgPdaSystem.Messenger));
            var data = Data(entMan, clown, user);
            Assert.That(((List<object>) data["virusLines"])[0], Is.EqualTo("5 viral files left."));
            var first = (Dictionary<string, object>) ((List<object>) data["pdas"])[0];
            Assert.That((List<object>) first["viruses"], Has.Count.EqualTo(1));
            Do(entMan, clown, user, "virus", ("target", entMan.GetNetEntity(alice).Id.ToString()), ("app", VgPdaSystem.VirusHonk));
            Assert.That(Comp(alice).HonkAmount, Is.InRange(15, 20));
            Assert.That(sys.CartridgeOf(clown)!.Value.Comp.Charges, Is.EqualTo(4));
            Do(entMan, clown, user, "return");

            // The mime's makes it silent.
            var mime = Pda(entMan, "MimePDA", "Marcel", map.GridCoords);
            Do(entMan, mime, user, "app", ("id", VgPdaSystem.Messenger));
            Do(entMan, mime, user, "virus", ("target", entMan.GetNetEntity(alice).Id.ToString()), ("app", VgPdaSystem.VirusSilent));
            Assert.That(Comp(alice).Silent);
            Assert.That(Comp(alice).Ttone, Is.EqualTo("silence"));

            // Eject is on the main menu: the cartridge comes to the hand and its applications go. It fits any PDA.
            Do(entMan, clown, user, "eject");
            Assert.That(sys.CartridgeOf(clown), Is.Null);
            Assert.That(Comp(clown).Apps, Does.Not.Contain(VgPdaSystem.Honk));
            var cart = hands.GetActiveItem(user);
            Assert.That(cart, Is.Not.Null);
            Assert.That(interact.InteractUsing(user, cart!.Value, alice, map.GridCoords, checkCanInteract: false, checkCanUse: false));
            Assert.That(sys.CartridgeOf(alice)?.Owner, Is.EqualTo(cart));
            Assert.That(Comp(alice).Apps, Does.Contain(VgPdaSystem.Honk));

            // Scanners: the menu entry switches one on, and the PDA then scans what it is used on.
            Do(entMan, medic, user, "app", ("id", VgPdaSystem.ScanMedical));
            Assert.That(Comp(medic).ScanningApp, Is.EqualTo(VgPdaSystem.ScanMedical));
            Assert.That(Comp(medic).CurrentApp, Is.Null);
            Assert.That(Menu(medic), Does.Contain("Disable Medical Scanner"));
            var patient = entMan.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(interact.InteractUsing(user, medic, patient, map.GridCoords, checkCanInteract: false, checkCanUse: false));
            Do(entMan, medic, user, "app", ("id", VgPdaSystem.ScanMedical));
            Assert.That(Comp(medic).ScanningApp, Is.Null);

            Do(entMan, chef, user, "app", ("id", VgPdaSystem.ScanReagent));
            var beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(interact.InteractUsing(user, chef, beaker, map.GridCoords, checkCanInteract: false, checkCanUse: false));
            Do(entMan, captain, user, "app", ("id", VgPdaSystem.ScanAtmos));
            Assert.That(interact.InteractUsing(user, captain, beaker, map.GridCoords, checkCanInteract: false, checkCanUse: false));
            Do(entMan, captain, user, "app", ("id", VgPdaSystem.ScanEngineer));
            Assert.That(Comp(captain).ScanningApp, Is.EqualTo(VgPdaSystem.ScanEngineer), "one scanner at a time");
            Assert.That(interact.InteractUsing(user, captain, patient, map.GridCoords, checkCanInteract: false, checkCanUse: false));

            // Status displays show the lines.
            var display = entMan.SpawnEntity("VgStatusDisplay", map.GridCoords);
            Do(entMan, hop, user, "app", ("id", VgPdaSystem.Status));
            Do(entMan, hop, user, "line1", ("value", "HELLO"));
            Do(entMan, hop, user, "line2", ("value", "CREW"));
            Assert.That(Data(entMan, hop, user)["message1"], Is.EqualTo("HELLO"));
            Do(entMan, hop, user, "statusMessage");
            Assert.That(entMan.System<SharedAppearanceSystem>().TryGetData<string>(display, Content.Shared.TextScreen.TextScreenVisuals.ScreenText, out var shown));
            Assert.That(shown, Is.EqualTo("HELLO CREW"));
            Do(entMan, hop, user, "return");

            // Custodial locator.
            entMan.SpawnEntity("MopItem", map.GridCoords);
            Do(entMan, hop, user, "app", ("id", VgPdaSystem.Custodial));
            Assert.That((List<object>) Data(entMan, hop, user)["mops"], Has.Count.EqualTo(1));

            // Signaler.
            Do(entMan, rd, user, "app", ("id", VgPdaSystem.Signaler));
            Do(entMan, rd, user, "freq", ("d", "2"));
            Do(entMan, rd, user, "code", ("d", "5"));
            data = Data(entMan, rd, user);
            Assert.That(data["frequency"], Is.EqualTo("145.9"));
            Assert.That(data["code"], Is.EqualTo(35));
            Do(entMan, rd, user, "send");

            // The monitors and the records open with nothing to show here.
            Do(entMan, engineer, user, "app", ("id", VgPdaSystem.Power));
            Assert.That(Data(entMan, engineer, user)["monitor"], Is.Null);
            Do(entMan, engineer, user, "return");
            Do(entMan, engineer, user, "app", ("id", VgPdaSystem.Alert));
            Assert.That((List<object>) Data(entMan, engineer, user)["monitors"], Is.Empty);
            Do(entMan, warden, user, "app", ("id", VgPdaSystem.SecRecords));
            Assert.That(Data(entMan, warden, user)["recordId"], Is.Null);

            // Detomatix: not offered against the captain's PDA; against another it takes a charge, and the PDA
            // either blows up or its owner gets the garbled message.
            Do(entMan, syndi, user, "app", ("id", VgPdaSystem.Messenger));
            var targets = ((List<object>) Data(entMan, syndi, user)["pdas"]).Cast<Dictionary<string, object>>().ToList();
            var cap = targets.Single(t => (int) t["id"] == entMan.GetNetEntity(captain).Id);
            Assert.That((List<object>) cap["viruses"], Is.Empty);
            Do(entMan, syndi, user, "virus", ("target", entMan.GetNetEntity(captain).Id.ToString()), ("app", VgPdaSystem.VirusDetonate));
            Assert.That(sys.CartridgeOf(syndi)!.Value.Comp.Charges, Is.EqualTo(5));
            var before = Comp(janitor).Messages.Count;
            Do(entMan, syndi, user, "virus", ("target", entMan.GetNetEntity(janitor).Id.ToString()), ("app", VgPdaSystem.VirusDetonate));
            Assert.That(sys.CartridgeOf(syndi)!.Value.Comp.Charges, Is.EqualTo(4));
            Assert.That(entMan.IsQueuedForDeletion(janitor) || Comp(janitor).Messages.Count == before + 1);
        });
        await pair.RunTicksSync(5);

        await pair.CleanReturnAsync();
    }

    /// <summary>vg13's PDA terminal: applications bought for the PDA in it, a new PDA, and the Ringer hearing a desk bell.</summary>
    [Test]
    public async Task TerminalAndBoughtApps()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid user = default, alice = default, terminal = default;

        await server.WaitPost(() =>
        {
            entMan.System<VgEconomySystem>().EnsureSetup();
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            alice = Pda(entMan, "PassengerPDA", "Alice", map.GridCoords);
            terminal = entMan.SpawnEntity("VgPdaTerminal", map.GridCoords);
            // The test map has no power.
            entMan.System<Content.Shared.Power.EntitySystems.SharedPowerReceiverSystem>().SetNeedsPower(terminal, false);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgPdaSystem>();
            var term = entMan.System<VgPdaTerminalSystem>();
            var eco = entMan.System<VgEconomySystem>();
            var slots = entMan.System<ItemSlotsSystem>();
            var comp = entMan.GetComponent<VgPdaComponent>(alice);
            var termComp = entMan.GetComponent<VgPdaTerminalComponent>(terminal);
            Assert.That(entMan.System<SharedPointLightSystem>().TryGetLight(alice, out var light));

            // Nothing to buy for until a PDA is in.
            Assert.That(Data(entMan, terminal, user)["hasPda"], Is.EqualTo(false));
            Assert.That(slots.TryInsert(terminal, "pda", alice, user));
            var data = Data(entMan, terminal, user);
            Assert.That(data["hasPda"], Is.EqualTo(true));
            Assert.That(data["pdaOwner"], Is.EqualTo("Alice"));
            var offered = ((List<object>) data["apps"]).Cast<Dictionary<string, object>>().Select(a => (string) a["name"]).ToList();
            Assert.That(offered, Does.Contain("Ringer (10$)").And.Contain("PDA Flashlight Enhancer (60$)"));

            // The buyer has no card on them, so the one in the PDA pays, from its virtual wallet.
            var wallet = eco.GetWallet(sys.IdOf(alice)!.Value);
            wallet.Money = 5;
            Do(entMan, terminal, user, "purchase", ("id", VgPdaSystem.Ringer));
            Assert.That(comp.Apps, Does.Not.Contain(VgPdaSystem.Ringer), "not enough money");
            wallet.Money = 200;
            Do(entMan, terminal, user, "purchase", ("id", VgPdaSystem.Ringer));
            Assert.That(comp.Apps, Does.Contain(VgPdaSystem.Ringer));
            Assert.That(wallet.Money, Is.EqualTo(190));
            Assert.That(term.Available(comp), Does.Not.Contain(VgPdaSystem.Ringer));

            var radius = light.Radius;
            Do(entMan, terminal, user, "purchase", ("id", VgPdaSystem.LightUpgrade));
            Assert.That(wallet.Money, Is.EqualTo(130));
            Assert.That(light.Radius, Is.GreaterThan(radius));

            // A new PDA costs 100.
            var pdas = entMan.Count<VgPdaComponent>();
            Do(entMan, terminal, user, "new_pda");
            Assert.That(wallet.Money, Is.EqualTo(30));
            Assert.That(entMan.Count<VgPdaComponent>(), Is.EqualTo(pdas + 1));
            Do(entMan, terminal, user, "new_pda");
            Assert.That(entMan.Count<VgPdaComponent>(), Is.EqualTo(pdas + 1));

            // The Ringer: its screen, and a desk bell on its frequency.
            Do(entMan, terminal, user, "pda");
            Assert.That(term.PdaOf((terminal, termComp)), Is.Null);
            Do(entMan, alice, user, "app", ("id", VgPdaSystem.Ringer));
            Assert.That(Data(entMan, alice, user)["frequency"], Is.EqualTo("145.7"));
            Do(entMan, alice, user, "freq", ("d", "2"));
            Assert.That(comp.RingerFrequency, Is.EqualTo(1459));
            Do(entMan, alice, user, "freq", ("d", "-2"));
            var bell = entMan.SpawnEntity("DeskBell", map.GridCoords);
            term.Ring((bell, entMan.GetComponent<VgDeskBellComponent>(bell)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>vg13's PDA spam event and the Spam Filter application bought against it.</summary>
    [Test]
    public async Task SpamAndFilter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgPdaSystem>();
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var pda = Pda(entMan, "PassengerPDA", "Alice", map.GridCoords);
            var comp = entMan.GetComponent<VgPdaComponent>(pda);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, pda));
            Assert.That(sys.ViewablePdas().Select(p => p.Owner), Does.Contain(pda));

            // Every kind of spam has someone it claims to be from and something to say.
            var rule = entMan.System<VgPdaSpamRuleSystem>();
            for (var i = 0; i < 200; i++)
            {
                var (sender, message) = rule.Roll();
                Assert.That(sender, Is.Not.Empty);
                Assert.That(message, Is.Not.Empty);
            }

            // Without the filter it lands in the messenger's log.
            sys.ReceiveSpam((pda, comp), "MaxBet", "Triple deposits are waiting for you.");
            Assert.That(comp.Messages, Has.Count.EqualTo(1));
            Assert.That(comp.Messages[0].Header, Does.Contain("MaxBet").And.Contain("Unknown"));

            // A new filter conceals: still logged. Set to block, nothing arrives.
            sys.Install((pda, comp), VgPdaSystem.SpamFilter);
            Assert.That(comp.SpamFilter, Is.EqualTo(1));
            sys.ReceiveSpam((pda, comp), "MaxBet", "Second.");
            Assert.That(comp.Messages, Has.Count.EqualTo(2));

            Do(entMan, pda, user, "app", ("id", VgPdaSystem.SpamFilter));
            Assert.That(Data(entMan, pda, user)["spamFilter"], Is.EqualTo(1));
            Do(entMan, pda, user, "setFilter", ("filter", "2"));
            Assert.That(comp.SpamFilter, Is.EqualTo(2));
            sys.ReceiveSpam((pda, comp), "MaxBet", "Third.");
            Assert.That(comp.Messages, Has.Count.EqualTo(2));
        });

        // The event itself runs without trouble.
        await server.WaitPost(() => entMan.System<Content.Server.GameTicking.ServerGameTicker>().StartGameRule("VgPdaSpam"));
        await pair.RunTicksSync(150);

        await pair.CleanReturnAsync();
    }

    /// <summary>vg13 PDA/apps/games/: Minesweeper and Snake II.</summary>
    [Test]
    public async Task Games()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid user = default, pda = default;
        VgPdaComponent comp = default!;

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgPdaSystem>();
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            pda = Pda(entMan, "PassengerPDA", "Alice", map.GridCoords);
            comp = entMan.GetComponent<VgPdaComponent>(pda);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, pda));
            sys.Install((pda, comp), VgPdaSystem.Minesweeper);
            sys.Install((pda, comp), VgPdaSystem.Snake);

            // Minesweeper: a covered board; the first click starts the game and is never a mine.
            Do(entMan, pda, user, "app", ("id", VgPdaSystem.Minesweeper));
            var images = ((List<object>) Data(entMan, pda, user)["images"]).Cast<Dictionary<string, object>>().ToList();
            Assert.That(images.Count(i => (string) i["act"] == "mineNewGame"), Is.EqualTo(64));
            Do(entMan, pda, user, "mineNewGame", ("arg", "4,4"));
            var game = comp.Mines;
            Assert.That(comp.MineIngame);
            Assert.That(game.MineCount, Is.EqualTo(10));
            Assert.That(game.At(4, 4)!.Dug && !game.At(4, 4)!.Mined);

            // A click selects, a second digs; the flag button marks the selected tile.
            var mine = game.Tiles.First(t => t.Mined);
            Do(entMan, pda, user, "mineDig", ("arg", $"{mine.X},{mine.Y}"));
            Assert.That(mine.Selected && !mine.Dug);
            Do(entMan, pda, user, "mineFlag");
            Assert.That(mine.Flagged, Is.EqualTo(1));
            Do(entMan, pda, user, "mineDig", ("arg", $"{mine.X},{mine.Y}"));
            Assert.That(!mine.Dug && !game.GameOver, "a flagged tile isn't dug");

            // Digging everything else wins and takes the station's high score.
            foreach (var tile in game.Tiles.Where(t => !t.Mined).ToList())
            {
                Do(entMan, pda, user, "mineDig", ("arg", $"{tile.X},{tile.Y}"));
                Do(entMan, pda, user, "mineDig", ("arg", $"{tile.X},{tile.Y}"));
            }
            Assert.That(game.GameOver);
            Assert.That(game.Face, Is.EqualTo("win"));
            Assert.That(Data(entMan, pda, user)["bestPlayer"], Is.EqualTo("Alice"));

            Do(entMan, pda, user, "mineDifficulty", ("difficulty", "expert"));
            Assert.That((game.Columns, game.Rows, game.InitialMines), Is.EqualTo((30, 16, 99)));
            Assert.That(!comp.MineIngame);

            // A mine ends it; the smiley makes a new board half a second later.
            Do(entMan, pda, user, "mineNewGame", ("arg", "1,1"));
            mine = game.Tiles.First(t => t.Mined);
            Do(entMan, pda, user, "mineDig", ("arg", $"{mine.X},{mine.Y}"));
            Do(entMan, pda, user, "mineDig", ("arg", $"{mine.X},{mine.Y}"));
            Assert.That(game.GameOver);
            Assert.That(game.Face, Is.EqualTo("dead"));
            Do(entMan, pda, user, "mineReset");
        });
        await pair.RunTicksSync(40);

        await server.WaitAssertion(() =>
        {
            Assert.That(!comp.MineIngame && !comp.Mines.GameOver);
            Assert.That(comp.Mines.Tiles.All(t => !t.Dug && !t.Mined));

            // Snake II runs while its player has it on screen.
            Do(entMan, pda, user, "return");
            Do(entMan, pda, user, "app", ("id", VgPdaSystem.Snake));
            Assert.That(entMan.System<Content.Server._VG.NanoUI.VgNanoUiSystem>().Open(pda, user));
            Do(entMan, pda, user, "snakeLevel", ("level", "9"));
            Do(entMan, pda, user, "snakeNewGame");
            Assert.That(comp.SnakeIngame);
            Assert.That(comp.Snake.Head.X, Is.EqualTo(10));
        });
        await pair.RunTicksSync(40);

        var x = 0;
        await server.WaitAssertion(() =>
        {
            x = comp.Snake.Head.X;
            Assert.That(x, Is.GreaterThan(10), "the snake moves east");
            Assert.That(!comp.SnakePaused);
            Assert.That(Data(entMan, pda, user)["images"], Is.Not.Empty);

            // Leaving the application pauses it.
            Do(entMan, pda, user, "return");
        });
        await pair.RunTicksSync(40);

        await server.WaitAssertion(() =>
        {
            Assert.That(comp.SnakePaused);
            var paused = comp.Snake.Head.X;
            Do(entMan, pda, user, "app", ("id", VgPdaSystem.Snake));
            Do(entMan, pda, user, "snakeUnPause");
            Assert.That(!comp.SnakePaused);
            Assert.That(comp.Snake.Head.X, Is.EqualTo(paused));

            // Eat the egg by hand, then turn back into itself: game over, and the score is kept.
            comp.Snake.Score = 37;
            comp.Snake.GameOver = true;
        });
        await pair.RunTicksSync(400);

        await server.WaitAssertion(() =>
        {
            Assert.That(!comp.SnakeIngame);
            Assert.That(comp.SnakeScores[9, 0], Is.EqualTo(37));
            Assert.That(Data(entMan, pda, user)["bestPlayer"], Is.EqualTo("Alice"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>vg13 PDA/apps/games/spess pets.dm.</summary>
    [Test]
    public async Task SpessPets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid user = default, pda = default, other = default;
        VgPdaComponent comp = default!;
        VgSpessPet pet = default!, guest = default!;

        List<Dictionary<string, object>> Images() =>
            ((List<object>) Data(entMan, pda, user)["images"]).Cast<Dictionary<string, object>>().ToList();
        bool Offers(string act) => Images().Any(i => (string) i["act"] == act);

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgPdaSystem>();
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            pda = Pda(entMan, "PassengerPDA", "Alice", map.GridCoords);
            other = Pda(entMan, "PassengerPDA", "Bob", map.GridCoords);
            comp = entMan.GetComponent<VgPdaComponent>(pda);
            pet = comp.Pet;
            guest = entMan.GetComponent<VgPdaComponent>(other).Pet;
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, pda));
            sys.Install((pda, comp), VgPdaSystem.SpessPets);
            sys.Install((other, entMan.GetComponent<VgPdaComponent>(other)), VgPdaSystem.SpessPets);
            Do(entMan, pda, user, "app", ("id", VgPdaSystem.SpessPets));

            // The eggs go round; the chosen one is named and starts to hatch.
            Do(entMan, pda, user, "eggNext");
            Assert.That((pet.Race, pet.Name), Is.EqualTo(("Borgegg", "Borgitchi")));
            Do(entMan, pda, user, "eggPrev");
            Do(entMan, pda, user, "eggPrev");
            Assert.That((pet.Race, pet.Name), Is.EqualTo(("Syndegg", "Nukitchi")));
            Do(entMan, pda, user, "eggChose");
            Assert.That(Data(entMan, pda, user)["naming"], Is.EqualTo(true));
            Do(entMan, pda, user, "eggName", ("name", "  Rex  "));
            Assert.That((pet.State, pet.Name), Is.EqualTo((1, "Rex")));
            Assert.That(Offers("eggHatch"), Is.False);
        });
        await pair.RunTicksSync(100);

        await server.WaitAssertion(() =>
        {
            Assert.That(pet.Hatching, Is.GreaterThan(1), "the egg ages by the second");
            Assert.That(pet.Spoken, Is.EqualTo("The egg stands still."));

            // Ten minutes in, it can be helped out.
            pet.Hatching = 601;
            Assert.That(Offers("eggHatch"));
            Do(entMan, pda, user, "eggHatch");
            Assert.That((pet.State, pet.Level), Is.EqualTo((2, 1)));
            Assert.That(pet.Spoken, Is.EqualTo("Rex is born!"));

            Do(entMan, pda, user, "eggTalk");
            Assert.That(pet.SpokenBy);
            Assert.That(new[] { "arrr", "errr", "newkemm", "madabone?" }, Does.Contain(pet.Spoken));

            // No vg13 areas on the test map: nowhere to walk to, and nobody to meet yet.
            Do(entMan, pda, user, "eggVisit");
            Assert.That(pet.Spoken, Is.EqualTo("There is no one to meet nearby."));

            // A wild animal: the fight is settled two seconds later.
            Do(entMan, pda, user, "eggFight");
            Assert.That(pet.Spoken, Does.StartWith("Rex runs accross a level"));
        });
        await pair.RunTicksSync(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(pet.Spoken, Is.EqualTo("Rex has defeated the enemy!").Or.EqualTo("Rex has lost to the enemy!"));
            Assert.That(pet.Happy > 0 || pet.Hurt > 0);
            Assert.That(pet.Exp, Is.GreaterThan(0));
            pet.Hurt = 1;
            Assert.That(Offers("eggHeal"));
            Do(entMan, pda, user, "eggHeal");
            Assert.That(pet.Hurt, Is.Zero);

            // Another hatched pet within three tiles: they meet, and not again for ten minutes.
            guest.State = 2;
            guest.Level = 1;
            guest.Name = "Ian";
            Do(entMan, pda, user, "eggVisit");
            Assert.That(pet.Spoken, Is.EqualTo("Rex meets Ian"));
            Assert.That(guest.Spoken, Is.EqualTo("Ian meets Rex"));
        });
        await pair.RunTicksSync(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(pet.Spoken, Does.StartWith("Rex and Ian are"));
            Assert.That(guest.Spoken, Does.StartWith("Ian and Rex are"));
            Do(entMan, pda, user, "eggVisit");
            Assert.That(pet.Spoken, Is.EqualTo("There is no one to meet nearby."));

            // Work from level 16: nanocoins, then sleep; the coins go to the ID's bank account at the day's rate.
            Assert.That(Offers("eggWork"), Is.False);
            pet.Level = 16;
            Do(entMan, pda, user, "eggWork");
            Assert.That(pet.AtWork, Is.EqualTo(600));
            Assert.That(Offers("eggTalk"), Is.False);
            pet.AtWork = 2;
            pet.NextCoin = 1;
        });
        await pair.RunTicksSync(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(pet.AtWork, Is.Zero);
            Assert.That(pet.Sleeping, Is.GreaterThan(500));
            Assert.That(pet.Coins, Is.EqualTo(1));
            Assert.That(Offers("eggCash"));

            var sys = entMan.System<VgPdaSystem>();
            var economy = entMan.System<Content.Server._VG.Economy.VgEconomySystem>();
            var id = entMan.GetComponent<PdaComponent>(pda).ContainedId!.Value;
            pet.Coins = 100;
            Do(entMan, pda, user, "eggRate");
            Assert.That(pet.Spoken, Does.StartWith("At the current rates you will get"));
            var bank = economy.GetCardAccount(id);
            var before = bank?.Money ?? 0;
            Do(entMan, pda, user, "eggCash");
            if (bank == null)
            {
                Assert.That(pet.Spoken, Does.StartWith("Unable to access account."));
                Assert.That(pet.Coins, Is.EqualTo(100));
            }
            else
            {
                Assert.That(pet.Coins, Is.Zero);
                Assert.That(bank.Money - before, Is.EqualTo((int) MathF.Floor(100 * sys.NanocoinRate)));
            }

            // Left hurt for ten minutes, the pet dies, and that is that.
            pet.Hurt = 599;
        });
        await pair.RunTicksSync(100);

        await server.WaitAssertion(() =>
        {
            Assert.That(pet.State, Is.EqualTo(3));
            Assert.That(Images(), Has.Count.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }
}
