#nullable enable
using System.Linq;
using Content.Server.Chat.Systems;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Implants;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Mindshield.Components;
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
using Robust.Shared.Configuration;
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

    /// <summary>
    ///     Any typed emote can set an implant off (SS14's too, doing what their button does), and every implant you set
    ///     off has a hotbar button, unless vg.implant_buttons is off.
    /// </summary>
    [Test]
    public async Task FreeTextEmotesAndButtons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        EntityUid mob = default, shield = default, freedom = default, hidden = default;

        await server.WaitPost(() =>
        {
            mob = Mob(entMan, map.GridCoords);
            var implants = entMan.System<SharedSubdermalImplantSystem>();
            shield = implants.AddImplant(mob, "FakeMindShieldImplant")!.Value;
            freedom = implants.AddImplant(mob, "FreedomImplant")!.Value;
            var trigger = entMan.GetComponent<VgEmoteTriggerComponent>(shield);
            Assert.That(trigger.Emote, Is.Not.Empty, "no implanter: a random emote");
            trigger.Emote = "coughs";
            Emote(entMan, mob, "*Coughs!");
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            Assert.That(entMan.GetComponent<FakeMindShieldComponent>(shield).IsEnabled, "*coughs did the button's toggle");

            var action = entMan.GetComponent<SubdermalImplantComponent>(freedom).Action;
            Assert.That(action, Is.Not.Null, "freedom has a button");
            Assert.That(entMan.GetComponent<MetaDataComponent>(action!.Value).EntityPrototype?.ID, Is.EqualTo("ActionVgActivateImplant"));
            Assert.That(entMan.GetComponent<ActionsComponent>(mob).Actions, Does.Contain(action.Value));
            entMan.System<SharedActionsSystem>().PerformAction(mob, (action.Value, entMan.GetComponent<ActionComponent>(action.Value)), predicted: false);
            Assert.That(entMan.GetComponent<VgEmoteTriggerComponent>(freedom).Uses, Is.EqualTo(4), "the button used it");

            cfg.SetCVar(VgCCVars.ImplantButtons, false);
            hidden = entMan.System<SharedSubdermalImplantSystem>().AddImplant(mob, "FreedomImplant")!.Value;
            Assert.That(entMan.GetComponent<SubdermalImplantComponent>(hidden).Action, Is.Null, "no button with buttons off");
            var trigger = entMan.GetComponent<VgEmoteTriggerComponent>(hidden);
            Assert.That(trigger.HiddenAction, Is.Not.Null);
            Assert.That(entMan.GetComponent<ActionsComponent>(mob).Actions, Does.Not.Contain(trigger.HiddenAction!.Value));
            trigger.Emote = "taps their foot";
            Emote(entMan, mob, "taps their foot.");
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgEmoteTriggerComponent>(hidden).Uses, Is.EqualTo(4), "the emote still works");
            var action = entMan.GetComponent<VgEmoteTriggerComponent>(hidden).HiddenAction!.Value;
            entMan.System<SharedSubdermalImplantSystem>().ForceRemove(mob, hidden);
            cfg.SetCVar(VgCCVars.ImplantButtons, true);
            Assert.That(entMan.Deleted(action) || entMan.IsQueuedForDeletion(action), "the hidden button goes with it");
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
