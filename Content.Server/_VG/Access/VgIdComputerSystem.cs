// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Economy;
using Content.Server._VG.NanoUI;
using Content.Server.CrewManifest;
using Content.Server.Station.Systems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Economy;
using Content.Shared._VG.Jobs;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Access;

/// <summary>
///     vg13's Identification Computer (code/game/machinery/computer/card.dm) in its NanoUI window: an authorizing
///     card with ID Computer access lets the other card be renamed, given an account number, an assignment (with
///     that job's access) and any of the station's access levels by region; it prints access reports and the crew
///     manifest. It keeps its cards in SS14's console's two slots.
/// </summary>
public sealed class VgIdComputerSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _reader = default!;
    [Dependency] private CrewManifestSystem _manifest = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedAccessSystem _access = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private VgEconomySystem _economy = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    /// <summary>vg13 access_change_ids: what a card needs to go in the authorizing slot.</summary>
    private static readonly ProtoId<AccessLevelPrototype> ChangeIds = "VgChangeIds";

    private static readonly ProtoId<AccessGroupPrototype> Station = "VgStation";

    /// <summary>get_region_accesses(1..7), in vg13's order, with the key of each one's name.</summary>
    public static readonly (ProtoId<AccessGroupPrototype> Group, string Name)[] Regions =
    {
        ("VgRegionSecurity", "vg-access-region-security"),
        ("VgRegionMedbay", "vg-access-region-medbay"),
        ("VgRegionResearch", "vg-access-region-research"),
        ("VgRegionEngineering", "vg-access-region-engineering"),
        ("VgRegionCommand", "vg-access-region-command"),
        ("VgRegionStationGeneral", "vg-access-region-station-general"),
        ("VgRegionSupply", "vg-access-region-supply"),
    };

    /// <summary>The assignment table's rows, as the template has them: a name and the departments it lists.</summary>
    private static readonly (string Name, string[] Departments)[] JobRows =
    {
        ("Command", new[] { "Command" }),
        ("Cargo", new[] { "Cargo" }),
        ("Engineering", new[] { "Engineering" }),
        ("Medical", new[] { "Medical" }),
        ("Science", new[] { "Science" }),
        ("Security", new[] { "Security" }),
        ("Civilian", new[] { "Civilian", "Service" }),
    };

    /// <summary>vg13: spawn(50) before the paper comes out.</summary>
    private static readonly TimeSpan PrintTime = TimeSpan.FromSeconds(5);

    private const int MaxAssignmentLength = 44;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgIdComputerComponent, InteractUsingEvent>(OnInteractUsing, before: new[] { typeof(ItemSlotsSystem) });
        SubscribeLocalEvent<VgIdComputerComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgIdComputerComponent, VgNanoActionEvent>(OnAction);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<VgIdComputerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.PrintingUntil is not { } until || _timing.CurTime < until)
                continue;

            comp.PrintingUntil = null;
            Print((uid, comp));
            _nano.Update(uid);
        }
    }

    private ItemSlot? Scan(EntityUid uid) => CompOrNull<IdCardConsoleComponent>(uid)?.PrivilegedIdSlot;

    private ItemSlot? Modify(EntityUid uid) => CompOrNull<IdCardConsoleComponent>(uid)?.TargetIdSlot;

    /// <summary>vg13 is_authenticated(): the authorizing card passes the computer's access check.</summary>
    public bool Authenticated(EntityUid uid)
    {
        return Scan(uid)?.Item is { } card && _reader.IsAllowed(card, uid);
    }

    // vg13 attackby(): a card with ID Computer access authorizes if nothing does yet; otherwise it is the target.
    private void OnInteractUsing(Entity<VgIdComputerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<IdCardComponent>(args.Used) || Scan(ent) is not { } scan || Modify(ent) is not { } modify)
            return;

        args.Handled = true;
        var canChange = _access.TryGetTags(args.Used)?.Contains(ChangeIds) ?? false;
        if (scan.Item == null && canChange)
            _slots.TryInsert(ent, scan, args.Used, args.User);
        else if (modify.Item == null)
            _slots.TryInsert(ent, modify, args.Used, args.User);

        _nano.Update(ent);
        _nano.Open(ent, args.User);
    }

    private void OnData(Entity<VgIdComputerComponent> ent, ref VgNanoDataEvent args)
    {
        var scan = Scan(ent)?.Item;
        var modify = Modify(ent)?.Item;
        var card = CompOrNull<IdCardComponent>(modify);
        var data = new Dictionary<string, object?>
        {
            ["station_name"] = _economy.StationName(),
            ["mode"] = ent.Comp.Manifest,
            ["printing"] = ent.Comp.PrintingUntil != null,
            ["manifest"] = ent.Comp.Manifest ? ManifestData(ent) : null,
            ["target_name"] = modify != null ? Name(modify.Value) : "-----",
            ["target_owner"] = string.IsNullOrEmpty(card?.FullName) ? "-----" : card!.FullName,
            ["target_rank"] = Rank(card),
            ["scan_name"] = scan != null ? Name(scan.Value) : "-----",
            ["authenticated"] = Authenticated(ent),
            ["has_modify"] = modify != null,
            ["account_number"] = CompOrNull<VgIdAccountComponent>(modify)?.AccountNumber.ToString() ?? string.Empty,
            ["departments"] = null,
            ["regions"] = null,
        };

        if (modify != null && !ent.Comp.Manifest)
        {
            data["departments"] = JobData();

            var has = _access.TryGetTags(modify.Value)?.ToHashSet() ?? new HashSet<ProtoId<AccessLevelPrototype>>();
            var regions = new List<Dictionary<string, object?>>();
            foreach (var (group, name) in Regions)
            {
                var accesses = new List<Dictionary<string, object?>>();
                foreach (var level in _prototypes.Index(group).Tags)
                {
                    accesses.Add(new() { ["desc"] = AccessName(level), ["ref"] = level.Id, ["allowed"] = has.Contains(level) });
                }

                regions.Add(new() { ["name"] = Loc.GetString(name), ["accesses"] = accesses });
            }

            data["regions"] = regions;
        }

        args.Data = data;
    }

    /// <summary>vg13 get_access_desc().</summary>
    public string AccessName(ProtoId<AccessLevelPrototype> level)
    {
        return Loc.TryGetString($"vg-access-desc-{level.Id}", out var name)
            ? name
            : _prototypes.Index(level).GetAccessLevelName();
    }

    private static string Rank(IdCardComponent? card)
    {
        return string.IsNullOrEmpty(card?.LocalizedJobTitle) ? "Unassigned" : card!.LocalizedJobTitle!;
    }

    private List<Dictionary<string, object?>> JobData()
    {
        var rows = new List<Dictionary<string, object?>>();
        foreach (var (name, departments) in JobRows)
        {
            var jobs = new List<Dictionary<string, object?>>();
            foreach (var id in departments)
            {
                if (!_prototypes.TryIndex<DepartmentPrototype>(id, out var department))
                    continue;

                foreach (var role in department.Roles)
                {
                    if (_prototypes.HasIndex<VgJobPrototype>(role.Id) && _prototypes.TryIndex(role, out var job) &&
                        jobs.All(j => (string?) j["job"] != job.ID))
                    {
                        jobs.Add(new() { ["display_name"] = JobTitle(job), ["job"] = job.ID });
                    }
                }
            }

            rows.Add(new() { ["name"] = name, ["jobs"] = jobs });
        }

        return rows;
    }

    private static string JobTitle(JobPrototype job)
    {
        return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(job.LocalizedName);
    }

    private List<Dictionary<string, object?>> ManifestData(EntityUid uid)
    {
        var result = new List<Dictionary<string, object?>>();
        var station = _station.GetOwningStation(uid);
        if (station == null && _station.GetStations() is { Count: > 0 } stations)
            station = stations[0];
        if (station == null || _manifest.GetCrewManifest(station.Value).entries is not { } entries)
            return result;

        foreach (var entry in entries.Entries)
        {
            result.Add(new() { ["name"] = entry.Name, ["rank"] = entry.JobTitle });
        }

        return result;
    }

    private void OnAction(Entity<VgIdComputerComponent> ent, ref VgNanoActionEvent args)
    {
        if (ent.Comp.PrintingUntil != null || Scan(ent) is not { } scan || Modify(ent) is not { } modify)
            return;

        var target = modify.Item;
        switch (args.Action)
        {
            case "modify":
                Swap(ent, modify, args.Actor);
                break;

            case "scan":
                Swap(ent, scan, args.Actor);
                break;

            case "mode" when args.TryGetString("mode_target", out var mode):
                ent.Comp.Manifest = mode == "1";
                break;

            case "print":
                if (ent.Comp.Manifest || target != null)
                    ent.Comp.PrintingUntil = _timing.CurTime + PrintTime;
                break;

            case "access" when target != null && Authenticated(ent) &&
                               args.TryGetString("access_target", out var level) &&
                               args.TryGetString("allowed", out var allowed):
                // Only the station's levels, as vg13 checks against get_all_accesses().
                if (!_prototypes.Index(Station).Tags.Contains(level))
                    break;

                var tags = _access.TryGetTags(target.Value)?.ToHashSet() ?? new HashSet<ProtoId<AccessLevelPrototype>>();
                tags.Remove(level);
                if (allowed == "0")
                    tags.Add(level);
                _access.TrySetTags(target.Value, tags);
                break;

            case "assign" when target != null && Authenticated(ent) && args.TryGetString("assign_target", out var job):
                Assign(target.Value, job, args.TryGetString("value", out var custom) ? custom : null, args.Actor);
                break;

            case "reg" when target != null && Authenticated(ent) && args.TryGetString("value", out var name):
                name = name.Trim();
                var max = _config.GetCVar(CCVars.MaxNameLength);
                if (name.Length == 0 || name.Any(char.IsControl))
                {
                    var buzz = Loc.GetString("vg-id-computer-buzz", ("machine", ent.Owner));
                    _popup.Visible(ent, buzz, buzz, null);
                    break;
                }

                if (name.Length > max)
                    name = name[..max];
                _idCard.TryChangeFullName(target.Value, name, player: args.Actor);
                UpdateRecord(target.Value, null);
                break;

            case "account" when target != null && Authenticated(ent) && args.TryGetString("value", out var text):
                if (!int.TryParse(text.Trim(), out var number) || _economy.GetAccount(number) is not { } account)
                {
                    _popup.Self(args.Actor, Loc.GetString("vg-id-computer-account-invalid"), null);
                    break;
                }

                if (account.Hidden)
                {
                    _popup.Self(args.Actor, Loc.GetString("vg-id-computer-account-reserved"), null);
                    break;
                }

                EnsureComp<VgIdAccountComponent>(target.Value).AccountNumber = number;
                break;
        }
    }

    // vg13: a click on a slot's link ejects its card into the hand, or takes the card held.
    private void Swap(EntityUid uid, ItemSlot slot, EntityUid user)
    {
        if (slot.Item != null)
            _slots.TryEjectToHands(uid, slot, user);
        else if (TryComp<HandsComponent>(user, out var hands) && _hands.GetActiveItem((user, hands)) is { } held &&
                 HasComp<IdCardComponent>(held))
            _slots.TryInsertFromHand(uid, slot, (user, hands));
    }

    /// <summary>
    ///     vg13 "assign": a job gives its access list and title; "Custom" only changes what the card says.
    /// </summary>
    public void Assign(EntityUid card, string target, string? custom, EntityUid? user = null)
    {
        if (target == "Custom")
        {
            custom = custom?.Trim() ?? string.Empty;
            if (custom.Length == 0 || custom.Any(char.IsControl))
                return;

            if (custom.Length > MaxAssignmentLength)
                custom = custom[..MaxAssignmentLength];
            _idCard.TryChangeJobTitle(card, custom, player: user);
            UpdateRecord(card, null);
            return;
        }

        if (!_prototypes.HasIndex<VgJobPrototype>(target) || !_prototypes.TryIndex<JobPrototype>(target, out var job))
            return;

        _access.SetAccessToJob(card, job, false);
        _idCard.TryChangeJobTitle(card, JobTitle(job), player: user);
        if (_prototypes.TryIndex(job.Icon, out var icon))
            _idCard.TryChangeJobIcon(card, icon, player: user);
        _idCard.TryChangeJobDepartment(card, job);
        UpdateRecord(card, job);
    }

    // vg13 data_core.manifest_modify(): the crew record follows the card.
    private void UpdateRecord(EntityUid card, JobPrototype? job)
    {
        if (!TryComp<IdCardComponent>(card, out var id) ||
            !TryComp<StationRecordKeyStorageComponent>(card, out var storage) || storage.Key is not { } key ||
            !_records.TryGetRecord<GeneralStationRecord>(key, out var record))
            return;

        record.Name = id.FullName ?? record.Name;
        record.JobTitle = id.LocalizedJobTitle ?? record.JobTitle;
        if (job != null)
        {
            record.JobPrototype = job.ID;
            record.JobIcon = job.Icon;
        }

        _records.Synchronize(key);
    }

    private void Print(Entity<VgIdComputerComponent> ent)
    {
        string name, html;
        if (ent.Comp.Manifest)
        {
            name = Loc.GetString("vg-id-computer-manifest-paper");
            html = "<h4>Crew Manifest</h4><br>" + string.Concat(ManifestData(ent)
                .Select(e => $"{VgHtml.Escape((string?) e["name"] ?? "")} - {VgHtml.Escape((string?) e["rank"] ?? "")}<br>"));
        }
        else if (Modify(ent)?.Item is { } target && TryComp<IdCardComponent>(target, out var card))
        {
            var by = CompOrNull<IdCardComponent>(Scan(ent)?.Item)?.FullName;
            name = Loc.GetString("vg-id-computer-report-paper");
            html = "<h4>Access Report</h4>" +
                   $"<u>Prepared By:</u> {VgHtml.Escape(string.IsNullOrEmpty(by) ? "Unknown" : by)}<br>" +
                   $"<u>For:</u> {VgHtml.Escape(string.IsNullOrEmpty(card.FullName) ? "Unregistered" : card.FullName)}<br><hr>" +
                   $"<u>Assignment:</u> {VgHtml.Escape(Rank(card))}<br>" +
                   $"<u>Account Number:</u> #{CompOrNull<VgIdAccountComponent>(target)?.AccountNumber ?? 0}<br><br>" +
                   "<u>Access:</u><br><ul>" +
                   string.Concat((_access.TryGetTags(target) ?? Array.Empty<ProtoId<AccessLevelPrototype>>())
                       .Select(a => $"<li>{VgHtml.Escape(AccessName(a))}</li>")) +
                   "</ul>";
        }
        else
        {
            return;
        }

        var paper = Spawn("Paper", _transform.GetMoverCoordinates(ent));
        _meta.SetEntityName(paper, name);
        _paper.SetContent(paper, VgHtml.ToMarkup(html));
    }
}
