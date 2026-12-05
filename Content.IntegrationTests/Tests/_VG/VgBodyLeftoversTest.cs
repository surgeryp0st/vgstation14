using System.Linq;
using Content.Server._VG.Cleaning;
using Content.Shared._VG.Body;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's severed head surgery, cleaning away gibs, and the admin smites on vg13 limbs and organs.</summary>
[TestFixture]
public sealed class VgBodyLeftoversTest
{
    private static bool Use(IEntityManager entMan, EntityUid user, string tool, EntityUid target)
    {
        var hands = entMan.System<SharedHandsSystem>();
        if (hands.GetActiveItem(user) is { } held)
            entMan.DeleteEntity(held);

        var item = entMan.SpawnEntity(tool, entMan.GetComponent<TransformComponent>(user).Coordinates);
        hands.TryPickupAnyHand(user, item);
        return entMan.System<SharedInteractionSystem>().InteractUsing(user, item, target,
            entMan.GetComponent<TransformComponent>(target).Coordinates, checkCanInteract: false);
    }

    [Test]
    public async Task BrainOutOfASeveredHead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var surgeon = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, human);

            var body = entMan.GetComponent<VgBodyComponent>(human);
            var head = entMan.System<SharedVgBodySystem>().DropLimb((human, body), body.Limbs[VgLimbs.Head], force: true);
            Assert.That(head, Is.Not.Null);
            var headComp = entMan.GetComponent<VgLimbItemComponent>(head!.Value);
            Assert.That(entMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(head), "the head takes the mind");
            Assert.That(headComp.Organs.Any(o => o.Id == VgOrgans.Brain));

            // vg13: a health analyzer shocks it to see if anyone's in there; nothing else happens.
            Assert.That(Use(entMan, surgeon, "HandheldHealthAnalyzer", head.Value), "the analyzer shocks it");
            Assert.That(headComp.BrainOpStage, Is.EqualTo(0));

            // A saw first does nothing: it has to be cut open.
            Use(entMan, surgeon, "VgCircularSaw", head.Value);
            Assert.That(headComp.BrainOpStage, Is.EqualTo(0));

            Use(entMan, surgeon, "VgScalpel", head.Value);
            Assert.That(headComp.BrainOpStage, Is.EqualTo(1));
            Use(entMan, surgeon, "VgCircularSaw", head.Value);
            Assert.That(headComp.BrainOpStage, Is.EqualTo(2));
            Use(entMan, surgeon, "VgScalpel", head.Value);
            Assert.That(headComp.BrainOpStage, Is.EqualTo(3));
            Use(entMan, surgeon, "VgCircularSaw", head.Value);
            Assert.That(headComp.BrainOpStage, Is.EqualTo(4));

            Assert.That(headComp.Organs.Any(o => o.Id == VgOrgans.Brain), Is.False);
            var brain = entMan.GetComponent<MindComponent>(mind).OwnedEntity;
            Assert.That(brain, Is.Not.Null.And.Not.EqualTo(head), "the mind goes with the brain");
            Assert.That(entMan.GetComponent<VgOrganItemComponent>(brain!.Value).Organ, Is.EqualTo(VgOrgans.Brain));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MopAndSpaceCleanerCleanGibs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid gibs = default, core = default, plate = default;
        await server.WaitAssertion(() =>
        {
            var janitor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gibs = entMan.SpawnEntity("VgGibs", map.GridCoords);
            core = entMan.SpawnEntity("VgGibsCore", map.GridCoords);
            Assert.That(entMan.HasComponent<VgCleanableComponent>(gibs));

            // A dry mop doesn't.
            Use(entMan, janitor, "MopItem", gibs);
            Assert.That(entMan.Deleted(gibs) || entMan.IsQueuedForDeletion(gibs), Is.False, "the mop is dry");

            var mop = entMan.System<SharedHandsSystem>().GetActiveItem(janitor)!.Value;
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mop, "absorbed", out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "Water", 10);
            entMan.System<SharedInteractionSystem>().InteractUsing(janitor, mop, gibs,
                entMan.GetComponent<TransformComponent>(gibs).Coordinates, checkCanInteract: false);
            Assert.That(entMan.IsQueuedForDeletion(gibs) && entMan.IsQueuedForDeletion(core), "the whole tile is cleaned");
            Assert.That(solutions.GetTotalPrototypeQuantity(mop, "Water").Float(), Is.EqualTo(9).Within(0.01f), "one unit a clean");

            plate = entMan.SpawnEntity("VgBrokenPlate", map.GridCoords);
            var tile = entMan.System<SharedMapSystem>().GetTileRef(map.Grid, map.Grid.Comp, map.GridCoords);
            new VgCleanTileReaction().TileReact(tile, server.ProtoMan.Index<ReagentPrototype>("SpaceCleaner"), 5, entMan, null);
            Assert.That(entMan.IsQueuedForDeletion(plate), "space cleaner cleans the mess off a tile");

            // vg13 soap: one mess at a time.
            var gibs2 = entMan.SpawnEntity("VgGibs", map.GridCoords);
            var core2 = entMan.SpawnEntity("VgGibsCore", map.GridCoords);
            Use(entMan, janitor, "Soap", gibs2);
            Assert.That(entMan.IsQueuedForDeletion(gibs2), "scrubbed out");
            Assert.That(entMan.IsQueuedForDeletion(core2), Is.False, "only the one");

            // vg13 cleanbot: it cleans the tile it reaches.
            var bot = entMan.SpawnEntity("MobCleanBot", map.GridCoords);
            entMan.System<SharedInteractionSystem>().InteractHand(bot, core2);
            Assert.That(entMan.IsQueuedForDeletion(core2), "the cleanbot cleans it");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SmitesOnVgLimbsAndOrgans()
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

            effects.ApplyEffect(human, new VgDropLimbs { Limbs = { VgLimbs.LeftHand, VgLimbs.RightHand }, MaxCount = 1 });
            Assert.That(body.Limbs[VgLimbs.LeftHand].IsExisting, Is.False, "remove hand");
            Assert.That(body.Limbs[VgLimbs.RightHand].IsExisting, "only one");

            effects.ApplyEffect(human, new VgRemoveOrgans { Organs = { VgOrgans.Lungs }, Delete = true });
            Assert.That(body.Organs.ContainsKey(VgOrgans.Lungs), Is.False, "lungs removal");

            effects.ApplyEffect(human, new VgRemoveOrgans { Organs = { VgOrgans.Liver, VgOrgans.Kidneys } });
            Assert.That(body.Organs.ContainsKey(VgOrgans.Liver) || body.Organs.ContainsKey(VgOrgans.Kidneys), Is.False,
                "vomit organs");
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task YankOutEmbeddedObjects()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid human = default, helper = default, knife = default, shrapnel = default;
        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            helper = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var body = entMan.System<Content.Server._VG.Body.VgBodySystem>();
            var comp = entMan.GetComponent<VgBodyComponent>(human);

            knife = entMan.SpawnEntity("VgKitchenKnife", map.GridCoords);
            shrapnel = entMan.SpawnEntity("VgShrapnel", map.GridCoords);
            body.Embed((human, comp), comp.Limbs[VgLimbs.Chest], knife);
            body.Embed((human, comp), comp.Limbs[VgLimbs.LeftArm], shrapnel);

            var visible = body.VisibleEmbedded((human, comp));
            Assert.That(visible.Select(v => v.Item), Is.EquivalentTo(new[] { knife }), "shrapnel takes surgery");
            Assert.That(body.StartYank((human, comp), helper, shrapnel), Is.False);
            Assert.That(body.StartYank((human, comp), helper, knife));
        });

        await server.WaitRunTicks((int) (server.Timing.TickRate * 9));

        await server.WaitAssertion(() =>
        {
            var body = entMan.System<Content.Server._VG.Body.VgBodySystem>();
            var comp = entMan.GetComponent<VgBodyComponent>(human);
            Assert.That(body.VisibleEmbedded((human, comp)), Is.Empty);
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(knife), Is.False, "on the floor");
            Assert.That(body.ImplantsIn(human, comp.Limbs[VgLimbs.LeftArm]), Is.EquivalentTo(new[] { shrapnel }));
            Assert.That(entMan.GetComponent<VgStatusComponent>(human).ShockStage, Is.GreaterThan(0),
                "pain_shock_stage += 10 (less what Life() has worn off since)");
        });

        await pair.CleanReturnAsync();
    }
}
