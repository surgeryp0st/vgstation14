using System.Collections.Generic;
using Robust.Shared.Maths;
using System.Linq;
using System.Numerics;
using Content.Server._VG.PDA;
using Content.Server._VG.Photography;
using Content.Shared._VG.NanoUI;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's camera and photos (code/modules/paperwork/photography.dm), and the PDA's camera cartridge.</summary>
[TestFixture]
public sealed class VgPhotoTest
{
    [Test]
    public async Task CameraAndPhotos()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid user = default, target = default, camera = default, photo = default, locker = default;
        VgCameraComponent cameraComp = default!;
        VgPhotoComponent photoComp = default!;
        NetEntity scene = default;

        await server.WaitAssertion(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var grid = entMan.GetComponent<MapGridComponent>(map.Grid);
            var plating = mapSys.GetTileRef(map.Grid, grid, Vector2i.Zero).Tile;
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                {
                    mapSys.SetTile(map.Grid, grid, new Vector2i(x, y), plating);
                }
            }

            user = entMan.SpawnEntity("MobHuman", mapSys.GridTileToLocal(map.Grid, grid, new Vector2i(0, -1)));
            target = entMan.SpawnEntity("MobHuman", mapSys.GridTileToLocal(map.Grid, grid, new Vector2i(0, 1)));
            entMan.System<MetaDataSystem>().SetEntityName(target, "Urist McModel");
            var suit = entMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", entMan.GetComponent<TransformComponent>(target).Coordinates);
            Assert.That(entMan.System<InventorySystem>().TryEquip(target, suit, "jumpsuit", silent: true, force: true));
            var wrench = entMan.SpawnEntity("Wrench", entMan.GetComponent<TransformComponent>(target).Coordinates);
            Assert.That(hands.TryPickupAnyHand(target, wrench));
            locker = entMan.SpawnEntity("LockerEngineerFilled", mapSys.GridTileToLocal(map.Grid, grid, new Vector2i(1, 1)));
            // Behind a wall: not on the picture.
            entMan.SpawnEntity("WallSolid", mapSys.GridTileToLocal(map.Grid, grid, new Vector2i(-1, 0)));
            entMan.SpawnEntity("Crowbar", mapSys.GridTileToLocal(map.Grid, grid, new Vector2i(-1, 2)));

            camera = entMan.SpawnEntity("VgCamera", entMan.GetComponent<TransformComponent>(user).Coordinates);
            cameraComp = entMan.GetComponent<VgCameraComponent>(camera);
            Assert.That(hands.TryPickupAnyHand(user, camera));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var ev = new AfterInteractEvent(user, camera, target, entMan.GetComponent<TransformComponent>(target).Coordinates, false);
            entMan.EventBus.RaiseLocalEvent(camera, ev);
            Assert.That(ev.Handled);
            Assert.That(cameraComp.PicturesLeft, Is.EqualTo(9));
            Assert.That(cameraComp.On, Is.False);

            photo = hands.EnumerateHeld(user).Single(e => entMan.HasComponent<VgPhotoComponent>(e));
            photoComp = entMan.GetComponent<VgPhotoComponent>(photo);
            Assert.That(photoComp.Info, Does.Contain("You can see Urist McModel on the photo").And.Contain("They are holding"));

            // The scene: the floor, the model with their clothes and wrench, and an empty stand-in of the locker.
            var photos = entMan.System<VgPhotoSystem>();
            scene = photos.SceneOf(photoComp.Image);
            Assert.That(scene.IsValid());
            var root = entMan.GetEntity(scene);
            var photoMap = entMan.GetComponent<TransformComponent>(root).MapID;
            Assert.That(photoMap, Is.Not.EqualTo(entMan.GetComponent<TransformComponent>(user).MapID));
            var copies = entMan.AllEntities<TransformComponent>().Where(e => e.Comp.MapID == photoMap).Select(e => e.Owner).ToList();
            string Proto(EntityUid uid) => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;

            var model = copies.Single(e => Proto(e) == "MobHuman" && entMan.GetComponent<MetaDataComponent>(e).EntityName == "Urist McModel");
            Assert.That(entMan.System<InventorySystem>().TryGetSlotEntity(model, "jumpsuit", out var worn));
            Assert.That(Proto(worn!.Value), Is.EqualTo("ClothingUniformJumpsuitColorGrey"));
            Assert.That(hands.EnumerateHeld(model).Select(Proto), Does.Contain("Wrench"));
            Assert.That(copies.Count(e => Proto(e) == "LockerEngineerFilled"), Is.EqualTo(1));
            Assert.That(copies.Count(e => Proto(e) == "Crowbar"), Is.Zero, "behind the wall");
            Assert.That(copies.Any(e => entMan.HasComponent<MapGridComponent>(e)));
            // The photographer is outside a 3x3 around the model.
            Assert.That(copies.Count(e => Proto(e) == "MobHuman"), Is.EqualTo(1));

            // Can't be used again at once.
            ev = new AfterInteractEvent(user, camera, target, entMan.GetComponent<TransformComponent>(target).Coordinates, false);
            entMan.EventBus.RaiseLocalEvent(camera, ev);
            Assert.That(cameraComp.PicturesLeft, Is.EqualTo(9));

            // Looking at the photo puts the scene in the viewer's sight.
            photos.Show((photo, photoComp), user);
        });
        await pair.RunTicksSync(450);

        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.TryGetEntity(scene, out var root), "the scene reached the client");
            var photoMap = client.EntMan.GetComponent<TransformComponent>(root!.Value).MapID;
            var seen = client.EntMan.AllEntities<TransformComponent>().Count(e => e.Comp.MapID == photoMap);
            Assert.That(seen, Is.GreaterThan(3));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(cameraComp.On, "back on after 6.4 seconds");

            // Film only goes into an empty camera.
            cameraComp.PicturesLeft = 0;
            var film = entMan.SpawnEntity("VgCameraFilm", entMan.GetComponent<TransformComponent>(user).Coordinates);
            var use = new InteractUsingEvent(user, film, camera, entMan.GetComponent<TransformComponent>(camera).Coordinates);
            entMan.EventBus.RaiseLocalEvent(camera, use);
            Assert.That(cameraComp.PicturesLeft, Is.EqualTo(10));

            // SS14's travel camera is vg13's camera now.
            var travel = entMan.SpawnEntity("TravelCamera", entMan.GetComponent<TransformComponent>(user).Coordinates);
            Assert.That(entMan.HasComponent<VgCameraComponent>(travel));

            var photos = entMan.System<VgPhotoSystem>();
            photos.Forget(photoComp.Image);
            Assert.That(photos.SceneOf(photoComp.Image).IsValid(), Is.False);
        });
        await pair.RunTicksSync(5);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PdaCamera()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var ids = entMan.System<SharedIdCardSystem>();
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            EntityUid Pda(string name)
            {
                var uid = entMan.SpawnEntity("PassengerPDA", map.GridCoords);
                ids.TryChangeFullName(entMan.GetComponent<PdaComponent>(uid).ContainedId!.Value, name);
                return uid;
            }
            void Do(EntityUid uid, string action, params (string, string)[] args)
            {
                var ev = new VgNanoActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(uid, ref ev);
            }
            Dictionary<string, object> Data(EntityUid uid)
            {
                var ev = new VgNanoDataEvent(user);
                entMan.EventBus.RaiseLocalEvent(uid, ref ev);
                return (Dictionary<string, object>) ev.Data!;
            }

            var alice = Pda("Alice");
            var bob = Pda("Bob");
            Assert.That(hands.TryPickupAnyHand(user, alice));

            // The camera cartridge goes in; its camera takes pictures of what the PDA is used on, at any distance.
            var cart = entMan.SpawnEntity("VgCartridgeCamera", map.GridCoords);
            if (entMan.System<Robust.Shared.Containers.SharedContainerSystem>().TryGetContainer(alice, VgPdaSystem.CartridgeContainer, out var slot))
                entMan.System<Robust.Shared.Containers.SharedContainerSystem>().CleanContainer(slot);
            var insert = new InteractUsingEvent(user, cart, alice, map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, cart));
            entMan.EventBus.RaiseLocalEvent(alice, insert);
            var cartComp = entMan.GetComponent<VgPdaCartridgeComponent>(cart);
            var comp = entMan.GetComponent<VgPdaComponent>(alice);
            Assert.That(comp.Apps, Does.Contain(VgPdaSystem.ScanCamera).And.Contain(VgPdaSystem.Photos));

            Do(alice, "app", ("id", VgPdaSystem.ScanCamera));
            Assert.That(comp.ScanningApp, Is.EqualTo(VgPdaSystem.ScanCamera));
            var shot = new BeforeRangedInteractEvent(user, alice, null, map.GridCoords.Offset(new Vector2(3, 0)), false);
            entMan.EventBus.RaiseLocalEvent(alice, shot);
            Assert.That(shot.Handled);
            Assert.That(cartComp.StoredPhotos, Has.Count.EqualTo(1));
            Assert.That(cartComp.StoredPhotos[0].Name, Is.EqualTo("photo 1"));

            Do(alice, "app", ("id", VgPdaSystem.Photos));
            var listed = ((List<object>) Data(alice)["photos"]).Cast<Dictionary<string, object>>().ToList();
            Assert.That(listed, Has.Count.EqualTo(1));
            Assert.That(Convert.ToInt32(listed[0]["id"]), Is.GreaterThan(0));

            // Marked, it goes with the messages.
            Do(alice, "attachPhoto", ("index", "0"));
            var sys = entMan.System<VgPdaSystem>();
            var bobComp = entMan.GetComponent<VgPdaComponent>(bob);
            Assert.That(sys.SendMessage((alice, comp), user, (bob, bobComp), "Look at this"));
            Assert.That(bobComp.Messages[^1].Image, Is.EqualTo(cartComp.StoredPhotos[0].Image));

            Do(alice, "clearPhotos");
            Assert.That(cartComp.StoredPhotos, Is.Empty);

            // A photo in the PDA's slot goes with its messages too.
            var photo = entMan.SpawnEntity("VgPhoto", map.GridCoords);
            entMan.GetComponent<VgPhotoComponent>(photo).Image = entMan.System<VgPhotoSystem>().Capture(user, map.GridCoords, 1, out _);
            Assert.That(hands.TryPickupAnyHand(user, photo));
            var put = new InteractUsingEvent(user, photo, alice, map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(alice, put);
            Do(alice, "return");
            Assert.That(Data(alice)["photo"], Is.EqualTo(true));
            comp.LastText = TimeSpan.Zero;
            Assert.That(sys.SendMessage((alice, comp), user, (bob, bobComp), "And this"));
            Assert.That(bobComp.Messages[^1].Image, Is.EqualTo(entMan.GetComponent<VgPhotoComponent>(photo).Image));
            Do(alice, "ejectPhoto");
            Assert.That(Data(alice)["photo"], Is.EqualTo(false));
        });

        await pair.CleanReturnAsync();
    }
}
