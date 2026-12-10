using System.Linq;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Research;

namespace Content.Server._VG.Research;

/// <summary>
///     vg13's fabricators with a window of their own (fabricators.dm ui_interact() and Topic()): the exosuit fabricator's
///     exofab window, its part sets, queue, materials and sync with the linked console.
/// </summary>
public sealed partial class VgFabricatorSystem
{
    /// <summary>vg13 FAB_MAX_QUEUE.</summary>
    public const int WindowMaxQueue = 20;

    /// <summary>vg13 spawn(30) before sync().</summary>
    private static readonly TimeSpan SyncDelay = TimeSpan.FromSeconds(3);

    private void InitializeWindow()
    {
        SubscribeLocalEvent<VgFabricatorComponent, VgNanoDataEvent>(OnWindowData);
        SubscribeLocalEvent<VgFabricatorComponent, VgNanoActionEvent>(OnWindowAction);
    }

    /// <summary>vg13 convert_designs(): the known designs this fabricator builds, by part set (Misc if not one of its sets).</summary>
    public Dictionary<string, List<VgDesignPrototype>> PartSets(VgFabricatorComponent comp)
    {
        var sets = comp.PartSets.ToDictionary(s => s, _ => new List<VgDesignPrototype>());
        var build = BuildType(comp.Kind);
        foreach (var design in _research.KnownDesigns(comp.Files))
        {
            if (!design.Build.Contains(build) || design.Result == null)
                continue;
            var set = design.Category != null && sets.ContainsKey(design.Category) ? design.Category : "Misc";
            if (!sets.TryGetValue(set, out var list))
                sets[set] = list = new List<VgDesignPrototype>();
            list.Add(design);
        }
        return sets;
    }

    private void OnWindowData(Entity<VgFabricatorComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        var queue = new List<object>();
        for (var i = 0; i < comp.Queue.Count; i++)
        {
            var name = _proto.TryIndex<VgDesignPrototype>(comp.Queue[i], out var d) ? d.Name : comp.Queue[i];
            queue.Add(new Dictionary<string, object?>
            {
                ["name"] = name,
                ["commands"] = new Dictionary<string, object?> { ["remove_from_queue"] = i + 1 },
            });
        }

        var materials = new List<object>();
        foreach (var mat in _proto.EnumeratePrototypes<VgResearchMaterialPrototype>())
        {
            var stored = comp.Materials.GetValueOrDefault(mat.ID);
            if (stored <= 0)
                continue;
            materials.Add(new Dictionary<string, object?>
            {
                ["name"] = mat.Name,
                ["storage"] = stored,
                ["commands"] = new Dictionary<string, object?> { ["eject"] = mat.ID },
            });
        }

        var parts = new Dictionary<string, object?>();
        foreach (var (set, designs) in PartSets(comp))
        {
            var list = new List<object>();
            for (var i = 0; i < designs.Count; i++)
            {
                var key = $"{i + 1}{set}";
                list.Add(new Dictionary<string, object?>
                {
                    ["name"] = designs[i].Name,
                    ["cost"] = CostText(comp, designs[i]),
                    ["time"] = BuildTime(comp, designs[i]).TotalSeconds,
                    ["command1"] = new Dictionary<string, object?> { ["add_to_queue"] = key },
                    ["command2"] = new Dictionary<string, object?> { ["build"] = key },
                });
            }
            parts[set] = list;
        }

        args.Data = new Dictionary<string, object?>
        {
            ["screen"] = comp.Screen,
            ["queue"] = queue,
            ["materials"] = materials,
            ["parts"] = parts,
            ["building"] = comp.Building is { } b && _proto.TryIndex<VgDesignPrototype>(b, out var bd) ? bd.Name : null,
        };
    }

    /// <summary>vg13 getTopicDesign(): "3Ripley" is the third design of the Ripley set.</summary>
    private VgDesignPrototype? TopicDesign(VgFabricatorComponent comp, string key)
    {
        var digits = key.TakeWhile(char.IsDigit).Count();
        if (digits == 0 || !int.TryParse(key[..digits], out var index))
            return null;
        return PartSets(comp).TryGetValue(key[digits..], out var set) && index >= 1 && index <= set.Count ? set[index - 1] : null;
    }

    private void OnWindowAction(Entity<VgFabricatorComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        if (_wires.IsPanelOpen(ent.Owner) || !_power.IsPowered(ent))
            return;

        switch (args.Action)
        {
            case "remove_from_queue" when args.TryGetInt("remove_from_queue", out var index):
                RemoveFromQueue(ent, index - 1);
                break;
            case "eject" when args.TryGetString("eject", out var mat):
                // vg13 asks how many (5 by default, 50 at most).
                var amount = args.TryGetInt("amount", out var n) ? Math.Clamp(n, 0, 50) : 5;
                EjectSheets(ent, mat, amount);
                break;
            case "build" when args.TryGetString("build", out var key):
                if (comp.Stopped && TopicDesign(comp, key) is { } design)
                    StartBuild(ent, design.ID);
                break;
            case "add_to_queue" when args.TryGetString("add_to_queue", out var queueKey):
                if (comp.Queue.Count > WindowMaxQueue)
                {
                    _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-queue-full", ("machine", ent)), null, null);
                    return;
                }
                if (TopicDesign(comp, queueKey) is { } queued)
                    comp.Queue.Add(queued.ID);
                break;
            case "queue_part_set" when args.TryGetString("queue_part_set", out var setName):
                if (comp.Queue.Count > WindowMaxQueue)
                {
                    _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-queue-full", ("machine", ent)), null, null);
                    return;
                }
                if (PartSets(comp).TryGetValue(setName, out var set))
                {
                    comp.Queue.AddRange(set.Select(d => d.ID));
                    _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-set-queued", ("machine", ent),
                        ("set", setName.Replace('_', ' '))), null, null);
                }
                break;
            case "clear_queue":
                comp.Stopped = true;
                comp.Queue.Clear();
                break;
            case "sync":
                comp.Queue.Clear();
                comp.SyncAt = _timing.CurTime + SyncDelay;
                break;
            case "process_queue":
                if (!comp.Stopped)
                    return;
                comp.Stopped = false;
                break;
            case "screen" when args.TryGetInt("screen", out var screen):
                comp.Screen = screen;
                break;
            default:
                return;
        }

        _nano.Update(ent);
    }

    /// <summary>vg13 sync(): the linked console's research, and a note of what improved.</summary>
    private void Sync(Entity<VgFabricatorComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Building != null)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-sync-busy", ("machine", ent)), null, null);
            return;
        }
        if (comp.Console is not { } console || !TryComp<VgRdConsoleComponent>(console, out var rd))
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-sync-unlinked", ("machine", ent)), null, null);
            return;
        }

        var oldMaterials = comp.Files.Level("materials");
        var oldProgramming = comp.Files.Level("programming");
        var oldDesigns = comp.Files.Designs.Count;
        _research.Merge(rd.Files, comp.Files);
        _research.Refresh(comp.Files);

        var improved = new List<string>();
        if (comp.Files.Level("materials") > oldMaterials)
            improved.Add(Loc.GetString("vg-rd-fabricator-sync-efficiency"));
        if (comp.Files.Level("programming") > oldProgramming)
            improved.Add(Loc.GetString("vg-rd-fabricator-sync-routines"));
        if (comp.Files.Designs.Count > oldDesigns || improved.Count > 0)
            _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-synced", ("machine", ent)), null, null);
        if (improved.Count > 0)
            _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-says", ("machine", ent), ("text", string.Join(" ", improved))), null, null);
        UpdateCoeff(ent);
        _nano.Update(ent);
    }

    private void UpdateSyncs()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgFabricatorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.SyncAt is not { } at || now < at)
                continue;
            comp.SyncAt = null;
            Sync((uid, comp));
        }
    }
}
