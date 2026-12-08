using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Guns;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's gun handling beyond loading and firing: spent shells kept until the pump, the L6's cover, AUTOMAGDROP,
///     the Bison's ray, shooting yourself, what projectiles do on a hit, and the parts that go on guns.
/// </summary>
[TestFixture]
[TestOf(typeof(VgGunPartsComponent))]
public sealed class VgGunHandlingTest
{
    private static int Rounds(IEntityManager entMan, EntityUid gun)
    {
        var ev = new GetAmmoCountEvent();
        entMan.EventBus.RaiseLocalEvent(gun, ref ev);
        return ev.Count;
    }

    private static string State(IEntityManager entMan, EntityUid gun)
    {
        entMan.System<SharedAppearanceSystem>().TryGetData<string>(gun, VgFirearmVisuals.State, out var state);
        return state;
    }

    private static bool Shoot(IEntityManager entMan, EntityUid user, EntityUid gun, EntityUid? target = null)
    {
        var where = target != null
            ? entMan.GetComponent<TransformComponent>(target.Value).Coordinates
            : new EntityCoordinates(user, new System.Numerics.Vector2(3, 0));
        return entMan.System<SharedGunSystem>().AttemptShoot(user, (gun, entMan.GetComponent<GunComponent>(gun)), where, target);
    }

    private static float Damage(IEntityManager entMan, EntityUid uid)
    {
        return entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage((uid, entMan.GetComponent<DamageableComponent>(uid))).Float();
    }

    /// <summary>
    ///     A pump gun keeps the fired shell until the next pump throws it out; the L6 fires only with its cover shut
    ///     and gives up its magazine only with it open; an AUTOMAGDROP pistol drops its magazine after the last round.
    /// </summary>
    [Test]
    public async Task CasingsCoversAndMagazines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var interaction = entMan.System<SharedInteractionSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var guns = entMan.System<SharedGunSystem>();
        EntityUid human = default, gun = default;

        EntityUid? Magazine() => containers.TryGetContainer(gun, "gun_magazine", out var m) && m.ContainedEntities.Count > 0
            ? m.ContainedEntities[0]
            : null;
        int Spent() => containers.TryGetContainer(gun, SharedGunSystem.VgSpentChamber, out var c) ? c.ContainedEntities.Count : 0;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunShotgun", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(40);
        var loaded = 0;
        await server.WaitAssertion(() =>
        {
            loaded = Rounds(entMan, gun);
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Shoot(entMan, human, gun), "pumped: it fires");
        });
        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(loaded - 1));
            Assert.That(Spent(), Is.EqualTo(1), "the fired shell stays in the gun");
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Spent(), Is.EqualTo(0), "the pump throws it out");
            Assert.That(entMan.GetComponent<VgFirearmComponent>(gun).Pumped, "and chambers the next");
            entMan.DeleteEntity(gun);

            // The L6.
            gun = entMan.SpawnEntity("VgGunL6Saw", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            var vg = entMan.GetComponent<VgFirearmComponent>(gun);
            Assert.That(State(entMan, gun), Does.StartWith("l6closed"));
            Assert.That(guns.VgFirearmCoverInteract((gun, vg), human, null), Is.False, "cover shut: the magazine stays");
            interaction.UseInHandInteraction(human, gun);
            Assert.That(vg.CoverOpen, "use in hand opens the cover");
            Assert.That(State(entMan, gun), Does.StartWith("l6open"));
            Assert.That(Shoot(entMan, human, gun), Is.False, "cover open: no shot");
            Assert.That(guns.VgFirearmCoverInteract((gun, vg), human, null), "cover open: the magazine comes out");
            Assert.That(Magazine(), Is.Null);
            interaction.UseInHandInteraction(human, gun);
            Assert.That(vg.CoverOpen, Is.False);
            Assert.That(State(entMan, gun), Is.EqualTo("l6closed-empty"));
            foreach (var held in hands.EnumerateHeld(human).ToList())
            {
                entMan.DeleteEntity(held);
            }

            // AUTOMAGDROP
            gun = entMan.SpawnEntity("VgGunStechkin", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(40);
        var rounds = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgFirearmComponent>(gun).AutoMagDrop);
            rounds = Rounds(entMan, gun);
        });
        for (var i = 0; i < rounds; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(Magazine(), Is.Not.Null, "the magazine is in until the last shot");
                Assert.That(Shoot(entMan, human, gun), "it fires");
            });
            await server.WaitRunTicks(i == rounds - 1 ? 5 : 30);
        }

        await server.WaitAssertion(() => Assert.That(Magazine(), Is.Not.Null, "not at once: automagdrop_delay_time"));
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(Magazine(), Is.Null, "the emptied magazine dropped out");
            Assert.That(State(entMan, gun), Is.EqualTo("pistol-e"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     The Bison's ray goes through everyone in line; a radiation bolt irradiates; the hunting rifle doesn't stun
    ///     people; a gun in your own mouth kills, and the Russian revolver takes its turn.
    /// </summary>
    [Test]
    public async Task ShotsAndTheirEffects()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var interaction = entMan.System<SharedInteractionSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var combat = entMan.System<VgCombatSystem>();
        var projectiles = entMan.System<VgProjectileSystem>();
        var proto = server.ResolveDependency<IPrototypeManager>();
        EntityUid human = default, gun = default, first = default, second = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            first = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(1, 0)));
            second = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(2, 0)));
            gun = entMan.SpawnEntity("VgGunBison", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() => interaction.UseInHandInteraction(human, gun));
        await server.WaitRunTicks(40);
        float firstBefore = 0, secondBefore = 0;
        await server.WaitAssertion(() =>
        {
            firstBefore = Damage(entMan, first);
            secondBefore = Damage(entMan, second);
            Assert.That(Shoot(entMan, human, gun, second), "the Bison fires");
        });
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(Damage(entMan, first), Is.GreaterThan(firstBefore), "the ray burns the first in line");
            Assert.That(Damage(entMan, second), Is.GreaterThan(secondBefore), "and goes on through to the second");
            entMan.DeleteEntity(gun);

            // on_hit() effects.
            var rad = proto.Index<VgProjectilePrototype>("VgProjectileEnergyDeclone");
            var before = entMan.EnsureComponent<Content.Shared._VG.Radiation.VgRadiationComponent>(first).Radiation;
            projectiles.ApplyEffects(first, rad);
            Assert.That(entMan.GetComponent<Content.Shared._VG.Radiation.VgRadiationComponent>(first).Radiation, Is.GreaterThan(before),
                "irradiated");

            Assert.That(projectiles.GetGun(entMan.SpawnEntity("VgGunHuntingRifle", map.GridCoords)), Is.Not.Null);
            var rifle = proto.Index<VgGunPrototype>("VgGunHuntingRifle");
            Assert.That(rifle.NoStunOnHumans && rifle.AnimalDamage == 6, "bullet_hitting()");

            // The Russian revolver, at your own head.
            gun = entMan.SpawnEntity("VgGunRussianRevolver", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(1), "one round");
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Rounds(entMan, gun), Is.EqualTo(1), "a spin loses nothing");

            // Put the round under the hammer.
            var revolver = entMan.GetComponent<RevolverAmmoProviderComponent>(gun);
            for (var i = 0; i < revolver.Capacity; i++)
            {
                if (revolver.AmmoSlots[i] != null || revolver.Chambers[i] == true)
                    revolver.CurrentIndex = i;
            }

            combat.SetZone(human, VgLimbs.Chest);
            Shoot(entMan, human, gun, human);
        });
        await server.WaitRunTicks(330);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<MobStateSystem>().IsDead(human), Is.False, "aimed at the chest: nothing happens");
            combat.SetZone(human, VgLimbs.Head);
            Shoot(entMan, human, gun, human);
        });
        await server.WaitRunTicks(330);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<MobStateSystem>().IsDead(human), "You are dead, dead, dead.");

            // Any gun, in the mouth.
            entMan.DeleteEntity(gun);
            // Someone the Bison hasn't burnt.
            second = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(0, 2)));
            gun = entMan.SpawnEntity("VgGunRevolver", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(second, gun), "picked up");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            combat.SetZone(second, VgLimbs.Mouth);
            Shoot(entMan, second, gun, second);
            Assert.That(entMan.System<MobStateSystem>().IsDead(second), Is.False, "not at once: four seconds with it in the mouth");
        });
        await server.WaitRunTicks(330);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<MobStateSystem>().IsDead(second), "dead");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A silencer screws onto a gun that takes one, quietens it and comes off when the emptied gun is used in
    ///     hand; the glock shows its magazine; the hunting rifle's telescopic sight works only while it is wielded.
    /// </summary>
    [Test]
    public async Task GunParts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var interaction = entMan.System<SharedInteractionSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var appearance = entMan.System<SharedAppearanceSystem>();
        var verbs = entMan.System<Content.Shared.Verbs.SharedVerbSystem>();
        EntityUid human = default, gun = default, part = default;

        bool Use(EntityUid used) => interaction.InteractUsing(human, used, gun, entMan.GetComponent<TransformComponent>(human).Coordinates);
        string Text(System.Enum key) => appearance.TryGetData<string>(gun, key, out var value) ? value : null;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunStechkin", map.GridCoords);
            part = entMan.SpawnEntity("VgGunPartSilencer", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
            Assert.That(hands.TryPickupAnyHand(human, part), "picked up the silencer");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            var parts = entMan.GetComponent<VgGunPartsComponent>(gun);
            var gunComp = entMan.GetComponent<GunComponent>(gun);
            var loud = gunComp.SoundGunshotModified!.Params.Volume;
            Assert.That(parts.Quiet, Is.False);
            Assert.That(State(entMan, gun), Is.EqualTo("pistol"));

            Assert.That(Use(part), "the silencer goes on");
            Assert.That(parts.HasSilencer && parts.Quiet && parts.SilencedShots);
            Assert.That(hands.IsHolding(human, part), Is.False, "it is on the gun");
            Assert.That(State(entMan, gun), Is.EqualTo("pistol-silencer"));
            Assert.That(entMan.GetComponent<ItemComponent>(gun).Size.Id, Is.EqualTo("Normal"), "W_CLASS_MEDIUM");
            Assert.That(gunComp.SoundGunshotModified!.Params.Volume, Is.EqualTo(loud - 13.98f).Within(0.01), "a fifth of the volume");

            // Magazine out, round out, then the silencer.
            interaction.UseInHandInteraction(human, gun);
            foreach (var held in hands.EnumerateHeld(human).ToList())
            {
                if (held != gun)
                    entMan.DeleteEntity(held);
            }

            interaction.UseInHandInteraction(human, gun);
            Assert.That(parts.HasSilencer, "still on while a round was chambered");
            Assert.That(State(entMan, gun), Is.EqualTo("pistol-silencer-e"));
            interaction.UseInHandInteraction(human, gun);
            Assert.That(parts.HasSilencer, Is.False, "unscrewed");
            Assert.That(hands.IsHolding(human, part), "into the hand");
            Assert.That(parts.Quiet, Is.False);
            Assert.That(entMan.GetComponent<ItemComponent>(gun).Size.Id, Is.EqualTo("Small"));
            Assert.That(State(entMan, gun), Is.EqualTo("pistol-e"));
            Assert.That(gunComp.SoundGunshotModified!.Params.Volume, Is.EqualTo(loud).Within(0.01));
            entMan.DeleteEntity(gun);

            // The glock: a mounted silencer is drawn at its barrel, and its magazine shows.
            gun = entMan.SpawnEntity("VgGunGlock", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up the glock");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(Text(VgGunPartVisuals.Magazine), Is.EqualTo("m380AUTO"), "MAG_OVERLAYS");
            Assert.That(appearance.TryGetData<int>(gun, VgGunPartVisuals.MagazineX, out var x) ? x : 0, Is.EqualTo(11));
            Assert.That(Use(part), "the silencer goes on");
            Assert.That(Text(VgGunPartVisuals.Silencer), Is.EqualTo("silencer_mounted"));

            var remove = verbs.GetLocalVerbs(gun, human, typeof(Content.Shared.Verbs.Verb)).FirstOrDefault(v => v.Text == "Remove Attachments");
            Assert.That(remove, Is.Not.Null, "Remove Attachments verb");
            remove!.Act!.Invoke();
            Assert.That(Text(VgGunPartVisuals.Silencer), Is.EqualTo(string.Empty));
            Assert.That(hands.IsHolding(human, part));

            var unload = verbs.GetLocalVerbs(gun, human, typeof(Content.Shared.Verbs.Verb)).FirstOrDefault(v => v.Text == "Remove Ammo / Magazine");
            Assert.That(unload, Is.Not.Null, "Remove Ammo / Magazine verb");
            entMan.DeleteEntity(part);
            unload!.Act!.Invoke();
            Assert.That(Text(VgGunPartVisuals.Magazine), Is.EqualTo(string.Empty), "magazine out");

            foreach (var held in hands.EnumerateHeld(human).ToList())
            {
                entMan.DeleteEntity(held);
            }

            // The hunting rifle and its telescopic sight.
            gun = entMan.SpawnEntity("VgGunHuntingRifle", map.GridCoords);
            part = entMan.SpawnEntity("VgGunPartScope", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up the rifle");
            Assert.That(hands.TryPickupAnyHand(human, part), "picked up the sight");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            var parts = entMan.GetComponent<VgGunPartsComponent>(gun);
            var system = entMan.System<Content.Server._VG.Guns.VgGunPartsSystem>();
            var eye = entMan.EnsureComponent<Content.Shared.Movement.Components.ContentEyeComponent>(human);
            var wieldable = entMan.GetComponent<WieldableComponent>(gun);

            interaction.UseInHandInteraction(human, gun);
            Assert.That(wieldable.Wielded, Is.False, "no free hand");
            Assert.That(Use(part), "the sight goes on");
            Assert.That(appearance.TryGetData<bool>(gun, VgGunPartVisuals.Scope, out var shown) && shown, "hf_scope overlay");

            system.ToggleScope((gun, parts), human);
            Assert.That(parts.ScopeOn, Is.False, "not while it isn't wielded");
            Assert.That(eye.TargetZoom.X, Is.EqualTo(1f).Within(0.001));

            interaction.UseInHandInteraction(human, gun);
            Assert.That(wieldable.Wielded, "wielded");
            Assert.That(eye.TargetZoom.X, Is.EqualTo(1f).Within(0.001), "wielding alone doesn't zoom");
            system.ToggleScope((gun, parts), human);
            Assert.That(eye.TargetZoom.X, Is.EqualTo(1.5f).Within(0.001), "view * 1.5");
            system.ToggleScope((gun, parts), human);
            Assert.That(eye.TargetZoom.X, Is.EqualTo(1f).Within(0.001));
            system.ToggleScope((gun, parts), human);

            system.RemoveAttach((gun, parts), human);
            Assert.That(eye.TargetZoom.X, Is.EqualTo(1f).Within(0.001), "sight off: view back");
            Assert.That(system.Scope(gun), Is.Null);
        });

        await pair.CleanReturnAsync();
    }
}
