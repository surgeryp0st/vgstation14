using System.Linq;
using Content.Server._VG.Genetics;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chemistry;
using Content.Shared.EntityEffects;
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
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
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
        });
        await pair.RunTicksSync(5);

        // vg13 update_body(): the husk overlay, under the clothes.
        await pair.Client.WaitAssertion(() =>
        {
            var clientEnt = pair.Client.EntMan;
            var uid = pair.ToClientUid(human);
            var sprites = clientEnt.System<Robust.Client.GameObjects.SpriteSystem>();
            var sprite = clientEnt.GetComponent<Robust.Client.GameObjects.SpriteComponent>(uid);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), "vg_husk", out var husk, false));
            Assert.That(sprite[husk].Visible);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), "jumpsuit", out var jumpsuit, false));
            Assert.That(husk, Is.LessThan(jumpsuit));
        });

        await server.WaitAssertion(() =>
        {
            var body = entMan.GetComponent<VgBodyComponent>(human);
            entMan.System<RejuvenateSystem>().PerformRejuvenate(human);
            Assert.That(body.Husk || body.Limbs[VgLimbs.Head].Disfigured, Is.False, "rejuvenating heals the face");
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(Identity.Name(human, entMan), Is.EqualTo(realName)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ColdBurnsAreFrostbite()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var body = entMan.GetComponent<VgBodyComponent>(human);
            var burn = server.ProtoMan.Index<DamageTypePrototype>("Burn");

            // vg13 handle_environment(): below the cold limit the burn is WPN_LOW_BODY_TEMP, and the face it takes is
            // frostbitten. It's cleared once the damage is in.
            body.TakingColdDamage = true;
            entMan.System<DamageableSystem>().TryChangeDamage(human, new DamageSpecifier(burn, 45).WithVgZone(VgLimbs.Head), true);
            body.TakingColdDamage = false;
            Assert.That(body.Limbs[VgLimbs.Head].Disfigured, "the frozen face blisters and cracks");
        });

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
    [Test]
    public async Task AcidMeltsFacesAndRezadoneMendsThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var body = entMan.GetComponent<VgBodyComponent>(human);
            var effects = entMan.System<SharedEntityEffectsSystem>();

            // Polytrinic acid on a bare face melts it.
            effects.ApplyEffect(human, new VgAcidFace { Polytrinic = true }, 10);
            Assert.That(body.Limbs[VgLimbs.Head].Disfigured, "polyacid melts the face");
            // vg13 lets a hit of 10+ brute put half of itself into an organ inside the limb, 5% of the time.
            var inHead = body.Organs.Values.Where(o => o.Parent == VgLimbs.Head).Sum(o => o.Damage);
            Assert.That(body.Limbs[VgLimbs.Head].BruteDamage + inHead, Is.EqualTo(15).Within(0.01), "volume x 4, up to 15");

            // A mask keeps it off.
            var masked = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var mask = entMan.SpawnEntity("ClothingMaskGas", map.GridCoords);
            Assert.That(entMan.System<Content.Shared.Inventory.InventorySystem>().TryEquip(masked, mask, "mask", silent: true, force: true));
            effects.ApplyEffect(masked, new VgAcidFace { Polytrinic = true }, 10);
            Assert.That(entMan.GetComponent<VgBodyComponent>(masked).Limbs[VgLimbs.Head].Disfigured, Is.False, "the mask protects it");

            // vg13 rezadone, ticks 16 to 35: the face knits back.
            new VgRepairFace().Apply(new VgReagentArgs(entMan, human, "rezadone", 10, 20, (_, _) => { }, System.Array.Empty<string>()));
            Assert.That(body.Limbs[VgLimbs.Head].Disfigured, Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
