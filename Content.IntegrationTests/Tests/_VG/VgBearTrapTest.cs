#nullable enable
using Content.Server._VG.Weapons;
using Content.Shared._VG.Body;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 bear trap (misc_weapons.dm): arming it in hand drops and anchors it; a caught human can't move and has a
///     hurt leg; dragged off the trap, the leg is torn and the trap lets go.
/// </summary>
[TestFixture]
public sealed class VgBearTrapTest
{
    [Test]
    public async Task ArmTrapAndTear()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sys = entMan.System<VgBearTrapSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var blocker = entMan.System<ActionBlockerSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid trap = default, human = default, victim = default;
        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            trap = entMan.SpawnEntity("VgBearTrap", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, trap), Is.True);
            var comp = entMan.GetComponent<VgBearTrapComponent>(trap);
            sys.TryArm((trap, comp), human);
            Assert.That(comp.Armed, Is.True);
            Assert.That(hands.IsHolding(human, trap), Is.False);
            Assert.That(entMan.GetComponent<TransformComponent>(trap).Anchored, Is.True);

            victim = entMan.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(sys.Trap((trap, comp), victim), Is.True);
            Assert.That(comp.Armed, Is.False);
            Assert.That(comp.Trapped, Is.EqualTo(victim));
            Assert.That(blocker.CanMove(victim), Is.False);
            var body = entMan.GetComponent<VgBodyComponent>(victim);
            Assert.That(body.Limbs[comp.TrappedLimb!].BruteDamage, Is.GreaterThan(0f));
            Assert.That(entMan.GetComponent<TransformComponent>(trap).Anchored, Is.True);
        });

        await server.WaitAssertion(() =>
        {
            // Dragged off a tile away: torn and let go.
            var before = 0f;
            foreach (var limb in entMan.GetComponent<VgBodyComponent>(victim).Limbs.Values)
                before += limb.BruteDamage;
            xforms.SetCoordinates(victim, new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            var comp = entMan.GetComponent<VgBearTrapComponent>(trap);
            Assert.That(comp.Trapped, Is.Null);
            Assert.That(blocker.CanMove(victim), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(trap).Anchored, Is.False);
            // The tear (30 brute, sharpness 50) often takes the leg off, which leaves less damage on the body.
            var after = 0f;
            var legsLeft = 0;
            foreach (var (id, limb) in entMan.GetComponent<VgBodyComponent>(victim).Limbs)
            {
                after += limb.BruteDamage;
                if (id is VgLimbs.LeftLeg or VgLimbs.RightLeg && limb.IsUsable)
                    legsLeft++;
            }
            Assert.That(after > before || legsLeft < 2, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnimalSetsItOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var xforms = entMan.System<SharedTransformSystem>();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid trap = default, mouse = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(1, 0), plating);
            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;
            entMan.Dirty(map.Grid, gravity);
            trap = entMan.SpawnEntity("VgBearTrapArmed", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            mouse = entMan.SpawnEntity("MobMouse", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => xforms.SetCoordinates(mouse, new EntityCoordinates(map.Grid, 0.5f, 0.5f)));
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgBearTrapComponent>(trap).Armed, Is.False);
            Assert.That(entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(mouse).Float(),
                Is.GreaterThan(0f));
        });

        await pair.CleanReturnAsync();
    }
}
