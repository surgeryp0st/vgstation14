// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Server._VG.Access;
using Content.Shared._VG.Doors;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgAccessDoorsTest
{
    /// <summary>
    ///     vg13 req_access_dir: a door that checks access only for somebody on one side of it.
    /// </summary>
    [Test]
    public async Task DoorChecksAccessFromOneSide()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var doors = server.System<SharedDoorSystem>();
            var xform = server.System<SharedTransformSystem>();
            // As a map loads it: the access is on the door, and moves to its electronics.
            var readers = entMan.System<Content.Shared.Access.Systems.AccessReaderSystem>();
            var door = entMan.CreateEntityUninitialized("VgAirlockMedicalGlass", map.GridCoords);
            readers.TrySetAccesses((door, entMan.EnsureComponent<AccessReaderComponent>(door)), new System.Collections.Generic.List<Robust.Shared.Prototypes.ProtoId<Content.Shared.Access.AccessLevelPrototype>> { "Medical" });
            entMan.InitializeAndStartEntity(door);
            Assert.That(readers.GetMainAccessReader(door, out var main) && main.Value.Owner != door && main.Value.Comp.AccessLists.Count == 1,
                Is.True, "the map's access is on the door's electronics");
            var side = entMan.AddComponent<VgAccessDirComponent>(door);
            side.Dir = DirectionFlag.North;

            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0, 1)));
            Assert.That(doors.HasAccess(door, mob), Is.False, "from the north, without access");

            xform.SetCoordinates(mob, map.GridCoords.Offset(new Vector2(0, -1)));
            Assert.That(doors.HasAccess(door, mob), Is.True, "from the south, unchecked");

            side.NotDir = false;
            Assert.That(doors.HasAccess(door, mob), Is.False, "access_not_dir = 0");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13's personal closet: the first card swiped owns it; another card can't unlock it.
    /// </summary>
    [Test]
    public async Task PersonalLockerTakesItsOwnersCard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var locks = server.System<LockSystem>();
            var ids = server.System<Content.Shared.Access.Systems.SharedIdCardSystem>();
            var locker = entMan.SpawnEntity("VgSecureClosetPersonal", map.GridCoords);
            var comp = entMan.GetComponent<VgPersonalLockerComponent>(locker);
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var mine = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            var theirs = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            ids.TryChangeFullName(mine, "Urist McOwner");
            ids.TryChangeFullName(theirs, "Somebody Else");

            void Swipe(EntityUid card)
            {
                var ev = new InteractUsingEvent(user, card, locker, entMan.GetComponent<TransformComponent>(locker).Coordinates);
                entMan.EventBus.RaiseLocalEvent(locker, ev);
            }

            var locked = locks.IsLocked(locker);
            Swipe(mine);
            Assert.That(locks.IsLocked(locker), Is.EqualTo(!locked), "an unowned locker takes any card");
            Assert.That(comp.RegisteredName, Is.EqualTo("Urist McOwner"));

            Swipe(theirs);
            Assert.That(locks.IsLocked(locker), Is.EqualTo(!locked), "not their locker");

            Swipe(mine);
            Assert.That(locks.IsLocked(locker), Is.EqualTo(locked));
        });

        await pair.CleanReturnAsync();
    }
}
