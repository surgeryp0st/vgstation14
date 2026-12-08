#nullable enable
using System.Linq;
using Content.Server._VG.Lighting;
using Content.Shared._VG.Lighting;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's light tubes and bulbs and its light replacer.
/// </summary>
[TestFixture]
public sealed class VgLightsTest
{
    private static int Count(IEntityManager entMan, EntityUid replacer, string slot)
    {
        var box = ((ContainerSlot) entMan.System<SharedContainerSystem>().GetContainer(replacer, slot)).ContainedEntity;
        Assert.That(box, Is.Not.Null, $"no {slot} box");
        return entMan.GetComponent<StorageComponent>(box!.Value).Container.ContainedEntities.Count;
    }

    [Test]
    public async Task LightsDescribeAndShatter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var tube = entMan.SpawnEntity("VgLightTube", map.GridCoords);
            Assert.That(entMan.GetComponent<MetaDataComponent>(tube).EntityDescription, Is.EqualTo("A replacement light tube."));

            Assert.That(entMan.System<VgLightItemSystem>().Shatter((tube, entMan.GetComponent<VgLightItemComponent>(tube))));
            Assert.That(entMan.GetComponent<LightBulbComponent>(tube).State, Is.EqualTo(LightBulbState.Broken));
            Assert.That(entMan.GetComponent<MetaDataComponent>(tube).EntityDescription, Is.EqualTo("A broken light tube."));

            var burned = entMan.SpawnEntity("VgLightBulbBroken", map.GridCoords);
            Assert.That(entMan.GetComponent<MetaDataComponent>(burned).EntityDescription, Is.EqualTo("A broken light bulb."));

            // SS14's ids are vg13's lights.
            var alias = entMan.SpawnEntity("LightTube", map.GridCoords);
            Assert.That(entMan.HasComponent<VgLightItemComponent>(alias));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PlasmaSyringeRigsALight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var tube = entMan.SpawnEntity("VgLightTube", map.GridCoords);
            var syringe = entMan.SpawnEntity("Syringe", map.GridCoords);
            var injector = entMan.GetComponent<InjectorComponent>(syringe);
            entMan.System<InjectorSystem>().ToggleMode((syringe, injector), user,
                server.ResolveDependency<IPrototypeManager>().Index<InjectorModePrototype>("SyringeInjectMode"), popup: false);
            Assert.That(solutions.TryGetSolution(syringe, injector.SolutionName, out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "Plasma", 10, out _);

            var ev = new InteractUsingEvent(user, syringe, tube, map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(tube, ev);
            Assert.That(ev.Handled);
            Assert.That(entMan.GetComponent<VgLightItemComponent>(tube).Rigged);
            Assert.That(soln.Value.Comp.Solution.Volume.Float(), Is.EqualTo(5f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LightReplacerReplacesBuildsAndRecycles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var system = entMan.System<VgLightReplacerSystem>();
            var fixtures = entMan.System<SharedPoweredLightSystem>();
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var replacerUid = entMan.SpawnEntity("VgLightReplacerLoaded", map.GridCoords);
            var replacer = (replacerUid, entMan.GetComponent<VgLightReplacerComponent>(replacerUid));
            Assert.That(replacer.Item2.Glass, Is.EqualTo(5 * VgLightReplacerComponent.GlassPerSheet));
            Assert.That(Count(entMan, replacerUid, VgLightReplacerComponent.SupplySlot), Is.EqualTo(21));
            Assert.That(Count(entMan, replacerUid, VgLightReplacerComponent.WasteSlot), Is.EqualTo(0));

            // A fixture with a broken tube gets a working one; the broken one goes to waste.
            var fixture = entMan.SpawnEntity("VgLightFixture", map.GridCoords);
            var old = fixtures.GetBulb(fixture);
            Assert.That(old, Is.Not.Null);
            entMan.System<SharedLightBulbSystem>().SetState(old!.Value, LightBulbState.Broken);
            system.ReplaceLight(replacer, fixture, user);
            var now = fixtures.GetBulb(fixture);
            Assert.That(now, Is.Not.Null.And.Not.EqualTo(old));
            Assert.That(entMan.GetComponent<LightBulbComponent>(now!.Value).State, Is.EqualTo(LightBulbState.Normal));
            Assert.That(Count(entMan, replacerUid, VgLightReplacerComponent.SupplySlot), Is.EqualTo(20));
            Assert.That(Count(entMan, replacerUid, VgLightReplacerComponent.WasteSlot), Is.EqualTo(1));

            // A high efficiency bulb costs 150 × 1.5 glass and goes into the supply box with vg13's switch count.
            replacer.Item2.Shape = "Bulb";
            replacer.Item2.Type = "High Efficiency";
            var glass = replacer.Item2.Glass;
            system.BuildLight(replacer, user);
            Assert.That(replacer.Item2.Glass, Is.EqualTo(glass - 225));
            Assert.That(Count(entMan, replacerUid, VgLightReplacerComponent.SupplySlot), Is.EqualTo(21));

            // Recycling the waste box gives back a quarter of the broken tube's glass.
            replacer.Item2.Glass = 0;
            system.Recycle(replacer, "waste", user);
            Assert.That(replacer.Item2.Glass, Is.EqualTo(25));
            Assert.That(Count(entMan, replacerUid, VgLightReplacerComponent.WasteSlot), Is.EqualTo(0));
        });
        await pair.CleanReturnAsync();
    }
}
