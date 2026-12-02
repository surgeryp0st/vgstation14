using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._VG.Body;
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
}
