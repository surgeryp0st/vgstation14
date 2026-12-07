using System.Linq;
using Content.Server._VG.Chat;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CrewManifest;
using Content.Server.Hands.Systems;
using Content.Server.Station.Systems;
using Content.Shared._VG.Economy;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.PDA;
using Content.Shared.Access.Components;
using Content.Shared.Chat;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.Ghost.Components;
using Content.Shared.Random.Helpers;
using Content.Shared.Store.Components;
using Content.Shared.Interaction;
using Content.Shared.Light;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.PDA.Ringer;
using Content.Server._VG.Areas;
using Content.Server._VG.Holomap;
using Content.Shared.Popups;
using Content.Shared.Store;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.PDA;

/// <summary>
///     vg13's PDA (PDA.dm): the owner, the main menu and its applications (apps/general.dm, apps/messenger.dm) in a
///     NanoUI window laid out like vg13's browse() page, and its cartridge (PDA/cart/, VgPdaSystem.Cartridge.cs). Bought
///     applications and the games are not here yet.
/// </summary>
public sealed partial class VgPdaSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private CrewManifestSystem _manifest = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRingerSystem _ringer = default!;
    [Dependency] private SharedStoreSystem _store = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private UnpoweredFlashlightSystem _flashlight = default!;
    [Dependency] private VgCashSystem _cash = default!;
    [Dependency] private VgChatLineSystem _chat = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgHolomapSystem _holomap = default!;
    [Dependency] private VgAreaSystem _areas = default!;

    public const string Alarm = "alarm";
    public const string Notekeeper = "notekeeper";
    public const string Messenger = "messenger";
    public const string Multimessage = "multimessage";
    public const string Events = "events";
    public const string Manifest = "manifest";
    public const string Balance = "balance";
    public const string AtmosScan = "atmos";
    public const string Light = "light";
    public const string Ringer = "ringer";
    public const string LightUpgrade = "lightUpgrade";
    public const string SpamFilter = "spamFilter";
    public const string StationMap = "stationMap";

    /// <summary>vg13 MAX_MESSAGE_LEN.</summary>
    public const int MaxMessageLength = 1024;

    /// <summary>vg13 /datum/pda_app: name, category, icon, whether the menu lists it and whether it has a screen.</summary>
    public sealed record App(string Name, string Category, string Icon, bool Menu = true, bool HasScreen = true,
        bool Scanner = false, string? Virus = null, int? Price = null, string Desc = "");

    public static readonly Dictionary<string, App> AppInfo = new()
    {
        [Alarm] = new("Alarm", "General Functions", "pda_clock", Menu: false), // listed by the clock instead
        [Notekeeper] = new("Notekeeper", "General Functions", "pda_notes"),
        [Messenger] = new("Messenger", "General Functions", "pda_mail"),
        [Multimessage] = new("Department Messenger", "General Functions", "pda_mail"),
        [Events] = new("Current Events", "General Functions", "pda_clock"),
        [Manifest] = new("View Crew Manifest", "General Functions", "pda_notes"),
        [Balance] = new("Virtual Wallet and Balance Check", "General Functions", "pda_money"),
        [AtmosScan] = new("Atmospheric Scan", "Utilities", "pda_atmos"),
        [Light] = new("Flashlight", "Utilities", "pda_flashlight", HasScreen: false),

        // vg13 PDA/cart/: the cartridges' applications. A scanner's entry switches it on or off; a virus is sent
        // from the messenger's list (Virus: what its charges are called).
        [Status] = new("Set Status Display", "General Functions", "pda_status"),
        [Custodial] = new("Custodial Locator", "Utilities", "pda_bucket"),
        [Honk] = new("Honk Synthesizer", "General Functions", "pda_honk", HasScreen: false),
        [VirusHonk] = new("Send Virus", "General Functions", "pda_honk", Menu: false, Virus: "viral files"),
        [VirusSilent] = new("Send Virus", "General Functions", "pda_blank", Menu: false, Virus: "viral files"),
        [VirusDetonate] = new("Detonate", "General Functions", "pda_boom", Menu: false, Virus: "detonation charges"),
        [Power] = new("Power Monitor", "Engineering Functions", "pda_power"),
        [Alert] = new("Alert Monitor", "Engineering Functions", "pda_alert"),
        [ScanEngineer] = new("Halogen counter", "Utilities", "pda_reagent", HasScreen: false, Scanner: true),
        [ScanAtmos] = new("Gas Scanner", "Utilities", "pda_reagent", HasScreen: false, Scanner: true),
        [ScanMedical] = new("Medical Scanner", "Medical Functions", "pda_scanner", HasScreen: false, Scanner: true),
        [ScanReagent] = new("Reagent Scanner", "Utilities", "pda_reagent", HasScreen: false, Scanner: true),
        [ScanCamera] = new("Camera", "Utilities", "pda_app", HasScreen: false, Scanner: true),
        [Photos] = new("Show Photos", "Utilities", "pda_app"),
        [MedRecords] = new("Medical Records", "Medical Functions", "pda_medical"),
        [SecRecords] = new("Security Records", "Security Functions", "pda_cuffs"),
        [Signaler] = new("Signaler System", "Utilities", "pda_signaler"),

        // vg13 apps/purchased.dm: bought at a PDA terminal (Price).
        [Ringer] = new("Ringer", "General Functions", "pda_bell", Price: 10,
            Desc: "Set the frequency to that of a desk bell to be notified anytime someone presses it."),
        [LightUpgrade] = new("PDA Flashlight Enhancer", "General Functions", "pda_flashlight", Menu: false, HasScreen: false, Price: 60,
            Desc: "Slightly increases the luminosity of your PDA's flashlight."),
        [SpamFilter] = new("Spam Filter", "General Functions", "pda_mail", Price: 30,
            Desc: "Spam messages won't ring your PDA anymore. Enjoy the quiet."),
        [StationMap] = new("Station Holo-Map ver. 2.0", "General Functions", "pda_map", HasScreen: false, Price: 50,
            Desc: "Displays a holo-map of the station. Useful for finding your way."),

        // vg13 apps/games/.
        [Minesweeper] = new("Minesweeper", "Games", "pda_game", Price: 5,
            Desc: "A video game. This old classic from Earth made it all the way to the far reaches of space! Includes station leaderboard."),
        [Snake] = new("Snake II", "Games", "pda_game", Price: 3,
            Desc: "A video game. This old classic from Earth made it all the way to the far reaches of space! Includes station leaderboard."),
        [SpessPets] = new("Spess Pets", "Games", "pda_egg", Price: 10,
            Desc: "A virtual pet simulator. For when you don't have the balls to own a real pet. Includes multi-PDA interactions and Nanocoin mining."),
    };

    private static readonly SoundSpecifier TwoBeep = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
    private static readonly SoundSpecifier Chime = new SoundPathSpecifier("/Audio/Machines/chime.ogg");
    private static readonly SoundSpecifier Polaroid = new SoundCollectionSpecifier("VgPolaroid");

    private readonly Dictionary<string, VgPdaTypePrototype?> _types = new();
    private TimeSpan _nextAlarmCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _types.Clear());
        InitializeGames();
        SubscribeLocalEvent<VgPdaComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgPdaComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgPdaComponent, VgNanoActionEvent>(OnAction);
        SubscribeLocalEvent<VgPdaComponent, VgNanoStatusEvent>(OnStatus);
        SubscribeLocalEvent<VgPdaComponent, InteractUsingEvent>(OnInteractUsing, before: new[] { typeof(ItemSlotsSystem) });
        SubscribeLocalEvent<VgPdaComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgPdaComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<VgPdaComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<VgPdaComponent, BeforeRangedInteractEvent>(OnBeforeInteract);
        SubscribeLocalEvent<VgPdaComponent, LightToggleEvent>((uid, _, _) => _nano.Update(uid));
        SubscribeLocalEvent<VgTransactionLoggedEvent>(OnTransaction);
    }

    /// <summary>vg13 PDA_types.dm, by entity prototype.</summary>
    public VgPdaTypePrototype? TypeOf(EntityUid pda)
    {
        if (MetaData(pda).EntityPrototype is not { } entityProto)
            return null;
        if (_types.TryGetValue(entityProto.ID, out var cached))
            return cached;

        VgPdaTypePrototype? found = null;
        // Abstract parents count too (BaseSecurityPDA).
        foreach (var (parent, _) in _proto.EnumerateAllParents<EntityPrototype>(entityProto.ID, includeSelf: true))
        {
            if (_proto.TryIndex(parent, out found))
                break;
        }
        return _types[entityProto.ID] = found;
    }

    private void OnMapInit(Entity<VgPdaComponent> ent, ref MapInitEvent args)
    {
        if (TypeOf(ent) is { } type)
        {
            ent.Comp.Ttone = type.Ttone;
            ent.Comp.Silent = type.Silent;
            ent.Comp.Hidden = type.Hidden;
        }

        // vg13 /datum/pda_app/events/onInstall().
        ent.Comp.CurrentEvents = new[] { Pick("VgPdaEvents1"), Pick("VgPdaEvents2"), Pick("VgPdaEvents3") };
        ent.Comp.OnThisDay = Pick("VgPdaHistory");
        ent.Comp.Fact = Pick("VgPdaFacts");
        SpawnCartridge(ent);
    }

    /// <summary>vg13 onInstall() of an application bought at a PDA terminal.</summary>
    public void Install(Entity<VgPdaComponent> ent, string app)
    {
        if (!AppInfo.ContainsKey(app) || ent.Comp.Apps.Contains(app))
            return;
        ent.Comp.Apps.Add(app);

        // vg13 light_upgrade: f_lum 2 becomes 3.
        if (app == LightUpgrade && _light.TryGetLight(ent, out var light))
            _light.SetRadius(ent, light.Radius * 1.5f, light);
        _nano.Update(ent);
    }

    private string Pick(string dataset) => Loc.GetString(_random.Pick(_proto.Index<Content.Shared.Dataset.LocalizedDatasetPrototype>(dataset)));

    #region Owner, ID and what is used on it

    /// <summary>The ID in the PDA.</summary>
    public Entity<IdCardComponent>? IdOf(EntityUid pda)
    {
        if (TryComp<PdaComponent>(pda, out var comp) && comp.ContainedId is { } id && TryComp<IdCardComponent>(id, out var card))
            return (id, card);
        return null;
    }

    /// <summary>
    ///     A PDA handed out with its ID inside (every job's) is its holder's from the start: vg13 sets owner when it
    ///     equips the job. The card only has its name once the job is set up, so this is checked when it matters.
    /// </summary>
    public bool HasOwner(Entity<VgPdaComponent> ent)
    {
        if (ent.Comp.Owner != null)
            return true;
        if (IdOf(ent) is not { } id || string.IsNullOrEmpty(id.Comp.FullName))
            return false;
        SetOwner(ent, id.Comp);
        return true;
    }

    /// <summary>vg13 sets a PDA's owner and job from the ID when it equips a job, wherever the ID is worn.</summary>
    public void SetOwner(Entity<VgPdaComponent> ent, IdCardComponent card)
    {
        ent.Comp.Owner = card.FullName;
        UpdateInfo(ent, card);
    }

    /// <summary>vg13 "UpdateInfo": the job off the card, and the PDA's name.</summary>
    private void UpdateInfo(Entity<VgPdaComponent> ent, IdCardComponent card)
    {
        ent.Comp.OwnJob = card.LocalizedJobTitle ?? string.Empty;
        // No rename event: SS14's PDA system would take the new name for its owner's.
        _meta.SetEntityName(ent, Loc.GetString("vg-pda-name", ("owner", ent.Comp.Owner ?? string.Empty), ("job", ent.Comp.OwnJob)), raiseEvents: false);
    }

    /// <summary>The mob carrying the PDA (vg13: the mob it is directly on), for its messages.</summary>
    public EntityUid? Holder(EntityUid pda) =>
        _container.TryGetContainingContainer((pda, null, null), out var container) ? container.Owner : null;

    /// <summary>vg13's to_chat("[bicon(src)] ...") to whoever carries the PDA.</summary>
    private void Tell(EntityUid? who, string message)
    {
        if (who is { } mob)
            _chat.ToOne(mob, message, ChatChannel.Notifications);
    }

    private void OnInteractUsing(Entity<VgPdaComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<IdCardComponent>(args.Used, out var card))
        {
            // vg13 attackby(): a card with no name is rejected; the first card only gives the PDA its owner; after
            // that a card goes into the slot, swapping with the one in it (SS14's ID slot does that part).
            if (string.IsNullOrEmpty(card.FullName))
            {
                _popup.PopupEntity(Loc.GetString("vg-pda-rejects-id", ("pda", ent.Owner)), ent, args.User);
                args.Handled = true;
            }
            else if (!HasOwner(ent))
            {
                SetOwner(ent, card);
                _popup.PopupEntity(Loc.GetString("vg-pda-card-scanned"), ent, args.User);
                args.Handled = true;
                _nano.Update(ent);
            }
            return;
        }

        if (HasComp<VgPdaCartridgeComponent>(args.Used))
        {
            args.Handled = TryInsertCartridge(ent, args.User, args.Used);
            return;
        }

        if (HasComp<Content.Server._VG.Photography.VgPhotoComponent>(args.Used))
        {
            args.Handled = TryInsertPhoto(ent, args.User, args.Used);
            return;
        }

        if (TryComp<VgCashComponent>(args.Used, out var cash))
        {
            args.Handled = true;
            if (IdOf(ent) is not { } id)
            {
                _popup.PopupEntity(Loc.GetString("vg-pda-no-id"), ent, args.User, PopupType.SmallCaution);
                return;
            }

            // vg13 add_to_virtual_wallet().
            var amount = _cash.GetWorth((args.Used, cash));
            var wallet = _economy.GetWallet(id);
            wallet.Money += amount;
            _economy.Log(wallet, "Currency deposit", amount, Name(ent), Name(args.User));
            _audio.PlayPvs(Polaroid, ent);
            _popup.PopupEntity(Loc.GetString("vg-pda-insert-cash", ("amount", amount)), ent, args.User);
            QueueDel(args.Used);
            _nano.Update(ent);
        }
    }

    private void OnAfterInteract(Entity<VgPdaComponent> ent, ref AfterInteractEvent args)
    {
        // vg13 afterattack(): a paper is scanned into the notekeeper.
        if (args.Handled || !args.CanReach || args.Target is not { } target || !TryComp<PaperComponent>(target, out var paper))
            return;
        if (ent.Comp.ScanningApp != null || !HasOwner(ent) || !ent.Comp.Apps.Contains(Notekeeper))
            return;

        args.Handled = true;
        ent.Comp.Note = Truncate(paper.Content);
        _popup.PopupEntity(Loc.GetString("vg-pda-paper-scanned"), ent, args.User);
        _nano.Update(ent);
    }

    private void OnInserted(Entity<VgPdaComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == PdaComponent.PdaIdSlotId && ent.Comp.Incoming.Count > 0 && HasComp<IdCardComponent>(args.Entity))
            ReceiveIncoming(ent, args.Entity);
        if (args.Container.ID == CartridgeContainer && TryComp<VgPdaCartridgeComponent>(args.Entity, out var cart))
            InstallCartridge(ent, cart);
        _nano.Update(ent);
    }

    private void OnRemoved(Entity<VgPdaComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == CartridgeContainer && TryComp<VgPdaCartridgeComponent>(args.Entity, out var cart))
            UninstallCartridge(ent, cart);
        _nano.Update(ent);
    }

    private static string Truncate(string text) => text.Length > MaxMessageLength ? text[..MaxMessageLength] : text;

    #endregion

    #region Window

    private void OnStatus(Entity<VgPdaComponent> ent, ref VgNanoStatusEvent args)
    {
        // vg13 can_use(): only while it is on you (in a hand, a pocket, the ID or belt slot).
        if (args.Status == VgNanoStatus.Close || HasComp<GhostComponent>(args.Actor))
            return;
        if (Holder(ent) != args.Actor)
            args.Status = VgNanoStatus.Close;
    }

    private void OnData(Entity<VgPdaComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        var id = IdOf(ent);
        var pda = CompOrNull<PdaComponent>(ent);
        var data = new Dictionary<string, object?>
        {
            ["owner"] = HasOwner(ent) ? comp.Owner : null,
            ["ownjob"] = comp.OwnJob,
            ["idName"] = id is { } card ? $"{card.Comp.FullName}, {card.Comp.LocalizedJobTitle}" : null,
            ["time"] = _economy.TimeString(),
            ["hasPai"] = pda?.PaiSlot.HasItem ?? false,
            ["app"] = comp.CurrentApp,
            ["hasAlarm"] = comp.Apps.Contains(Alarm),
            ["uplink"] = TryComp<RingerUplinkComponent>(ent, out var uplink) && uplink.Unlocked,
            ["categories"] = Categories(ent, args.Actor),
            ["theme"] = "pda",
            ["cartridge"] = CartridgeOf(ent) is { } cart ? Name(cart) : null,
            ["photo"] = PhotoOf(ent) != null,
        };

        if (comp.CurrentApp != null)
            AppData(ent, args.Actor, data);
        args.Data = data;
    }

    /// <summary>vg13 categorised_applications: the menu's headings, in the order their first application was installed.</summary>
    private List<Dictionary<string, object?>> Categories(Entity<VgPdaComponent> ent, EntityUid? viewer = null)
    {
        var lightOn = CompOrNull<PdaComponent>(ent)?.FlashlightOn ?? false;
        var result = new List<Dictionary<string, object?>>();
        foreach (var id in ent.Comp.Apps)
        {
            if (!AppInfo.TryGetValue(id, out var app) || !app.Menu)
                continue;
            var category = result.FirstOrDefault(c => (string) c["title"]! == app.Category);
            if (category == null)
                result.Add(category = new() { ["title"] = app.Category, ["apps"] = new List<object?>() });
            ((List<object?>) category["apps"]!).Add(new Dictionary<string, object?>
            {
                ["id"] = id,
                // vg13 /datum/pda_app/light: the entry says what a click does.
                ["name"] = id == Light ? (lightOn ? "Disable Flashlight" : "Enable Flashlight")
                    : app.Scanner ? $"{(ent.Comp.ScanningApp == id ? "Disable" : "Enable")} {app.Name}"
                    // vg13 keeps the one name; here the entry says it closes a map that is up.
                    : id == StationMap && viewer is { } watching && _holomap.IsWatching(watching, ent) ? $"Close {app.Name}"
                    : app.Name,
                ["icon"] = app.Icon,
            });
        }
        return result;
    }

    private void OnAction(Entity<VgPdaComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        var user = args.Actor;

        // vg13 Topic(): anything done inside an application clears the new message overlay.
        if (comp.CurrentApp != null)
            _appearance.SetData(ent, VgPdaVisuals.Alert, false);

        // vg13: the clown's virus.
        if (comp.HonkAmount > 0 && _random.Prob(0.6f))
        {
            comp.HonkAmount--;
            _audio.PlayPvs(BikeHorn, ent, AudioParams.Default.WithVolume(-4f));
        }

        switch (args.Action)
        {
            case "refresh":
                if (comp.CurrentApp == Events)
                    comp.Fact = Pick("VgPdaFacts");
                return;

            case "return":
                // An application on one of its inner screens goes back to its first; otherwise back to the menu.
                if (comp.CurrentApp == Messenger && comp.MessengerMode != 0)
                    comp.MessengerMode = 0;
                else if (!ReturnInCartridgeApp(ent))
                    comp.CurrentApp = null;
                return;

            case "ejectPhoto":
                EjectPhoto(ent, user);
                return;

            case "eject":
                // vg13: only from the main menu.
                if (comp.CurrentApp == null)
                    EjectCartridge(ent, user);
                return;

            case "authenticate":
                Authenticate(ent, user);
                return;

            case "updateInfo":
                if (IdOf(ent) is { } id && HasOwner(ent))
                    UpdateInfo(ent, id.Comp);
                return;

            case "pai":
                if (TryComp<PdaComponent>(ent, out var paiPda))
                    _slots.TryEjectToHands(ent, paiPda.PaiSlot, user);
                return;

            case "uplink":
                OpenUplink(ent, user);
                return;

            case "lockUplink":
                if (TryComp<RingerUplinkComponent>(ent, out var uplink))
                {
                    if (TryComp<RemoteStoreComponent>(ent, out var remote))
                        remote.Store = null;
                    _ringer.LockUplink((ent.Owner, uplink));
                }
                return;
        }

        if (!HasOwner(ent))
            return;

        // vg13 Topic(): anything but the map application's own entry takes the holomap down.
        if (!(args.Action == "app" && args.TryGetString("id", out var chosen) && chosen == StationMap))
            _holomap.HideSource(ent);

        if (args.Action == "app")
        {
            if (!args.TryGetString("id", out var app) || !comp.Apps.Contains(app) || !AppInfo.TryGetValue(app, out var info))
                return;
            if (app == StationMap)
            {
                SelectStationMap(ent, user);
                return;
            }
            // vg13 on_select(): the flashlight has no screen, it just toggles.
            if (app == Light)
                _flashlight.TryToggleLight(ent.Owner, user);
            else
                SelectCartridgeApp(ent, user, app, info);
            if (!info.HasScreen || info.Virus != null)
                return;
            comp.CurrentApp = app;
            comp.MessengerMode = 0;
            if (app == Events)
                comp.Fact = Pick("VgPdaFacts");
            _appearance.SetData(ent, VgPdaVisuals.Alert, false);
            return;
        }

        if (comp.CurrentApp != null)
            AppAction(ent, user, ref args);
    }

    /// <summary>
    ///     vg13 /datum/pda_app/station_map/on_select(): the holomap comes up (it stays until something else on the PDA
    ///     is pressed or the PDA leaves its holder), and a line says where the PDA is.
    /// </summary>
    private void SelectStationMap(Entity<VgPdaComponent> ent, EntityUid user)
    {
        // vg13 toggleHolomap(): chosen again by the one watching, it goes away.
        if (_holomap.IsWatching(user, ent))
        {
            _holomap.Hide(user);
            _nano.Update(ent);
            return;
        }

        var mapped = _holomap.ShowPortable(ent, user);
        _nano.Update(ent);
        if (!_holomap.IsWatching(user, ent))
            return;
        if (!mapped)
        {
            Tell(user, "<span class='warning'>The holomap failed to initialize. This area of space cannot be mapped.</span>");
            return;
        }

        Tell(user, "<span class='notice'>A hologram of the station appears before your eyes.</span>");
        if (_areas.TryGetTile(ent, out var grid, out var tile) && TryComp<VgAreaMapComponent>(grid, out var areaMap)
            && _areas.GetArea((grid, areaMap), tile) is { } area)
        {
            var turf = _areas.Turf(areaMap, tile);
            Tell(user, $"Current Location: <b>{Content.Shared._VG.Chat.VgHtml.Escape(area.Name)} ({turf.X},{turf.Y},1)</b>");
        }
    }

    /// <summary>vg13 id_check(user, 1): the ID comes out, or the one in hand goes in.</summary>
    private void Authenticate(Entity<VgPdaComponent> ent, EntityUid user)
    {
        if (!TryComp<PdaComponent>(ent, out var pda))
            return;
        if (pda.IdSlot.HasItem)
            _slots.TryEjectToHands(ent, pda.IdSlot, user);
        else if (_hands.GetActiveItem(user) is { } held && HasComp<IdCardComponent>(held))
            _slots.TryInsertFromHand(ent, pda.IdSlot, user);
    }

    /// <summary>SS14's uplink, opened from vg13's menu once the code has been entered as the ringtone.</summary>
    private void OpenUplink(EntityUid pda, EntityUid user)
    {
        if (!TryComp<RingerUplinkComponent>(pda, out var uplink) || !uplink.Unlocked || _store.GetStore(pda) is not { } store)
            return;
        if (store.Owner != pda)
        {
            if (TryComp<RemoteStoreComponent>(pda, out var remote))
                remote.Store = store;
            _store.ToggleUi(user, store, remoteAccess: pda);
        }
        else
        {
            _store.ToggleUi(user, store);
        }
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        GameUpdate(frameTime);
        if (_timing.CurTime < _nextAlarmCheck)
            return;
        _nextAlarmCheck = _timing.CurTime + TimeSpan.FromSeconds(1);

        var query = EntityQueryEnumerator<VgPdaComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.AlarmPending && comp.AlarmTarget <= _timing.CurTime)
                FireAlarm((uid, comp));
        }
    }
}
