#nullable enable
using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Status;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 surgery: the generic steps on an operating table, and where you can't operate.</summary>
[TestFixture]
public sealed class VgSurgeryTest
{
    private sealed class Theatre
    {
        public EntityUid Surgeon;
        public EntityUid Patient;
        public Entity<VgBodyComponent> Body;
    }

    private static Theatre Setup(IEntityManager entMan, EntityCoordinates at, string? surface = "OperatingTable")
    {
        if (surface != null)
            entMan.SpawnEntity(surface, at);

        var patient = entMan.SpawnEntity("MobHuman", at);
        var surgeon = entMan.SpawnEntity("MobHuman", at);
        foreach (var mob in new[] { patient, surgeon })
        {
            entMan.RemoveComponent<Content.Shared._VG.Breathing.VgBreathingComponent>(mob);
            entMan.RemoveComponent<Content.Shared._VG.Temperature.VgBodyTemperatureComponent>(mob);
        }

        // Out cold, so the patient doesn't squirm.
        entMan.System<StandingStateSystem>().Down(patient);
        entMan.System<VgStatusSystem>().Paralyse(patient, 1000);
        return new Theatre { Surgeon = surgeon, Patient = patient, Body = (patient, entMan.GetComponent<VgBodyComponent>(patient)) };
    }

    /// <summary>
    ///     Uses a fresh <paramref name="tool"/> on the patient and returns whether surgery took it.
    /// </summary>
    private static bool Use(IEntityManager entMan, Theatre t, string tool)
    {
        var hands = entMan.System<SharedHandsSystem>();
        foreach (var held in hands.EnumerateHeld(t.Surgeon).ToList())
            entMan.DeleteEntity(held);

        var item = entMan.SpawnEntity(tool, entMan.GetComponent<TransformComponent>(t.Surgeon).Coordinates);
        hands.TryPickupAnyHand(t.Surgeon, item);
        return entMan.System<SharedInteractionSystem>().InteractUsing(t.Surgeon, item, t.Patient,
            entMan.GetComponent<TransformComponent>(t.Patient).Coordinates, checkCanInteract: false);
    }

    [Test]
    public async Task OpenAndCloseOnAnOperatingTable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        Theatre t = default!;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Chest);
        });

        async Task Step(string tool, float seconds)
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        // 100% tools on a patient who's out: every step works.
        await Step("VgScalpel", 4);
        await server.WaitAssertion(() =>
        {
            var chest = t.Body.Comp.Limbs[VgLimbs.Chest];
            Assert.That(chest.Open, Is.EqualTo(1), "incision");
            Assert.That((chest.Status & VgLimbStatus.Bleeding) != 0);
        });

        await Step("VgHemostat", 3);
        await server.WaitAssertion(() =>
            Assert.That((t.Body.Comp.Limbs[VgLimbs.Chest].Status & VgLimbStatus.Bleeding) == 0, "clamped"));

        await Step("VgRetractor", 3);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.Chest].Open, Is.EqualTo(2), "retracted"));

        // The ribcage: saw, force open, bend back, glue.
        float Chest() => t.Body.Comp.Limbs[VgLimbs.Chest].Open;
        await Step("VgCircularSaw", 5);
        await server.WaitAssertion(() => Assert.That(Chest(), Is.EqualTo(2.5f), "ribcage sawn"));
        await Step("VgRetractor", 3);
        await server.WaitAssertion(() => Assert.That(Chest(), Is.EqualTo(3f), "ribcage open"));
        await Step("VgRetractor", 2);
        await server.WaitAssertion(() => Assert.That(Chest(), Is.EqualTo(2.5f), "ribcage closed"));
        await Step("VgBoneGel", 2);
        await server.WaitAssertion(() => Assert.That(Chest(), Is.EqualTo(2f), "ribcage glued"));

        await Step("VgCautery", 3);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.Chest].Open, Is.EqualTo(0), "closed"));

        // Mending a broken arm: open it, glue, set, glue, close.
        await server.WaitPost(() =>
        {
            var arm = t.Body.Comp.Limbs[VgLimbs.RightArm];
            entMan.System<SharedVgBodySystem>().Fracture(t.Body, arm);
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.RightArm);
        });
        await Step("VgScalpel", 4);
        await Step("VgRetractor", 3);
        await Step("VgBoneGel", 5);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.RightArm].Stage, Is.EqualTo(1), "glued"));
        await Step("VgBoneSetter", 6);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.RightArm].Stage, Is.EqualTo(2), "set"));
        // A screwdriver stands in for bone gel (75%); swapping it out spoils that go, harmlessly.
        await server.WaitPost(() => Assert.That(Use(entMan, t, "Screwdriver"), "a screwdriver works as bone gel"));
        await server.WaitPost(() =>
        {
            foreach (var held in entMan.System<SharedHandsSystem>().EnumerateHeld(t.Surgeon).ToList())
                entMan.DeleteEntity(held);
        });
        await pair.RunTicksSync(10);
        await Step("VgBoneGel", 5);
        await server.WaitAssertion(() =>
        {
            var arm = t.Body.Comp.Limbs[VgLimbs.RightArm];
            Assert.That(arm.IsBroken, Is.False, "mended");
            Assert.That(arm.Stage, Is.Zero);
        });

        // Sawing an arm off.
        await server.WaitPost(() => entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.LeftArm));
        await Step("VgCircularSaw", 11);
        await server.WaitAssertion(() =>
        {
            Assert.That(t.Body.Comp.Limbs[VgLimbs.LeftArm].IsExisting, Is.False, "amputated");
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "VgLimbLeftArm"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NoOperatingOffTheTable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            // On the floor, a scalpel is just a scalpel.
            var t = Setup(entMan, map.GridCoords, surface: null);
            Assert.That(Use(entMan, t, "VgScalpel"), Is.False);

            // SS14's tools are vg13's now.
            var t2 = Setup(entMan, map.GridCoords.Offset(new System.Numerics.Vector2(2, 0)));
            entMan.System<VgCombatSystem>().SetZone(t2.Surgeon, VgLimbs.Chest);
            Assert.That(Use(entMan, t2, "Scalpel"), "SS14's scalpel cuts");

            // Things that aren't surgical tools go on to their own interaction.
            var t3 = Setup(entMan, map.GridCoords.Offset(new System.Numerics.Vector2(4, 0)));
            entMan.System<VgCombatSystem>().SetZone(t3.Surgeon, VgLimbs.Chest);
            var slash = new Content.Shared.Damage.DamageSpecifier(server.ProtoMan.Index<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Slash"), 15);
            entMan.System<Content.Shared.Damage.DamageableSystem>().TryChangeDamage(t3.Patient, slash.WithVgZone(VgLimbs.Chest), true);
            Use(entMan, t3, "VgBruisePack");
            Assert.That(t3.Body.Comp.Limbs[VgLimbs.Chest].Wounds.All(w => w.Bandaged), "a bruise pack still bandages");
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task TakeOutAndPutBackAnOrgan()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        Theatre t = default!;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Chest);
        });

        async Task Step(string tool, float seconds, string? organ = null)
        {
            await server.WaitPost(() =>
            {
                Assert.That(Use(entMan, t, tool), $"{tool} starts a step");
                if (organ != null)
                    entMan.System<Content.Shared._VG.Surgery.VgSurgerySystem>().ChooseOrgan(t.Body, t.Surgeon, organ);
            });
            await pair.RunSeconds(seconds + 0.5f);
        }

        // Open the chest all the way: skin, ribcage.
        await Step("VgScalpel", 4);
        await Step("VgRetractor", 3);
        await Step("VgCircularSaw", 5);
        await Step("VgRetractor", 3);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.Chest].Open, Is.EqualTo(3f)));

        // Cut the liver loose and take it out.
        await Step("VgScalpel", 9, "liver");
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Organs[VgOrgans.Liver].CutAway, "detached"));
        await Step("VgHemostat", 6, "liver");
        EntityUid liver = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(t.Body.Comp.Organs.ContainsKey(VgOrgans.Liver), Is.False, "removed");
            liver = entMan.EntityQuery<Content.Shared._VG.Body.VgOrganItemComponent>().Single(o => o.Organ == VgOrgans.Liver).Owner;
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(t.Surgeon, liver), "in the surgeon's hands");
        });

        // Put it back and reattach it.
        await server.WaitPost(() =>
        {
            var why = entMan.System<SharedVgBodySystem>().CantInsert(t.Body, (liver, entMan.GetComponent<Content.Shared._VG.Body.VgOrganItemComponent>(liver)), t.Body.Comp.Limbs[VgLimbs.Chest]);
            Assert.That(why, Is.Null, "the liver fits");
            Assert.That(entMan.System<StandingStateSystem>().IsDown(t.Patient), "still lying down");

            // It went into the free hand; hold it in the active one.
            var hands = entMan.System<SharedHandsSystem>();
            hands.TryDrop(t.Surgeon, liver);
            foreach (var held in hands.EnumerateHeld(t.Surgeon).ToList())
                entMan.DeleteEntity(held);
            hands.TryPickupAnyHand(t.Surgeon, liver);
            Assert.That(entMan.System<SharedInteractionSystem>().InteractUsing(t.Surgeon, liver, t.Patient,
                entMan.GetComponent<TransformComponent>(t.Patient).Coordinates, checkCanInteract: false), "transplanting");
        });
        await pair.RunSeconds(6.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(t.Body.Comp.Organs[VgOrgans.Liver].CutAway, "back in, still loose");
            Assert.That(entMan.Deleted(liver));
        });
        await Step("VgFixOVein", 10, "liver");
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Organs[VgOrgans.Liver].CutAway, Is.False, "reattached"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheBrainTakesTheMind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var t = Setup(entMan, map.GridCoords);
            var minds = entMan.System<Content.Shared.Mind.SharedMindSystem>();
            var mindId = minds.CreateMind(null, "Patient");
            minds.TransferTo(mindId, t.Patient);

            var body = entMan.System<SharedVgBodySystem>();
            var brain = t.Body.Comp.Organs[VgOrgans.Brain];
            body.RemoveOrgan(t.Body, brain, t.Surgeon);
            var item = entMan.EntityQuery<Content.Shared._VG.Body.VgOrganItemComponent>().Single(o => o.Organ == VgOrgans.Brain).Owner;

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<Content.Shared.Mind.MindComponent>(mindId).OwnedEntity, Is.EqualTo(item), "the mind went with the brain");
                Assert.That(entMan.System<Content.Shared.Mobs.Systems.MobStateSystem>().IsDead(t.Patient), "no brain, no life");
            });
        });

        await pair.CleanReturnAsync();
    }
}
