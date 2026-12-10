using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Robotics;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Robotics;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG.Robotics;

/// <summary>
///     vg13's exosuits: a pilot gets in, it turns then steps on its cell, punches what's in front of it, absorbs and
///     deflects damage by vg13's numbers, and at no health throws the pilot out and leaves its wreckage.
/// </summary>
public sealed class VgMechTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private EntityUid _mech;

    private async Task Board()
    {
        await AddAtmosphere();
        await Server.WaitPost(() =>
        {
            var map = SEntMan.System<SharedMapSystem>();
            var plating = new Tile(ProtoMan.Index<Content.Shared.Maps.ContentTileDefinition>("Plating").TileId);
            for (var x = -3; x <= 4; x++)
            for (var y = -3; y <= 4; y++)
                map.SetTile(MapData.Grid, MapData.Grid.Comp, new Vector2i(x, y), plating);
        });
        await SpawnTarget("VgMechCombatGygax");
        _mech = STarget!.Value;
        await Server.WaitPost(() =>
        {
            var seat = SEntMan.System<SharedContainerSystem>().GetContainer(_mech, "vg-mech-pilot");
            Assert.That(SEntMan.System<SharedContainerSystem>().Insert(SPlayer, seat));
        });
        await RunTicks(2);
    }

    private Vector2 Pos(EntityUid uid) => SEntMan.System<SharedTransformSystem>().GetWorldPosition(uid);

    private float Charge() => SEntMan.System<VgMechSystem>().Charge(_mech)!.Value;

    private TimeSpan Move(Direction dir)
    {
        var ev = new VgMechMoveEvent(dir);
        SEntMan.EventBus.RaiseLocalEvent(_mech, ref ev);
        return ev.Delay ?? TimeSpan.Zero;
    }

    [Test]
    public async Task EnterTurnStep()
    {
        await Board();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VehicleComponent>(_mech).Operator, Is.EqualTo(SPlayer));
            SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(_mech, VgMechVisuals.Occupied, out var occupied);
            Assert.That(occupied, "the cockpit closes on its pilot");
            Assert.That(Charge(), Is.EqualTo(15000).Within(0.5), "vg13's custom high-capacity cell");
            Assert.That(SEntMan.GetComponent<TransformComponent>(_mech).LocalRotation.GetCardinalDir(), Is.EqualTo(Direction.North),
                "a Gygax faces dir_in, north");

            var start = Pos(_mech);
            Assert.That(Move(Direction.East), Is.GreaterThan(TimeSpan.Zero));
            Assert.That(Pos(_mech), Is.EqualTo(start), "turning doesn't step");
            Assert.That(SEntMan.GetComponent<TransformComponent>(_mech).LocalRotation.GetCardinalDir(), Is.EqualTo(Direction.East));
            Assert.That(Charge(), Is.EqualTo(14990).Within(0.5), "a turn draws step_energy_drain");

            Assert.That(Move(Direction.East), Is.EqualTo(TimeSpan.FromSeconds(0.3)).Within(TimeSpan.FromSeconds(0.05)), "step_in 3");
        });
        await RunTicks(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Charge(), Is.EqualTo(14980).Within(0.5));
        });
    }

    [Test]
    public async Task PunchAbsorbWreck()
    {
        await Board();
        EntityUid victim = default;
        await Server.WaitPost(() =>
        {
            var at = SEntMan.GetComponent<TransformComponent>(_mech).Coordinates.Offset(new Vector2(0, 1));
            victim = SEntMan.SpawnEntity("MobHuman", at);
            SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Harm);
        });
        await RunTicks(2);

        await Server.WaitAssertion(() =>
        {
            var damageable = SEntMan.System<DamageableSystem>();
            var coords = SEntMan.GetComponent<TransformComponent>(victim).Coordinates;
            Assert.That(SEntMan.System<VgMechSystem>().TryPilotClick(SPlayer, coords, victim));
            var hurt = damageable.GetTotalDamage(victim).Float();
            Assert.That(hurt, Is.InRange(15f, 15.01f * 2), "rand(force/2, force), force 30");

            // Absorption: a Gygax takes 0.8 of a bullet's damage.
            var mech = SEntMan.GetComponent<VgMechComponent>(_mech);
            mech.DeflectChance = 0;
            var brute = ProtoMan.Index<DamageTypePrototype>("Brute");
            Assert.That(damageable.TryChangeDamage(_mech, new DamageSpecifier(brute, FixedPoint2.New(100)).WithVgAttack(VgArmorType.Bullet, null), out var done), $"{SEntMan.HasComponent<DamageableComponent>(_mech)}");
            Assert.That(damageable.GetTotalDamage(_mech).Float(), Is.EqualTo(80).Within(0.01), done.ToString());

            mech.DeflectChance = 100;
            damageable.TryChangeDamage(_mech, new DamageSpecifier(brute, FixedPoint2.New(100)).WithVgAttack(VgArmorType.Laser, null));
            Assert.That(damageable.GetTotalDamage(_mech).Float(), Is.EqualTo(80).Within(0.01), "deflected");

            mech.DeflectChance = 0;
            mech.Enclosed = false; // no explosion roll
            damageable.TryChangeDamage(_mech, new DamageSpecifier(brute, FixedPoint2.New(400)));
        });
        await RunTicks(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(_mech), "no health left");
            Assert.That(SEntMan.GetComponent<TransformComponent>(SPlayer).ParentUid, Is.EqualTo(MapData.Grid.Owner), "the pilot is out");
            var wreck = SEntMan.EntityQuery<VgMechWreckageComponent>().Single();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(wreck.Owner).EntityPrototype!.ID, Is.EqualTo("VgMechWreckageGygax"));
            var salvage = SEntMan.System<SharedContainerSystem>().GetContainer(wreck.Owner, "vg-mech-wreckage-salvage");
            Assert.That(salvage.ContainedEntities, Has.Count.EqualTo(1), "the cell is left to pry out");
        });
    }
}
