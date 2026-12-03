#nullable enable
using System.Linq;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Implants;
using Content.Shared.Body.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 implants: emote triggers, breaking on removal, cases and implanters, chem, pax, the nuclear explosive.</summary>
[TestFixture]
public sealed class VgImplantTest
{
    private static EntityUid Mob(IEntityManager entMan, EntityCoordinates at)
    {
        var mob = entMan.SpawnEntity("MobHuman", at);
        entMan.RemoveComponent<Content.Shared._VG.Breathing.VgBreathingComponent>(mob);
        entMan.RemoveComponent<Content.Shared._VG.Temperature.VgBodyTemperatureComponent>(mob);
        entMan.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(mob);
        return mob;
    }

    private static void Emote(IEntityManager entMan, EntityUid mob, string text)
    {
        entMan.System<ChatSystem>().TrySendInGameICMessage(mob, text, InGameICChatType.Emote, ChatTransmitRange.Normal,
            ignoreActionBlocker: true);
    }

    [Test]
    public async Task EmotesSetImplantsOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid mob = default, freedom = default, chem = default;

        await server.WaitPost(() =>
        {
            mob = Mob(entMan, map.GridCoords);
            var implants = entMan.System<SharedSubdermalImplantSystem>();
            freedom = implants.AddImplant(mob, "FreedomImplant")!.Value;
            chem = implants.AddImplant(mob, "VgChemImplant")!.Value;

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(chem, "chem", out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "methylin", 10, out _);
        });

        await server.WaitPost(() =>
        {
            var trigger = entMan.GetComponent<VgEmoteTriggerComponent>(freedom);
            Assert.That(VgEmotes.Activation, Does.Contain(trigger.Emote), "freedom picks a vg13 emote");
            Assert.That(trigger.Uses, Is.EqualTo(5));
            Emote(entMan, mob, trigger.Emote);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<VgEmoteTriggerComponent>(freedom).Uses, Is.EqualTo(4), "*emote used it"));

        await server.WaitPost(() => Emote(entMan, mob, "deathgasp"));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(chem), "an empty chem implant is used up");
            var blood = entMan.GetComponent<BloodstreamComponent>(mob);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.ResolveSolution(mob, blood.BloodSolutionName, ref blood.BloodSolution, out var chemicals));
            Assert.That(chemicals!.GetTotalPrototypeQuantity("methylin").Float(), Is.GreaterThan(0), "injected on *deathgasp");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BrokenImplantsAndCases()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var mob = Mob(entMan, map.GridCoords);
            var implants = entMan.System<SharedSubdermalImplantSystem>();
            var freedom = implants.AddImplant(mob, "FreedomImplant")!.Value;
            entMan.GetComponent<VgImplantComponent>(freedom).BreakOnRemoval = 100;
            implants.ForceRemove(mob, freedom);
            Assert.That(entMan.GetComponent<VgImplantComponent>(freedom).Malfunction, Is.EqualTo(VgImplantMalfunction.Permanent),
                "makeunusable(75), made certain");
            Assert.That(entMan.GetComponent<MetaDataComponent>(freedom).EntityName, Does.StartWith("melted"));

            // A case swaps its implant into an empty implanter, and won't take a broken one.
            var slots = entMan.System<ItemSlotsSystem>();
            var implantCase = entMan.SpawnEntity("VgImplantCaseTracking", map.GridCoords);
            var implanter = entMan.SpawnEntity("Implanter", map.GridCoords);
            var interaction = entMan.System<SharedInteractionSystem>();
            interaction.InteractUsing(mob, implanter, implantCase, map.GridCoords, checkCanInteract: false);
            Assert.That(slots.GetItemOrNull(implantCase, VgImplantCaseComponent.SlotId), Is.Null, "case emptied");
            var loaded = slots.GetItemOrNull(implanter, ImplanterComponent.ImplanterSlotId);
            Assert.That(loaded != null && entMan.GetComponent<MetaDataComponent>(loaded.Value).EntityPrototype?.ID == "TrackingImplant");

            Assert.That(slots.TryInsert(implantCase, VgImplantCaseComponent.SlotId, freedom, null), Is.False,
                "a broken implant won't go back in a case");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PaxAndTheNuclearExplosive()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid pacifist = default, operative = default;

        await server.WaitPost(() =>
        {
            pacifist = Mob(entMan, map.GridCoords);
            operative = Mob(entMan, new EntityCoordinates(map.Grid, 0.5f, 3.5f));
            var implants = entMan.System<SharedSubdermalImplantSystem>();
            implants.AddImplant(pacifist, "VgPaxImplant");
            implants.AddImplant(operative, "MicroBombImplant");
        });

        await pair.RunSeconds(3);
        await server.WaitPost(() =>
        {
            Assert.That(entMan.HasComponent<PacifiedComponent>(pacifist), "the pax implant pacifies");
            Emote(entMan, operative, "deathgasp");
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(entMan.Deleted(operative), "*deathgasp sets off the nuclear operative's implant"));
        await pair.CleanReturnAsync();
    }
}
