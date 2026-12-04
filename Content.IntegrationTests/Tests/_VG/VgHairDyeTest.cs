#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._VG.Cosmetics;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 hair dye (cosmetics.dm): used on yourself it colours your hair at once; a hat in the way stops it.
/// </summary>
[TestFixture]
public sealed class VgHairDyeTest
{
    [Test]
    public async Task DyesHair()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var visual = entMan.System<SharedVisualBodySystem>();

        EntityUid human = default, dye = default;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            dye = entMan.SpawnEntity("VgHairDye", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            visual.ApplyMarkings(human, new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>
            {
                ["Head"] = new()
                {
                    [HumanoidVisualLayers.Hair] = new() { new Marking("HumanHairAfro", new[] { Color.Black }) },
                },
            });
        });
        await pair.RunTicksSync(5);

        List<Marking> Hair()
        {
            Assert.That(visual.TryGatherMarkingsData(human, null, out _, out _, out var applied), Is.True);
            return applied!.Values.SelectMany(l => l.TryGetValue(HumanoidVisualLayers.Hair, out var m) ? m : new()).ToList();
        }

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgHairDyeSystem>();
            var comp = entMan.GetComponent<VgHairDyeComponent>(dye);
            comp.Color = Color.Red;
            Assert.That(Hair(), Has.Count.EqualTo(1));

            // A hard hat covers the head: no dyeing through it.
            var hat = entMan.SpawnEntity("ClothingHeadHatHardhatYellow", entMan.GetComponent<TransformComponent>(human).Coordinates);
            Assert.That(entMan.System<InventorySystem>().TryEquip(human, hat, "head", force: true), Is.True);
            Assert.That(sys.TryDye((dye, comp), human, human), Is.False);
            Assert.That(Hair()[0].MarkingColors[0], Is.EqualTo(Color.Black));

            entMan.DeleteEntity(hat);
            Assert.That(sys.TryDye((dye, comp), human, human), Is.True);
            Assert.That(Hair()[0].MarkingColors[0], Is.EqualTo(Color.Red));
        });

        await pair.CleanReturnAsync();
    }
}
