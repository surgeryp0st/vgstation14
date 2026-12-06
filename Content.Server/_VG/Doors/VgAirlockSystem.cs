using Content.Server._VG.Chat;
using Content.Server.Electrocution;
using Content.Server.Power.EntitySystems;
using Content.Server.Wires;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Doors;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Electrocution;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Wires;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Doors;

/// <summary>
///     vg13's airlock wires (code/datums/wires/airlock.dm) and the airlock procs they call
///     (code/game/machinery/doors/airlock.dm): main and backup power with vg13's 60 and 10 second timers, the
///     electrify timer, AI control, the ID scanner, bolts, safety, speed and the bolt lights.
/// </summary>
public sealed class VgAirlockSystem : SharedVgAirlockSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PowerReceiverSystem _receiver = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private SharedAirlockSystem _airlock = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedStationAiSystem _ai = default!;
    [Dependency] private WiresSystem _wires = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    /// <summary>vg13's airlock wire layouts are SS14's with a "Vg" in front (VgAirlock, VgAirlockSecurity, ...).</summary>
    public const string LayoutPrefix = "Vg";

    private float _second;
    private int _refresh;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAirlockComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgAirlockComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgAirlockComponent, DoorStateChangedEvent>(OnDoorState);
    }

    /// <summary>vg13 open(): a door that opened with power sets off the assembly on its On Open wire.</summary>
    private void OnDoorState(EntityUid uid, VgAirlockComponent comp, DoorStateChangedEvent args)
    {
        if (args.State != DoorState.Opening || !_receiver.IsPowered(uid))
            return;
        _wires.VgSignalWire(uid, wire => wire.Action is VgAirlockWireAction { Kind: VgAirlockWire.OnOpen });
    }

    private void OnInit(Entity<VgAirlockComponent> ent, ref ComponentInit args)
    {
        // Before the wires are laid out on map init: each kind of airlock keeps its own layout, shuffled once a round,
        // as vg13's same_wires per door type.
        if (TryComp<WiresComponent>(ent, out var wires)
            && !string.IsNullOrEmpty(wires.LayoutId)
            && !wires.LayoutId.Id.StartsWith(LayoutPrefix)
            && _proto.HasIndex<WireLayoutPrototype>(LayoutPrefix + wires.LayoutId.Id))
        {
            wires.LayoutId = LayoutPrefix + wires.LayoutId.Id;
        }
    }

    private void OnMapInit(Entity<VgAirlockComponent> ent, ref MapInitEvent args)
    {
        UpdateSpeed(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // vg13 counts its door timers down once a second.
        _second += frameTime;
        if (_second < 1f)
            return;
        _second -= 1f;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgAirlockComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var changed = false;
            if (comp.MainPowerLost > 0 && !IsCut(uid, VgAirlockWire.MainPower))
            {
                comp.MainPowerLost = MathF.Max(0, comp.MainPowerLost - 1);
                changed = true;
            }
            if (comp.BackupPowerLost > 0 && !IsCut(uid, VgAirlockWire.BackupPower))
            {
                comp.BackupPowerLost = MathF.Max(0, comp.BackupPowerLost - 1);
                changed = true;
            }
            if (changed)
                UpdatePower((uid, comp));

            if (!comp.ElectrifiedForever && comp.ElectrifiedUntil != TimeSpan.Zero && now >= comp.ElectrifiedUntil)
            {
                comp.ElectrifiedUntil = TimeSpan.Zero;
                UpdateElectrified((uid, comp));
                changed = true;
            }

            if (comp.AiRestoreAt is { } restore && now >= restore)
            {
                comp.AiRestoreAt = null;
                if (!IsCut(uid, VgAirlockWire.AiControl) && TryComp<StationAiWhitelistComponent>(uid, out var ai))
                    _ai.SetWhitelistEnabled((uid, ai), true);
                changed = true;
            }

            if (changed)
                RefreshWindow(uid);
        }
    }

    #region Wires

    /// <summary>vg13 isWireCut(): whether any wire of this kind is cut.</summary>
    public bool IsCut(EntityUid uid, VgAirlockWire kind, Wire? except = null)
    {
        if (!TryComp<WiresComponent>(uid, out var wires))
            return false;
        foreach (var wire in wires.WiresList)
        {
            if (wire != except && wire.IsCut && wire.Action is VgAirlockWireAction action && action.Kind == kind)
                return true;
        }
        return false;
    }

    /// <summary>vg13 UpdateCut(): cut and mended.</summary>
    public void WireCut(Entity<VgAirlockComponent> ent, EntityUid user, Wire wire, bool mended)
    {
        var uid = ent.Owner;
        var kind = ((VgAirlockWireAction) wire.Action!).Kind;
        switch (kind)
        {
            case VgAirlockWire.MainPower:
                // Cutting either disables main power; backup power takes over 10 seconds later unless it's cut too.
                if (!mended)
                {
                    LoseMainPower(ent);
                    Shock(ent, user, 50);
                }
                else if (!IsCut(uid, VgAirlockWire.MainPower, wire))
                {
                    RegainMainPower(ent);
                    Shock(ent, user, 50);
                }
                break;
            case VgAirlockWire.BackupPower:
                if (!mended)
                {
                    LoseBackupPower(ent);
                    Shock(ent, user, 50);
                }
                else if (!IsCut(uid, VgAirlockWire.BackupPower, wire))
                {
                    RegainBackupPower(ent);
                    Shock(ent, user, 50);
                }
                break;
            case VgAirlockWire.Bolts:
                // Cutting drops the bolts, power or not; mending doesn't raise them.
                ent.Comp.BoltWireCut = !mended;
                Dirty(ent);
                if (TryComp<DoorBoltComponent>(uid, out var bolts))
                {
                    _door.SetBoltWireCut((uid, bolts), !mended);
                    if (!mended && !bolts.BoltsDown)
                        _door.SetBoltsDown((uid, bolts), true);
                }
                break;
            case VgAirlockWire.AiControl:
                ent.Comp.AiRestoreAt = null;
                if (TryComp<StationAiWhitelistComponent>(uid, out var ai))
                    _ai.SetWhitelistEnabled((uid, ai), mended, announce: !mended);
                break;
            case VgAirlockWire.Electrify:
                // Cut: electrified until mended.
                ent.Comp.ElectrifiedForever = !mended;
                if (mended)
                    ent.Comp.ElectrifiedUntil = TimeSpan.Zero;
                UpdateElectrified(ent);
                break;
            case VgAirlockWire.Safety:
                if (TryComp<AirlockComponent>(uid, out var safety))
                    _airlock.SetSafety(safety, mended);
                break;
            case VgAirlockWire.Speed:
                // Cut: it stays open. Mended: it closes itself again, starting now.
                ent.Comp.AutoCloseCut = !mended;
                Dirty(ent);
                if (mended)
                    _door.TryClose(uid);
                break;
            case VgAirlockWire.Lights:
                if (TryComp<DoorBoltComponent>(uid, out var lights))
                    _door.SetBoltLightsEnabled((uid, lights), mended);
                break;
            case VgAirlockWire.IdScan:
                SetIdScan(ent, mended);
                break;
            case VgAirlockWire.Open:
                ent.Comp.OpenWireCut = !mended;
                Dirty(ent);
                break;
        }
        RefreshWindow(uid);
    }

    /// <summary>vg13 UpdatePulsed().</summary>
    public void WirePulsed(Entity<VgAirlockComponent> ent, EntityUid user, Wire wire)
    {
        var uid = ent.Owner;
        var kind = ((VgAirlockWireAction) wire.Action!).Kind;
        switch (kind)
        {
            case VgAirlockWire.IdScan:
                // Flashes the red light, if it has power and is closed.
                if (_receiver.IsPowered(uid) && TryComp<DoorComponent>(uid, out var deny) && deny.State == DoorState.Closed)
                    _door.Deny(uid, deny);
                break;
            case VgAirlockWire.MainPower:
                // Trips the breaker: off for 10 seconds while backup power is up, a minute if not.
                LoseMainPower(ent);
                break;
            case VgAirlockWire.BackupPower:
                LoseBackupPower(ent);
                break;
            case VgAirlockWire.Bolts:
                // Drops the bolts whether there's power or not; raises them only with power.
                if (!TryComp<DoorBoltComponent>(uid, out var bolts))
                    break;
                if (!bolts.BoltsDown)
                {
                    _door.SetBoltsDown((uid, bolts), true);
                    ToNearby(uid, Loc.GetString("vg-airlock-wire-clunk"));
                }
                else if (_receiver.IsPowered(uid))
                {
                    _door.SetBoltsDown((uid, bolts), false);
                    ToNearby(uid, Loc.GetString("vg-airlock-wire-clunk"));
                }
                break;
            case VgAirlockWire.AiControl:
                // Off, and back on a second later.
                if (TryComp<StationAiWhitelistComponent>(uid, out var ai) && ai.Enabled)
                {
                    _ai.SetWhitelistEnabled((uid, ai), false);
                    ent.Comp.AiRestoreAt = _timing.CurTime + TimeSpan.FromSeconds(1);
                }
                break;
            case VgAirlockWire.Electrify:
                // Electrified for 30 seconds.
                if (!IsElectrified(ent.Comp))
                {
                    ent.Comp.ElectrifiedUntil = _timing.CurTime + TimeSpan.FromSeconds(30);
                    UpdateElectrified(ent);
                }
                break;
            case VgAirlockWire.Open:
                // Tries to open (or close) the door without an ID: works only if the ID wire is cut or it needs no access.
                ToNearby(uid, Loc.GetString("vg-airlock-wire-keypad", ("door", uid)));
                if (!RequiresId(uid) && TryComp<DoorComponent>(uid, out var door))
                {
                    if (door.State == DoorState.Closed)
                        _door.TryOpen(uid, door);
                    else if (door.State == DoorState.Open)
                        _door.TryClose(uid, door);
                }
                break;
            case VgAirlockWire.Safety:
                if (TryComp<AirlockComponent>(uid, out var safety))
                {
                    _airlock.SetSafety(safety, !safety.Safety);
                    _door.TryClose(uid);
                }
                break;
            case VgAirlockWire.Speed:
                ent.Comp.NormalSpeed = !ent.Comp.NormalSpeed;
                Dirty(ent);
                UpdateSpeed(ent);
                break;
            case VgAirlockWire.Lights:
                if (TryComp<DoorBoltComponent>(uid, out var lights))
                    _door.SetBoltLightsEnabled((uid, lights), !lights.BoltLightsEnabled);
                break;
            case VgAirlockWire.OnOpen:
                _popup.Visible(uid, VgHtml.ToMarkup(Loc.GetString("vg-airlock-wire-whirr", ("door", uid))), null, null, PopupType.Small);
                break;
        }
        RefreshWindow(uid);
    }

    /// <summary>The window's lights follow timers too, so ask the wire window to resend.</summary>
    private void RefreshWindow(EntityUid uid)
    {
        _wires.SetData(uid, VgAirlockRefreshKey.Key, ++_refresh);
    }

    private enum VgAirlockRefreshKey : byte
    {
        Key,
    }

    #endregion

    #region Airlock procs

    /// <summary>vg13 arePowerSystemsOn().</summary>
    public static bool PowerSystemsOn(VgAirlockComponent comp) => comp.MainPowerLost <= 0 || comp.BackupPowerLost <= 0;

    /// <summary>vg13 loseMainPower(): a minute without main power, and backup power takes 10 seconds to come in.</summary>
    public void LoseMainPower(Entity<VgAirlockComponent> ent)
    {
        if (ent.Comp.MainPowerLost <= 0)
        {
            ent.Comp.MainPowerLost = 60;
            if (ent.Comp.BackupPowerLost < 10)
                ent.Comp.BackupPowerLost = 10;
        }
        UpdatePower(ent);
    }

    public void RegainMainPower(Entity<VgAirlockComponent> ent)
    {
        ent.Comp.MainPowerLost = 0;
        UpdatePower(ent);
    }

    public void LoseBackupPower(Entity<VgAirlockComponent> ent)
    {
        if (ent.Comp.BackupPowerLost < 60)
            ent.Comp.BackupPowerLost = 60;
        UpdatePower(ent);
    }

    public void RegainBackupPower(Entity<VgAirlockComponent> ent)
    {
        ent.Comp.BackupPowerLost = 0;
        UpdatePower(ent);
    }

    /// <summary>
    ///     Without main or backup power the door is unpowered as far as SS14 is concerned: it can be pried open and its
    ///     bolts can't be raised.
    /// </summary>
    private void UpdatePower(Entity<VgAirlockComponent> ent)
    {
        _receiver.SetPowerDisabled(ent, !PowerSystemsOn(ent.Comp));
    }

    /// <summary>vg13 isElectrified().</summary>
    public bool IsElectrified(VgAirlockComponent comp) =>
        comp.ElectrifiedForever || comp.ElectrifiedUntil != TimeSpan.Zero && _timing.CurTime < comp.ElectrifiedUntil;

    /// <summary>SS14's electrified door shocks whoever touches it while it has power, as vg13's does.</summary>
    private void UpdateElectrified(Entity<VgAirlockComponent> ent)
    {
        if (TryComp<ElectrifiedComponent>(ent, out var electrified))
            _electrocution.SetElectrified((ent, electrified), IsElectrified(ent.Comp));
    }

    /// <summary>vg13 shock(): a chance of a shock while the door has power, at most one a second.</summary>
    public bool Shock(Entity<VgAirlockComponent> ent, EntityUid user, int chance)
    {
        if (!_receiver.IsPowered(ent.Owner) || !HasComp<MobStateComponent>(user))
            return false;
        var now = _timing.CurTime;
        if (now < ent.Comp.NextShock || !_random.Prob(chance / 100f))
            return false;

        var damage = 7.5f;
        var time = 5f;
        if (TryComp<ElectrifiedComponent>(ent, out var electrified))
        {
            damage = electrified.ShockDamage;
            time = electrified.ShockTime;
        }
        if (!_electrocution.TryDoElectrocution(user, ent, (int) damage, TimeSpan.FromSeconds(time), true))
            return false;
        ent.Comp.NextShock = now + TimeSpan.FromSeconds(1);
        return true;
    }

    /// <summary>vg13 requiresID(): not with the ID Scan wire cut. A door with no access needs none either.</summary>
    public bool RequiresId(EntityUid uid)
    {
        if (!TryComp<AccessReaderComponent>(uid, out var reader) || !reader.Enabled)
            return false;
        return !_access.IsAllowed(new List<ProtoId<Content.Shared.Access.AccessLevelPrototype>>(),
            new List<Content.Shared.StationRecords.StationRecordKey>(), uid, reader);
    }

    private void SetIdScan(Entity<VgAirlockComponent> ent, bool mended)
    {
        if (!TryComp<AccessReaderComponent>(ent, out var reader))
            return;
        if (!mended && reader.Enabled)
        {
            _access.SetActive((ent, reader), false);
            ent.Comp.ReaderDisabledByWire = true;
        }
        else if (mended && ent.Comp.ReaderDisabledByWire)
        {
            _access.SetActive((ent, reader), true);
            ent.Comp.ReaderDisabledByWire = false;
        }
    }

    /// <summary>vg13 normalspeed: shuts itself 15 seconds after opening, or 2 seconds.</summary>
    private void UpdateSpeed(Entity<VgAirlockComponent> ent)
    {
        if (!TryComp<AirlockComponent>(ent, out var airlock) || airlock.AutoCloseDelay <= TimeSpan.Zero)
            return;
        var delay = ent.Comp.NormalSpeed ? ent.Comp.NormalCloseDelay : ent.Comp.FastCloseDelay;
        _airlock.SetAutoCloseDelayModifier(airlock, (float) (delay / airlock.AutoCloseDelay));
    }

    /// <summary>vg13's to_chat for every mob within a tile of the door.</summary>
    private void ToNearby(EntityUid uid, string html)
    {
        var markup = VgHtml.ToMarkup(html);
        foreach (var mob in _lookup.GetEntitiesInRange<Robust.Shared.Player.ActorComponent>(Transform(uid).Coordinates, 1.5f))
            _chat.ToOne(mob, markup, ChatChannel.Server, uid);
    }

    #endregion
}
