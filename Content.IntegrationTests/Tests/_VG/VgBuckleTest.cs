using System.Numerics;
using Content.Shared._VG.Buckle;
using Content.Shared._VG.Movement;
using Content.Shared.Buckle.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 buckling (bed.dm, chairs.dm): into the chair you're on, out by a hand on the chair; office chairs aren't
///     dense.
/// </summary>
[TestFixture]
[TestOf(typeof(VgBuckleSystem))]
public sealed class VgBuckleTest
{
    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    [Test]
    public async Task BuckleOnTheTile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var buckleSys = entMan.System<VgBuckleSystem>();
        var interaction = entMan.System<Content.Shared.Interaction.SharedInteractionSystem>();
        EntityUid sitter = default, helper = default, chair = default, office = default, walker = default, dragged = default, bed = default;

        await server.WaitPost(() =>
        {
            var plating = new Tile(tileDefs["Plating"].TileId);
            var mapSys = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 10; x++)
            for (var y = 0; y < 6; y++)
            {
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            }

            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;

            chair = entMan.SpawnEntity("VgChair", At(map.Grid, 2, 1));
            sitter = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            helper = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 2));
            office = entMan.SpawnEntity("VgChairOfficeLight", At(map.Grid, 6, 1));
            walker = entMan.SpawnEntity("MobHuman", At(map.Grid, 5, 1));
            bed = entMan.SpawnEntity("VgBed", At(map.Grid, 2, 4));
            dragged = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 4));

            Assert.That(entMan.HasComponent<VgBedComponent>(chair), "chairs are vg13 beds");
            Assert.That(entMan.HasComponent<VgBedComponent>(office));
            Assert.That(entMan.HasComponent<VgBedComponent>(bed));
            Assert.That(entMan.HasComponent<VgBedComponent>(entMan.SpawnEntity("VgRollerBed", At(map.Grid, 8, 4))));

            // Next to the chair: a click on it doesn't sit you down, nor does alt-click.
            interaction.InteractHand(sitter, chair);
            buckleSys.AltClick((chair, entMan.GetComponent<StrapComponent>(chair)), sitter);
            Assert.That(entMan.GetComponent<BuckleComponent>(sitter).Buckled, Is.False, "you buckle into the chair you're on, not one beside you");

            // Walking into the office chair: onto its tile, and it stays where it is.
            Assert.That(entMan.System<VgTileMovementSystem>().Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(entMan.GetComponent<TransformComponent>(walker).LocalPosition, Is.EqualTo(new Vector2(6.5f, 1.5f)));
            Assert.That(entMan.GetComponent<TransformComponent>(office).LocalPosition, Is.EqualTo(new Vector2(6.5f, 1.5f)), "an office chair isn't dense: walked onto, not pushed");

            // On the chair: alt-click buckles in.
            Assert.That(entMan.System<VgTileMovementSystem>().Step(sitter, Direction.East, TimeSpan.FromSeconds(0.1)));
            buckleSys.AltClick((chair, entMan.GetComponent<StrapComponent>(chair)), sitter);
            Assert.That(entMan.GetComponent<BuckleComponent>(sitter).BuckledTo, Is.EqualTo(chair), "alt-click on the chair you're on buckles you in");

            // Someone lying on a bed, dragged onto it by someone next to it.
            Assert.That(entMan.System<VgTileMovementSystem>().Step(helper, Direction.North, TimeSpan.FromSeconds(0.1)));
            buckleSys.MouseDrop((bed, entMan.GetComponent<StrapComponent>(bed)), dragged, helper);
            Assert.That(entMan.GetComponent<BuckleComponent>(dragged).BuckledTo, Is.EqualTo(bed), "dragging someone on the bed onto it buckles them in");

            // A hand on the bed lets them out again.
            interaction.InteractHand(helper, bed);
            Assert.That(entMan.GetComponent<BuckleComponent>(dragged).Buckled, Is.False, "a click on the bed unbuckles who's in it");
        });

        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            // The one in the chair lets themself out with a click on it.
            interaction.InteractHand(sitter, chair);
            Assert.That(entMan.GetComponent<BuckleComponent>(sitter).Buckled, Is.False, "and so does the one in the chair, for themself");
        });

        await pair.CleanReturnAsync();
    }
}
