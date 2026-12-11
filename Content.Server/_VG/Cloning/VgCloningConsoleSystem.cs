using System.Linq;
using Content.Server._VG.Genetics;
using Content.Server._VG.VGUI;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Cloning;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Popups;
using Content.Shared._VG.VGUI;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Emag.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.PDA;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Cloning;

/// <summary>
///     vg13 /obj/machinery/computer/cloning: scans the people in the DNA modifiers beside it into cloning records and
///     sends them to the clone pods within seven tiles. Everything happens on the server; the window shows the page.
/// </summary>
public sealed class VgCloningConsoleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgCloningPodSystem _pods = default!;
    [Dependency] private VgDnaScannerSystem _scanner = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly TimeSpan ScanTime = TimeSpan.FromSeconds(2);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCloningConsoleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgCloningConsoleComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<VgCloningConsoleComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCloningConsoleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<VgCloningConsoleComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgCloningConsoleComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgCloningConsoleComponent, VgCloningConsoleRefreshEvent>(OnRefresh);
        SubscribeLocalEvent<VgCloningConsoleComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgCloningConsoleComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnMapInit(Entity<VgCloningConsoleComponent> ent, ref MapInitEvent args)
    {
        _containers.EnsureContainer<ContainerSlot>(ent, VgCloningConsoleComponent.DiskId);
        UpdateModules(ent);
    }

    private void OnTerminating(Entity<VgCloningConsoleComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_containers.TryGetContainer(ent, VgCloningConsoleComponent.DiskId, out var disk))
            _containers.EmptyContainer(disk, force: true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgCloningConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Scanning is { } scanner && now >= comp.LoadingUntil)
            {
                comp.Scanning = null;
                if (TryComp<VgDnaScannerComponent>(scanner, out var scannerComp))
                    ScanMob((uid, comp), _scanner.Occupant(scanner));
                else
                    comp.ScanTemp = Loc.GetString("vg-cloning-scan-no-data");
                UpdateUi((uid, comp));
                continue;
            }

            if (now < comp.NextUpdate)
                continue;

            comp.NextUpdate = now + TimeSpan.FromSeconds(1);
            UpdateVisuals((uid, comp));
            UpdateUi((uid, comp));
        }
    }

    #region Machine

    /// <summary>vg13 updatemodules(): DNA modifiers in the four tiles beside it, clone pods within seven.</summary>
    public void UpdateModules(Entity<VgCloningConsoleComponent> ent)
    {
        var comp = ent.Comp;
        comp.Scanners.Clear();
        comp.Pods.Clear();

        var xform = Transform(ent);
        var coords = xform.Coordinates;
        foreach (var dir in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
        {
            var tile = coords.Offset(dir.ToVec());
            foreach (var scanner in _lookup.GetEntitiesInRange<VgDnaScannerComponent>(tile, 0.3f))
            {
                if (!comp.Scanners.Contains(scanner))
                    comp.Scanners.Add(scanner);
                break;
            }
        }

        foreach (var pod in _lookup.GetEntitiesInRange<VgCloningPodComponent>(coords, VgCloningConsoleComponent.PodRange))
        {
            comp.Pods.Add(pod);
        }

        // Nearest first, as vg13's orange() goes outwards.
        var origin = _transformPos(ent);
        comp.Pods.Sort((a, b) => (_transformPos(a) - origin).LengthSquared().CompareTo((_transformPos(b) - origin).LengthSquared()));
    }

    private System.Numerics.Vector2 _transformPos(EntityUid uid)
    {
        return Transform(uid).Coordinates.Position;
    }

    private EntityUid? Disk(EntityUid console)
    {
        return _containers.TryGetContainer(console, VgCloningConsoleComponent.DiskId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    private Entity<VgDataDiskComponent>? DiskComp(EntityUid console)
    {
        return Disk(console) is { } disk && TryComp<VgDataDiskComponent>(disk, out var comp) ? (disk, comp) : null;
    }

    /// <summary>vg13 attackby(): insert some diskettes.</summary>
    private void OnInteractUsing(Entity<VgCloningConsoleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<VgDataDiskComponent>(args.Used))
            return;

        args.Handled = true;
        if (Disk(ent) != null)
            return;

        var slot = _containers.EnsureContainer<ContainerSlot>(ent, VgCloningConsoleComponent.DiskId);
        if (!_hands.TryDrop(args.User, args.Used) || !_containers.Insert(args.Used, slot))
            return;

        Chat(args.User, Loc.GetString("vg-cloning-insert-disk", ("disk", VgHtml.Escape(Name(args.Used)))));
        UpdateUi(ent);
    }

    /// <summary>vg13 emag_act(): the safety overrides go, and with them the protocols on names and species.</summary>
    private void OnEmagged(Entity<VgCloningConsoleComponent> ent, ref GotEmaggedEvent args)
    {
        if (ent.Comp.Emagged)
            return;

        args.Handled = true;
        ent.Comp.Emagged = true;
        _vgPopup.Visible(args.UserUid,
            VgHtml.ToMarkup(Loc.GetString("vg-cloning-emag-others", ("user", VgHtml.Escape(Identity.Name(args.UserUid, EntityManager))),
                ("console", VgHtml.Escape(Name(ent))))),
            VgHtml.ToMarkup(Loc.GetString("vg-cloning-emag-self", ("console", VgHtml.Escape(Name(ent))))),
            null);
        UpdateUi(ent);
    }

    private void OnUiOpened(Entity<VgCloningConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateModules(ent);
        UpdateUi(ent);
    }

    private void OnRefresh(Entity<VgCloningConsoleComponent> ent, ref VgCloningConsoleRefreshEvent args)
    {
        UpdateVisuals(ent);
        UpdateUi(ent);
    }

    private void OnPowerChanged(Entity<VgCloningConsoleComponent> ent, ref PowerChangedEvent args)
    {
        UpdateVisuals(ent);
    }

    /// <summary>vg13 update_icon(): a scanning overlay while a scanner holds someone, a pod one while a pod's busy.</summary>
    private void UpdateVisuals(Entity<VgCloningConsoleComponent> ent)
    {
        var powered = _power.IsPowered(ent.Owner);
        var scanning = powered && ent.Comp.Scanners.Any(s => Exists(s) && _scanner.Occupant(s) != null);
        var pod = powered && ent.Comp.Pods.Any(p => Exists(p) && _pods.Occupants(p).Count > 0);
        _appearance.SetData(ent, VgCloningConsoleVisuals.Scanning, scanning);
        _appearance.SetData(ent, VgCloningConsoleVisuals.Pod, pod);
    }

    #endregion

    #region Topic

    /// <summary>A link in the window: the action's name (scan, lock, menu, ...), with <c>a</c> its number and <c>text</c> what was typed.</summary>
    private void OnVgUiAction(Entity<VgCloningConsoleComponent> ent, ref VgUiActionEvent args)
    {
        if (!Enum.TryParse<VgCloningConsoleAction>(args.Action, true, out var action))
            return;
        args.TryGetInt("a", out var a);
        args.TryGetString("text", out var text);
        Handle(ent, args.Actor, new VgCloningConsoleMessage(action, a, text));
    }

    /// <summary>vg13 Topic(): one link clicked by <paramref name="user"/>.</summary>
    public void Handle(Entity<VgCloningConsoleComponent> ent, EntityUid user, VgCloningConsoleMessage args)
    {
        var comp = ent.Comp;
        if (!_power.IsPowered(ent.Owner) || comp.Scanning != null)
            return;

        switch (args.Action)
        {
            case VgCloningConsoleAction.Scan:
                if (args.A >= 0 && args.A < comp.Scanners.Count && Exists(comp.Scanners[args.A]))
                {
                    comp.ScanTemp = string.Empty;
                    comp.Scanning = comp.Scanners[args.A];
                    comp.LoadingUntil = _timing.CurTime + ScanTime;
                }
                break;

            case VgCloningConsoleAction.Lock:
                // vg13: no locking an open scanner.
                if (args.A >= 0 && args.A < comp.Scanners.Count &&
                    TryComp<VgDnaScannerComponent>(comp.Scanners[args.A], out var scanner))
                {
                    var uid = comp.Scanners[args.A];
                    _scanner.SetLocked((uid, scanner), !scanner.Locked && _scanner.Occupant(uid) != null);
                }
                break;

            case VgCloningConsoleAction.ViewRecord:
                if (args.A < 0 || args.A >= comp.Records.Count)
                {
                    comp.ActiveRecord = null;
                    comp.Temp = Loc.GetString("vg-cloning-record-missing");
                    break;
                }

                comp.ActiveRecord = comp.Records[args.A];
                if (comp.ActiveRecord.UserId == null)
                {
                    comp.Records.Remove(comp.ActiveRecord);
                    comp.ActiveRecord = null;
                    comp.Temp = Loc.GetString("vg-cloning-record-corrupt");
                }
                else
                {
                    comp.Menu = 3;
                }
                break;

            case VgCloningConsoleAction.DeleteRecord:
                DeleteRecord(ent, user);
                break;

            case VgCloningConsoleAction.LoadDisk:
                if (DiskComp(ent) is not { Comp.Record: { } diskRecord })
                {
                    comp.Temp = Loc.GetString("vg-cloning-load-error");
                    break;
                }

                if (comp.ActiveRecord == null)
                {
                    comp.Temp = Loc.GetString("vg-cloning-record-error");
                    comp.Menu = 1;
                    break;
                }

                comp.ActiveRecord = diskRecord.Clone();
                comp.Temp = Loc.GetString("vg-cloning-load-successful");
                break;

            case VgCloningConsoleAction.EjectDisk:
                if (_containers.TryGetContainer(ent, VgCloningConsoleComponent.DiskId, out var diskSlot))
                    _containers.EmptyContainer(diskSlot, force: true);
                break;

            case VgCloningConsoleAction.SaveDisk:
                SaveDisk(ent, args.A);
                break;

            case VgCloningConsoleAction.Clone:
                Clone(ent);
                break;

            case VgCloningConsoleAction.Menu:
                if (args.A is >= 1 and <= 4)
                    comp.Menu = args.A;
                break;

            case VgCloningConsoleAction.ChangeName:
                if (comp.Emagged && comp.ActiveRecord != null && !string.IsNullOrWhiteSpace(args.Text))
                {
                    var name = args.Text.Trim();
                    comp.ActiveRecord.RealName = name.Length > 42 ? name[..42] : name;
                    comp.ActiveRecord.Name = comp.ActiveRecord.RealName;
                }
                break;

            case VgCloningConsoleAction.ChangeSpecies:
                if (comp.Emagged && comp.ActiveRecord != null && args.Text is { } species)
                {
                    var available = AvailableSpecies();
                    if (species == "random" && available.Count > 0)
                        comp.ActiveRecord.Species = _random.Pick(available);
                    else if (available.Contains(species))
                        comp.ActiveRecord.Species = species;
                }
                break;

            case VgCloningConsoleAction.Refresh:
                UpdateModules(ent);
                break;
        }

        UpdateVisuals(ent);
        UpdateUi(ent);
    }

    /// <summary>vg13 del_rec: menu 3 asks, menu 4 wants an ID with access in hand.</summary>
    private void DeleteRecord(Entity<VgCloningConsoleComponent> ent, EntityUid user)
    {
        var comp = ent.Comp;
        if (comp.ActiveRecord == null || comp.Menu < 3)
            return;

        if (comp.Menu == 3)
        {
            comp.Temp = Loc.GetString("vg-cloning-edit-record");
            comp.Menu = 4;
            return;
        }

        if (_hands.GetActiveItem(user) is not { } held ||
            !HasComp<IdCardComponent>(held) && !HasComp<PdaComponent>(held))
        {
            return;
        }

        if (!_access.IsAllowed(held, ent))
        {
            comp.Temp = Loc.GetString("vg-cloning-access-denied");
            return;
        }

        comp.Records.Remove(comp.ActiveRecord);
        comp.ActiveRecord = null;
        comp.Temp = Loc.GetString("vg-cloning-record-deleted");
        comp.Menu = 2;
    }

    /// <summary>vg13 save_disk: a copy of the record, as UI, UI + UE or SE.</summary>
    private void SaveDisk(Entity<VgCloningConsoleComponent> ent, int which)
    {
        var comp = ent.Comp;
        if (DiskComp(ent) is not { } disk || disk.Comp.ReadOnly || comp.ActiveRecord == null)
        {
            comp.Temp = Loc.GetString("vg-cloning-save-error");
            return;
        }

        var record = comp.ActiveRecord.Clone();
        (record.Types, var kind) = which switch
        {
            1 => (VgDnaBuffer.UI | VgDnaBuffer.UE, "ue"),
            2 => (VgDnaBuffer.SE, "se"),
            _ => (VgDnaBuffer.UI, "ui"),
        };

        disk.Comp.Record = record;
        Dirty(disk);
        _meta.SetEntityName(disk, Loc.GetString("vg-cloning-disk-name", ("name", RecordName(comp.ActiveRecord))));
        comp.Temp = Loc.GetString("vg-cloning-save-successful", ("kind", kind));
    }

    /// <summary>vg13 clone: the first pod that's in range, empty, fed and clean grows it.</summary>
    private void Clone(Entity<VgCloningConsoleComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.ActiveRecord is not { } record)
        {
            comp.Temp = Loc.GetString("vg-cloning-data-corruption");
            return;
        }

        Entity<VgCloningPodComponent>? used = null;
        var errors = new List<string>();
        var origin = Transform(ent).Coordinates;
        foreach (var podUid in comp.Pods)
        {
            if (!TryComp<VgCloningPodComponent>(podUid, out var pod))
                continue;

            var index = errors.Count + 1;
            if (!Transform(podUid).Coordinates.TryDistance(EntityManager, origin, out var dist) ||
                dist >= VgCloningConsoleComponent.PodRange)
            {
                errors.Add(Loc.GetString("vg-cloning-pod-unlinkable", ("i", index)));
            }
            else if (_pods.Occupants(podUid).Count > 0)
            {
                errors.Add(Loc.GetString("vg-cloning-pod-occupied", ("i", index)));
            }
            else if (pod.Biomass < VgCloningPodComponent.CloneBiomass)
            {
                errors.Add(Loc.GetString("vg-cloning-pod-biomass", ("i", index)));
            }
            else if (pod.Mess)
            {
                errors.Add(Loc.GetString("vg-cloning-pod-malfunctioned", ("i", index)));
            }
            else
            {
                used = (podUid, pod);
                break;
            }
        }

        if (used is { } chosen)
        {
            if (_pods.GrowClone(chosen, record) != null)
            {
                comp.Temp = Loc.GetString("vg-cloning-initiating");
                comp.Records.Remove(record);
                comp.ActiveRecord = null;
                comp.Menu = 1;
            }
            else
            {
                comp.Temp = Loc.GetString("vg-cloning-initiating") + "<br>" + Loc.GetString("vg-cloning-post-init-failed");
            }

            return;
        }

        if (errors.Count > 0)
            comp.Temp = Loc.GetString("vg-cloning-error") + " " + string.Join(" ", errors);
    }

    /// <summary>vg13 emag_cloneable_species: the species people can play.</summary>
    private List<string> AvailableSpecies()
    {
        return _proto.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart).Select(s => s.ID).OrderBy(s => s)
            .ToList();
    }

    #endregion

    #region Scanning

    /// <summary>vg13 scan_mob(): a record for someone whose mind can still be reached.</summary>
    public void ScanMob(Entity<VgCloningConsoleComponent> ent, EntityUid? subject)
    {
        var comp = ent.Comp;
        if (subject is not { } uid || !TryComp<VgDnaComponent>(uid, out var dna))
        {
            comp.ScanTemp = Loc.GetString("vg-cloning-scan-no-data");
            return;
        }

        if (TryComp<VgBodyComponent>(uid, out var body) && !body.Organs.ContainsKey(VgOrgans.Brain))
        {
            comp.ScanTemp = Loc.GetString("vg-cloning-scan-no-brain");
            return;
        }

        if (!_minds.TryGetMind(uid, out var mindId, out var mind) || mind.UserId is not { } userId)
        {
            comp.ScanTemp = Loc.GetString("vg-cloning-scan-mental-failure");
            return;
        }

        // vg13 mind.suiciding: they may not be revived, and are told why.
        if (HasComp<VgSuicidedComponent>(mindId))
        {
            comp.ScanTemp = Loc.GetString("vg-cloning-scan-mental-failure");
            if (mind.CurrentEntity is { } current)
                _chatLines.ToOne(current, VgHtml.ToMarkup(Loc.GetString("vg-cloning-suicided")), ChatChannel.Visual);
            return;
        }

        // vg13 M_NOCLONE (a husk): no clone, though the brain may still be used.
        if (body?.Husk == true)
        {
            if (mind.CurrentEntity == uid && _player.TryGetSessionById(userId, out _))
                comp.ScanTemp = Loc.GetString("vg-cloning-scan-husk-present");
            else
                comp.ScanTemp = Loc.GetString("vg-cloning-scan-husk-absent", ("state", GhostReenterAlert(mind)
                    ? Loc.GetString("vg-cloning-scan-husk-not-responding")
                    : Loc.GetString("vg-cloning-scan-husk-failed")));
            return;
        }

        // vg13 !subject.client: nobody is in the body, they ghosted or logged out.
        if (mind.CurrentEntity != uid || !_player.TryGetSessionById(userId, out _))
        {
            comp.ScanTemp = GhostReenterAlert(mind)
                ? Loc.GetString("vg-cloning-scan-not-responding")
                : Loc.GetString("vg-cloning-scan-mental-failure");
            return;
        }

        if (comp.Records.Any(r => r.UserId == userId))
        {
            comp.ScanTemp = Loc.GetString("vg-cloning-scan-already");
            return;
        }

        comp.Records.Add(new VgDnaRecord
        {
            Types = VgDnaBuffer.UI | VgDnaBuffer.UE | VgDnaBuffer.SE,
            Name = dna.RealName,
            UI = new List<int>(dna.UI),
            SE = new List<int>(dna.SE),
            UniqueEnzymes = dna.UniqueEnzymes,
            RealName = dna.RealName,
            Species = dna.Species,
            Mind = mindId,
            UserId = userId,
            TimesCloned = dna.TimesCloned,
            Clown = EntityManager.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().TryGetStatusEffect(uid, VgCloningPodSystem.ClumsyStatus, out _),
        });
        comp.ScanTemp = Loc.GetString("vg-cloning-scan-success");
    }

    /// <summary>vg13 ghost_reenter_alert(): a ghost that could go back is asked to.</summary>
    public bool GhostReenterAlert(MindComponent mind)
    {
        if (mind.VisitingEntity is not { } ghost || !TryComp<GhostComponent>(ghost, out var ghostComp) ||
            !ghostComp.CanReturnToBody || !_player.TryGetSessionById(mind.UserId, out var session))
        {
            return false;
        }

        _eui.OpenEui(new ReturnToBodyEui(mind, _minds, _player), session);
        return true;
    }

    #endregion

    #region UI

    private static string RecordName(VgDnaRecord record)
    {
        return string.IsNullOrEmpty(record.RealName) ? "Unknown" : record.RealName;
    }

    public void UpdateUi(Entity<VgCloningConsoleComponent> ent)
    {
        _vgui.Update(ent);
    }

    private void OnVgUiData(Entity<VgCloningConsoleComponent> ent, ref VgUiDataEvent args)
    {
        var comp = ent.Comp;
        var state = new VgCloningConsoleState
        {
            Menu = comp.Menu,
            Temp = comp.Temp,
            ScanTemp = comp.ScanTemp,
            Loading = comp.Scanning != null,
            HasDisk = Disk(ent) != null,
            Emagged = comp.Emagged,
        };

        foreach (var scannerUid in comp.Scanners)
        {
            if (!TryComp<VgDnaScannerComponent>(scannerUid, out var scanner))
                continue;

            var occupant = _scanner.Occupant(scannerUid);
            state.Scanners.Add(new VgCloningScannerInfo(scanner.Locked,
                occupant is { } o ? Identity.Name(o, EntityManager) : null));
        }

        foreach (var podUid in comp.Pods)
        {
            if (TryComp<VgCloningPodComponent>(podUid, out var pod))
            {
                state.PodBiomass.Add(pod.Biomass);
                if (pod.Biomass >= VgCloningPodComponent.CloneBiomass)
                    state.BiomassFound = true;
            }
        }

        foreach (var record in comp.Records)
        {
            state.Records.Add(RecordName(record));
        }

        if (comp.ActiveRecord is { } active)
        {
            state.HasActive = true;
            state.ActiveName = RecordName(active);
            state.ActiveUI = Hex(active.UI);
            state.ActiveSE = Hex(active.SE);
        }

        if (comp.Emagged)
        {
            state.Species = AvailableSpecies();
            state.Species.Insert(0, "random");
        }

        args.Data = state;
    }

    /// <summary>vg13 uni_identity / struc_enzymes: three hex digits a block.</summary>
    private static string Hex(List<int> blocks)
    {
        return string.Concat(blocks.Select(b => b.ToString("X3")));
    }

    #endregion

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }
}
