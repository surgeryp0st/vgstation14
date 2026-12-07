using System.Linq;
using System.Text;
using Content.Server._VG.Assemblies;
using Content.Server._VG.Explosion;
using Content.Server._VG.Medical;
using Content.Server._VG.Power;
using Content.Server.Atmos;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Monitor.Components;
using Content.Server.Power.Components;
using Content.Server.Screens.Components;
using Content.Shared._VG.Chat;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.PDA;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Power;
using Content.Shared._VG.Radiation;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Monitor;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CriminalRecords;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.PDA;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Systems;
using Content.Shared.TextScreen;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._VG.PDA;

// vg13 PDA/cart/: the cartridge in a PDA, its applications and the scanners.
public sealed partial class VgPdaSystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPowerReceiverSystem _receiver = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private VgHealthAnalyzerSystem _analyzer = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgSignalerSystem _signaler = default!;

    public const string CartridgeContainer = "vg-pda-cartridge";

    public const string Status = "status";
    public const string Custodial = "custodial";
    public const string Honk = "honk";
    public const string VirusHonk = "virusHonk";
    public const string VirusSilent = "virusSilent";
    public const string VirusDetonate = "virusDetonate";
    public const string Power = "power";
    public const string Alert = "alert";
    public const string ScanEngineer = "scanEngineer";
    public const string ScanAtmos = "scanAtmos";
    public const string ScanMedical = "scanMedical";
    public const string ScanReagent = "scanReagent";
    public const string MedRecords = "medRecords";
    public const string SecRecords = "secRecords";
    public const string Signaler = "signaler";

    private static readonly SoundSpecifier BikeHorn = new SoundPathSpecifier("/Audio/Items/bikehorn.ogg");
    private static readonly TimeSpan HonkCooldown = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SignalCooldown = TimeSpan.FromSeconds(1);

    /// <summary>vg13 Detomatix: what its error names.</summary>
    private static readonly string[] DetonateErrors = { "Encryption", "Connection", "Verification", "Handshake", "Detonation", "Injection" };

    private static readonly string[] Garble =
    {
        "stack.Insert", "KillProcess(", "-DROP TABLE", "kernel = ", " / 0", ";", ";;", "{", "(", "((", "<", " ", "-", "null", " * 1.#INF",
    };

    /// <summary>The cartridge applications a Detomatix finds harder to get past (vg13 difficulty).</summary>
    private static readonly string[] DetonateDifficulty = { MedRecords, SecRecords, Power, Honk, Custodial };

    #region The cartridge

    public Entity<VgPdaCartridgeComponent>? CartridgeOf(EntityUid pda)
    {
        if (_container.TryGetContainer(pda, CartridgeContainer, out var container) && container.ContainedEntities.Count > 0
            && TryComp<VgPdaCartridgeComponent>(container.ContainedEntities[0], out var comp))
            return (container.ContainedEntities[0], comp);
        return null;
    }

    /// <summary>vg13 New(): the PDA type's default_cartridge.</summary>
    private void SpawnCartridge(Entity<VgPdaComponent> ent)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, CartridgeContainer);
        if (slot.ContainedEntity == null && TypeOf(ent)?.Cartridge is { } proto)
            TrySpawnInContainer(proto, ent, CartridgeContainer, out _);
    }

    /// <summary>vg13 attackby(): a cartridge goes in if there is none.</summary>
    private bool TryInsertCartridge(Entity<VgPdaComponent> ent, EntityUid user, EntityUid cartridge)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, CartridgeContainer);
        if (slot.ContainedEntity != null || !_hands.TryDropIntoContainer(user, cartridge, slot))
            return false;
        _popup.PopupEntity(Loc.GetString("vg-pda-cartridge-insert", ("cartridge", cartridge), ("pda", ent.Owner)), ent, user);
        return true;
    }

    /// <summary>vg13 "Eject": the cartridge to the hands; its applications go with it.</summary>
    private void EjectCartridge(Entity<VgPdaComponent> ent, EntityUid user)
    {
        if (CartridgeOf(ent) is not { } cart || !_container.TryGetContainer(ent, CartridgeContainer, out var slot))
            return;
        if (_container.Remove(cart.Owner, slot))
            _hands.PickupOrDrop(user, cart);
    }

    /// <summary>vg13 onInstall() of each of the cartridge's applications.</summary>
    private void InstallCartridge(Entity<VgPdaComponent> ent, VgPdaCartridgeComponent cart)
    {
        foreach (var app in cart.Apps)
        {
            if (AppInfo.ContainsKey(app) && !ent.Comp.Apps.Contains(app))
                ent.Comp.Apps.Add(app);
        }
    }

    /// <summary>vg13 onUninstall().</summary>
    private void UninstallCartridge(Entity<VgPdaComponent> ent, VgPdaCartridgeComponent cart)
    {
        foreach (var app in cart.Apps)
        {
            ent.Comp.Apps.Remove(app);
            if (ent.Comp.CurrentApp == app)
                ent.Comp.CurrentApp = null;
            if (ent.Comp.ScanningApp == app)
                ent.Comp.ScanningApp = null;
        }
    }

    /// <summary>vg13 on_select() of the applications with no screen. True if this was one of the cartridge's.</summary>
    private bool SelectCartridgeApp(Entity<VgPdaComponent> ent, EntityUid user, string app, App info)
    {
        if (info.Scanner)
        {
            ent.Comp.ScanningApp = ent.Comp.ScanningApp == app ? null : app;
            return true;
        }

        if (app == Honk && CartridgeOf(ent) is { } cart)
        {
            // No honk spamming.
            if (cart.Comp.LastHonk == TimeSpan.Zero || _timing.CurTime >= cart.Comp.LastHonk + HonkCooldown)
            {
                _audio.PlayPvs(BikeHorn, ent);
                cart.Comp.LastHonk = _timing.CurTime;
            }
            return true;
        }

        return false;
    }

    /// <summary>"Return" inside a cartridge application that has an inner screen: back to its list.</summary>
    private bool ReturnInCartridgeApp(Entity<VgPdaComponent> ent)
    {
        if (CartridgeOf(ent) is not { } cart)
            return false;
        var comp = cart.Comp;
        switch (ent.Comp.CurrentApp)
        {
            case Power when comp.PowerMonitor != null:
                comp.PowerMonitor = null;
                return true;
            case Alert when comp.AlertMonitor != null:
                comp.AlertMonitor = null;
                return true;
            case MedRecords when comp.MedRecord != null:
                comp.MedRecord = null;
                return true;
            case SecRecords when comp.SecRecord != null:
                comp.SecRecord = null;
                return true;
        }
        return false;
    }

    #endregion

    #region Application screens

    private void CartridgeData(Entity<VgPdaComponent> ent, EntityUid user, Dictionary<string, object?> data)
    {
        if (CartridgeOf(ent) is not { } cart)
            return;
        var comp = cart.Comp;
        switch (ent.Comp.CurrentApp)
        {
            case Photos:
                PhotosData(comp, user, data);
                break;

            case Status:
                data["message1"] = comp.Message1;
                data["message2"] = comp.Message2;
                break;

            case Custodial:
                CustodialData(ent, data);
                break;

            case Power:
                PowerData(ent, comp, data);
                break;

            case Alert:
                AlertData(ent, comp, data);
                break;

            case MedRecords:
                RecordData(ent, comp.MedRecord, false, data);
                break;

            case SecRecords:
                RecordData(ent, comp.SecRecord, true, data);
                break;

            case Signaler:
                data["frequency"] = VgSignalerSystem.FormatFrequency(comp.Frequency);
                data["code"] = comp.Code;
                break;
        }
    }

    private void CartridgeAction(Entity<VgPdaComponent> ent, EntityUid user, ref VgNanoActionEvent args)
    {
        if (CartridgeOf(ent) is not { } cart)
            return;
        var comp = cart.Comp;
        switch (ent.Comp.CurrentApp)
        {
            case Photos:
                PhotosAction(comp, ref args);
                break;

            case Status:
                switch (args.Action)
                {
                    case "line1" when args.TryGetString("value", out var line):
                        comp.Message1 = StatusLine(line);
                        break;
                    case "line2" when args.TryGetString("value", out var line):
                        comp.Message2 = StatusLine(line);
                        break;
                    case "statusMessage":
                        PostStatus(ent, $"{comp.Message1} {comp.Message2}".Trim());
                        _adminLog.Add(LogType.PdaInteract, LogImpact.Low,
                            $"{ToPrettyString(user):user} set the status displays with {ToPrettyString(ent):pda}. Message: {comp.Message1} {comp.Message2}");
                        break;
                    case "statusBlank":
                    case "statusShuttle":
                        // The shuttle's timer takes a display over by itself, as SS14's screens do.
                        PostStatus(ent, string.Empty);
                        break;
                }
                break;

            case Power when args.Action == "monitor" && args.TryGetInt("target", out var id):
                if (TryGetEntity(new NetEntity(id), out var monitor) && HasComp<PowerMonitoringConsoleComponent>(monitor))
                    comp.PowerMonitor = monitor;
                break;

            case Alert when args.Action == "monitor" && args.TryGetInt("target", out var id):
                if (TryGetEntity(new NetEntity(id), out var computer) && HasComp<AtmosAlertsComputerComponent>(computer))
                    comp.AlertMonitor = computer;
                break;

            case MedRecords when args.Action == "record" && args.TryGetInt("target", out var id):
                comp.MedRecord = (uint) id;
                break;

            case SecRecords when args.Action == "record" && args.TryGetInt("target", out var id):
                comp.SecRecord = (uint) id;
                break;

            case Signaler:
                switch (args.Action)
                {
                    case "freq" when args.TryGetInt("d", out var d):
                        comp.Frequency = VgSignalerSystem.SanitizeFrequency(comp.Frequency + d);
                        break;
                    case "code" when args.TryGetInt("d", out var d):
                        comp.Code = Math.Clamp(comp.Code + d, 1, 100);
                        break;
                    case "send":
                        if (comp.LastSignal != TimeSpan.Zero && _timing.CurTime < comp.LastSignal + SignalCooldown)
                            break;
                        comp.LastSignal = _timing.CurTime;
                        _signaler.Broadcast(null, comp.Frequency, comp.Code);
                        _adminLog.Add(LogType.PdaInteract, LogImpact.Low,
                            $"{ToPrettyString(user):user} sent a signal on {VgSignalerSystem.FormatFrequency(comp.Frequency)}/{comp.Code} with {ToPrettyString(ent):pda}");
                        break;
                }
                break;
        }
    }

    /// <summary>vg13: 40 characters a line.</summary>
    private static string StatusLine(string text)
    {
        text = text.Trim();
        return text.Length > 40 ? text[..40] : text;
    }

    /// <summary>vg13 post_status(): the status displays (SS14's screens) on the PDA's map show the text.</summary>
    private void PostStatus(EntityUid pda, string text)
    {
        var map = Transform(pda).MapID;
        var query = EntityQueryEnumerator<ScreenComponent, AppearanceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var appearance, out var xform))
        {
            if (xform.MapID != map)
                continue;
            // A running timer keeps the display, as with the communications console's messages.
            if (_appearance.TryGetData(uid, TextScreenVisuals.TargetTime, out TimeSpan target, appearance) && target > _timing.CurTime)
                continue;
            _appearance.SetData(uid, TextScreenVisuals.ScreenText, text, appearance);
            _appearance.SetData(uid, TextScreenVisuals.ScreenTextTime, _timing.CurTime, appearance);
        }
    }

    private (int X, int Y) Tile(EntityUid uid)
    {
        var pos = _transform.GetWorldPosition(uid);
        return ((int) MathF.Floor(pos.X), (int) MathF.Floor(pos.Y));
    }

    /// <summary>vg13 "[x, y] (DIR)" of something on the PDA's map, or null if it is elsewhere.</summary>
    private string? Locate(EntityUid pda, EntityUid thing)
    {
        if (Transform(thing).MapID != Transform(pda).MapID)
            return null;
        var here = Tile(pda);
        var there = Tile(thing);
        var dir = string.Empty;
        if (there.Y != here.Y)
            dir += there.Y > here.Y ? "N" : "S";
        if (there.X != here.X)
            dir += there.X > here.X ? "E" : "W";
        return $"[{there.X}, {there.Y} ({dir})]";
    }

    private float SolutionVolume(EntityUid uid)
    {
        var total = 0f;
        if (!TryComp<SolutionManagerComponent>(uid, out var manager))
            return total;
        foreach (var (_, solution) in _solutions.EnumerateSolutions((uid, manager)))
        {
            total += solution.Comp.Solution.Volume.Float();
        }
        return total;
    }

    private bool IsA(EntityUid uid, params string[] ids)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;
        foreach (var (parent, _) in _proto.EnumerateAllParents<Robust.Shared.Prototypes.EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (ids.Contains(parent))
                return true;
        }
        return false;
    }

    /// <summary>vg13 custodial_locator: where the mops, mop buckets, cleanbots and janitorial carts are.</summary>
    private void CustodialData(EntityUid pda, Dictionary<string, object?> data)
    {
        var here = Tile(pda);
        data["location"] = $"[{here.X}, {here.Y}]";
        var mops = new List<object?>();
        var buckets = new List<object?>();
        var bots = new List<object?>();
        var carts = new List<object?>();

        var query = EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            // A cheap look at the id first: this goes over everything there is.
            if (meta.EntityPrototype?.ID is not { } id || !id.Contains("Mop") && !id.Contains("CleanBot") && !id.Contains("Janitorial"))
                continue;
            if (Locate(pda, uid) is not { } where)
                continue;
            if (IsA(uid, "MopBucket"))
                buckets.Add($"Bucket - {where} - Water level: {MathF.Round(SolutionVolume(uid))}/100");
            else if (IsA(uid, "MopItem"))
                mops.Add($"Mop - {where} - {(SolutionVolume(uid) > 0 ? "Wet" : "Dry")}");
            else if (IsA(uid, "MobCleanBot"))
                bots.Add($"Cleanbot - {where} - {(TryComp<MobStateComponent>(uid, out var state) && state.CurrentState == Content.Shared.Mobs.MobState.Alive ? "Online" : "Offline")}");
            else if (IsA(uid, "JanitorialTrolley"))
                carts.Add($"Jani-Cart - {where}");
        }

        data["mops"] = mops;
        data["buckets"] = buckets;
        data["cleanbots"] = bots;
        data["carts"] = carts;
    }

    /// <summary>vg13 format_watts().</summary>
    private static string Watts(float watts)
    {
        return watts switch
        {
            >= 1e6f => $"{MathF.Round(watts / 1e6f, 2)} MW",
            >= 1e3f => $"{MathF.Round(watts / 1e3f, 2)} kW",
            _ => $"{MathF.Round(watts)} W",
        };
    }

    private List<object?> Monitors<T>(EntityUid pda) where T : IComponent
    {
        // vg13: only the powered computers on the PDA's z-level.
        var map = Transform(pda).MapID;
        var result = new List<object?>();
        var query = EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != map || !_receiver.IsPowered(uid))
                continue;
            result.Add(new Dictionary<string, object?> { ["id"] = GetNetEntity(uid).Id, ["name"] = Name(uid) });
        }
        return result;
    }

    /// <summary>
    ///     vg13 power_monitor: the power monitoring computers in reach, then what the chosen one reads: the power made
    ///     and used on its grid and each APC's channels, load and cell.
    /// </summary>
    private void PowerData(EntityUid pda, VgPdaCartridgeComponent cart, Dictionary<string, object?> data)
    {
        if (cart.PowerMonitor is not { } monitor || TerminatingOrDeleted(monitor))
        {
            cart.PowerMonitor = null;
            data["monitor"] = null;
            data["monitors"] = Monitors<PowerMonitoringConsoleComponent>(pda);
            return;
        }

        data["monitor"] = Name(monitor);
        var grid = Transform(monitor).GridUid;
        var power = 0f;
        var suppliers = EntityQueryEnumerator<PowerSupplierComponent, TransformComponent>();
        while (suppliers.MoveNext(out _, out var supplier, out var xform))
        {
            if (xform.GridUid == grid)
                power += supplier.CurrentSupply;
        }

        var load = 0f;
        var rows = new List<(string Name, Dictionary<string, object?> Row)>();
        var apcs = EntityQueryEnumerator<ApcComponent, PowerNetworkBatteryComponent, TransformComponent>();
        while (apcs.MoveNext(out var uid, out _, out var battery, out var xform))
        {
            if (xform.GridUid != grid)
                continue;
            load += battery.CurrentSupply;
            var channels = CompOrNull<VgApcChannelsComponent>(uid);
            var charge = battery.NetworkBattery.Capacity > 0 ? battery.NetworkBattery.CurrentStorage / battery.NetworkBattery.Capacity : 0;
            // vg13 chg: Not charging, Charging, Full.
            var charging = charge >= 0.99f ? "F" : battery.CurrentReceiving > battery.CurrentSupply ? "C" : "N";
            rows.Add((Name(uid), new Dictionary<string, object?>
            {
                ["name"] = Name(uid),
                ["channels"] = $"{Channel(channels?.Equipment)} {Channel(channels?.Lighting)} {Channel(channels?.Environment)}",
                ["load"] = Watts(battery.CurrentSupply),
                ["cell"] = $"{MathF.Round(charge * 100)}% {charging}",
            }));
        }

        data["power"] = Watts(power);
        data["load"] = Watts(load);
        data["apcs"] = rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Select(r => (object?) r.Row).ToList();
    }

    private static string Channel(VgApcChannelState? state)
    {
        return state switch
        {
            VgApcChannelState.Off => "Off",
            VgApcChannelState.AutoOff => "AOff",
            VgApcChannelState.AutoOn => "AOn",
            _ => "On",
        };
    }

    /// <summary>
    ///     vg13 alert_monitor: the alert computers in reach, then the chosen one's alarms: fire alarms and air alarms
    ///     that are going off and APCs that cut their equipment, on its grid.
    /// </summary>
    private void AlertData(EntityUid pda, VgPdaCartridgeComponent cart, Dictionary<string, object?> data)
    {
        if (cart.AlertMonitor is not { } monitor || TerminatingOrDeleted(monitor))
        {
            cart.AlertMonitor = null;
            data["monitor"] = null;
            data["monitors"] = Monitors<AtmosAlertsComputerComponent>(pda);
            return;
        }

        data["monitor"] = Name(monitor);
        var grid = Transform(monitor).GridUid;
        var fire = new SortedSet<string>();
        var atmosphere = new SortedSet<string>();
        var power = new SortedSet<string>();

        var alarms = EntityQueryEnumerator<AtmosAlarmableComponent, TransformComponent>();
        while (alarms.MoveNext(out var uid, out var alarm, out var xform))
        {
            if (xform.GridUid != grid || alarm.LastAlarmState is not (AtmosAlarmType.Danger or AtmosAlarmType.Warning))
                continue;
            if (HasComp<FireAlarmComponent>(uid))
                fire.Add(Name(uid));
            else if (HasComp<AirAlarmComponent>(uid))
                atmosphere.Add(Name(uid));
        }

        var apcs = EntityQueryEnumerator<VgApcChannelsComponent, TransformComponent>();
        while (apcs.MoveNext(out var uid, out var channels, out var xform))
        {
            if (xform.GridUid == grid && !VgApcChannelSystem.IsOn(channels.Equipment))
                power.Add(Name(uid));
        }

        data["alarms"] = new List<object?>
        {
            new Dictionary<string, object?> { ["title"] = "Fire", ["sources"] = fire.ToList() },
            new Dictionary<string, object?> { ["title"] = "Atmosphere", ["sources"] = atmosphere.ToList() },
            new Dictionary<string, object?> { ["title"] = "Power", ["sources"] = power.ToList() },
        };
    }

    /// <summary>
    ///     vg13 medical_records and security_records, read from the station's records (SS14's, which hold what the
    ///     records consoles show): the list, then one record's general part and its medical or security part.
    /// </summary>
    private void RecordData(EntityUid pda, uint? open, bool security, Dictionary<string, object?> data)
    {
        data["recordId"] = null;
        data["general"] = null;
        data["criminal"] = null;
        EntityUid? station = _station.GetOwningStation(pda);
        if (station == null && _station.GetStations() is { Count: > 0 } stations)
            station = stations[0];
        if (station == null)
        {
            data["records"] = new List<object?>();
            return;
        }

        if (open is not { } id)
        {
            data["records"] = _records.GetRecordsOfType<GeneralStationRecord>(station.Value)
                .OrderBy(r => r.Item2.Name, StringComparer.OrdinalIgnoreCase)
                .Select(r => (object?) new Dictionary<string, object?> { ["id"] = (int) r.Item1, ["name"] = r.Item2.Name })
                .ToList();
            return;
        }

        var key = new StationRecordKey(id, station.Value);
        data["recordId"] = (int) id;
        if (_records.TryGetRecord<GeneralStationRecord>(key, out var general))
        {
            data["general"] = new Dictionary<string, object?>
            {
                ["name"] = general.Name,
                ["sex"] = general.Gender.ToString(),
                ["age"] = general.Age,
                ["rank"] = general.JobTitle,
                ["species"] = general.Species,
                ["fingerprint"] = general.Fingerprint ?? "Unknown",
                ["dna"] = general.DNA ?? "Unknown",
                ["notes"] = security ? general.VgSecurityNotes : string.Empty,
            };
        }

        if (security && _records.TryGetRecord<CriminalRecord>(key, out var criminal))
        {
            data["criminal"] = new Dictionary<string, object?>
            {
                ["status"] = criminal.Status.ToString(),
                ["reason"] = criminal.Reason,
                ["log"] = criminal.History.Select(h => (object?) $"{h.Crime}{(h.InitiatorName != null ? $" ({h.InitiatorName})" : string.Empty)}").ToList(),
            };
        }
    }

    #endregion

    #region Scanners

    /// <summary>vg13 preattack(), attack() and afterattack() with a scanning_app: the PDA scans what it is used on.</summary>
    private void OnBeforeInteract(Entity<VgPdaComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || ent.Comp.ScanningApp is not { } app || !ent.Comp.Apps.Contains(app))
            return;

        var user = args.User;
        // The camera works at any distance.
        if (app == ScanCamera)
        {
            args.Handled = true;
            CameraScan(ent, user, args.ClickLocation);
            return;
        }
        if (!args.CanReach)
            return;

        if (app == ScanAtmos)
        {
            args.Handled = true;
            GasScan(user, args.Target, args.ClickLocation);
            return;
        }

        if (args.Target is not { } target)
            return;

        switch (app)
        {
            case ScanReagent:
                args.Handled = true;
                ReagentScan(user, target);
                break;

            case ScanMedical when HasComp<MobStateComponent>(target):
                args.Handled = true;
                _analyzer.Analyze(ent, user, target, true, false);
                break;

            case ScanEngineer when HasComp<MobStateComponent>(target):
                args.Handled = true;
                HalogenScan(user, target);
                break;
        }
    }

    /// <summary>vg13 /datum/pda_app/cart/scanner/reagent/preattack().</summary>
    private void ReagentScan(EntityUid user, EntityUid target)
    {
        var name = VgHtml.Escape(Name(target));
        if (!TryComp<SolutionManagerComponent>(target, out var manager))
        {
            Tell(user, $"<span class='notice'>No significant chemical agents found in {name}.</span>");
            return;
        }

        var amounts = new Dictionary<string, float>();
        foreach (var (_, solution) in _solutions.EnumerateSolutions((target, manager)))
        {
            foreach (var reagent in solution.Comp.Solution.Contents)
            {
                amounts[reagent.Reagent.Prototype] = amounts.GetValueOrDefault(reagent.Reagent.Prototype) + reagent.Quantity.Float();
            }
        }

        if (amounts.Count == 0)
        {
            Tell(user, $"<span class='notice'>No active chemical agents found in {name}.</span>");
            return;
        }

        var message = new StringBuilder($"<span class='notice'>{amounts.Count} chemical agent{(amounts.Count > 1 ? "s" : "")} found.</span>");
        foreach (var (id, amount) in amounts)
        {
            var reagent = _proto.TryIndex<ReagentPrototype>(id, out var proto) ? proto.LocalizedName : id;
            message.Append($"<br><span class='notice'>&nbsp;&nbsp;&nbsp;{VgHtml.Escape(reagent)}: {MathF.Round(amount, 2)} units</span>");
        }
        Tell(user, message.ToString());
    }

    /// <summary>vg13 /datum/pda_app/cart/scanner/engineer/attack(): the halogen counter.</summary>
    private void HalogenScan(EntityUid user, EntityUid target)
    {
        var who = VgHtml.Escape(Name(target));
        _vgPopup.Visible(user, $"<span class='warning'>{VgHtml.Escape(Name(user))} has analyzed {who}'s radiation levels!</span>", null, null);
        var radiation = CompOrNull<VgRadiationComponent>(target)?.Radiation ?? 0;
        Tell(user, $"<span class='notice'>Analyzing Results for {who}:</span><br>" + (radiation > 0
            ? $"<span class='good'>Radiation Level: </span>{MathF.Round(radiation, 1)}"
            : "<span class='notice'>No radiation detected.</span>"));
    }

    /// <summary>
    ///     vg13 /datum/pda_app/cart/scanner/atmos: the cartridge's gas analyzer. What holds gas (a tank, a canister, a
    ///     pipe) is read; anything else gives the air where it is.
    /// </summary>
    private void GasScan(EntityUid user, EntityUid? target, EntityCoordinates click)
    {
        if (target is { } thing)
        {
            var ev = new GasAnalyzerScanEvent();
            RaiseLocalEvent(thing, ev);
            if (ev.GasMixtures is { Count: > 0 } mixes)
            {
                foreach (var (_, mix) in mixes)
                {
                    Tell(user, GasReadout(mix, Name(thing), false));
                }
                return;
            }
        }

        GasMixture? air = null;
        if (target is { } at)
        {
            air = _atmos.GetContainingMixture(at, true);
        }
        else if (_transform.GetGrid(click) is { } grid && TryComp<Robust.Shared.Map.Components.MapGridComponent>(grid, out var gridComp))
        {
            air = _atmos.GetTileMixture(grid, Transform(grid).MapUid, _map.CoordinatesToTile(grid, gridComp, click), true);
        }
        Tell(user, GasReadout(air, null, true));
    }

    /// <summary>vg13 output_gas_scan().</summary>
    private string GasReadout(GasMixture? mix, string? container, bool humanStandard)
    {
        if (mix == null)
            return "<span class='warning'>No gas mixture found.</span>";

        var message = new StringBuilder(container == null
            ? "<span class='bnotice'>Results:</span>"
            : $"<span class='bnotice'>Results of {VgHtml.Escape(container)} scan:</span>");
        var total = mix.TotalMoles;
        if (total <= 0)
        {
            message.Append($"<br><span class='warning'>No gasses detected{(container != null ? $" in the {VgHtml.Escape(container)}." : "")}!</span>");
            return message.ToString();
        }

        var pressure = mix.Pressure;
        message.Append($"<br><span class='{(humanStandard && MathF.Abs(pressure - Atmospherics.OneAtmosphere) > 10 ? "bad" : "notice")}'>Pressure: {MathF.Round(pressure, 1)} kPa</span>");
        for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
        {
            var gas = (Gas) i;
            var moles = mix.GetMoles(gas);
            var concentration = moles / total;
            if (concentration < 0.01f)
                continue;
            // vg13 only calls out what isn't oxygen or nitrogen.
            var bad = humanStandard && gas is not (Gas.Oxygen or Gas.Nitrogen);
            message.Append($"<br><span class='{(bad ? "bad" : "notice")}'>{Loc.GetString(_atmos.GetGas(gas).Name)}: {MathF.Round(moles, 1)} mol, {MathF.Round(concentration * 100)}%</span>");
        }

        // vg13 BODYTEMP_COLD_DAMAGE_LIMIT and BODYTEMP_HEAT_DAMAGE_LIMIT.
        var temperature = mix.Temperature;
        var harmful = humanStandard && temperature is < 260.15f or > 360.15f;
        message.Append($"<br><span class='{(harmful ? "bad" : "notice")}'>Temperature: {MathF.Round(temperature, 1)}K ({MathF.Round(temperature - Atmospherics.T0C, 1)}&deg;C)</span>");
        message.Append($"<br><span class='notice'>Heat capacity: {MathF.Round(_atmos.GetHeatCapacity(mix, true), 2)}</span>");
        return message.ToString();
    }

    #endregion

    #region Viruses

    /// <summary>vg13 accepted_viruses.</summary>
    private bool Accepts(Entity<VgPdaComponent> target, string virus)
    {
        return virus != VirusDetonate || TypeOf(target)?.NoDetonate != true;
    }

    /// <summary>The cartridge's virus applications, for the messenger's list.</summary>
    private List<string> Viruses(Entity<VgPdaComponent> ent)
    {
        return ent.Comp.Apps.Where(a => AppInfo.TryGetValue(a, out var info) && info.Virus != null).ToList();
    }

    /// <summary>vg13 /datum/pda_app/cart/virus/Topic().</summary>
    private void SendVirus(Entity<VgPdaComponent> ent, EntityUid user, Entity<VgPdaComponent> target, string virus)
    {
        if (!ent.Comp.Apps.Contains(virus) || !AppInfo.TryGetValue(virus, out var info) || info.Virus == null)
            return;
        if (CartridgeOf(ent) is not { } cart || cart.Comp.Charges <= 0 || target.Comp.ReceiverOff || !Accepts(target, virus))
            return;

        cart.Comp.Charges--;
        _adminLog.Add(LogType.PdaInteract, LogImpact.High,
            $"{ToPrettyString(user):user} sent the {virus} virus from {ToPrettyString(ent):pda} to {ToPrettyString(target):target}");

        switch (virus)
        {
            case VirusHonk:
                Tell(user, "<span class='notice'>Virus sent!</span>");
                target.Comp.HonkAmount = _random.Next(15, 21);
                break;

            case VirusSilent:
                Tell(user, "<span class='notice'>Virus sent!</span>");
                target.Comp.Silent = true;
                target.Comp.Ttone = "silence";
                break;

            case VirusDetonate:
                Detonate(ent, user, target);
                break;
        }
    }

    /// <summary>vg13 /datum/pda_app/cart/virus/detonate/infect().</summary>
    private void Detonate(Entity<VgPdaComponent> ent, EntityUid user, Entity<VgPdaComponent> target)
    {
        var difficulty = 2;
        if (CartridgeOf(target) is { } theirs)
            difficulty += DetonateDifficulty.Count(theirs.Comp.Apps.Contains);

        // A PDA that is somebody's uplink doesn't blow up, and neither does one that gets lucky; its owner sees
        // what was tried.
        if (_store.TryGetStore(target.Owner, out _) || _random.Prob(difficulty * 0.02f))
        {
            Tell(user, $"<span class='warning'>An error flashes on your PDA; {_random.Pick(DetonateErrors)} error!</span>");
            ent.Comp.CurrentApp = null;
            var garble = new StringBuilder();
            for (var i = 0; i < 10; i++)
            {
                garble.Append(_random.Pick(Garble));
            }
            AnonymousMessage(target, garble.ToString());
            return;
        }

        Tell(user, "<span class='notice'>Success!</span>");
        Explode(target, user);
    }

    /// <summary>vg13 create_message() with no sender.</summary>
    private void AnonymousMessage(Entity<VgPdaComponent> target, string text)
    {
        target.Comp.Messages.Add(new VgPdaMessage(true, Loc.GetString("vg-pda-message-from", ("name", "Unknown"), ("job", "Unknown")), text));
        Ring(target);
        Tell(Holder(target), Loc.GetString("vg-pda-message-received", ("name", "Unknown"), ("job", "Unknown"), ("message", Esc(text))));
        _appearance.SetData(target, VgPdaVisuals.Alert, true);
        _nano.Update(target);
    }

    /// <summary>vg13 /obj/item/device/pda/proc/explode().</summary>
    public void Explode(Entity<VgPdaComponent> pda, EntityUid? user)
    {
        Tell(Holder(pda), $"<span class='warning'>Your {VgHtml.Escape(Name(pda))} explodes!</span>");
        var epicenter = _transform.GetMapCoordinates(pda);

        // vg13 Destroy(): the ID and the pAI are left behind.
        if (TryComp<PdaComponent>(pda, out var comp))
        {
            _slots.TryEject(pda, comp.IdSlot, null, out _, excludeUserAudio: true);
            _slots.TryEject(pda, comp.PaiSlot, null, out _, excludeUserAudio: true);
        }

        _explosion.Explode(epicenter, -1, -1, 2, user);
        QueueDel(pda);
    }

    #endregion
}
