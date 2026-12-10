using System.Linq;
using Content.Server._VG.Areas;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Power.Components;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Systems;
using Content.Shared.Station.Systems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Atmos;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Flash;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Gravity;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax;
using Content.Shared.Power.EntitySystems;
using Content.Shared._VG.Movement;
using Content.Shared.Throwing;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's supermatter cascade (/datum/universal_state/supermatter_cascade, game/gamemodes/endgame/supermatter_cascade):
///     started when a supermatter explodes. Everyone is flashed and hears it, the escape shuttle stops and cannot be
///     called, the station's APCs are drained, space turns blue, a supermatter sea spreads from where it exploded and a
///     bluespace rift opens at one of the map's rift landmarks, sending everyone near it to the rift beach. Central
///     Command explains half a minute to a minute later, and five minutes after that the round ends.
/// </summary>
public sealed partial class VgCascadeSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EmergencyShuttleSystem _evac = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgSupermatterSystem _supermatter = default!;

    public static readonly EntProtoId Sea = "VgSupermatterSea";
    public static readonly EntProtoId Rift = "VgBluespaceRift";
    private static readonly SoundSpecifier CascadeSound = new SoundPathSpecifier("/Audio/_VG/Effects/cascade.ogg");
    private static readonly SoundSpecifier SeaSound = new SoundPathSpecifier("/Audio/_VG/Effects/supermatter.ogg");

    /// <summary>vg13 maps/misc/riftbeach1-3.dmm, one picked at random (rift_beach pre_load()).</summary>
    private static readonly ResPath[] Beaches =
    {
        new("/Maps/_VG/Misc/riftbeach1.yml"),
        new("/Maps/_VG/Misc/riftbeach2.yml"),
        new("/Maps/_VG/Misc/riftbeach3.yml"),
    };

    /// <summary>vg13 next_check: how often a sea tile tries to spread.</summary>
    private static readonly TimeSpan SpreadDelay = TimeSpan.FromSeconds(5);

    /// <summary>vg13 spawn(10): a second after picking the tile it is eaten.</summary>
    private static readonly TimeSpan EatDelay = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan RiftDelay = TimeSpan.FromSeconds(2);

    /// <summary>vg13 sleep(5 MINUTES) after the alert.</summary>
    private static readonly TimeSpan CollapseDelay = TimeSpan.FromMinutes(5);

    /// <summary>vg13 sleep(300): the world reboots 30 s after the round ends.</summary>
    private static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(30);

    /// <summary>Whether the universe is ending (vg13's <c>universe</c> is the cascade).</summary>
    public bool Active { get; private set; }

    private TimeSpan? _alertAt;
    private TimeSpan? _collapseAt;
    private EntityUid? _rift;

    /// <summary>The map the cascade started on: when it is gone (a test's map), so is the cascade.</summary>
    private MapId _map;

    /// <summary>Tiles turning to sea a second from now: (when, grid or map, tile, the sea it came from).</summary>
    private readonly List<(TimeSpan At, EntityUid Parent, Vector2i Tile, EntityUid From)> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<VgSupermatterSeaComponent, MapInitEvent>(OnSeaInit);
        SubscribeLocalEvent<VgSupermatterSeaComponent, ActivateInWorldEvent>(OnSeaTouch);
        SubscribeLocalEvent<VgSupermatterSeaComponent, InteractUsingEvent>(OnSeaInteractUsing);
        SubscribeLocalEvent<VgSupermatterSeaComponent, VgBumpedEvent>(OnSeaBumped);
        SubscribeLocalEvent<VgSupermatterSeaComponent, ThrowHitByEvent>(OnSeaThrowHit);
    }

    private void Reset()
    {
        Active = false;
        _alertAt = null;
        _collapseAt = null;
        _rift = null;
        _map = MapId.Nullspace;
        _pending.Clear();
    }

    #region Universal state

    /// <summary>
    ///     vg13 supermatter explode(): a sea tile where it was, then SetUniversalState(supermatter_cascade) unless the
    ///     universe is already ending.
    /// </summary>
    public void Start(MapCoordinates at)
    {
        SpawnSea(at);
        if (Active)
            return;
        Active = true;
        _map = at.MapId;
        Log.Info($"A supermatter cascade started at {at}.");

        // vg13 OnEnter().
        var flash = VgHtml.ToMarkup(Loc.GetString("vg-cascade-flash"));
        _chatManager.ChatMessageToAll(ChatChannel.Server, VgHtml.Plain(flash), flash, EntityUid.Invalid, false, true);
        _audio.PlayGlobal(CascadeSound, Filter.Broadcast(), true);
        var mobs = EntityQueryEnumerator<MobStateComponent, ActorComponent>();
        while (mobs.MoveNext(out var mob, out _, out _))
        {
            _flash.Flash(mob, null, null, TimeSpan.FromSeconds(2), 1f, displayPopup: false);
        }

        ShutdownShuttle();
        DrainApcs();
        SetSpace();
        OpenRift(at.MapId);

        _alertAt = _timing.CurTime + TimeSpan.FromSeconds(_random.Next(30, 61));
    }

    /// <summary>vg13 emergency_shuttle.force_shutdown(): the shuttle stops where it is.</summary>
    private void ShutdownShuttle()
    {
        if (_evac.EmergencyShuttleArrived)
        {
            _chat.DispatchGlobalAnnouncement(Loc.GetString("vg-cascade-shuttle-returned"), Loc.GetString("vg-cascade-captain"));
            return;
        }
        if (_roundEnd.IsRoundEndRequested())
            _roundEnd.CancelRoundEndCountdown(forceRecall: true);
    }

    /// <summary>
    ///     vg13 OnShuttleCall(): false, with the static the caller hears, while the universe is ending. Called by
    ///     <see cref="RoundEndSystem.RequestRoundEnd(TimeSpan, EntityUid?, EntityUid?, bool, string, string, bool)"/>.
    /// </summary>
    public bool OnShuttleCall(EntityUid? user)
    {
        if (!Active)
            return true;
        if (user is { } mob)
        {
            var hallucinating = CompOrNull<VgStatusComponent>(mob)?.Hallucination > 0;
            var msg = hallucinating
                ? Loc.GetString("vg-cascade-shuttle-call-hallucinating", ("noise", HallucinatedNoise()))
                : Loc.GetString("vg-cascade-shuttle-call");
            _vgPopup.Self(mob, msg, null);
        }
        return false;
    }

    /// <summary>Whether the escape shuttle may count down to leaving: not while the universe ends.</summary>
    public bool ShuttleFrozen => Active;

    private string HallucinatedNoise()
    {
        var language = _random.Pick(new[] { "french", "siik'tajr", "gibberish" });
        var who = _random.Pick(new[] { "somebody", "your parents", "a gorilla", "a man", "a woman" });
        var sound = _random.Pick(new[] { "chicken", "cow", "train", "duck", "cat", "dog", "strange", "funny" });
        return _random.Next(4) switch
        {
            0 => "your mother and father arguing",
            1 => "a smooth jazz tune",
            2 => $"somebody speaking {language}",
            _ => $"{who} making {sound} sounds",
        };
    }

    /// <summary>vg13 APCSet(): every APC stops charging and its cell is emptied.</summary>
    private void DrainApcs()
    {
        var query = EntityQueryEnumerator<ApcComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (TryComp<PowerNetworkBatteryComponent>(uid, out var net))
                net.CanCharge = false;
            _battery.SetCharge(uid, 0);
        }
    }

    /// <summary>vg13 OverlayAndAmbientSet() and convert_parallax(): space turns #0066FF with end01 over it.</summary>
    private void SetSpace()
    {
        var query = EntityQueryEnumerator<MapComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (HasComp<VgRiftBeachComponent>(uid))
                continue;
            var parallax = EnsureComp<ParallaxComponent>(uid);
            parallax.Parallax = "VgCascade";
            Dirty(uid, parallax);
        }
    }

    /// <summary>vg13 OnEnter(): load_dungeon(rift_beach), then the exit rift at one of the map's rift landmarks.</summary>
    private void OpenRift(MapId map)
    {
        LoadBeach();

        var exits = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<VgCascadeExitComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == map)
                exits.Add(xform.Coordinates);
        }
        if (exits.Count == 0)
        {
            // vg13 maps put their rift landmarks off the station (Box's are in the asteroid's research outpost), and the
            // port has only the station's z-level so far: the rift opens at an arrivals spawn instead.
            var spawns = EntityQueryEnumerator<Content.Shared.Spawners.Components.SpawnPointComponent, TransformComponent>();
            while (spawns.MoveNext(out _, out var spawn, out var xform))
            {
                if (xform.MapID == map && spawn.SpawnType == Content.Shared.Spawners.Components.SpawnPointType.LateJoin)
                    exits.Add(xform.Coordinates);
            }
        }
        if (exits.Count == 0)
        {
            // vg13 message_admins(): somebody didn't put endgame exits on this map.
            Log.Error($"No bluespace rift landmarks on {map}: the supermatter cascade has no way out.");
            return;
        }
        _rift = SpawnAtPosition(Rift, _random.Pick(exits));
    }

    private void LoadBeach()
    {
        var path = _random.Pick(Beaches);
        if (!_loader.TryLoadMap(path, out var map, out _, new DeserializationOptions { InitializeMaps = true }))
        {
            Log.Error($"Could not load the rift beach from {path}");
            return;
        }
        var mapUid = map.Value.Owner;
        _meta.SetEntityName(mapUid, Loc.GetString("vg-cascade-beach"));
        EnsureComp<VgRiftBeachComponent>(mapUid);
        var gravity = EnsureComp<GravityComponent>(mapUid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(mapUid, gravity);
        var light = EnsureComp<MapLightComponent>(mapUid);
        light.AmbientLightColor = Color.White;
        Dirty(mapUid, light);
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        _atmos.SetMapAtmosphere(mapUid, false, air);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!Active)
            return;
        if (!_maps.MapExists(_map))
        {
            Reset();
            return;
        }
        var now = _timing.CurTime;

        // vg13 spawn(rand(30,60) SECONDS): Central Command's alert, then five minutes.
        if (_alertAt is { } alert && now >= alert)
        {
            _alertAt = null;
            CommandAlert();
            _collapseAt = now + CollapseDelay;
        }
        if (_collapseAt is { } collapse && now >= collapse)
        {
            _collapseAt = null;
            Log.Info("The universe collapsed: ending the round.");
            _roundEnd.EndRound(RestartDelay);
        }

        UpdateSea(now);
        if (_rift is { } rift && TryComp<VgBluespaceRiftComponent>(rift, out var riftComp) && now >= riftComp.NextProcess)
        {
            riftComp.NextProcess = now + RiftDelay;
            EatAround((rift, riftComp));
        }
    }

    /// <summary>vg13 /datum/command_alert/supermatter_cascade.</summary>
    private void CommandAlert()
    {
        var station = _stations.GetStations().FirstOrNull();
        var stationName = station is { } s ? Name(s) : Loc.GetString("vg-cascade-the-station");
        var area = _rift is { } rift && !TerminatingOrDeleted(rift) && _areas.GetArea(rift) is { } a ? a.Name : Loc.GetString("vg-cascade-somewhere");
        _chat.DispatchGlobalAnnouncement(Loc.GetString("vg-cascade-alert", ("station", stationName), ("area", area)),
            Loc.GetString("vg-cascade-alert-title"), colorOverride: Color.Red);
    }

    #endregion

    #region Supermatter sea

    /// <summary>A sea tile at <paramref name="at"/>, on the grid there if any, unless one is already there.</summary>
    public EntityUid? SpawnSea(MapCoordinates at)
    {
        var coords = _transform.ToCoordinates(at);
        if (_transform.GetGrid(coords) is { } grid && TryComp<MapGridComponent>(grid, out var gridComp))
        {
            var tile = _maps.TileIndicesFor(grid, gridComp, coords);
            return SpawnSea(grid, tile);
        }
        var mapUid = _maps.GetMap(at.MapId);
        return SpawnSea(mapUid, new Vector2i((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y)));
    }

    private EntityUid? SpawnSea(EntityUid parent, Vector2i tile)
    {
        if (SeaAt(parent, tile) != null)
            return null;
        var sea = SpawnAttachedTo(Sea, new EntityCoordinates(parent, tile + new System.Numerics.Vector2(0.5f, 0.5f)));
        _transform.AnchorEntity(sea);
        return sea;
    }

    private EntityUid? SeaAt(EntityUid parent, Vector2i tile)
    {
        foreach (var uid in _lookup.GetEntitiesIntersecting(MapOf(parent), Box(parent, tile), LookupFlags.Static | LookupFlags.Sundries))
        {
            if (HasComp<VgSupermatterSeaComponent>(uid))
                return uid;
        }
        return null;
    }

    private MapCoordinates Centre(EntityUid parent, Vector2i tile)
        => _transform.ToMapCoordinates(new EntityCoordinates(parent, tile + new System.Numerics.Vector2(0.5f, 0.5f)));

    private Box2 Box(EntityUid parent, Vector2i tile)
        => Box2.CenteredAround(Centre(parent, tile).Position, new System.Numerics.Vector2(0.9f, 0.9f));

    private MapId MapOf(EntityUid parent) => Transform(parent).MapID;

    /// <summary>vg13 New(): one of three crystals, turned 0 or 270 degrees.</summary>
    private void OnSeaInit(Entity<VgSupermatterSeaComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextCheck = _timing.CurTime + SpreadDelay;
        if (_random.Prob(0.5f))
            _transform.SetLocalRotation(ent, Angle.FromDegrees(270));
    }

    /// <summary>vg13 process().</summary>
    private void UpdateSea(TimeSpan now)
    {
        var query = EntityQueryEnumerator<VgSupermatterSeaComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sea, out var xform))
        {
            if (sea.AvailableDirections.Count == 0 || now < sea.NextCheck || xform.ParentUid is not { Valid: true } parent)
                continue;
            sea.NextCheck = now + SpreadDelay;

            var dir = _random.Pick(sea.AvailableDirections);
            sea.AvailableDirections.Remove(dir);
            var tile = Tile(uid, xform) + dir.ToIntVec();
            if (SeaAt(parent, tile) != null)
                continue;
            _pending.Add((now + EatDelay, parent, tile, uid));
        }

        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (at, parent, tile, from) = _pending[i];
            if (now < at)
                continue;
            _pending.RemoveAt(i);
            if (TerminatingOrDeleted(parent))
                continue;
            Eat(parent, tile);
            if (SpawnSea(parent, tile) is { } sea && Exists(from) && TryComp<VgSupermatterSeaComponent>(sea, out var seaComp))
            {
                // vg13: the new tile does not spread back where it came from.
                var back = (Tile(from, Transform(from)) - tile);
                seaComp.AvailableDirections.RemoveAll(d => d.ToIntVec() == back);
            }
        }
    }

    private Vector2i Tile(EntityUid uid, TransformComponent xform)
    {
        var local = xform.LocalPosition;
        return new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y));
    }

    /// <summary>vg13: everything on the tile is deleted, the living too; singularities, ghosts and the sea stay.</summary>
    private void Eat(EntityUid parent, Vector2i tile)
    {
        foreach (var uid in _lookup.GetEntitiesIntersecting(MapOf(parent), Box(parent, tile), LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries))
        {
            if (uid == parent || HasComp<MapGridComponent>(uid) || HasComp<MapComponent>(uid)
                || HasComp<VgSupermatterSeaComponent>(uid) || HasComp<VgSingularityComponent>(uid)
                || HasComp<GhostComponent>(uid) || HasComp<VgBluespaceRiftComponent>(uid))
                continue;
            if (HasComp<MobStateComponent>(uid))
                Log.Info($"{ToPrettyString(uid)} was eaten by the supermatter sea.");
            QueueDel(uid);
        }
    }

    /// <summary>vg13 attack_hand().</summary>
    private void OnSeaTouch(Entity<VgSupermatterSeaComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        var user = args.User;
        _vgPopup.Visible(user, Loc.GetString("vg-cascade-sea-touch", ("user", user), ("target", ent)),
            Loc.GetString("vg-cascade-sea-touch-self", ("target", ent)), null);
        _audio.PlayPvs(SeaSound, ent);
        Consume(ent, user);
    }

    /// <summary>vg13 attackby().</summary>
    private void OnSeaInteractUsing(Entity<VgSupermatterSeaComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        _vgPopup.Visible(args.User, Loc.GetString("vg-cascade-sea-item", ("user", args.User), ("item", args.Used), ("target", ent)),
            Loc.GetString("vg-cascade-sea-item-self", ("item", args.Used), ("target", ent)), null);
        _audio.PlayPvs(SeaSound, ent);
        Consume(ent, args.Used);
    }

    private void OnSeaBumped(Entity<VgSupermatterSeaComponent> ent, ref VgBumpedEvent args)
    {
        args.Handled = true;
        Bumped(ent, args.Bumper);
    }

    private void OnSeaThrowHit(Entity<VgSupermatterSeaComponent> ent, ref ThrowHitByEvent args)
    {
        Bumped(ent, args.Thrown);
    }

    /// <summary>vg13 Bumped().</summary>
    private void Bumped(Entity<VgSupermatterSeaComponent> ent, EntityUid other)
    {
        if (TerminatingOrDeleted(other))
            return;
        if (HasComp<MobStateComponent>(other))
        {
            _vgPopup.Visible(other, Loc.GetString("vg-cascade-sea-slam", ("user", other), ("target", ent)),
                Loc.GetString("vg-cascade-sea-slam-self", ("target", ent)), null);
        }
        else
        {
            _vgPopup.Visible(other, Loc.GetString("vg-cascade-sea-smack", ("item", other), ("target", ent)), null, null);
        }
        _audio.PlayPvs(SeaSound, ent);
        Consume(ent, other);
    }

    /// <summary>vg13 Consume(): supermatter_act(), as touching the crystal; ghosts are left alone.</summary>
    private void Consume(EntityUid sea, EntityUid target)
    {
        if (HasComp<GhostComponent>(target))
            return;
        _supermatter.Dust(sea, target);
    }

    #endregion

    #region Rift

    /// <summary>
    ///     vg13 narsie/large/exit eat() and consume(): within its range the living (with the bed they are buckled to)
    ///     and mechs are sent to the rift beach, and walls stop blocking.
    /// </summary>
    private void EatAround(Entity<VgBluespaceRiftComponent> rift)
    {
        var spawns = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<VgCascadeSafespawnComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            spawns.Add(xform.Coordinates);
        }

        var at = _transform.GetMapCoordinates(rift);
        var range = rift.Comp.ConsumeRange + 0.5f;
        var box = new Box2(at.Position - new System.Numerics.Vector2(range), at.Position + new System.Numerics.Vector2(range));
        foreach (var uid in _lookup.GetEntitiesIntersecting(at.MapId, box, LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries))
        {
            if (HasComp<Content.Shared.Wall.WallComponent>(uid) && TryComp<PhysicsComponent>(uid, out var body) && body.CanCollide)
            {
                _physics.SetCanCollide(uid, false, body: body);
                continue;
            }
            if (spawns.Count == 0 || !(HasComp<MobStateComponent>(uid) || HasComp<MechComponent>(uid)))
                continue;
            var moved = uid;
            if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo is { } strap && HasComp<StrapComponent>(strap))
                moved = strap;
            if (!Transform(moved).ParentUid.IsValid() || HasComp<MechComponent>(Transform(uid).ParentUid))
                continue;
            _transform.SetCoordinates(moved, _random.Pick(spawns));
            _transform.AttachToGridOrMap(moved);
        }
    }

    #endregion
}

/// <summary>The rift beach's map, left as it is when space turns blue.</summary>
[RegisterComponent]
public sealed partial class VgRiftBeachComponent : Component;
