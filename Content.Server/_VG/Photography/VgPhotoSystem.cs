// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Server._VG.Chat;
using Content.Server.Administration;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Photography;
using System.Linq;
using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Shared.Cloning;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Parallax;
using Content.Shared.Whitelist;
using Content.Shared.Damage.Components;
using Content.Shared.Database;
using Content.Shared.Administration.Logs;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.Photography;

/// <summary>
///     vg13 code/modules/paperwork/photography.dm: the camera, its film and photos. The pictures are drawn by the
///     photographer's client (see <see cref="VgPhotography"/>) and kept here by number for the round.
/// </summary>
public sealed class VgPhotoSystem : EntitySystem
{
    [Dependency] private Content.Shared.Damage.Systems.DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedCloningSystem _cloning = default!;
    [Dependency] private SharedViewSubscriberSystem _viewers = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    public static readonly SoundSpecifier Polaroid = new SoundCollectionSpecifier("VgPolaroid", AudioParams.Default.WithVolume(-3f));
    private static readonly EntProtoId PhotoProto = "VgPhoto";
    private static readonly ProtoId<TagPrototype> WriteTag = "Write";

    /// <summary>vg13 world.view.</summary>
    private const int View = 7;

    /// <summary>vg13 MAX_NAME_LEN.</summary>
    private const int NameLength = 26;

    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(6.4);

    /// <summary>Tiles between one scene and the next on the photo map, so a viewer of one is not sent its neighbours.</summary>
    private const int SceneSpacing = 100;

    /// <summary>The most stand-ins a scene gets, and the most scenes kept.</summary>
    private const int SceneLimit = 150;
    private const int MaxScenes = 200;

    /// <summary>The scenes a client keeps in view at a time.</summary>
    private const int ShownLimit = 12;

    // What a stand-in must not carry: it would show up in the round's lists and networks, or draw HUD markers
    // (status icons: the SSD mark, job and HUD icons; the typing bubble) onto the picture.
    private static readonly string[] Stripped =
    {
        "GhostRole", "GhostTakeoverAvailable", "SurveillanceCamera", "DeviceNetwork", "ApcPowerReceiver", "StationMember",
        "ActiveListener", "ActiveRadio", "NavMapBeacon", "WarpPoint", "HTN", "VgPda", "VgStationMap",
        "StatusIcon", "SSDIndicator", "TypingIndicator",
    };

    private static readonly EntityWhitelist EquipmentBlacklist = new() { Components = new[] { "AttachedClothing", "VirtualItem" } };

    private sealed class Scene
    {
        /// <summary>An entity at the scene's middle: what viewers are subscribed to and told to look at.</summary>
        public EntityUid Root;
        public readonly List<EntityUid> Entities = new();
        public readonly HashSet<ICommonSession> Viewers = new();
    }

    private int _nextId = 1;
    private MapId? _photoMap;
    private readonly Dictionary<int, Scene> _scenes = new();
    private readonly Dictionary<ICommonSession, List<int>> _shown = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<VgCameraComponent, AfterInteractEvent>(OnCameraAfterInteract);
        SubscribeLocalEvent<VgCameraComponent, InteractUsingEvent>(OnCameraInteractUsing);
        SubscribeLocalEvent<VgCameraComponent, ExaminedEvent>(OnCameraExamined);
        SubscribeLocalEvent<VgCameraComponent, GetVerbsEvent<AlternativeVerb>>(OnCameraVerbs);
        SubscribeLocalEvent<VgCameraComponent, MapInitEvent>(OnCameraInit);

        SubscribeLocalEvent<VgPhotoComponent, UseInHandEvent>(OnPhotoUse);
        SubscribeLocalEvent<VgPhotoComponent, ExaminedEvent>(OnPhotoExamined);
        SubscribeLocalEvent<VgPhotoComponent, InteractUsingEvent>(OnPhotoInteractUsing);
        SubscribeLocalEvent<VgPhotoComponent, GetVerbsEvent<Verb>>(OnPhotoVerbs);

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<PlayerDetachedEvent>(OnDetached);
    }

    private void Reset()
    {
        // The round's maps go with it.
        _nextId = 1;
        _photoMap = null;
        _scenes.Clear();
        _shown.Clear();
    }

    private void OnDetached(PlayerDetachedEvent args)
    {
        if (args.Player.Status != Robust.Shared.Enums.SessionStatus.Disconnected || !_shown.Remove(args.Player, out var shown))
            return;
        foreach (var id in shown)
        {
            if (_scenes.TryGetValue(id, out var scene))
                scene.Viewers.Remove(args.Player);
        }
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgCameraComponent>();
        while (query.MoveNext(out var uid, out var camera))
        {
            if (camera.ReadyAt is not { } at || now < at)
                continue;
            camera.ReadyAt = null;
            camera.On = true;
            _appearance.SetData(uid, VgCameraVisuals.State, VgCameraState.On);
        }
    }

    #region Camera

    private void OnCameraInit(Entity<VgCameraComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetData(ent, VgCameraVisuals.State, VgCameraState.New);
    }

    /// <summary>vg13 /obj/item/device/camera/afterattack().</summary>
    private void OnCameraAfterInteract(Entity<VgCameraComponent> ent, ref AfterInteractEvent args)
    {
        var camera = ent.Comp;
        if (args.Handled || !camera.On || camera.PicturesLeft <= 0 || !args.ClickLocation.IsValid(EntityManager))
            return;
        // vg13: the target is a turf or stands on one.
        if (args.Target is { } target && !Transform(target).ParentUid.IsValid())
            return;

        args.Handled = true;
        camera.PicturesLeft--;

        var image = Capture(args.User, args.ClickLocation, camera.PhotoSize, out var info);
        var photo = Spawn(PhotoProto, Transform(args.User).Coordinates);
        var comp = Comp<VgPhotoComponent>(photo);
        comp.Image = image;
        comp.Info = info;
        comp.PhotoSize = camera.PhotoSize;
        _hands.PickupOrDrop(args.User, photo);

        _audio.PlayPvs(Polaroid, ent);
        _chat.ToOne(args.User, $"<span class='notice'>{camera.PicturesLeft} photos left.</span>", ChatChannel.Notifications);
        camera.On = false;
        _appearance.SetData(ent, VgCameraVisuals.State, VgCameraState.Off);
        if (camera.PicturesLeft > 0)
            camera.ReadyAt = _timing.CurTime + Cooldown;
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} took photo {image} with {ToPrettyString(ent):camera} at {args.ClickLocation}");
    }

    /// <summary>vg13 attackby(): a film cartridge reloads an empty camera.</summary>
    private void OnCameraInteractUsing(Entity<VgCameraComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<VgCameraFilmComponent>(args.Used))
            return;
        args.Handled = true;

        var name = VgHtml.Escape(Name(ent));
        if (ent.Comp.PicturesLeft > 0)
        {
            _chat.ToOne(args.User, $"<span class='notice'>{name} still has some film in it!</span>", ChatChannel.Notifications);
            return;
        }

        _chat.ToOne(args.User, $"<span class='notice'>You insert {VgHtml.Escape(Name(args.Used))} into {name}.</span>", ChatChannel.Notifications);
        QueueDel(args.Used);
        ent.Comp.PicturesLeft = ent.Comp.PicturesMax;
        ent.Comp.On = true;
        ent.Comp.ReadyAt = null;
        _appearance.SetData(ent, VgCameraVisuals.State, VgCameraState.On);
    }

    private void OnCameraExamined(Entity<VgCameraComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-camera-photos-left", ("count", ent.Comp.PicturesLeft)));
    }

    /// <summary>vg13 set_zoom(), on alt-click.</summary>
    private void OnCameraVerbs(Entity<VgCameraComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Using != ent.Owner && !_hands.IsHolding(args.User, ent.Owner))
            return;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-camera-zoom-verb"),
            Act = () =>
            {
                ent.Comp.PhotoSize = ent.Comp.PhotoSize switch { 1 => 3, 3 => 5, 5 => 7, _ => 1 };
                var size = ent.Comp.PhotoSize;
                _chat.ToOne(user, $"<span class='info'>You switch the camera zoom to {size}x{size}.</span>", ChatChannel.Notifications);
            },
        });
    }

    #endregion

    #region Taking the picture

    /// <summary>
    ///     vg13 captureimage(): a picture of the tiles around where <paramref name="user"/> clicked, those in view.
    ///     vg13 stacks the icons of what is there into an image. Here nothing but a client can draw, so the server
    ///     keeps a copy of the scene instead: the floor and a stand-in for each thing, with the look it had, on a
    ///     hidden paused map. Whoever looks at the photo is shown that copy. Returns the scene's number and vg13's
    ///     line about who is on it.
    /// </summary>
    public int Capture(EntityUid user, EntityCoordinates click, int size, out string info)
    {
        if (!VgPhotography.ValidSize(size))
            size = 3;
        var radius = size / 2;

        // The tile clicked: the grid's, or a tile-sized square of space.
        var clickMap = _transform.ToMapCoordinates(click);
        MapCoordinates centerMap;
        var rotation = Angle.Zero;
        Entity<MapGridComponent>? source = null;
        var centerTile = Vector2i.Zero;
        if (_transform.GetGrid(click) is { } gridUid && TryComp<MapGridComponent>(gridUid, out var mapGrid))
        {
            source = (gridUid, mapGrid);
            centerTile = _map.CoordinatesToTile(gridUid, mapGrid, clickMap);
            centerMap = _transform.ToMapCoordinates(_map.GridTileToLocal(gridUid, mapGrid, centerTile));
            rotation = _transform.GetWorldRotation(gridUid);
        }
        else
            centerMap = new MapCoordinates(new Vector2(MathF.Floor(clickMap.X) + 0.5f, MathF.Floor(clickMap.Y) + 0.5f), clickMap.MapId);

        // vg13 get_hear(world.view, eye): the tiles within the view and not behind something opaque.
        var visible = new HashSet<Vector2i>();
        var userMap = _transform.GetMapCoordinates(user);
        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                var at = new MapCoordinates(centerMap.Position + rotation.RotateVec(new Vector2(dx, dy)), centerMap.MapId);
                var offset = at.Position - userMap.Position;
                if (at.MapId == userMap.MapId && MathF.Max(MathF.Abs(offset.X), MathF.Abs(offset.Y)) <= View + 0.5f
                    && _examine.InRangeUnOccluded(userMap, at, View * 2, null))
                    visible.Add(new Vector2i(dx, dy));
            }
        }

        var id = _nextId++;
        var scene = new Scene();
        _scenes[id] = scene;
        var origin = new MapCoordinates(new Vector2(id % 1000 * SceneSpacing, 0), PhotoMap());
        scene.Root = Spawn(null, new MapCoordinates(origin.Position + new Vector2(0.5f, 0.5f), origin.MapId));

        // The floor.
        Entity<MapGridComponent>? floor = null;
        if (source is { } from)
        {
            foreach (var tile in visible)
            {
                var copied = _map.GetTileRef(from, centerTile + tile).Tile;
                if (copied.IsEmpty)
                    continue;
                if (floor == null)
                {
                    floor = _map.CreateGridEntity(origin.MapId);
                    _transform.SetWorldPosition(floor.Value.Owner, origin.Position);
                    scene.Entities.Add(floor.Value);
                }
                _map.SetTile(floor.Value, tile, copied);
            }
        }

        // What stands on it.
        var lines = new List<string>();
        foreach (var uid in _lookup.GetEntitiesInRange(centerMap, radius + 1.5f, LookupFlags.Uncontained))
        {
            if (scene.Entities.Count >= SceneLimit)
                break;
            var xform = Transform(uid);
            var local = (-rotation).RotateVec(_transform.GetWorldPosition(xform) - centerMap.Position);
            var tile = new Vector2i((int) MathF.Round(local.X), (int) MathF.Round(local.Y));
            if (!visible.Contains(tile) || !Photographed(uid))
                continue;

            var at = floor is { } grid
                ? new EntityCoordinates(grid, local + new Vector2(0.5f, 0.5f))
                : _transform.ToCoordinates(new MapCoordinates(origin.Position + local + new Vector2(0.5f, 0.5f), origin.MapId));
            if (StandIn(uid, xform, at, _transform.GetWorldRotation(xform) - rotation) is { } copy)
                scene.Entities.Add(copy);
            if (HasComp<MobStateComponent>(uid))
                lines.Add(MobLine(uid, lines.Count == 0));
        }
        info = string.Concat(lines);

        // The oldest scenes go once there are too many; their photos turn blank.
        if (_scenes.Count > MaxScenes)
            Forget(_scenes.Keys.Min());
        return id;
    }

    /// <summary>The paused map the scenes are kept on, each well apart from the next.</summary>
    private MapId PhotoMap()
    {
        if (_photoMap is { } map && _map.MapExists(map))
            return map;
        var uid = _map.CreateMap(out var mapId);
        _meta.SetEntityName(uid, "vg13 photos");
        _map.SetPaused(uid, true);
        EnsureComp<ParallaxComponent>(uid).Parallax = "Blank";
        _photoMap = mapId;
        return mapId;
    }

    /// <summary>What a camera sees: things of the world, not ghosts and the like.</summary>
    private bool Photographed(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype == null || HasComp<MapGridComponent>(uid) || HasComp<MapComponent>(uid) || HasComp<GhostComponent>(uid))
            return false;
        return !TryComp<VisibilityComponent>(uid, out var visibility) || visibility.Layer == 1;
    }

    /// <summary>
    ///     A stand-in for something photographed: another of its kind that only takes its look. A person keeps their
    ///     looks, clothes and what they hold; anything else is made without being started up (nothing in its
    ///     lockers, no spawners running) and without the parts that would make it take part in the round.
    /// </summary>
    private EntityUid? StandIn(EntityUid original, TransformComponent xform, EntityCoordinates at, Angle rotation)
    {
        var proto = MetaData(original).EntityPrototype!.ID;
        EntityUid copy;
        try
        {
            if (HasComp<HumanoidProfileComponent>(original))
            {
                copy = Spawn(proto, at);
                _visualBody.CopyAppearanceFrom(original, copy);
                _cloning.CopyEquipment(original, copy, SlotFlags.All, null, EquipmentBlacklist);
                foreach (var hand in _hands.EnumerateHands(original))
                {
                    if (_hands.TryGetHeldItem(original, hand, out var held) && !HasComp<VirtualItemComponent>(held)
                        && _cloning.CopyItem(held.Value, at) is { } heldCopy
                        && !_hands.TryPickup(copy, heldCopy, hand, checkActionBlocker: false, animate: false))
                        Del(heldCopy);
                }
            }
            else
            {
                copy = EntityManager.CreateEntityUninitialized(proto, at);
                foreach (var name in Stripped)
                {
                    if (Factory.TryGetRegistration(name, out var registration))
                        RemComp(copy, registration.Type);
                }
                EntityManager.InitializeAndStartEntity(copy, false);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Photo stand-in for {ToPrettyString(original)} failed: {e}");
            return null;
        }

        _meta.SetEntityName(copy, Name(original));
        var copyXform = Transform(copy);
        _transform.SetLocalRotation(copy, rotation, copyXform);
        if (xform.Anchored && !copyXform.Anchored)
            _transform.AnchorEntity(copy, copyXform);
        if (HasComp<AppearanceComponent>(original) && HasComp<AppearanceComponent>(copy))
            _appearance.CopyData(original, copy);
        return copy;
    }

    /// <summary>vg13 camera_get_mobs().</summary>
    private string MobLine(EntityUid mob, bool first)
    {
        var name = VgHtml.Escape(Name(mob));
        var hurt = false;
        if (HasComp<DamageableComponent>(mob))
        {
            // vg13: health under 75 for carbons, under half for simple animals.
            var damage = _damageable.GetTotalDamage(mob);
            if (HasComp<VgBodyComponent>(mob))
                hurt = damage > 25;
            else if (_thresholds.TryGetThresholdForState(mob, MobState.Dead, out var dead))
                hurt = damage > dead.Value / 2;
        }

        var holding = string.Empty;
        foreach (var held in _hands.EnumerateHeld(mob))
        {
            holding += holding.Length == 0 ? $" They are holding {Loc.GetString("vg-photo-a", ("item", held))}" : $" and {Loc.GetString("vg-photo-a", ("item", held))}";
        }
        if (holding.Length > 0)
            holding += ".";

        return $"You can {(first ? "see" : "also see")} {name} on the photo{(hurt ? $" - {name} looks hurt" : "")}.{holding} ";
    }

    /// <summary>
    ///     Lets a client see a scene before something shows it. A client keeps the few it was shown last.
    /// </summary>
    public void Send(ICommonSession session, int id)
    {
        if (!_scenes.TryGetValue(id, out var scene) || Deleted(scene.Root))
            return;
        var shown = _shown.GetOrNew(session);
        shown.Remove(id);
        shown.Add(id);
        if (scene.Viewers.Add(session))
            _viewers.AddViewSubscriber(scene.Root, session);
        while (shown.Count > ShownLimit)
        {
            var old = shown[0];
            shown.RemoveAt(0);
            if (_scenes.TryGetValue(old, out var oldScene) && oldScene.Viewers.Remove(session) && !Deleted(oldScene.Root))
                _viewers.RemoveViewSubscriber(oldScene.Root, session);
        }
    }

    public void Send(EntityUid viewer, int id)
    {
        if (TryComp<ActorComponent>(viewer, out var actor))
            Send(actor.PlayerSession, id);
    }

    /// <summary>What a client is told to look at for a scene: its middle. Invalid for a scene that is gone.</summary>
    public NetEntity SceneOf(int id) => _scenes.TryGetValue(id, out var scene) && !Deleted(scene.Root) ? GetNetEntity(scene.Root) : NetEntity.Invalid;

    /// <summary>Drops a scene.</summary>
    public void Forget(int id)
    {
        if (!_scenes.Remove(id, out var scene))
            return;
        foreach (var session in scene.Viewers)
        {
            if (!Deleted(scene.Root))
                _viewers.RemoveViewSubscriber(scene.Root, session);
            if (_shown.TryGetValue(session, out var shown))
                shown.Remove(id);
        }
        foreach (var uid in scene.Entities)
        {
            QueueDel(uid);
        }
        QueueDel(scene.Root);
    }

    #endregion

    #region Photo

    /// <summary>vg13 /obj/item/weapon/photo/show(): the picture in a window, and who is on it in chat.</summary>
    public void Show(Entity<VgPhotoComponent> ent, EntityUid user)
    {
        if (!TryComp<ActorComponent>(user, out var actor))
            return;
        Send(actor.PlayerSession, ent.Comp.Image);
        RaiseNetworkEvent(new VgPhotoShowEvent
        {
            Scene = SceneOf(ent.Comp.Image),
            Title = Name(ent),
            Size = ent.Comp.PhotoSize,
            Scribble = ent.Comp.Scribble,
        }, actor.PlayerSession);
        if (ent.Comp.Info.Length > 0)
            _chat.ToOne(user, ent.Comp.Info, ChatChannel.Notifications);
    }

    private void OnPhotoUse(Entity<VgPhotoComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Show(ent, args.User);
    }

    private void OnPhotoExamined(Entity<VgPhotoComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            Show(ent, args.Examiner);
        else
            args.PushMarkup(Loc.GetString("vg-photo-too-far"));
    }

    /// <summary>vg13 attackby(): a pen or crayon writes on the back.</summary>
    private void OnPhotoInteractUsing(Entity<VgPhotoComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tags.HasTag(args.Used, WriteTag) || !TryComp<ActorComponent>(args.User, out var actor))
            return;
        args.Handled = true;
        var user = args.User;
        _dialog.OpenDialog(actor.PlayerSession, Loc.GetString("vg-photo-write-title"), Loc.GetString("vg-photo-write-prompt"), (string text) =>
        {
            if (Deleted(ent) || Deleted(user) || !_examine.InRangeUnOccluded(user, ent.Owner, SharedInteractionSystem.InteractionRange))
                return;
            text = text.Trim();
            ent.Comp.Scribble = text.Length > 127 ? text[..127] : text;
        });
    }

    /// <summary>vg13 the "Rename photo" verb.</summary>
    private void OnPhotoVerbs(Entity<VgPhotoComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp<ActorComponent>(args.User, out var actor))
            return;
        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-photo-rename-verb"),
            Act = () => _dialog.OpenDialog(actor.PlayerSession, Loc.GetString("vg-photo-rename-title"), Loc.GetString("vg-photo-rename-prompt"), (string label) =>
            {
                if (Deleted(ent) || Deleted(user) || !_examine.InRangeUnOccluded(user, ent.Owner, SharedInteractionSystem.InteractionRange))
                    return;
                label = label.Trim();
                if (label.Length > NameLength)
                    label = label[..NameLength];
                _meta.SetEntityName(ent, label.Length > 0 ? $"photo- '{label}'" : "photo");
            }),
        });
    }

    #endregion
}
