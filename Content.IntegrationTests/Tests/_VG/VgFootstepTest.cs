using Content.Server._VG.Movement;
using Content.Shared._VG.Movement;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 footsteps: a running human makes a sound every other step; walking makes none.
/// </summary>
[TestFixture]
[TestOf(typeof(VgFootstepSystem))]
public sealed class VgFootstepTest
{
    [Test]
    public async Task RunningMakesFootstepsEveryOtherStep()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);

        await server.WaitAssertion(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            for (var x = 0; x <= 6; x++)
            {
                mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), plating);
            }

            var tiles = entMan.System<VgTileMovementSystem>();
            var human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var mover = entMan.GetComponent<InputMoverComponent>(human);

            mover.HeldMoveButtons |= Content.Shared.Movement.Systems.MoveButtons.Walk;
            Assert.That(tiles.Step(human, Direction.East, TimeSpan.Zero));
            Assert.That(entMan.HasComponent<VgFootstepsComponent>(human), Is.False, "walking is silent");

            mover.HeldMoveButtons &= ~Content.Shared.Movement.Systems.MoveButtons.Walk;
            Assert.That(tiles.Step(human, Direction.East, TimeSpan.Zero));
            Assert.That(entMan.GetComponent<VgFootstepsComponent>(human).StepsTaken, Is.EqualTo(1), "the first running step counts");
            Assert.That(tiles.Step(human, Direction.East, TimeSpan.Zero));
            Assert.That(entMan.GetComponent<VgFootstepsComponent>(human).StepsTaken, Is.EqualTo(0), "the second plays a footstep");

            // Clown shoes get vg13's clownstep through their abstract parent; ninja shoes are silent.
            var footsteps = entMan.System<VgFootstepSystem>();
            Assert.That(footsteps.GetShoes(entMan.SpawnEntity("ClothingShoesClown", MapCoordinates.Nullspace))?.Sound, Is.Not.Null, "clown shoes honk");
            Assert.That(footsteps.GetShoes(entMan.SpawnEntity("ClothingShoesSpaceNinja", MapCoordinates.Nullspace))?.Silent, Is.True, "ninja shoes are silent");
        });

        await pair.CleanReturnAsync();
    }
}
