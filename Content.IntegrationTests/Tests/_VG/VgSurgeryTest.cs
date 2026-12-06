using System.Collections.Generic;
using Robust.Shared.Maths;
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
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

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
            // The test map is vacuum: pressure damage would land on random limbs.
            entMan.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(mob);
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
            entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().TryChangeDamage(t3.Patient, slash.WithVgZone(VgLimbs.Chest), true);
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

    /// <summary>
    ///     Uses <paramref name="item"/>, already spawned, on the patient.
    /// </summary>
    private static bool UseItem(IEntityManager entMan, Theatre t, EntityUid item)
    {
        var hands = entMan.System<SharedHandsSystem>();
        foreach (var held in hands.EnumerateHeld(t.Surgeon).ToList())
        {
            if (held != item)
                entMan.DeleteEntity(held);
        }

        if (!hands.IsHolding(t.Surgeon, item))
            hands.TryPickupAnyHand(t.Surgeon, item);

        return entMan.System<SharedInteractionSystem>().InteractUsing(t.Surgeon, item, t.Patient,
            entMan.GetComponent<TransformComponent>(t.Patient).Coordinates, checkCanInteract: false);
    }

    [Test]
    public async Task PutASeveredArmBackOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        Theatre t = default!;
        EntityUid arm = default;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            var body = entMan.System<SharedVgBodySystem>();
            body.ApplyDamage(t.Body, VgLimbs.LeftArm, 12, 0);
            arm = body.DropLimb(t.Body, t.Body.Comp.Limbs[VgLimbs.LeftArm], force: true)!.Value;
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.LeftArm);
        });

        await server.WaitAssertion(() =>
        {
            var item = entMan.GetComponent<VgLimbItemComponent>(arm);
            Assert.That(item.Data!.BruteDamage, Is.EqualTo(12f), "the arm keeps its damage");
            Assert.That(item.Children.Select(c => c.Id), Is.EquivalentTo(new[] { VgLimbs.LeftHand }), "the hand came off with it");
            Assert.That(t.Body.Comp.Limbs[VgLimbs.LeftHand].IsExisting, Is.False);
        });

        async Task Step(string tool, float seconds)
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        // The limb's stump: cut, mend, prepare.
        await Step("VgScalpel", 8);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.LeftArm].Status & VgLimbStatus.CutAway, Is.Not.EqualTo(VgLimbStatus.None)));
        await Step("VgRetractor", 8);
        await Step("VgCautery", 6);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.LeftArm].Status & VgLimbStatus.Attachable, Is.Not.EqualTo(VgLimbStatus.None), "ready for a limb"));

        await server.WaitPost(() => Assert.That(UseItem(entMan, t, arm), "attaching the arm"));
        await pair.RunSeconds(8.5f);
        await server.WaitAssertion(() =>
        {
            var limbs = t.Body.Comp.Limbs;
            Assert.Multiple(() =>
            {
                Assert.That(limbs[VgLimbs.LeftArm].IsExisting && limbs[VgLimbs.LeftHand].IsExisting, "arm and hand are back");
                // Its wounds go on healing once it's back, so a little less.
                Assert.That(limbs[VgLimbs.LeftArm].BruteDamage, Is.InRange(10f, 12f), "with the arm's damage");
                Assert.That(limbs[VgLimbs.LeftArm].Amputated, Is.False);
                Assert.That(entMan.Deleted(arm));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APegLeg()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        Theatre t = default!;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            entMan.System<SharedVgBodySystem>().DropLimb(t.Body, t.Body.Comp.Limbs[VgLimbs.RightLeg], force: true);
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.RightLeg);
        });

        foreach (var (tool, seconds) in new[] { ("VgScalpel", 8f), ("VgRetractor", 8f), ("VgCautery", 6f), ("VgPegLimb", 8f) })
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        await server.WaitAssertion(() =>
        {
            var leg = t.Body.Comp.Limbs[VgLimbs.RightLeg];
            Assert.That(leg.IsPeg && leg.IsExisting, "a peg leg");
            Assert.That(t.Body.Comp.Limbs[VgLimbs.RightFoot].IsExisting, Is.False, "a peg doesn't bring the foot back");

            // It comes off as the peg.
            var dropped = entMan.System<SharedVgBodySystem>().DropLimb(t.Body, leg, force: true);
            Assert.That(entMan.GetComponent<MetaDataComponent>(dropped!.Value).EntityPrototype!.ID, Is.EqualTo("VgPegLimb"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PutAHeadBackOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        Theatre t = default!;
        EntityUid head = default;
        EntityUid mindId = default;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            var minds = entMan.System<Content.Shared.Mind.SharedMindSystem>();
            mindId = minds.CreateMind(null, "Patient");
            minds.TransferTo(mindId, t.Patient);

            head = entMan.System<SharedVgBodySystem>().DropLimb(t.Body, t.Body.Comp.Limbs[VgLimbs.Head], force: true)!.Value;
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Head);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<Content.Shared.Mind.MindComponent>(mindId).OwnedEntity, Is.EqualTo(head), "the mind is in the head");
            var organs = entMan.GetComponent<VgLimbItemComponent>(head).Organs.Select(o => o.Id);
            Assert.That(organs, Is.EquivalentTo(new[] { VgOrgans.Brain, VgOrgans.Eyes }), "the head holds the brain and eyes");
        });

        foreach (var (tool, seconds) in new[] { ("VgRetractor", 8f), ("VgFixOVein", 8f), ("VgHemostat", 8f), ("VgCautery", 6f) })
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.Head].Stage, Is.EqualTo(4), "the neck is ready"));
        await server.WaitPost(() => Assert.That(UseItem(entMan, t, head), "attaching the head"));
        await pair.RunSeconds(8.5f);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(t.Body.Comp.Limbs[VgLimbs.Head].IsExisting, "the head is back");
                Assert.That(t.Body.Comp.Limbs[VgLimbs.Head].Stage, Is.EqualTo(0));
                Assert.That(entMan.GetComponent<Content.Shared.Mind.MindComponent>(mindId).OwnedEntity, Is.EqualTo(t.Patient), "and the mind with it");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AdvancedToolsAndTornVeins()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var body = entMan.System<SharedVgBodySystem>();
        Theatre t = default!;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            var arm = t.Body.Comp.Limbs[VgLimbs.RightArm];
            body.AddInternalBleeding(t.Body, arm);
            body.Fracture(t.Body, arm);
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.RightArm);
        });

        async Task Step(string tool, float seconds)
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        // The incision manager cuts, clamps and retracts in one go, at half the time.
        await Step("VgIncisionManager", 4);
        await server.WaitAssertion(() =>
        {
            var arm = t.Body.Comp.Limbs[VgLimbs.RightArm];
            Assert.That(arm.Open, Is.EqualTo(2), "cut and retracted");
            Assert.That((arm.Status & VgLimbStatus.Bleeding) == 0, "and clamped");
        });

        // Torn veins are patched with a fixOVein, which bloodies the surgeon's hands.
        await Step("VgFixOVein", 7);
        await server.WaitAssertion(() =>
        {
            var arm = t.Body.Comp.Limbs[VgLimbs.RightArm];
            Assert.That(arm.Wounds.Any(body.IsInternal), Is.False, "the vein is patched");
            Assert.That(entMan.HasComponent<VgBloodStainedComponent>(t.Surgeon), "bloody hands");
        });

        // The bone mender fuses the bone in one step.
        await Step("VgBoneMender", 4);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.RightArm].IsBroken, Is.False, "mended"));

        // The C.L.O.T. takes a bruise pack for biofoam and injects it.
        EntityUid clot = default;
        await server.WaitPost(() =>
        {
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Chest);
            clot = entMan.SpawnEntity("VgClot", map.GridCoords);
            var pack = entMan.SpawnEntity("VgBruisePack", map.GridCoords);
            Assert.That(entMan.System<SharedInteractionSystem>().InteractUsing(t.Surgeon, pack, clot,
                map.GridCoords, checkCanInteract: false));
            Assert.That(entMan.GetComponent<Content.Shared._VG.Surgery.VgClotComponent>(clot).Foam, Is.EqualTo(1));
            Assert.That(UseItem(entMan, t, clot), "injectfoam starts");
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<Content.Shared._VG.Surgery.VgClotComponent>(clot).Foam, Is.Zero, "the foam's injected");
            var bloodstream = entMan.GetComponent<Content.Shared.Body.Components.BloodstreamComponent>(t.Patient);
            var solutions = entMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
            Assert.That(solutions.ResolveSolution(t.Patient, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals));
            Assert.That(chemicals!.ContainsReagent("biofoam", null), "biofoam in the blood");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EyeSurgeryBrainRepairAndSutures()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var body = entMan.System<SharedVgBodySystem>();
        var combat = entMan.System<VgCombatSystem>();
        Theatre t = default!;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            body.TryGetOrgan(t.Body.AsNullable(), VgOrgans.Eyes, out var eyes);
            body.AdjustOrganDamage(t.Body, eyes!, 10);
            var blindable = entMan.GetComponent<Content.Shared.Eye.Blinding.Components.BlindableComponent>(t.Patient);
            entMan.System<Content.Shared.Eye.Blinding.Systems.BlindableSystem>()
                .SetMinDamage((t.Patient, blindable), blindable.MaxDamage);
            combat.SetZone(t.Surgeon, VgLimbs.Eyes);
        });

        async Task Step(string tool, float seconds)
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        // Eyes: cut, lift, mend, cauterize, and the blindness is cured.
        await Step("VgScalpel", 9);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.EyesStage, Is.EqualTo(1)));
        await Step("VgRetractor", 3);
        await Step("VgHemostat", 8);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.EyesStage, Is.EqualTo(3)));
        await Step("VgCautery", 7);
        await server.WaitAssertion(() =>
        {
            body.TryGetOrgan(t.Body.AsNullable(), VgOrgans.Eyes, out var eyes);
            var blindable = entMan.GetComponent<Content.Shared.Eye.Blinding.Components.BlindableComponent>(t.Patient);
            Assert.Multiple(() =>
            {
                Assert.That(t.Body.Comp.EyesStage, Is.EqualTo(0));
                Assert.That(eyes!.Damage, Is.EqualTo(0f), "the eyes are healed");
                Assert.That(blindable.MinDamage, Is.EqualTo(0), "no longer blind");
                Assert.That(blindable.EyeDamage, Is.EqualTo(0));
            });
        });

        // Brain: a hematoma brings it to 20, then the bone chips come out.
        await server.WaitPost(() =>
        {
            t.Body.Comp.Limbs[VgLimbs.Head].Open = 3;
            body.TryGetOrgan(t.Body.AsNullable(), VgOrgans.Brain, out var brain);
            body.AdjustOrganDamage(t.Body, brain!, 35);
            combat.SetZone(t.Surgeon, VgLimbs.Head);
        });
        await Step("VgFixOVein", 9);
        await server.WaitAssertion(() =>
        {
            body.TryGetOrgan(t.Body.AsNullable(), VgOrgans.Brain, out var brain);
            Assert.That(brain!.Damage, Is.EqualTo(20f), "hematoma mended");
        });
        await Step("VgHemostat", 8);
        await server.WaitAssertion(() =>
        {
            body.TryGetOrgan(t.Body.AsNullable(), VgOrgans.Brain, out var brain);
            Assert.That(brain!.Damage, Is.EqualTo(0f), "bone chips out");
        });

        // Sutures: a badly hurt, closed arm is stitched 10 at a time, down to 3/4 of its broken-bone damage.
        float threshold = 0;
        await server.WaitPost(() =>
        {
            var arm = t.Body.Comp.Limbs[VgLimbs.LeftArm];
            threshold = arm.MinBrokenDamage * 0.75f;
            body.ApplyDamage(t.Body, VgLimbs.LeftArm, threshold + 15, 0);
            combat.SetZone(t.Surgeon, VgLimbs.LeftArm);
        });
        await Step("VgSurgicalLine", 2);
        await server.WaitAssertion(() =>
            Assert.That(t.Body.Comp.Limbs[VgLimbs.LeftArm].BruteDamage, Is.EqualTo(threshold + 5).Within(0.5f), "stitched 10"));
        await Step("VgSurgicalLine", 2);
        float left = 0;
        await server.WaitPost(() =>
        {
            left = t.Body.Comp.Limbs[VgLimbs.LeftArm].BruteDamage;
            Assert.That(left, Is.LessThanOrEqualTo(threshold));
            Use(entMan, t, "VgSurgicalLine");
        });
        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
            Assert.That(t.Body.Comp.Limbs[VgLimbs.LeftArm].BruteDamage, Is.EqualTo(left).Within(0.5f), "nothing left to stitch"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CavityImplant()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var body = entMan.System<SharedVgBodySystem>();
        Theatre t = default!;
        EntityUid horn = default;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            t.Body.Comp.Limbs[VgLimbs.Chest].Open = 3;
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Chest);
        });

        async Task Step(string tool, float seconds)
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        await Step("VgSurgicalDrill", 6);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.Chest].Cavity, "room made"));

        // Any item that fits goes in.
        await server.WaitPost(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            foreach (var held in hands.EnumerateHeld(t.Surgeon).ToList())
                entMan.DeleteEntity(held);
            horn = entMan.SpawnEntity("BikeHorn", entMan.GetComponent<TransformComponent>(t.Surgeon).Coordinates);
            hands.TryPickupAnyHand(t.Surgeon, horn);
            Assert.That(entMan.System<SharedInteractionSystem>().InteractUsing(t.Surgeon, horn, t.Patient,
                entMan.GetComponent<TransformComponent>(t.Patient).Coordinates, checkCanInteract: false));
        });
        await pair.RunSeconds(8.5f);
        await server.WaitAssertion(() =>
        {
            var chest = t.Body.Comp.Limbs[VgLimbs.Chest];
            Assert.That(body.HiddenItem(t.Patient, chest), Is.EqualTo(horn), "the horn is inside");
            Assert.That(chest.Cavity, Is.False, "and the cavity is full");
        });

        // And comes back out into the surgeon's hands.
        await Step("VgHemostat", 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(body.HiddenItem(t.Patient, t.Body.Comp.Limbs[VgLimbs.Chest]), Is.Null);
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(t.Surgeon, horn), "taken out");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ImplantsAndShrapnelInLimbs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var body = entMan.System<SharedVgBodySystem>();
        var combat = entMan.System<VgCombatSystem>();
        Theatre t = default!;
        EntityUid implant = default;
        EntityUid shrapnel = default;
        EntityUid armImplant = default;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            var implanters = entMan.System<Content.Shared.Implants.SharedImplanterSystem>();

            // An implanter puts the implant in the limb it's aimed at.
            combat.SetZone(t.Surgeon, VgLimbs.Chest);
            var implanter = entMan.SpawnEntity("MindShieldImplanter", map.GridCoords);
            implanters.Implant(t.Surgeon, t.Patient,
                (implanter, entMan.GetComponent<Content.Shared.Implants.Components.ImplanterComponent>(implanter)));
            combat.SetZone(t.Surgeon, VgLimbs.LeftArm);
            var trombone = entMan.SpawnEntity("SadTromboneImplanter", map.GridCoords);
            implanters.Implant(t.Surgeon, t.Patient,
                (trombone, entMan.GetComponent<Content.Shared.Implants.Components.ImplanterComponent>(trombone)));

            var chest = t.Body.Comp.Limbs[VgLimbs.Chest];
            implant = body.ImplantsIn(t.Patient, chest).Single();
            armImplant = body.ImplantsIn(t.Patient, t.Body.Comp.Limbs[VgLimbs.LeftArm]).Single();
            Assert.That(entMan.GetComponent<Content.Shared.Implants.Components.SubdermalImplantComponent>(implant).ImplantedEntity,
                Is.EqualTo(t.Patient), "the implant works");

            // A bullet leaves shrapnel, which goes in after the implant.
            var bullet = entMan.SpawnEntity("BulletPistol", map.GridCoords);
            body.EmbedShrapnel(t.Body, chest, bullet);
            entMan.DeleteEntity(bullet);
            shrapnel = body.ImplantsIn(t.Patient, chest)[^1];
            Assert.That(entMan.GetComponent<MetaDataComponent>(shrapnel).EntityPrototype?.ID, Is.EqualTo("VgShrapnel"));

            chest.Open = 3;
            combat.SetZone(t.Surgeon, VgLimbs.Chest);
        });

        async Task Step(string tool, float seconds)
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
        }

        // Last in, first out: the shrapnel, onto the floor.
        await Step("VgHemostat", 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(body.ImplantsIn(t.Patient, t.Body.Comp.Limbs[VgLimbs.Chest]), Is.EqualTo(new[] { implant }));
            Assert.That(entMan.System<Robust.Shared.Containers.SharedContainerSystem>().IsEntityInContainer(shrapnel), Is.False);
        });

        // Then the implant, into the surgeon's hands, and it stops working.
        await Step("VgHemostat", 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(body.ImplantsIn(t.Patient, t.Body.Comp.Limbs[VgLimbs.Chest]), Is.Empty);
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(t.Surgeon, implant), "taken out into the hands");
            Assert.That(entMan.GetComponent<Content.Shared.Implants.Components.SubdermalImplantComponent>(implant).ImplantedEntity,
                Is.Null, "and stops working");
        });

        // An implant is lost with its limb.
        await server.WaitPost(() =>
            body.DropLimb(t.Body, t.Body.Comp.Limbs[VgLimbs.LeftArm], force: true));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(entMan.Deleted(armImplant)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FaceReconstruction()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var body = entMan.System<SharedVgBodySystem>();
        Theatre t = default!;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            body.Disfigure(t.Body, VgDisfigureType.Brute);
            Assert.That(t.Body.Comp.Limbs[VgLimbs.Head].Disfigured);
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Mouth);
        });

        async Task Step(string tool, float seconds, int stage)
        {
            await server.WaitPost(() => Assert.That(Use(entMan, t, tool), $"{tool} starts a step"));
            await pair.RunSeconds(seconds + 0.5f);
            await server.WaitAssertion(() => Assert.That(t.Body.Comp.FaceStage, Is.EqualTo(stage), tool));
        }

        // vg13 face.dm: cut, mend the vocal cords, pull the skin back, cauterize.
        await Step("VgScalpel", 9, 1);
        await Step("VgHemostat", 7, 2);
        await Step("VgRetractor", 8, 3);
        await Step("VgCautery", 7, 0);
        await server.WaitAssertion(() => Assert.That(t.Body.Comp.Limbs[VgLimbs.Head].Disfigured, Is.False, "the face is repaired"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LaserScalpelAndItsCautery()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        Theatre t = default!;
        EntityUid scalpel = default;

        await server.WaitPost(() =>
        {
            t = Setup(entMan, map.GridCoords);
            entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Chest);
            scalpel = entMan.SpawnEntity("VgScalpelLaser", map.GridCoords);
            Assert.That(UseItem(entMan, t, scalpel), "cutting mode: a laser scalpel cuts");
        });
        await pair.RunSeconds(4 * 0.6f + 0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(t.Body.Comp.Limbs[VgLimbs.Chest].Open, Is.EqualTo(1), "cut open, bloodless");

            // vg13 attack_self(): the cautery tool closes it.
            var lasers = entMan.System<Content.Server._VG.Surgery.VgLaserScalpelSystem>();
            var comp = entMan.GetComponent<Content.Shared._VG.Surgery.VgLaserScalpelComponent>(scalpel);
            lasers.Toggle((scalpel, comp), t.Surgeon);
            Assert.That(comp.CauteryMode);
            Assert.That(UseItem(entMan, t, scalpel), "cautery mode: a cautery");
        });
        await pair.RunSeconds(3 * 0.6f + 0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(t.Body.Comp.Limbs[VgLimbs.Chest].Open, Is.Zero, "cauterized");

            // A screwdriver in cautery mode takes the module off; without it there's no cautery mode.
            var comp = entMan.GetComponent<Content.Shared._VG.Surgery.VgLaserScalpelComponent>(scalpel);
            var interaction = entMan.System<SharedInteractionSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var screwdriver = entMan.SpawnEntity("Screwdriver", map.GridCoords);
            hands.TryPickupAnyHand(t.Surgeon, screwdriver);
            Assert.That(interaction.InteractUsing(t.Surgeon, screwdriver, scalpel, map.GridCoords, checkCanInteract: false));
            Assert.That(comp.Slot.ContainedEntity, Is.Null);
            Assert.That(comp.CauteryMode, Is.False);
            var lasers = entMan.System<Content.Server._VG.Surgery.VgLaserScalpelSystem>();
            lasers.Toggle((scalpel, comp), t.Surgeon);
            Assert.That(comp.CauteryMode, Is.False, "lacks a cautery attachment");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MobileOperatingTable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var theatres = new List<Theatre>();

        await server.WaitPost(() =>
        {
            // vg13 can_operate(): a mobile operating table works every time, where a roller bed slips 1 in 4.
            var mapSystem = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 8; x++)
            {
                mapSystem.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x * 2, 0), map.Tile.Tile);
                var t = Setup(entMan, new EntityCoordinates(map.Grid, x * 2 + 0.5f, 0.5f), "VgMobileOperatingTable");
                entMan.System<VgCombatSystem>().SetZone(t.Surgeon, VgLimbs.Chest);
                Assert.That(Use(entMan, t, "VgScalpel"));
                theatres.Add(t);
            }
        });
        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            foreach (var t in theatres)
                Assert.That(t.Body.Comp.Limbs[VgLimbs.Chest].Open, Is.EqualTo(1), "never slips off it");
        });

        await pair.CleanReturnAsync();
    }
}
