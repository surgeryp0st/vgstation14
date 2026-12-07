using System.Linq;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Server._VG.Vending;
using Content.Shared._VG.Economy;
using Content.Shared._VG.Vending;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgVendingTest
{
    /// <summary>vg13's machines' stock, prices and premium items (Tools/_VG/vending/gen_vending.py).</summary>
    [Test]
    public async Task MachinesHaveVg13Stock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var snack = entMan.SpawnEntity("VendingMachineSnack", map.GridCoords);
            var stock = entMan.GetComponent<VendingMachineComponent>(snack).Inventory;
            Assert.That(stock.ContainsKey("VgFoodCandy") && stock["VgFoodCandy"].Amount == 6, "vg13 snacks, full");
            Assert.That(stock.ContainsKey("FoodSnackChocolate"), Is.False, "not SS14's");
            Assert.That(entMan.GetComponent<VgVendingComponent>(snack).Prices["VgFoodCandy"], Is.EqualTo(8));

            var coffee = entMan.SpawnEntity("VendingMachineCoffee", map.GridCoords);
            Assert.That(entMan.GetComponent<VendingMachineComponent>(coffee).Inventory.ContainsKey("VgDrinkEspresso"));
            Assert.That(entMan.GetComponent<VgVendingComponent>(coffee).PremiumStock["VgDrinkThermos"], Is.EqualTo(3u));

            var dinnerware = entMan.SpawnEntity("VendingMachineDinnerware", map.GridCoords);
            Assert.That(entMan.GetComponent<VendingMachineComponent>(dinnerware).Inventory.ContainsKey("VgTrashBowl"));

            // The second batch: every listed machine starts full of vg13's stock, and what it lists exists.
            var expected = new (string Machine, string Item, uint Amount)[]
            {
                ("VendingMachineCigs", "VgCigPackGoldenCarp", 10),
                ("VendingMachineWallMedical", "SyringeInaprovaline", 4),
                ("VgVendingMachineWallMedical2", "VgSyringeAntiToxin", 3),
                ("VendingMachineMedical", "VgBottleCharcoal", 4),
                ("VendingMachineBooze", "VgDrinkBottleTriplesec", 5),
                ("VendingMachineNutri", "VgBottleEZNutrient", 30),
                ("VendingMachineYouTool", "Crowbar", 5),
                ("VendingMachineVendomat", "VgInfraredEmitter", 6),
                ("VendingMachineRobotics", "PowerCellHigh", 12),
                ("VendingMachineSec", "VgTapeRollPolice", 5),
                ("VendingMachineEngivend", "VgBottleSulphuricAcid", 3),
                ("VendingMachineSovietSoda", "VgDrinkPlasticWater", 10),
                ("VgVendingMachineGroans", "VgDrinkGroans", 10),
                ("VgVendingMachineNuka", "VgDrinkSodaCansNuka", 15),
                ("VgVendingMachineZamSnax", "VgFoodZamitos", 8),
                ("VgVendingMachineOffLicence", "VgDrinkSodaCansBlebweiser", 6),
                // The clothing machines (vg13's clothing: Tools/_VG/clothing/gen_clothing.py).
                ("VendingMachineTheater", "VgClothingBoxChickensuit", 5),
                ("VendingMachineChapel", "VgClothingUnderRankChaplain", 2),
                ("VendingMachineMagivend", "VgClothingBoxWizardRobes", 5),
                ("VgVendingMachineHatlord", "ClothingHeadHatBowlerHat", 10),
                ("VgVendingMachineShoelord", "ClothingShoesColorBlack", 10),
                ("VgVendingMachineSuitlord", "ClothingUniformJumpsuitColorBlack", 10),
                ("VgVendingMachineBarber", "VgClothingHeadBarber", 4),
                ("VgVendingMachineSnow", "VgClothingShoesWinterboots", 10),
                ("VgVendingMachineSoviet", "VgClothingUnderSoviet", 20),
                ("VgVendingMachineSyndicateSuits", "VgClothingUnderSyndicateCombat", 2),
                ("VgVendingMachineTeamSecurity", "VgFoodDonitos", 10),
            };
            foreach (var (machine, item, amount) in expected)
            {
                var uid = entMan.SpawnEntity(machine, map.GridCoords);
                var inv = entMan.GetComponent<VendingMachineComponent>(uid).Inventory;
                Assert.That(inv.TryGetValue(item, out var entry) && entry.Amount == amount, $"{machine}: {amount} {item}");
            }

            var cigs = entMan.SpawnEntity("VendingMachineCigs", map.GridCoords);
            var cigVend = entMan.GetComponent<VgVendingComponent>(cigs);
            Assert.That(cigVend.Prices["VgCigPackGoldenCarp"], Is.EqualTo(50));
            Assert.That(cigVend.PremiumStock["VgCigPackLuckyStrikeDeluxe"], Is.EqualTo(5u));
            Assert.That(entMan.GetComponent<VendingMachineComponent>(cigs).ContrabandInventory.ContainsKey("VgCigPackRedSuits"));

            // vg13's Groans Soda rolls one of five flavours: its own name, and its extras on top of the discount.
            var flavorSys = entMan.System<Content.Server._VG.Nutrition.VgRandomFlavorSystem>();
            var groans = entMan.SpawnEntity("VgDrinkGroans", map.GridCoords);
            Assert.That(entMan.GetComponent<MetaDataComponent>(groans).EntityName, Does.StartWith("Groans Soda: "));
            flavorSys.SetFlavor((groans, entMan.GetComponent<Content.Shared._VG.Nutrition.VgRandomFlavorComponent>(groans)), 2);
            Assert.That(entMan.GetComponent<MetaDataComponent>(groans).EntityName, Is.EqualTo("Groans Soda: Zero Calories"));
            entMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>().TryGetSolution(groans, "drink", out _, out var soda);
            Assert.That(soda!.GetTotalPrototypeQuantity("discount"), Is.GreaterThanOrEqualTo(Content.Shared.FixedPoint.FixedPoint2.New(10)));
            // On top of what it rolled as it spawned (which may have been Zero Calories too).
            Assert.That(soda.GetTotalPrototypeQuantity("Nutriment"), Is.GreaterThanOrEqualTo(Content.Shared.FixedPoint.FixedPoint2.New(20)));

            // vg13's packets hold six.
            var pack = entMan.SpawnEntity("VgCigPackStarlights", map.GridCoords);
            Assert.That(entMan.System<SharedContainerSystem>().GetContainer(pack, "storagebase").ContainedEntities, Has.Count.EqualTo(6));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VendingFollowsVg13()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid user = default, machine = default, card = default;
        VgMoneyAccount bank = default!;
        VgEconomySystem eco = default!;
        VgVendingSystem vending = default!;
        VgVendingComponent vg = default!;

        int Count(string proto) => entMan.AllEntities<MetaDataComponent>()
            .Count(e => !entMan.IsQueuedForDeletion(e) && e.Comp.EntityPrototype?.ID == proto);

        await server.WaitAssertion(() =>
        {
            eco = entMan.System<VgEconomySystem>();
            vending = entMan.System<VgVendingSystem>();
            eco.EnsureSetup();

            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            machine = entMan.SpawnEntity("VendingMachineCola", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);
        });
        await pair.RunTicksSync(5); // the power system applies it on its tick

        await server.WaitAssertion(() =>
        {
            vg = entMan.GetComponent<VgVendingComponent>(machine);
            var stock = entMan.GetComponent<VendingMachineComponent>(machine).Inventory;
            stock["VgDrinkSodaCansCola"].Amount = 5;
            stock["VgDrinkSodaCansStarkist"].Amount = 5;
            vg.Prices["VgDrinkSodaCansStarkist"] = 15;
            vg.Prices.Remove("VgDrinkSodaCansCola");

            Assert.DoesNotThrow(() => entMan.System<VgNanoUiSystem>().GetData(machine, user), "the window has data");

            Assert.That(entMan.System<Content.Server.VendingMachines.VendingMachineSystem>().VgCanVend((machine, null, null)), "the machine can vend");
            // Free: vends at once.
            vending.TrySelect((machine, vg), user, "VgDrinkSodaCansCola", VgVendSource.Regular);
            Assert.That(vg.Selected, Is.Null);
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 3)); // past the vend animation

        await server.WaitAssertion(() =>
        {
            Assert.That(Count("VgDrinkSodaCansCola"), Is.EqualTo(1), "the free can came out");

            // Priced: the pay screen, then $20 in chips pays $15 and gives $5 change.
            vending.TrySelect((machine, vg), user, "VgDrinkSodaCansStarkist", VgVendSource.Regular);
            Assert.That(vg.Selected, Is.EqualTo("VgDrinkSodaCansStarkist"));
            Assert.DoesNotThrow(() => entMan.System<VgNanoUiSystem>().GetData(machine, user), "the pay screen has data");
            var chips = entMan.SpawnEntity("VgSpaceCash10", map.GridCoords);
            entMan.System<SharedStackSystem>().SetCount(chips, 2);
            var vendorBefore = eco.Vendor!.Money;
            vending.PayWithCash((machine, vg), user, chips);
            Assert.That(vg.Selected, Is.Null, "paid");
            Assert.That(eco.Vendor.Money, Is.EqualTo(vendorBefore + 15));
            Assert.That(Count("VgSpaceCash"), Is.EqualTo(1), "five $1 chips of change, one stack");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 3)); // past the vend animation

        await server.WaitAssertion(() =>
        {
            Assert.That(Count("VgDrinkSodaCansStarkist"), Is.EqualTo(1));

            // Card: the wallet can't cover it, so vg13 asks whether to spend what's in it first.
            card = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            bank = eco.CreateAccount("Buyer", 100, security: VgAccountSecurity.AutoLogin);
            eco.Log(bank, "test", 0, "test");
            entMan.EnsureComponent<VgIdAccountComponent>(card).AccountNumber = bank.Number;
            eco.GetWallet(card).Money = 5;

            vending.TrySelect((machine, vg), user, "VgDrinkSodaCansStarkist", VgVendSource.Regular);
            vending.PayWithCard((machine, vg), user, card, null, null);
            Assert.That(vg.Prompt, Is.EqualTo(VgVendPrompt.WalletChoice));
            vending.PayWithCard((machine, vg), user, card, null, true);
            Assert.That(vg.Selected, Is.Null);
            Assert.That(eco.GetWallet(card).Money, Is.Zero);
            Assert.That(bank.Money, Is.EqualTo(90));

            // Cancelling hands back the cash put in.
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 3)); // past the vend animation

        await server.WaitAssertion(() =>
        {
            Assert.That(Count("VgDrinkSodaCansStarkist"), Is.EqualTo(2));

            vending.TrySelect((machine, vg), user, "VgDrinkSodaCansStarkist", VgVendSource.Regular);
            var chip = entMan.SpawnEntity("VgSpaceCash10", map.GridCoords);
            vending.PayWithCash((machine, vg), user, chip);
            Assert.That(vg.CreditsHeld, Is.EqualTo(10));
            vending.Cancel((machine, vg));
            Assert.That(vg.Selected, Is.Null);
            Assert.That(vg.CreditsHeld, Is.Zero);
            Assert.That(Count("VgSpaceCash10"), Is.EqualTo(1), "the $10 came back");

            // Premium: needs a coin, and eats it.
            vg.PremiumStock["DrinkSpaceMountainWindCan"] = 1;
            vending.TrySelect((machine, vg), user, "DrinkSpaceMountainWindCan", VgVendSource.Premium);
            Assert.That(vg.PremiumStock["DrinkSpaceMountainWindCan"], Is.EqualTo(1), "no coin, no item");
            var coin = entMan.SpawnEntity("VgCoinIron", map.GridCoords);
            // vg13 accepted_coins: the slot takes coins and Choco-Coins, wrapped or not, and nothing else.
            Assert.That(vending.TakesCoin(coin));
            Assert.That(vending.TakesCoin(entMan.SpawnEntity("VgFoodChococoin", map.GridCoords)));
            Assert.That(vending.TakesCoin(entMan.SpawnEntity("VgFoodChococoinWrapped", map.GridCoords)));
            Assert.That(vending.TakesCoin(entMan.SpawnEntity("VgFoodCandy", map.GridCoords)), Is.False);
            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(coin, containers.GetContainer(machine, VgVendingSystem.CoinContainer)));
            vending.TrySelect((machine, vg), user, "DrinkSpaceMountainWindCan", VgVendSource.Premium);
            Assert.That(vg.PremiumStock["DrinkSpaceMountainWindCan"], Is.Zero);
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 3)); // past the vend animation

        await server.WaitAssertion(() =>
        {
            Assert.That(Count("DrinkSpaceMountainWindCan"), Is.EqualTo(1));
            Assert.That(Count("VgCoinIron"), Is.Zero, "the coin was swallowed");

            // vg13's four wires, each doing what vg13's does.
            var wires = entMan.GetComponent<Content.Server.Wires.WiresComponent>(machine);
            Assert.That(wires.WiresList.Select(w => w.Action?.GetType().Name), Is.EquivalentTo(new[]
            {
                nameof(VgVendingFiringWireAction), nameof(VgVendingContrabandWireAction),
                nameof(VgVendingShockWireAction), nameof(VgVendingIdScanWireAction),
            }));
            var vend = entMan.GetComponent<VendingMachineComponent>(machine);
            var contraband = wires.WiresList.Single(w => w.Action is VgVendingContrabandWireAction);
            contraband.Action!.Pulse(user, contraband);
            Assert.That(vend.Contraband, "pulsing the contraband wire shows the hidden stock");
            contraband.Action.Cut(user, contraband);
            Assert.That(vend.Contraband, Is.False, "cutting it hides it");

            var firing = wires.WiresList.Single(w => w.Action is VgVendingFiringWireAction);
            firing.Action!.Cut(user, firing);
            Assert.That(entMan.HasComponent<Content.Server.VendingMachines.Components.VendingMachineShootComponent>(machine));
            firing.Action.Mend(user, firing);
            Assert.That(entMan.HasComponent<Content.Server.VendingMachines.Components.VendingMachineShootComponent>(machine), Is.False);

            var shock = wires.WiresList.Single(w => w.Action is VgVendingShockWireAction);
            shock.Action!.Pulse(user, shock);
            Assert.That(vending.IsElectrified(machine), "a pulse electrifies it");
            Assert.That(vg.ElectrifiedUntil, Is.Not.Null, "for 30 seconds");
        });
        await pair.RunTicksSync(1);

        await server.WaitAssertion(() =>
        {
            var shock = entMan.GetComponent<Content.Server.Wires.WiresComponent>(machine).WiresList.Single(w => w.Action is VgVendingShockWireAction);
            shock.Action!.Cut(user, shock);
            Assert.That(vending.IsElectrified(machine), "cut: live for good");
            Assert.That(vg.ElectrifiedUntil, Is.Null);
            shock.Action.Mend(user, shock);
            Assert.That(vending.IsElectrified(machine), Is.False, "mended: safe");
        });

        await pair.CleanReturnAsync();
    }
}
