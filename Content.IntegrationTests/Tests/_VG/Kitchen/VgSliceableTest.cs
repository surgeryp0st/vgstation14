using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 snacks slice_act() (VgSliceableSystem).</summary>
public sealed class VgSliceableTest : InteractionTest
{
    /// <summary>The slices lie apart around where the whole thing was, not on one spot, and the cut is heard.</summary>
    [Test]
    public async Task SlicesLieApart()
    {
        await SpawnTarget("VgFoodSliceableApplecake");
        var cake = SEntMan.GetEntity(Target!.Value);
        var count = SEntMan.GetComponent<VgSliceableComponent>(cake).Count;
        var slice = SEntMan.GetComponent<VgSliceableComponent>(cake).Slice.Id;
        var origin = SEntMan.GetComponent<TransformComponent>(cake).LocalPosition;

        await Server.WaitPost(() => SEntMan.System<VgSliceableSystem>()
            .Slice((cake, SEntMan.GetComponent<VgSliceableComponent>(cake)), SPlayer, SPlayer, VgSliceableSystem.AccurateSharpness));
        await RunTicks(2);

        var spots = SEntMan.EntityQuery<MetaDataComponent, TransformComponent>()
            .Where(e => e.Item1.EntityPrototype?.ID == slice && !e.Item1.EntityDeleted)
            .Select(e => e.Item2.LocalPosition)
            .ToList();
        Assert.That(spots, Has.Count.EqualTo(count));
        for (var i = 0; i < spots.Count; i++)
        {
            Assert.That((spots[i] - origin).Length(), Is.LessThan(0.3f), "a slice stays on the tile");
            for (var j = i + 1; j < spots.Count; j++)
                Assert.That((spots[i] - spots[j]).Length(), Is.GreaterThan(0.1f), "two slices on one spot");
        }

        Assert.That(SEntMan.EntityQuery<AudioComponent>().Select(a => a.FileName).Any(file => file.EndsWith("chop.ogg")), "the cut makes a sound");
    }
}
