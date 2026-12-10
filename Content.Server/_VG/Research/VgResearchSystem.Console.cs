using System.Linq;
using Content.Server.Administration.Managers;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Research;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._VG.Research;

public sealed partial class VgResearchSystem
{
    [Dependency] private IAdminManager _admins = default!;

    /// <summary>vg13 rdconsole part_sets: the protolathe's categories in order.</summary>
    public static readonly string[] LatheCategories =
    {
        "Stock Parts", "Bluespace", "Anomaly", "Data", "Engineering", "Medical", "Surgery", "Mining", "Robotics",
        "Weapons", "Armor", "Misc",
    };

    /// <summary>vg13 circuit_imprinter part_sets.</summary>
    public static readonly string[] ImprinterCategories =
    {
        "Machine Boards", "Console Boards", "Mecha Boards", "Module Boards", "Engineering Boards", "Misc",
    };

    /// <summary>Screens anyone may switch to (vg13: the main menu, research levels and the machines' menus).</summary>
    private static readonly HashSet<string> OpenScreens = new()
    {
        "main", "research", "analyzer", "lathe", "lathe_resources", "lathe_queue", "imprinter", "imprinter_chemicals",
        "imprinter_resources", "imprinter_queue",
    };

    private void InitializeConsole()
    {
        SubscribeLocalEvent<VgRdConsoleComponent, MapInitEvent>(OnConsoleMapInit);
        SubscribeLocalEvent<VgRdConsoleComponent, ComponentShutdown>(OnConsoleShutdown);
        SubscribeLocalEvent<VgRdConsoleComponent, InteractUsingEvent>(OnConsoleInteractUsing);
        SubscribeLocalEvent<VgRdConsoleComponent, GotEmaggedEvent>(OnConsoleEmagged);
        SubscribeLocalEvent<VgRdConsoleComponent, VgNanoDataEvent>(OnConsoleData);
        SubscribeLocalEvent<VgRdConsoleComponent, VgNanoActionEvent>(OnConsoleAction);
        SubscribeLocalEvent<VgRdConsoleComponent, EntRemovedFromContainerMessage>((uid, comp, _) => _nano.Update(uid));
        SubscribeLocalEvent<VgRdConsoleComponent, VgRdConsoleRefreshEvent>((uid, comp, _) => _nano.Update(uid));
    }

    private void OnConsoleMapInit(Entity<VgRdConsoleComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, VgRdConsoleComponent.DiskSlot);
        ent.Comp.Files = NewFiles();
        // vg13 initialize(): link up once the round's machines exist.
        ent.Comp.LinkPending = true;
    }

    private void OnConsoleShutdown(Entity<VgRdConsoleComponent> ent, ref ComponentShutdown args)
    {
        Unlink(ent);
    }

    private void UpdateConsoles()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgRdConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.LinkPending)
            {
                comp.LinkPending = false;
                SyncDevices((uid, comp));
            }

            if (comp.BusyUntil is { } until && now >= until)
            {
                comp.BusyUntil = null;
                comp.BusyScreen = null;
                var done = comp.OnDone;
                comp.OnDone = null;
                if (comp.AfterBusy != null)
                    comp.Screen = comp.AfterBusy;
                comp.AfterBusy = null;
                done?.Invoke();
                _nano.Update(uid);
            }
        }
    }

    /// <summary>Shows "Updating Database...." for a while, then does the work and shows <paramref name="after"/>.</summary>
    private void Busy(Entity<VgRdConsoleComponent> ent, string screen, float seconds, string? after, Action? done)
    {
        ent.Comp.BusyScreen = screen;
        ent.Comp.BusyUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        ent.Comp.AfterBusy = after;
        ent.Comp.OnDone = done;
    }

    #region Linking (vg13 SyncRDevices)

    /// <summary>vg13 SyncRDevices(): links the free R&amp;D machines in the console's area.</summary>
    public void SyncDevices(Entity<VgRdConsoleComponent> ent)
    {
        var area = _areas.GetArea(ent.Owner);
        if (area == null)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-rd-console-sync-failed", ("console", ent)), null, null);
            return;
        }
        var grid = Transform(ent).GridUid;

        bool Candidate(EntityUid machine, EntityUid? console)
        {
            return console == null && Transform(machine).GridUid == grid && _areas.GetArea(machine) == area
                   && !_wires.IsPanelOpen(machine);
        }

        if (ent.Comp.Analyzer == null)
        {
            var analyzers = EntityQueryEnumerator<VgDestructiveAnalyzerComponent>();
            while (analyzers.MoveNext(out var uid, out var analyzer))
            {
                if (!Candidate(uid, analyzer.Console))
                    continue;
                analyzer.Console = ent;
                ent.Comp.Analyzer = uid;
                UpdateLinkVisuals(uid, true);
                break;
            }
        }

        var fabricators = EntityQueryEnumerator<VgFabricatorComponent>();
        while (fabricators.MoveNext(out var uid, out var fab))
        {
            if (!Candidate(uid, fab.Console))
                continue;
            if (fab.Kind == VgFabricatorKind.Protolathe && ent.Comp.Protolathe == null)
                ent.Comp.Protolathe = uid;
            else if (fab.Kind == VgFabricatorKind.Imprinter && ent.Comp.Imprinter == null)
                ent.Comp.Imprinter = uid;
            else if (fab.Kind == VgFabricatorKind.MechFab)
                ent.Comp.Linked.Add(uid);
            else
                continue;
            fab.Console = ent;
            UpdateLinkVisuals(uid, true);
        }

        UpdatedResearch(ent);
    }

    /// <summary>vg13 "disconnect" and Destroy(): the machine forgets the console.</summary>
    public void Disconnect(Entity<VgRdConsoleComponent> ent, string which)
    {
        switch (which)
        {
            case "destroy" when ent.Comp.Analyzer is { } analyzer:
                if (TryComp<VgDestructiveAnalyzerComponent>(analyzer, out var da))
                    da.Console = null;
                UpdateLinkVisuals(analyzer, false);
                ent.Comp.Analyzer = null;
                break;
            case "lathe" when ent.Comp.Protolathe is { } lathe:
                if (TryComp<VgFabricatorComponent>(lathe, out var fab))
                    fab.Console = null;
                UpdateLinkVisuals(lathe, false);
                ent.Comp.Protolathe = null;
                _fabricators.UpdateCoeff(lathe);
                break;
            case "imprinter" when ent.Comp.Imprinter is { } imprinter:
                if (TryComp<VgFabricatorComponent>(imprinter, out var imp))
                    imp.Console = null;
                UpdateLinkVisuals(imprinter, false);
                ent.Comp.Imprinter = null;
                _fabricators.UpdateCoeff(imprinter);
                break;
        }
    }

    private void Unlink(Entity<VgRdConsoleComponent> ent)
    {
        Disconnect(ent, "destroy");
        Disconnect(ent, "lathe");
        Disconnect(ent, "imprinter");
        foreach (var other in ent.Comp.Linked)
        {
            if (TryComp<VgFabricatorComponent>(other, out var fab) && fab.Console == ent.Owner)
                fab.Console = null;
            UpdateLinkVisuals(other, false);
        }
        ent.Comp.Linked.Clear();
    }

    /// <summary>A machine going away or opening its panel drops its console (vg13 togglePanelOpen and Destroy()).</summary>
    public void MachineUnlinked(EntityUid machine, EntityUid? console)
    {
        if (console is not { } c || !TryComp<VgRdConsoleComponent>(c, out var comp))
            return;
        if (comp.Analyzer == machine)
            Disconnect((c, comp), "destroy");
        if (comp.Protolathe == machine)
            Disconnect((c, comp), "lathe");
        if (comp.Imprinter == machine)
            Disconnect((c, comp), "imprinter");
        comp.Linked.Remove(machine);
        _nano.Update(c);
    }

    public void UpdateLinkVisuals(EntityUid machine, bool linked)
    {
        _appearance.SetData(machine, VgRdMachineVisuals.Linked, linked);
    }

    /// <summary>vg13 updated_research(): the linked fabricators work out their coefficients again.</summary>
    private void UpdatedResearch(Entity<VgRdConsoleComponent> ent)
    {
        if (ent.Comp.Protolathe is { } lathe)
            _fabricators.UpdateCoeff(lathe);
        if (ent.Comp.Imprinter is { } imprinter)
            _fabricators.UpdateCoeff(imprinter);
    }

    #endregion

    #region Disks and emag

    private void OnConsoleInteractUsing(Entity<VgRdConsoleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var tech = HasComp<VgTechDiskComponent>(args.Used);
        var design = HasComp<VgDesignDiskComponent>(args.Used);
        if (!tech && !design)
            return;
        args.Handled = true;

        var slot = _container.EnsureContainer<ContainerSlot>(ent, VgRdConsoleComponent.DiskSlot);
        if (slot.ContainedEntity != null)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-rd-console-disk-loaded"), null);
            return;
        }

        if (!_container.Insert(args.Used, slot))
            return;
        _vgPopup.Self(args.User, Loc.GetString("vg-rd-console-disk-added"), null);
        _nano.Update(ent);
    }

    private void OnConsoleEmagged(Entity<VgRdConsoleComponent> ent, ref GotEmaggedEvent args)
    {
        if (args.Type != EmagType.Interaction || ent.Comp.Emagged)
            return;
        args.Handled = true;
        ent.Comp.Emagged = true;
        _vgPopup.Self(args.UserUid, Loc.GetString("vg-rd-console-emagged"), null);
    }

    private EntityUid? Disk(EntityUid console)
    {
        return _container.TryGetContainer(console, VgRdConsoleComponent.DiskSlot, out var c) && c.ContainedEntities.Count > 0
            ? c.ContainedEntities[0]
            : null;
    }

    #endregion

    #region Actions (vg13 Topic())

    private void OnConsoleAction(Entity<VgRdConsoleComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        var user = args.Actor;
        if (!Working(ent) || comp.BusyUntil != null)
            return;

        var allowed = Allowed(ent, user, comp.Emagged);

        if (args.Action == "sync")
        {
            Sync(ent, user);
            _nano.Update(ent);
            return;
        }

        if (comp.Screen == "locked" && args.Action != "unlock" && !allowed)
        {
            _vgPopup.Self(user, Loc.GetString("vg-rd-console-unauthorized"), null);
            return;
        }

        var disk = Disk(ent);
        switch (args.Action)
        {
            case "menu" when args.TryGetString("screen", out var screen):
                if (OpenScreens.Contains(screen) || allowed)
                    comp.Screen = screen;
                else
                    _vgPopup.Self(user, Loc.GetString("vg-rd-console-unauthorized"), null);
                break;
            case "lock":
            case "unlock":
                if (allowed)
                    comp.Screen = args.Action == "lock" ? "locked" : "settings";
                else
                    _vgPopup.Self(user, Loc.GetString("vg-rd-console-unauthorized"), null);
                break;
            case "togglesync":
                comp.Sync = !comp.Sync;
                break;
            case "updt_tech" when TryComp<VgTechDiskComponent>(disk, out var techDisk) && techDisk.Tech is { } stored:
                var storedLevel = techDisk.Level;
                Busy(ent, "update", 5, "disk_tech", () =>
                {
                    if (storedLevel > comp.Files.Level(stored))
                        comp.Files.Tech[stored] = storedLevel;
                    Refresh(comp.Files);
                    UpdatedResearch(ent);
                });
                break;
            case "clear_tech" when TryComp<VgTechDiskComponent>(disk, out var clearTech):
                clearTech.Tech = null;
                clearTech.Level = 0;
                break;
            case "copy_tech" when TryComp<VgTechDiskComponent>(disk, out var copyTech) && args.TryGetString("id", out var techId)
                                   && comp.Files.Tech.TryGetValue(techId, out var level):
                copyTech.Tech = techId;
                copyTech.Level = level;
                comp.Screen = "disk_tech";
                break;
            case "updt_design" when TryComp<VgDesignDiskComponent>(disk, out var designDisk) && designDisk.Design is { } storedDesign:
                Busy(ent, "update", 5, "disk_design", () => comp.Files.Designs.Add(storedDesign));
                break;
            case "clear_design" when TryComp<VgDesignDiskComponent>(disk, out var clearDesign):
                clearDesign.Design = null;
                break;
            case "copy_design" when TryComp<VgDesignDiskComponent>(disk, out var copyDesign) && args.TryGetString("id", out var designId)
                                     && comp.Files.Designs.Contains(designId):
                copyDesign.Design = designId;
                comp.Screen = "disk_design";
                break;
            case "eject_disk" when disk != null:
                _container.TryRemoveFromContainer(disk.Value);
                comp.Screen = "main";
                break;
            case "eject_item":
                EjectAnalyzerItem(comp.Analyzer, user);
                break;
            case "deconstruct":
                Deconstruct(ent, user);
                break;
            case "build" when args.TryGetString("id", out var build) && args.TryGetInt("n", out var n):
                if (comp.Protolathe is { } lathe)
                    _fabricators.Enqueue(lathe, comp.Files, build, n);
                break;
            case "imprint" when args.TryGetString("id", out var imprint) && args.TryGetInt("n", out var count):
                if (comp.Imprinter is { } imprinter)
                    _fabricators.Enqueue(imprinter, comp.Files, imprint, count);
                break;
            case "removeQItem" when args.TryGetInt("i", out var index):
                if (Device(comp, args) is { } removeFrom)
                    _fabricators.RemoveFromQueue(removeFrom, index);
                break;
            case "clearQ":
                if (Device(comp, args) is { } clearFrom)
                    _fabricators.ClearQueue(clearFrom);
                break;
            case "setStopped" when args.TryGetInt("value", out var stopped):
                if (Device(comp, args) is { } device)
                    _fabricators.SetStopped(device, stopped == 1);
                break;
            case "ejectsheet" when args.TryGetString("mat", out var mat) && args.TryGetInt("amount", out var sheets):
                if (!allowed)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-rd-console-unauthorized"), null);
                    return;
                }
                if (Device(comp, args) is { } ejectFrom)
                    _fabricators.EjectSheets(ejectFrom, mat, sheets);
                break;
            case "dispose" when args.TryGetString("reagent", out var reagent):
                if (!allowed)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-rd-console-unauthorized"), null);
                    return;
                }
                if (comp.Imprinter is { } disposeFrom)
                    _fabricators.DisposeReagent(disposeFrom, reagent);
                break;
            case "disposeall":
                if (!allowed)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-rd-console-unauthorized"), null);
                    return;
                }
                if (comp.Imprinter is { } disposeAll)
                    _fabricators.DisposeReagent(disposeAll, null);
                break;
            case "find_device":
                Busy(ent, "update", 2, "linkage", () => SyncDevices(ent));
                break;
            case "disconnect" when args.TryGetString("which", out var which):
                Disconnect(ent, which);
                break;
            case "reset":
                Busy(ent, "update", 2, "settings", () =>
                {
                    var alpha = comp.Files.AlphabetSort;
                    comp.Files = NewFiles();
                    comp.Files.AlphabetSort = alpha;
                    UpdatedResearch(ent);
                });
                break;
            case "alphatoggle":
                Busy(ent, "update", 2, "settings", () => comp.Files.AlphabetSort = !comp.Files.AlphabetSort);
                break;
            case "toggleCategory" when args.TryGetString("cat", out var cat) && args.TryGetString("machine", out var machine):
                var filter = machine == "imprinter" ? comp.FilteredImprinter : comp.FilteredLathe;
                if (!filter.Remove(cat))
                    filter.Add(cat);
                break;
            case "toggleAllCategories" when args.TryGetString("machine", out var allMachine):
                var all = allMachine == "imprinter" ? comp.FilteredImprinter : comp.FilteredLathe;
                var cats = allMachine == "imprinter" ? ImprinterCategories : LatheCategories;
                if (all.Count == cats.Length)
                    all.Clear();
                else
                    all.UnionWith(cats);
                break;
            case "hax" when TryComp<ActorComponent>(user, out var actor) && _admins.IsAdmin(actor.PlayerSession):
                Busy(ent, "update", 5, "main", () =>
                {
                    foreach (var tech in _proto.EnumeratePrototypes<VgTechPrototype>())
                    {
                        if (comp.Files.Tech.TryGetValue(tech.ID, out var known) && known < tech.MaxLevel)
                            comp.Files.Tech[tech.ID] = tech.MaxLevel;
                    }
                    Refresh(comp.Files);
                    UpdatedResearch(ent);
                });
                break;
            default:
                return;
        }

        _nano.Update(ent);
    }

    private static EntityUid? Device(VgRdConsoleComponent comp, VgNanoActionEvent args)
    {
        return args.TryGetString("device", out var device) && device == "imprinter" ? comp.Imprinter : comp.Protolathe;
    }

    /// <summary>
    ///     vg13 "sync": uploads to every server that takes this console's uploads (and CentCom's), downloads from those
    ///     it may download from, and heats each server it worked with.
    /// </summary>
    public void Sync(Entity<VgRdConsoleComponent> ent, EntityUid? user = null)
    {
        var comp = ent.Comp;
        if (!comp.Sync)
        {
            if (user != null)
                _vgPopup.Self(user.Value, Loc.GetString("vg-rd-console-sync-off"), null);
            return;
        }

        Busy(ent, "update", 3, "settings", () =>
        {
            var servers = EntityQueryEnumerator<VgRdServerComponent>();
            while (servers.MoveNext(out var uid, out var server))
            {
                if (server.Disabled)
                    continue;
                var processed = false;
                if (server.Upload.Contains(comp.ConsoleId) || server.Centcom)
                {
                    Merge(comp.Files, server.Files);
                    Refresh(server.Files);
                    processed = true;
                }

                if (server.Download.Contains(comp.ConsoleId) && !server.Centcom)
                {
                    Merge(server.Files, comp.Files);
                    Refresh(comp.Files);
                    processed = true;
                }

                if (processed && !server.Centcom)
                    ProduceHeat(uid, server, 100);
            }
            UpdatedResearch(ent);
        });
    }

    #endregion

    #region Window (vg13 attack_hand())

    private void OnConsoleData(Entity<VgRdConsoleComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        Refresh(comp.Files);

        // vg13: a machine's screens fall back when it's unlinked or empty.
        var screen = comp.Screen;
        if (screen.StartsWith("analyzer") || screen == "da_unlinked")
            screen = comp.Analyzer == null ? "da_unlinked" : "analyzer";
        if (screen.StartsWith("lathe") && comp.Protolathe == null)
            screen = "lathe_unlinked";
        if (screen.StartsWith("imprinter") && comp.Imprinter == null)
            screen = "imprinter_unlinked";
        var disk = Disk(ent);
        if (screen.StartsWith("disk_tech") && !HasComp<VgTechDiskComponent>(disk))
            screen = "main";
        if (screen.StartsWith("disk_design") && !HasComp<VgDesignDiskComponent>(disk))
            screen = "main";
        comp.Screen = screen;

        var data = new Dictionary<string, object?>
        {
            ["screen"] = comp.BusyScreen ?? screen,
            ["sync"] = comp.Sync,
            ["alphabetical"] = comp.Files.AlphabetSort,
            ["hasTechDisk"] = HasComp<VgTechDiskComponent>(disk),
            ["hasDesignDisk"] = HasComp<VgDesignDiskComponent>(disk),
            ["hasAnalyzer"] = comp.Analyzer != null,
            ["hasLathe"] = comp.Protolathe != null,
            ["hasImprinter"] = comp.Imprinter != null,
            ["admin"] = TryComp<ActorComponent>(args.Actor, out var actor) && _admins.IsAdmin(actor.PlayerSession),
        };

        switch (screen)
        {
            case "research":
            case "disk_tech_download":
                data["techs"] = KnownTech(comp.Files)
                    .Select(t => new { Id = t.Tech.ID, t.Tech.Name, Desc = t.Tech.Description, t.Level })
                    .ToList();
                break;
            case "disk_tech" when TryComp<VgTechDiskComponent>(disk, out var techDisk):
                data["disk"] = techDisk.Tech is { } stored && _proto.TryIndex(stored, out var techProto)
                    ? new { techProto.Name, techDisk.Level, Desc = techProto.Description }
                    : null;
                break;
            case "disk_design" when TryComp<VgDesignDiskComponent>(disk, out var designDisk):
                if (designDisk.Design is { } design && _proto.TryIndex(design, out var designProto))
                {
                    var lathe = designProto.Build.Contains(VgBuildType.Imprinter) ? "Circuit Imprinter"
                        : designProto.Build.Contains(VgBuildType.Protolathe) ? "Proto-lathe"
                        : designProto.Build.Contains(VgBuildType.Autolathe) ? "Auto-lathe" : "";
                    data["disk"] = new
                    {
                        designProto.Name,
                        Reliability = Math.Clamp(designProto.ReliabilityBase + _random.Next(-15, 16), 0, 100),
                        Lathe = lathe,
                        Materials = designProto.Materials.Select(m => $"{m.Key} x {m.Value}")
                            .Concat(designProto.Reagents.Select(r => $"{r.Key} x {r.Value}")).ToList(),
                    };
                }
                else
                {
                    data["disk"] = null;
                }
                break;
            case "disk_design_download":
                data["designs"] = KnownDesigns(comp.Files).Select(d => new { Id = d.ID, d.Name }).ToList();
                break;
            case "linkage":
                data["linked"] = new
                {
                    Analyzer = comp.Analyzer != null,
                    Lathe = comp.Protolathe != null,
                    Imprinter = comp.Imprinter != null,
                };
                break;
            case "analyzer":
                data["item"] = AnalyzerData(comp);
                break;
            case "lathe":
            case "lathe_resources":
            case "lathe_queue":
                if (comp.Protolathe is { } protolathe)
                    data["fab"] = _fabricators.ConsoleData(protolathe, comp, LatheCategories, comp.FilteredLathe, VgBuildType.Protolathe, 20);
                break;
            case "imprinter":
            case "imprinter_resources":
            case "imprinter_queue":
            case "imprinter_chemicals":
                if (comp.Imprinter is { } imp)
                    data["fab"] = _fabricators.ConsoleData(imp, comp, ImprinterCategories, comp.FilteredImprinter, VgBuildType.Imprinter, 10);
                break;
        }

        args.Data = data;
    }

    #endregion
}
