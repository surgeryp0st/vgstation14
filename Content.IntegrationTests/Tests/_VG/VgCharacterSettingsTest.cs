using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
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
}
