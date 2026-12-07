using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Economy;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.ParcelWrap.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's point of sale and EFTPOS scanner (POS.dm, EFTPOS.dm), and the small things mapped with them.</summary>
[TestFixture]
public sealed class VgPosTest
{
    private static VgNanoActionEvent Act(EntityUid actor, string action, params (string, string)[] args) =>
        new(actor, action, args.ToDictionary(a => a.Item1, a => a.Item2));

    [Test]
    public async Task RegisterRingsUpAndTakesCashAndCards()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid cashier = default, customer = default, pos = default;

        await server.WaitPost(() =>
        {
            entMan.System<VgEconomySystem>().EnsureSetup();
            cashier = entMan.SpawnEntity("MobHuman", map.GridCoords);
            customer = entMan.SpawnEntity("MobHuman", map.GridCoords);
            pos = entMan.SpawnEntity("VgPos", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(pos, false);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var eco = entMan.System<VgEconomySystem>();
            var interact = entMan.System<SharedInteractionSystem>();
            var comp = entMan.GetComponent<VgPosComponent>(pos);
            var station = eco.Station!;
            var before = station.Money;

            void Do(EntityUid actor, string action, params (string, string)[] args)
            {
                var ev = Act(actor, action, args);
                entMan.EventBus.RaiseLocalEvent(pos, ref ev);
            }

            int Count(string proto) => entMan.AllEntities<MetaDataComponent>()
                .Count(e => !entMan.IsQueuedForDeletion(e) && e.Comp.EntityPrototype?.ID == proto);

            // Nobody is logged in: nothing can be rung up. An ID logs its holder in.
            Do(cashier, "add_product", ("name", "Burger"), ("price", "12"));
            Assert.That(comp.Products, Is.Empty);
            var cashierCard = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            interact.InteractUsing(cashier, cashierCard, pos, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(comp.LoggedIn, Is.EqualTo(cashier));
            Assert.That(comp.Screen, Is.EqualTo(VgPosScreen.Order));

            // Products, and an order: 2 burgers and half a unit of fries, 10% tax.
            Do(customer, "add_product", ("name", "Scam"), ("price", "1"));
            Assert.That(comp.Products, Is.Empty, "only the cashier works the register");
            Do(cashier, "add_product", ("name", "Burger"), ("price", "12"));
            Do(cashier, "add_product", ("name", "Fries"), ("price", "5"));
            Do(cashier, "add_to_order", ("id", "0"), ("units", "2"));
            Do(cashier, "add_to_order", ("id", "1"), ("units", "0.5"));
            Assert.That(VgPosSystem.Subtotal(comp), Is.EqualTo(27), "24 + 2.5, rounded");
            Do(cashier, "finalize");
            Assert.That(comp.CreditsNeeded, Is.EqualTo(30));
            Assert.That(comp.Screen, Is.EqualTo(VgPosScreen.Finalize));

            // Cash: not enough, then too much: the sale goes to the station account and the rest comes back as change.
            var papers = entMan.EntityQuery<PaperComponent>().Count();
            interact.InteractUsing(customer, entMan.SpawnEntity("VgSpaceCash10", map.GridCoords), pos, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(comp.CreditsHeld, Is.EqualTo(10));
            Assert.That(comp.Screen, Is.EqualTo(VgPosScreen.Finalize));
            interact.InteractUsing(customer, entMan.SpawnEntity("VgSpaceCash10", map.GridCoords), pos, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            interact.InteractUsing(customer, entMan.SpawnEntity("VgSpaceCash10", map.GridCoords), pos, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(station.Money, Is.EqualTo(before + 30));
            Assert.That(comp.Screen, Is.EqualTo(VgPosScreen.Order));
            Assert.That(comp.Lines, Is.Empty);
            Assert.That(comp.CreditsHeld, Is.Zero);
            Assert.That(entMan.EntityQuery<PaperComponent>().Count(), Is.EqualTo(papers + 2), "a receipt and the cashier's copy");

            // A card: the buyer's account pays the register's.
            var card = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            var bank = eco.CreateAccount("Buyer", 100, security: VgAccountSecurity.AutoLogin);
            entMan.EnsureComponent<VgIdAccountComponent>(card).AccountNumber = bank.Number;
            Do(cashier, "add_to_order", ("id", "0"), ("units", "1"));
            Do(cashier, "finalize");
            Assert.That(comp.CreditsNeeded, Is.EqualTo(13));
            interact.InteractUsing(customer, card, pos, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(bank.Money, Is.EqualTo(87));
            Assert.That(station.Money, Is.EqualTo(before + 43));
            Assert.That(comp.Screen, Is.EqualTo(VgPosScreen.Order));

            // The window's data builds.
            var data = new VgNanoDataEvent(cashier);
            entMan.EventBus.RaiseLocalEvent(pos, ref data);
            Assert.That(((Dictionary<string, object?>) data.Data!)["isCashier"], Is.EqualTo(true));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EftposChargesALockedTransaction()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var eco = entMan.System<VgEconomySystem>();
            eco.EnsureSetup();
            var eftposSys = entMan.System<VgEftposSystem>();
            var holder = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var customer = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var eftpos = entMan.SpawnEntity("VgEftpos", map.GridCoords);
            var comp = entMan.GetComponent<VgEftposComponent>(eftpos);

            void Do(EntityUid actor, string action, params (string, string)[] args)
            {
                var ev = Act(actor, action, args);
                entMan.EventBus.RaiseLocalEvent(eftpos, ref ev);
            }

            // It comes with its access code on a paper in a small parcel, and pays the station account.
            Assert.That(comp.AccessCode, Is.InRange(1111, 111111));
            Assert.That(entMan.EntityQuery<WrappedParcelComponent>().Count(), Is.EqualTo(1));
            Assert.That(eftposSys.Linked(comp), Is.EqualTo(eco.Station));

            // Point it at the holder's own account: the number and the PIN.
            var shop = eco.CreateAccount("Shop", 0);
            Do(holder, "link", ("account", shop.Number.ToString()), ("pin", (shop.Pin + 1).ToString()));
            Assert.That(eftposSys.Linked(comp), Is.EqualTo(eco.Station), "wrong PIN");
            Do(holder, "link", ("account", shop.Number.ToString()), ("pin", shop.Pin.ToString()));
            Assert.That(eftposSys.Linked(comp), Is.EqualTo(shop));

            Do(holder, "purpose", ("value", "One haircut"));
            Do(holder, "value", ("value", "40"));
            var card = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            var bank = eco.CreateAccount("Buyer", 100, security: VgAccountSecurity.AutoLogin);
            entMan.EnsureComponent<VgIdAccountComponent>(card).AccountNumber = bank.Number;

            // Nothing is charged until the transaction is locked in; once paid, it can't be charged twice.
            eftposSys.Charge((eftpos, comp), customer, card, null, null);
            Assert.That(bank.Money, Is.EqualTo(100));
            Do(holder, "lock");
            Do(holder, "value", ("value", "9000"));
            Assert.That(comp.Amount, Is.EqualTo(40), "locked: the customer sees what they pay");
            eftposSys.Charge((eftpos, comp), customer, card, null, null);
            Assert.That(comp.Paid);
            Assert.That(bank.Money, Is.EqualTo(60));
            Assert.That(shop.Money, Is.EqualTo(40));
            eftposSys.Charge((eftpos, comp), customer, card, null, null);
            Assert.That(bank.Money, Is.EqualTo(60));

            // Resetting it for the next sale takes the access code.
            var code = comp.AccessCode;
            Do(holder, "unlock", ("code", (code + 1).ToString()));
            Assert.That(comp.Locked);
            Do(holder, "unlock", ("code", code.ToString()));
            Assert.That(comp.Locked, Is.False);
            Assert.That(comp.Paid, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ManualsWrapAndParcelsExist()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            foreach (var book in new[] { "VgBookMedicalCloning", "VgBookHydroponicsBeekeeping", "VgBookHydroponicsPodPeople" })
            {
                var uid = entMan.SpawnEntity(book, map.GridCoords);
                Assert.That(entMan.GetComponent<PaperComponent>(uid).Content, Has.Length.GreaterThan(200), book);
            }

            var wrap = entMan.SpawnEntity("VgPackageWrap", map.GridCoords);
            Assert.That(entMan.GetComponent<ParcelWrapComponent>(wrap).ParcelPrototype.Id, Is.EqualTo("VgDelivery"));
            Assert.That(entMan.GetComponent<Content.Shared.Charges.Components.LimitedChargesComponent>(wrap).MaxCharges, Is.EqualTo(24));
        });

        await pair.CleanReturnAsync();
    }
}
