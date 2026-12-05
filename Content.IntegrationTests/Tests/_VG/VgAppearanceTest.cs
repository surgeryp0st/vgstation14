using Content.Server._VG.Genetics;
using Content.Shared._VG.Body;
using Content.Shared._VG.Genetics;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Administration.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 disfigured faces, husks and the hulk's green: what the face and skin show.</summary>
[TestFixture]
public sealed class VgAppearanceTest
{
    [Test]
    public async Task DisfiguredFacesAndHusks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid human = default;
        string realName = string.Empty;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(human);
            realName = entMan.GetComponent<MetaDataComponent>(human).EntityName;
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Identity.Name(human, entMan), Is.EqualTo(realName));

            // vg13 head take_damage(): more than 40 burn on the head.
            var burn = server.ProtoMan.Index<DamageTypePrototype>("Burn");
            entMan.System<DamageableSystem>().TryChangeDamage(human, new DamageSpecifier(burn, 45).WithVgZone(VgLimbs.Head), true);
            var body = entMan.GetComponent<VgBodyComponent>(human);
            Assert.That(body.Limbs[VgLimbs.Head].Disfigured, "the face melts");
            Assert.That(body.Husk, Is.False);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Identity.Name(human, entMan), Is.Not.EqualTo(realName), "nobody can tell who it is");

            // Burnt past dead: a husk, in the husk's colour.
            var burn = server.ProtoMan.Index<DamageTypePrototype>("Burn");
            entMan.System<DamageableSystem>().TryChangeDamage(human, new DamageSpecifier(burn, 250), true);
            var body = entMan.GetComponent<VgBodyComponent>(human);
            Assert.That(body.Husk);

            entMan.System<RejuvenateSystem>().PerformRejuvenate(human);
            Assert.That(body.Husk || body.Limbs[VgLimbs.Head].Disfigured, Is.False, "rejuvenating heals the face");
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(Identity.Name(human, entMan), Is.EqualTo(realName)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HulksAreGreen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var dna = entMan.GetComponent<VgDnaComponent>(human);
            entMan.System<Content.Server._VG.Genetics.VgHulkSystem>().StartHulk((human, dna), TimeSpan.FromSeconds(30));
            Assert.That(SkinColor(entMan, human), Is.EqualTo(VgGeneticsSystem.HulkTone));
        });

        await pair.CleanReturnAsync();
    }

    private static Color SkinColor(IEntityManager entMan, EntityUid uid)
    {
        var visual = entMan.System<Content.Shared.Body.SharedVisualBodySystem>();
        Assert.That(visual.TryGatherMarkingsData(uid, null, out var profiles, out _, out _));
        foreach (var profile in profiles.Values)
            return profile.SkinColor;
        return default;
    }
}
