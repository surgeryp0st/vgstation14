using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Economy;
using Content.Shared._VG.Economy;
using Content.Shared.Access.Systems;
using Robust.Server.Player;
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
}
