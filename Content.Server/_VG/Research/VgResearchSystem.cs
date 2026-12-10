using System.Linq;
using Content.Server._VG.Areas;
using Content.Server._VG.NanoUI;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Research;
using Content.Shared.Access.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Research;

/// <summary>
///     vg13's research and development (code/modules/research): research data (research.dm), the R&amp;D console
///     (rdconsole.dm), the destructive analyzer and the research servers. Fabricators are <see cref="VgFabricatorSystem"/>.
/// </summary>
public sealed partial class VgResearchSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private VgFabricatorSystem _fabricators = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 RESEARCH_MAX_Q_LEN.</summary>
    public const int MaxQueue = 100;

    private readonly Dictionary<string, VgOriginTechPrototype?> _originCache = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializeConsole();
        InitializeAnalyzer();
        InitializeServer();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _originCache.Clear());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateConsoles();
        UpdateServers();
    }

    #region Research data (vg13 /datum/research)

    /// <summary>vg13 /datum/research/New(): every tech that isn't hidden at level 1, and what that unlocks.</summary>
    public VgResearchData NewFiles()
    {
        var files = new VgResearchData();
        foreach (var tech in _proto.EnumeratePrototypes<VgTechPrototype>())
        {
            if (!tech.Hidden)
                files.Tech[tech.ID] = 1;
        }
        Refresh(files);
        return files;
    }

    /// <summary>vg13 RefreshResearch(): levels kept between 1 and 20, and every design whose requirements are met.</summary>
    public void Refresh(VgResearchData files)
    {
        foreach (var id in files.Tech.Keys.ToList())
        {
            files.Tech[id] = Math.Clamp(files.Tech[id], 1, 20);
        }

        foreach (var design in _proto.EnumeratePrototypes<VgDesignPrototype>())
        {
            if (HasReqs(files, design))
                files.Designs.Add(design.ID);
        }
    }

    /// <summary>vg13 DesignHasReqs().</summary>
    public bool HasReqs(VgResearchData files, VgDesignPrototype design)
    {
        foreach (var (tech, level) in design.ReqTech)
        {
            if (files.Level(tech) < level)
                return false;
        }
        return true;
    }

    /// <summary>vg13 UpdateTech(): analyzing something of a level at or above what is known raises it.</summary>
    public void UpdateTech(VgResearchData files, string id, int level)
    {
        if (!files.Tech.TryGetValue(id, out var known))
        {
            if (!_proto.HasIndex<VgTechPrototype>(id))
                return;
            known = 1;
        }

        if (known <= level)
            known = Math.Max(known + 1, level - 1);
        files.Tech[id] = known;
    }

    /// <summary>vg13 AddTech2Known() and AddDesign2Known() for everything one holder knows.</summary>
    public void Merge(VgResearchData from, VgResearchData to)
    {
        foreach (var (id, level) in from.Tech)
        {
            if (level > to.Level(id))
                to.Tech[id] = level;
        }

        foreach (var design in from.Designs)
        {
            to.Designs.Add(design);
            if (from.ReliabilityMod.TryGetValue(design, out var mod) && mod > to.ReliabilityMod.GetValueOrDefault(design))
                to.ReliabilityMod[design] = mod;
        }
    }

    /// <summary>The designs a holder knows, sorted as vg13 lists them.</summary>
    public IEnumerable<VgDesignPrototype> KnownDesigns(VgResearchData files)
    {
        var designs = files.Designs
            .Select(id => _proto.TryIndex<VgDesignPrototype>(id, out var d) ? d : null)
            .Where(d => d != null)
            .Select(d => d!);
        return files.AlphabetSort ? designs.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase) : designs.OrderBy(d => d.ID);
    }

    /// <summary>The known techs in vg13's order (research.dm's subtypes), hidden ones last.</summary>
    public IEnumerable<(VgTechPrototype Tech, int Level)> KnownTech(VgResearchData files)
    {
        foreach (var tech in _proto.EnumeratePrototypes<VgTechPrototype>().OrderBy(t => t.Hidden).ThenBy(t => t.ID))
        {
            if (files.Tech.TryGetValue(tech.ID, out var level))
                yield return (tech, level);
        }
    }

    public string TechName(string id)
    {
        return _proto.TryIndex<VgTechPrototype>(id, out var tech) ? tech.Name : id;
    }

    /// <summary>An item's vg13 origin_tech and materials, through its parents (as <see cref="VgClothingSystem.Get"/>).</summary>
    public VgOriginTechPrototype? OriginTech(EntityUid item)
    {
        if (MetaData(item).EntityPrototype is not { } entityProto)
            return null;
        if (_originCache.TryGetValue(entityProto.ID, out var cached))
            return cached;

        VgOriginTechPrototype? found = null;
        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(entityProto.ID, includeSelf: true))
        {
            if (_proto.TryIndex(parent.ID, out found))
                break;
            if (parent.ID.StartsWith(VgClothingSystem.DormantPrefix)
                && _proto.TryIndex(parent.ID[VgClothingSystem.DormantPrefix.Length..], out found))
            {
                break;
            }
        }

        _originCache[entityProto.ID] = found;
        return found;
    }

    #endregion

    /// <summary>vg13 allowed(usr), or the console emagged.</summary>
    private bool Allowed(EntityUid console, EntityUid user, bool emagged)
    {
        return emagged || _access.IsAllowed(user, console);
    }

    private bool Working(EntityUid uid)
    {
        return _power.IsPowered(uid) && !_wires.IsPanelOpen(uid);
    }
}
