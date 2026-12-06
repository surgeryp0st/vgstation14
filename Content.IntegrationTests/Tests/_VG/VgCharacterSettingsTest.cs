using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server._VG.Preferences;
using Content.Shared._VG.Nutrition;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Inventory;
using Content.Shared.Speech.Components;
using Content.Shared.Traits.Assorted;
using Content.Server.Preferences.Managers;
using Content.Shared._VG.Body;
using Content.Shared._VG.Medical;
using Content.Shared.StationRecords;
using Content.Shared.Hands.Components;
using Robust.Shared.GameObjects;
using Content.Shared._VG.Preferences;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgCharacterSettingsTest : GameTest
{
    [Test]
    public void ChoosingAnArmTakesItsHandAlong()
    {
        var vg = new VgCharacterSettings();

        vg.SetLimb("l_arm", VgLimbChoice.Amputated);
        Assert.That(vg.GetLimb("l_hand"), Is.EqualTo(VgLimbChoice.Amputated));

        vg.SetLimb("l_hand", VgLimbChoice.Normal);
        Assert.That(vg.LimbChoices, Is.Empty);

        vg.SetLimb("r_hand", VgLimbChoice.Peg);
        Assert.That(vg.GetLimb("r_arm"), Is.EqualTo(VgLimbChoice.Normal));
    }

    [Test]
    public void InvalidChoicesAreDropped()
    {
        var vg = new VgCharacterSettings
        {
            Disabilities = VgDisability.Obese | VgDisability.Mute | (VgDisability) (1 << 20),
            LimbChoices = new Dictionary<string, VgLimbChoice> { ["head"] = VgLimbChoice.Amputated },
            OrganChoices = new Dictionary<string, VgOrganChoice> { ["brain"] = VgOrganChoice.Mechanical },
            Underwear = 99,
            WageRatio = 500,
            MedicalRecord = new string('a', 5000),
        };

        vg.EnsureValid("Reptilian");

        Assert.Multiple(() =>
        {
            Assert.That(vg.Disabilities, Is.EqualTo(VgDisability.Mute));
            Assert.That(vg.LimbChoices, Is.Empty);
            Assert.That(vg.OrganChoices, Is.Empty);
            Assert.That(vg.Underwear, Is.Zero);
            Assert.That(vg.WageRatio, Is.EqualTo(100));
            Assert.That(vg.MedicalRecord, Has.Length.EqualTo(VgCharacterSettings.MaxRecordLength));
        });
    }

    [Test]
    public async Task SettingsAreSavedWithTheCharacter()
    {
        var server = Pair.Server;
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        options.UseSqlite(connection);
        var db = new ServerDbSqlite(() => options.Options,
            true,
            server.ResolveDependency<IConfigurationManager>(),
            true,
            server.ResolveDependency<ILogManager>().GetSawmill("db.ops"),
            server.ResolveDependency<ISerializationManager>(),
            false);

        var vg = new VgCharacterSettings
        {
            Disabilities = VgDisability.NeedsGlasses | VgDisability.Vegan,
            Backpack = VgBackpackChoice.MessengerBag,
            Relation = VgNanotrasenRelation.Skeptical,
            BankSecurity = VgBankSecurity.Two,
            WageRatio = 20,
            EmploymentRecord = "Worked at Box.",
        };
        vg.SetLimb("r_leg", VgLimbChoice.Prosthesis);
        vg.SetOrgan("heart", VgOrganChoice.Assisted);

        var profile = new HumanoidCharacterProfile
        {
            Name = "Urist McVg",
            Species = "Human",
            Age = 30,
            Appearance = new(Color.Azure, Color.Beige, new()),
        }.WithVg(vg);

        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, profile);
        var saved = await db.GetPlayerPreferencesAsync(user);
        var preferences = (ServerPreferencesManager) server.ResolveDependency<IServerPreferencesManager>();
        var loaded = preferences.ConvertProfiles(saved!.Profiles.Find(p => p.Slot == 0));

        Assert.That(loaded.Vg, Is.EqualTo(vg));
        Assert.That(loaded.MemberwiseEquals(profile));
    }

    [Test]
    public async Task ChosenLimbsAndOrgansAreOnTheBody()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var vg = new VgCharacterSettings();
        vg.SetLimb("l_arm", VgLimbChoice.Amputated);
        vg.SetLimb("r_leg", VgLimbChoice.Prosthesis);
        vg.SetLimb("l_foot", VgLimbChoice.Peg);
        vg.SetOrgan("heart", VgOrganChoice.Assisted);
        vg.SetOrgan("lungs", VgOrganChoice.Mechanical);

        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var mob = entities.SpawnEntity("MobHuman", map.GridCoords);
            var body = entities.GetComponent<VgBodyComponent>(mob);

            entities.System<SharedVgBodySystem>().ApplyPreferences((mob, body), vg);

            Assert.Multiple(() =>
            {
                Assert.That(body.Limbs["l_arm"].IsExisting, Is.False);
                Assert.That(body.Limbs["l_hand"].IsExisting, Is.False);
                Assert.That(entities.GetComponent<HandsComponent>(mob).Count, Is.EqualTo(1));
                Assert.That(body.Limbs["r_leg"].IsRobotic);
                Assert.That(body.Limbs["r_foot"].IsRobotic);
                Assert.That(body.Limbs["l_foot"].IsPeg);
                Assert.That(body.Limbs["l_leg"].IsOrganic);
                Assert.That(body.Organs["heart"].Robotic, Is.EqualTo(1));
                Assert.That(body.Organs["lungs"].Robotic, Is.EqualTo(2));
            });
        });
    }

    [Test]
    public async Task ChosenHandicapsAreOnTheCharacter()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var vg = new VgCharacterSettings
        {
            Disabilities = VgDisability.NeedsGlasses | VgDisability.Obese | VgDisability.Lisp | VgDisability.Deaf |
                           VgDisability.Asthma | VgDisability.Seizures,
        };

        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var mob = entities.SpawnEntity("MobHuman", map.GridCoords);

            entities.System<VgSpawnPreferencesSystem>().Apply(mob, vg);

            var inventory = entities.System<InventorySystem>();
            var handicaps = entities.System<VgHandicapSystem>();
            handicaps.Seizure(mob);
            handicaps.AsthmaAttack(mob);

            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(mob, "eyes", out _), "no glasses");
                Assert.That(entities.GetComponent<PermanentBlindnessComponent>(mob).Blindness, Is.EqualTo(4));
                Assert.That(entities.System<Content.Server._VG.Genetics.VgGeneticsSystem>().HasGene(mob, "VgGeneLisp"), "the lisp gene is on");
                Assert.That(entities.System<Content.Server._VG.Genetics.VgGeneticsSystem>().HasGene(mob, "VgGeneEpilepsy"));
                Assert.That(entities.GetComponent<VgNutritionComponent>(mob).Fat);
                Assert.That(handicaps.IsDeaf(mob));
            });
        });

        // The asthma and seizures run on Life() ticks without trouble.
        await Pair.RunSeconds(6);
    }

    [Test]
    public async Task WrittenRecordsReachTheStationAndTheCharacter()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        var profile = new HumanoidCharacterProfile().WithVg(new VgCharacterSettings
        {
            EmploymentRecord = "Worked at Box.",
            SecurityRecord = "Stole a pen.",
        });

        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var record = new GeneralStationRecord();
            entities.System<VgSpawnPreferencesSystem>().ApplyRecords(record, profile.Vg);

            var mob = entities.SpawnEntity("MobHuman", map.GridCoords);
            entities.System<VgSpawnPreferencesSystem>().ApplyMedicalNotes(mob, "Allergic to honk.");

            Assert.Multiple(() =>
            {
                Assert.That(record.VgEmploymentNotes, Is.EqualTo("Worked at Box."));
                Assert.That(record.VgSecurityNotes, Is.EqualTo("Stole a pen."));
                Assert.That(entities.GetComponent<VgMedicalRecordComponent>(mob).Notes, Is.EqualTo("Allergic to honk."));
            });
        });
    }

    [Test]
    public async Task TheBagFollowsTheChosenStyle()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var inventory = entities.System<InventorySystem>();
            var spawn = entities.System<VgSpawnPreferencesSystem>();
            var mob = entities.SpawnEntity("MobHuman", map.GridCoords);
            var bag = entities.SpawnEntity("ClothingBackpackDuffelMedical", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, bag, "back", force: true));

            string Worn()
            {
                inventory.TryGetSlotEntity(mob, "back", out var worn);
                return worn is { } uid ? entities.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID : "";
            }

            spawn.SetBackpack(mob, VgBackpackChoice.Satchel);
            Assert.That(Worn(), Is.EqualTo("ClothingBackpackSatchelMedical"));
            spawn.SetBackpack(mob, VgBackpackChoice.MessengerBag);
            Assert.That(Worn(), Is.EqualTo("VgClothingBackpackMessengerMedical"));
        });

        await Pair.RunTicksSync(5);
    }
}
