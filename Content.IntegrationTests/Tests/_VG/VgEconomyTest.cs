using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Access.Systems;
using Robust.Server.Player;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgEconomyTest
{
    [Test]
    public async Task CardPaymentsFollowVg13()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var eco = entMan.System<VgEconomySystem>();
            eco.EnsureSetup();
            var shop = eco.Vendor!;
            var messages = new List<string>();

            var card = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            var bank = eco.CreateAccount("Test Person", 100);
            eco.Log(bank, "test", 0, "test"); // registers it
            entMan.EnsureComponent<VgIdAccountComponent>(card).AccountNumber = bank.Number;
            var wallet = eco.GetWallet(card);
            wallet.Money = 30;

            // The wallet pays first.
            Assert.That(eco.TryChargeCard(card, null, 20, shop, "snack", "Vendor", null, null, messages), Is.EqualTo(VgChargeResult.Success));
            Assert.That(wallet.Money, Is.EqualTo(10));
            Assert.That(bank.Money, Is.EqualTo(100));
            Assert.That(shop.Money, Is.EqualTo(20));

            // More than the wallet holds: vg13 asks whether to spend the rest of it first.
            Assert.That(eco.TryChargeCard(card, null, 50, shop, "meal", "Vendor", null, null, messages), Is.EqualTo(VgChargeResult.NeedWalletChoice));
            Assert.That(eco.TryChargeCard(card, null, 50, shop, "meal", "Vendor", null, true, messages), Is.EqualTo(VgChargeResult.Success));
            Assert.That(wallet.Money, Is.EqualTo(0));
            Assert.That(bank.Money, Is.EqualTo(60), "the bank paid the other 40");

            // Wallet empty: straight to the bank, no question.
            Assert.That(eco.TryChargeCard(card, null, 10, shop, "gum", "Vendor", null, null, messages), Is.EqualTo(VgChargeResult.Success));
            Assert.That(bank.Money, Is.EqualTo(50));

            Assert.That(eco.TryChargeCard(card, null, 500, shop, "car", "Vendor", null, null, messages), Is.EqualTo(VgChargeResult.NotEnoughFunds));
            Assert.That(bank.Money, Is.EqualTo(50), "a failed payment takes nothing");

            // Security level two: the PIN every time, and the card must be there.
            bank.Security = VgAccountSecurity.CardAndManualLogin;
            Assert.That(eco.TryChargeCard(card, null, 5, shop, "pen", "Vendor", null, null, messages), Is.EqualTo(VgChargeResult.NeedPin));
            Assert.That(eco.TryChargeCard(card, null, 5, shop, "pen", "Vendor", bank.Pin + 1, null, messages), Is.EqualTo(VgChargeResult.BadAccountPin));
            Assert.That(eco.TryChargeCard(card, null, 5, shop, "pen", "Vendor", bank.Pin, null, messages), Is.EqualTo(VgChargeResult.Success));
            Assert.That(eco.TryChargeCard(null, bank.Number, 5, shop, "pen", "Vendor", bank.Pin, null, messages), Is.EqualTo(VgChargeResult.SecurityLevel), "card not present");
            Assert.That(bank.Money, Is.EqualTo(45));

            // Both sides are logged.
            Assert.That(bank.Log.Last().Amount, Is.EqualTo(-5));
            Assert.That(shop.Log.Last().Amount, Is.EqualTo(5));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PayrollScalesWithTheStationAccount()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var eco = server.EntMan.System<VgEconomySystem>();
            eco.EnsureSetup();
            var worker = eco.CreateAccount("Worker", 0, wage: 50);
            eco.Log(worker, "test", 0, "test");
            eco.StationAllowance += 50 + 5;

            // Seven departments at 100 plus the worker's 50, each with 10% overhead: the modifier is 1.1.
            eco.PayStationAllowance();
            eco.WagePayout();
            Assert.That(eco.PayrollModifier, Is.EqualTo(1.1).Within(0.001));
            Assert.That(worker.Money, Is.EqualTo(55));
            Assert.That(eco.GetDepartment("Medical")!.Money, Is.EqualTo(VgEconomySystem.DepartmentStartFunds + 110));

            // Spend the station's money and wages fall to match.
            eco.Station!.Money /= 2; // $825 -> $412 for $750 of wages
            eco.WagePayout();
            Assert.That(eco.PayrollModifier, Is.EqualTo(412.0 / 750).Within(0.001));
            Assert.That(worker.Money, Is.EqualTo(55 + 27), "50 x 0.549 = 27.47, rounded to 27");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CrewSpawnWithAccounts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var eco = entMan.System<VgEconomySystem>();
            var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
            Assert.That(session.AttachedEntity, Is.Not.Null, "the player spawned into the round");
            var mob = session.AttachedEntity!.Value;

            Assert.That(entMan.System<SharedIdCardSystem>().TryFindIdCard(mob, out var card), "the crew member has an ID");
            var account = eco.GetCardAccount(card);
            Assert.That(account, Is.Not.Null, "the ID is tied to a bank account");
            Assert.That(account!.Money, Is.InRange(100, 250));
            Assert.That(account.WageGain, Is.GreaterThan(0));
            Assert.That(eco.GetWallet(card).Money, Is.InRange(100, 250), "the ID's virtual wallet has starting money");
            Assert.That(eco.Station!.Money, Is.GreaterThan(0), "the first station allowance went out");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpesosBecomeCreditChips()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid briefcase = default;

        await server.WaitPost(() =>
        {
            entMan.SpawnEntity("SpaceCash2500", map.GridCoords);
            briefcase = entMan.SpawnEntity("BriefcaseSyndieLobbyingBundleFilled", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var cash = entMan.System<VgCashSystem>();
            var stacks = entMan.System<SharedStackSystem>();
            var containers = entMan.System<SharedContainerSystem>();

            Assert.That(entMan.Count<Content.Shared.Cargo.Components.CashComponent>(), Is.Zero, "no spesos are left");

            int loose = 0, inCase = 0, chipStacks = 0;
            var query = entMan.EntityQueryEnumerator<VgCashComponent>();
            while (query.MoveNext(out var uid, out var chip))
            {
                Assert.That(stacks.GetCount(uid), Is.InRange(1, SharedVgCashSystem.MaxStack));
                chipStacks++;
                if (containers.TryGetContainingContainer((uid, null, null), out var c) && c.Owner == briefcase)
                    inCase += cash.GetWorth((uid, chip));
                else
                    loose += cash.GetWorth((uid, chip));
            }

            // vg13's dispense_cash: $2,500 is two 1000 chips and five 100 chips.
            Assert.That(loose, Is.EqualTo(2500));
            Assert.That(inCase, Is.EqualTo(30000), "the briefcase's spesos turned into chips inside it");
            Assert.That(chipStacks, Is.EqualTo(2 + 3), "a 1000 stack and a 100 stack, then three full 1000 stacks");

            var fortune = cash.DispenseCash(250000, map.GridCoords);
            Assert.That(fortune, Has.Count.EqualTo(1), "a fortune is one chip");
            Assert.That(cash.GetWorth(fortune[0]), Is.EqualTo(250000));

            var change = cash.DispenseCash(1234, map.GridCoords);
            Assert.That(change.Sum(c => cash.GetWorth(c)), Is.EqualTo(1234));
            Assert.That(change, Has.Count.EqualTo(4));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AtmFollowsVg13()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var eco = entMan.System<VgEconomySystem>();
            var cash = entMan.System<VgCashSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var nano = entMan.System<VgNanoUiSystem>();
            eco.EnsureSetup();

            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var atm = entMan.SpawnEntity("VgAtm", map.GridCoords);
            var comp = entMan.GetComponent<VgAtmComponent>(atm);
            var bank = eco.CreateAccount("Bob", 500, security: VgAccountSecurity.ManualLogin);
            eco.Log(bank, "test", 0, "test");
            var friend = eco.CreateAccount("Alice", 0);
            eco.Log(friend, "test", 0, "test");

            void Act(string action, params (string, string)[] args)
            {
                var ev = new VgNanoActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(atm, ref ev);
            }

            Assert.That(comp.MachineId, Does.Contain("ATM #"));
            Assert.DoesNotThrow(() => nano.GetData(atm, user), "the logged-out window has data");

            Act("login", ("account", bank.Number.ToString()), ("pin", (bank.Pin + 1).ToString()));
            Assert.That(comp.Account, Is.Zero, "a wrong PIN doesn't log in");
            Act("login", ("account", bank.Number.ToString()), ("pin", bank.Pin.ToString()));
            Assert.That(comp.Account, Is.EqualTo(bank.Number));
            Assert.DoesNotThrow(() => nano.GetData(atm, user));

            // No ID worn: vg13 hands over cash.
            Act("withdraw", ("value", "123"));
            Assert.That(bank.Money, Is.EqualTo(377));
            var held = hands.EnumerateHeld(user).Where(entMan.HasComponent<VgCashComponent>).Sum(c => cash.GetWorth(c));
            var floor = entMan.EntityQuery<VgCashComponent>().Sum(c => cash.GetWorth((c.Owner, c)));
            Assert.That(floor, Is.EqualTo(123), "the chips came out");
            Assert.That(held, Is.GreaterThan(0), "into the user's hands");

            Act("withdraw", ("value", "-5"));
            Act("withdraw", ("value", "9999"));
            Assert.That(bank.Money, Is.EqualTo(377), "bad amounts and overdrafts do nothing");

            Act("transfer", ("target", friend.Number.ToString()), ("value", "77"), ("purpose", "lunch"));
            Assert.That(bank.Money, Is.EqualTo(300));
            Assert.That(friend.Money, Is.EqualTo(77));
            Assert.That(friend.Log.Last().Purpose, Is.EqualTo("lunch"));

            Act("statement");
            var paper = entMan.EntityQuery<Content.Shared.Paper.PaperComponent>().Single();
            Assert.That(paper.Content, Does.Contain("Account holder:").And.Contain("Bob").And.Contain("$300"));

            Act("screen", ("value", "3"));
            Assert.DoesNotThrow(() => nano.GetData(atm, user), "the log screen has data");

            Act("security", ("value", "5"));
            Assert.That(bank.Security, Is.EqualTo(VgAccountSecurity.CardAndManualLogin), "clamped to two");

            // Lockdown: more than three wrong PINs in a row on one account.
            Act("logout");
            Assert.That(comp.Account, Is.Zero);
            bank.Security = VgAccountSecurity.ManualLogin;
            for (var i = 0; i < 5; i++)
                Act("login", ("account", bank.Number.ToString()), ("pin", (bank.Pin + 1).ToString()));
            Act("login", ("account", bank.Number.ToString()), ("pin", bank.Pin.ToString()));
            Assert.That(comp.Account, Is.Zero, "locked down: even the right PIN is refused");
            Assert.That(bank.Log.Any(t => t.Purpose == "Unauthorised login attempt"));
        });

        await pair.CleanReturnAsync();
    }
}
