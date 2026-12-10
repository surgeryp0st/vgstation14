using System.Linq;
using Content.Server._VG.Machines;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Research;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Construction;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Research;

/// <summary>
///     vg13 /obj/machinery/r_n_d/fabricator (fabricators.dm, protolathe.dm, circuitprinter.dm): materials in cm3 from
///     sheets, a queue of designs fed by the R&amp;D console, built one after another, faster and cheaper with better
///     parts and higher materials and data theory levels.
/// </summary>
public sealed partial class VgFabricatorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private VgMachinePartsSystem _parts = default!;
    [Dependency] private Content.Server._VG.NanoUI.VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgResearchSystem _research = default!;

    /// <summary>vg13 ANIM_LENGTH: sheets going in.</summary>
    private static readonly TimeSpan SheetAnimation = TimeSpan.FromSeconds(1);

    /// <summary>vg13 fabricator_cooldown (2 deciseconds) between items.</summary>
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(0.2);

    /// <summary>vg13 FAB_MAT_BASEMOD.</summary>
    private const float MaterialBaseMod = 100;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFabricatorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgFabricatorComponent, VgRefreshPartsEvent>(OnRefreshParts);
        SubscribeLocalEvent<VgFabricatorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgFabricatorComponent, MachineDeconstructedEvent>(OnDeconstructed);
        SubscribeLocalEvent<VgFabricatorComponent, ComponentShutdown>((uid, comp, _) => _research.MachineUnlinked(uid, comp.Console));
        SubscribeLocalEvent<VgRdServerComponent, VgRefreshPartsEvent>((uid, comp, _) => _research.RefreshServerParts((uid, comp)));
        InitializeWindow();
    }

    private void OnMapInit(Entity<VgFabricatorComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Files = _research.NewFiles();
        RefreshParts(ent);
        SetState(ent, string.Empty);
    }

    private void OnRefreshParts(Entity<VgFabricatorComponent> ent, ref VgRefreshPartsEvent args)
    {
        RefreshParts(ent);
    }

    /// <summary>The total rating of a machine's parts (vg13 server RefreshParts()).</summary>
    public int PartRatingTotal(EntityUid uid)
    {
        return _parts.Parts(uid).Sum(p => p.Comp.Rating);
    }

    /// <summary>
    ///     vg13 RefreshParts(): the protolathe holds 187500 cm3 more for each matter bin tier above basic; the imprinter
    ///     75000 per matter bin rating.
    /// </summary>
    public void RefreshParts(Entity<VgFabricatorComponent> ent)
    {
        var comp = ent.Comp;
        comp.MaxStorage = comp.Kind == VgFabricatorKind.Imprinter
            ? Math.Max(1, _parts.Sum(ent, VgPartKind.MatterBin)) * comp.BaseStorage
            : comp.BaseStorage + _parts.SumAboveBasic(ent, VgPartKind.MatterBin) * 187500;
        UpdateCoeff(ent);
    }

    /// <summary>
    ///     vg13 update_coeff(): each materials level above 1 saves 4% of the materials and each manipulator tier 8%;
    ///     each data theory level above 1 saves 4% of the time and each micro-laser tier 12%; at least 10% is left.
    ///     The levels are the linked console's, if higher than the machine's own.
    /// </summary>
    public void UpdateCoeff(EntityUid uid)
    {
        if (!TryComp<VgFabricatorComponent>(uid, out var comp))
            return;
        var console = comp.Console is { } c && TryComp<VgRdConsoleComponent>(c, out var consoleComp) ? consoleComp.Files : null;

        var materials = Math.Max(comp.Files.Level("materials"), console?.Level("materials") ?? 0);
        var manipulators = _parts.SumAboveBasic(uid, VgPartKind.Manipulator);
        comp.ResourceCoeff = MathF.Max(MathF.Round(1 - (materials - 1 + manipulators * 2) / 25f, 2), 0.1f);

        var programming = Math.Max(comp.Files.Level("programming"), console?.Level("programming") ?? 0);
        var lasers = _parts.SumAboveBasic(uid, VgPartKind.MicroLaser);
        comp.TimeCoeff = MathF.Max(MathF.Round(1 - (programming - 1 + lasers * 3) / 25f, 2), 0.1f);
    }

    #region Materials

    public int TotalMaterials(VgFabricatorComponent comp) => comp.Materials.Values.Sum();

    private VgResearchMaterialPrototype? MaterialFor(VgFabricatorComponent comp, string stackType)
    {
        foreach (var mat in _proto.EnumeratePrototypes<VgResearchMaterialPrototype>())
        {
            if (mat.Stack?.Id == stackType && (comp.Allowed.Count == 0 || comp.Allowed.Contains(mat.ID)))
                return mat;
        }
        return null;
    }

    /// <summary>vg13 attackby() with sheets: as many as fit go in.</summary>
    private void OnInteractUsing(Entity<VgFabricatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(args.Used, out var stack))
            return;
        var comp = ent.Comp;
        if (MaterialFor(comp, stack.StackTypeId) is not { } mat)
            return;
        args.Handled = true;

        var now = _timing.CurTime;
        if (now < comp.BusyUntil || comp.Building != null)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-rd-machine-busy", ("machine", ent)), null);
            return;
        }
        if (_wires.IsPanelOpen(ent.Owner) || !_power.IsPowered(ent))
            return;
        if (comp.Console == null)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-rd-machine-unlinked", ("machine", ent)), null);
            return;
        }

        var amount = Math.Min(_stack.GetCount((args.Used, stack)), (comp.MaxStorage - TotalMaterials(comp)) / mat.CcPerSheet);
        if (amount <= 0)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-rd-fabricator-full", ("machine", ent)), null);
            return;
        }

        comp.BusyUntil = now + SheetAnimation;
        // vg13: "[base_state]_[sheet name]" over the machine while the sheets go in, where its sprite has one.
        if (mat.Overlay != null && TryComp<VgRdMachineComponent>(ent, out var look))
        {
            _appearance.SetData(ent, VgRdMachineVisuals.Overlay, $"{look.BaseState}_{mat.Overlay}");
            Timer.Spawn(SheetAnimation, () =>
            {
                if (!Deleted(ent))
                    _appearance.SetData(ent, VgRdMachineVisuals.Overlay, string.Empty);
            });
        }

        _stack.ReduceCount((args.Used, stack), amount);
        comp.Materials[mat.ID] = comp.Materials.GetValueOrDefault(mat.ID) + amount * mat.CcPerSheet;
        _vgPopup.Self(args.User, Loc.GetString("vg-rd-fabricator-added", ("amount", amount), ("machine", ent)), null);
        UpdateConsole(ent, comp);
    }

    /// <summary>Materials from something the destructive analyzer took apart (vg13 TransferAll).</summary>
    public void AddMaterials(EntityUid uid, Dictionary<ProtoId<VgResearchMaterialPrototype>, int> materials, int times)
    {
        if (!TryComp<VgFabricatorComponent>(uid, out var comp))
            return;
        foreach (var (mat, amount) in materials)
        {
            comp.Materials[mat] = comp.Materials.GetValueOrDefault(mat) + amount * times;
        }
    }

    /// <summary>vg13 "lathe_ejectsheet": whole sheets of a material come out.</summary>
    public void EjectSheets(EntityUid uid, string material, int sheets)
    {
        if (sheets <= 0 || !TryComp<VgFabricatorComponent>(uid, out var comp)
            || !_proto.TryIndex<VgResearchMaterialPrototype>(material, out var mat) || mat.Stack is not { } stack)
        {
            return;
        }

        var available = comp.Materials.GetValueOrDefault(material) / mat.CcPerSheet;
        var amount = Math.Min(available, sheets);
        if (amount <= 0)
            return;
        comp.Materials[material] -= amount * mat.CcPerSheet;
        _stack.SpawnMultipleAtPosition(stack, amount, Transform(uid).Coordinates);
    }

    /// <summary>vg13 crowbarDestroy(): what's stored comes out as sheets.</summary>
    private void OnDeconstructed(Entity<VgFabricatorComponent> ent, ref MachineDeconstructedEvent args)
    {
        foreach (var mat in ent.Comp.Materials.Keys.ToList())
        {
            EjectSheets(ent, mat, int.MaxValue);
        }
    }

    /// <summary>vg13 "disposeI"/"disposeallI": one reagent, or all, poured away.</summary>
    public void DisposeReagent(EntityUid uid, string? reagent)
    {
        if (Solution(uid) is not { } solution)
            return;
        if (reagent == null)
            _solutions.RemoveAllSolution(solution);
        else
            _solutions.RemoveReagent(solution, reagent, FixedPoint2.MaxValue);
    }

    private Entity<Content.Shared.Chemistry.Components.SolutionComponent>? Solution(EntityUid uid)
    {
        if (!TryComp<VgFabricatorComponent>(uid, out var comp) || comp.Solution is not { } name)
            return null;
        return _solutions.TryGetSolution(uid, name, out var solution) ? solution : null;
    }

    private FixedPoint2 ReagentAmount(EntityUid uid, string reagent)
    {
        return Solution(uid) is { } solution ? solution.Comp.Solution.GetTotalPrototypeQuantity(reagent) : FixedPoint2.Zero;
    }

    /// <summary>vg13 get_resource_cost_w_coeff().</summary>
    public int Cost(VgFabricatorComponent comp, int amount)
    {
        return Math.Max(0, (int) MathF.Round(amount * comp.ResourceCoeff));
    }

    /// <summary>vg13 check_mat(): how many of a design the stored amount of one material or reagent makes.</summary>
    private int CheckMat(EntityUid uid, VgFabricatorComponent comp, int baseCost, string id, bool reagent)
    {
        var cost = Cost(comp, baseCost);
        if (cost <= 0)
            return int.MaxValue;
        var stored = reagent ? (float) ReagentAmount(uid, id) : comp.Materials.GetValueOrDefault(id);
        return (int) (stored / cost);
    }

    /// <summary>How many of a design the fabricator can build from what it holds.</summary>
    public int Buildable(EntityUid uid, VgFabricatorComponent comp, VgDesignPrototype design, int max)
    {
        var upTo = max;
        foreach (var (mat, amount) in design.Materials)
        {
            upTo = Math.Min(upTo, CheckMat(uid, comp, amount, mat, false));
        }
        foreach (var (reagent, amount) in design.Reagents)
        {
            upTo = Math.Min(upTo, CheckMat(uid, comp, amount, reagent, true));
        }
        return upTo;
    }

    /// <summary>vg13 remove_materials(): takes the design's cost, or nothing if anything is short.</summary>
    private bool RemoveMaterials(EntityUid uid, VgFabricatorComponent comp, VgDesignPrototype design)
    {
        if (Buildable(uid, comp, design, 1) < 1)
            return false;
        foreach (var (mat, amount) in design.Materials)
        {
            comp.Materials[mat] = comp.Materials.GetValueOrDefault(mat) - Cost(comp, amount);
        }
        if (Solution(uid) is { } solution)
        {
            foreach (var (reagent, amount) in design.Reagents)
            {
                _solutions.RemoveReagent(solution, reagent, Cost(comp, amount));
            }
        }
        return true;
    }

    /// <summary>vg13 output_part_cost(): "50 Iron | 20 Glass".</summary>
    public string CostText(VgFabricatorComponent comp, VgDesignPrototype design)
    {
        var parts = new List<string>();
        foreach (var (mat, amount) in design.Materials)
        {
            parts.Add($"{Cost(comp, amount)} {(_proto.TryIndex(mat, out var m) ? m.Name : mat.Id)}");
        }
        foreach (var (reagent, amount) in design.Reagents)
        {
            parts.Add($"{Cost(comp, amount)} {(_proto.TryIndex(reagent, out var r) ? r.LocalizedName : reagent.Id)}");
        }
        return string.Join(" | ", parts);
    }

    #endregion

    #region Queue

    /// <summary>vg13 "build"/"imprint": n of a known design onto the queue.</summary>
    public void Enqueue(EntityUid uid, VgResearchData files, string designId, int n)
    {
        if (!TryComp<VgFabricatorComponent>(uid, out var comp) || !files.Designs.Contains(designId)
            || !_proto.TryIndex<VgDesignPrototype>(designId, out var design) || design.Result == null)
        {
            return;
        }

        if (!design.Build.Contains(BuildType(comp.Kind)))
            return;

        n = Math.Clamp(n, 0, VgResearchSystem.MaxQueue - comp.Queue.Count);
        for (var i = 0; i < n; i++)
        {
            comp.Queue.Add(designId);
        }
        // vg13: queuing starts the queue.
        comp.Stopped = false;
    }

    public static VgBuildType BuildType(VgFabricatorKind kind)
    {
        return kind switch
        {
            VgFabricatorKind.Imprinter => VgBuildType.Imprinter,
            VgFabricatorKind.MechFab => VgBuildType.MechFab,
            _ => VgBuildType.Protolathe,
        };
    }

    public void RemoveFromQueue(EntityUid uid, int index)
    {
        if (TryComp<VgFabricatorComponent>(uid, out var comp) && index >= 0 && index < comp.Queue.Count)
            comp.Queue.RemoveAt(index);
    }

    public void ClearQueue(EntityUid uid)
    {
        if (TryComp<VgFabricatorComponent>(uid, out var comp))
            comp.Queue.Clear();
    }

    public void SetStopped(EntityUid uid, bool stopped)
    {
        if (TryComp<VgFabricatorComponent>(uid, out var comp))
            comp.Stopped = stopped;
    }

    /// <summary>vg13 get_construction_time_w_coeff(), in deciseconds: MatTotal / 100 × build_time × time_coeff.</summary>
    public TimeSpan BuildTime(VgFabricatorComponent comp, VgDesignPrototype design)
    {
        var deciseconds = MathF.Round(design.MaterialTotal() / MaterialBaseMod * comp.BuildTime * comp.TimeCoeff);
        return TimeSpan.FromSeconds(deciseconds / 10f);
    }

    /// <summary>vg13 process() and build_part_loop(): one design at a time while the queue runs.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateSyncs();
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgFabricatorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Building is { } building)
            {
                if (now >= comp.BuildEnd)
                    Finish((uid, comp), building);
                continue;
            }

            if (comp.Stopped || now < comp.NextBuild || now < comp.BusyUntil)
                continue;
            if (comp.Queue.Count == 0)
            {
                comp.Stopped = true;
                UpdateConsole(uid, comp);
                continue;
            }
            if (!_power.IsPowered(uid) || _wires.IsPanelOpen(uid))
                continue;

            StartNext((uid, comp));
        }
    }

    /// <summary>vg13 build_part(): takes the materials, then builds for the design's time.</summary>
    private void StartNext(Entity<VgFabricatorComponent> ent)
    {
        var comp = ent.Comp;
        var id = comp.Queue[0];
        comp.Queue.RemoveAt(0);
        if (!StartBuild(ent, id))
        {
            comp.Queue.Add(id);
            comp.Stopped = true;
            UpdateConsole(ent, comp);
        }
    }

    /// <summary>vg13 build_part(): false, with vg13's message, when the materials are short.</summary>
    public bool StartBuild(Entity<VgFabricatorComponent> ent, string id)
    {
        var comp = ent.Comp;
        if (comp.Building != null || !_proto.TryIndex<VgDesignPrototype>(id, out var design) || design.Result == null)
            return false;

        if (!RemoveMaterials(ent, comp, design))
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-no-materials", ("machine", ent)), null, null);
            return false;
        }

        comp.Building = id;
        comp.BuildEnd = _timing.CurTime + BuildTime(comp, design);
        SetState(ent, "_ani");
        UpdateConsole(ent, comp);
        return true;
    }

    private void Finish(Entity<VgFabricatorComponent> ent, string id)
    {
        var comp = ent.Comp;
        comp.Building = null;
        comp.NextBuild = _timing.CurTime + Cooldown;
        SetState(ent, string.Empty);

        if (_proto.TryIndex<VgDesignPrototype>(id, out var design) && design.Result is { } result)
        {
            var item = SpawnAtPosition(result, Transform(ent).Coordinates);
            _vgPopup.Visible(ent, Loc.GetString("vg-rd-fabricator-done", ("machine", ent), ("item", item)), null, null);
        }

        UpdateConsole(ent, comp);
    }

    /// <summary>The machine's state suffix: "" idle, "_ani" building (vg13 icon_state).</summary>
    private void SetState(EntityUid uid, string suffix)
    {
        _appearance.SetData(uid, VgRdMachineVisuals.State, suffix);
    }

    /// <summary>Redraws the windows that show the fabricator: its console's, or its own.</summary>
    private void UpdateConsole(EntityUid uid, VgFabricatorComponent comp)
    {
        if (comp.Console is { } console)
            RaiseLocalEvent(console, new VgRdConsoleRefreshEvent());
        _nano.Update(uid);
    }

    #endregion

    /// <summary>The protolathe or imprinter menus of the R&amp;D console (vg13 attack_hand() PROTOLATHE_*, CIRCUIT_*).</summary>
    public object? ConsoleData(EntityUid uid, VgRdConsoleComponent console, string[] categories, HashSet<string> filtered,
        VgBuildType build, int maxUpTo)
    {
        if (!TryComp<VgFabricatorComponent>(uid, out var comp))
            return null;

        var designs = _research.KnownDesigns(console.Files)
            .Where(d => d.Build.Contains(build) && d.Result != null)
            .ToList();
        var sets = categories.Select(cat => new
            {
                Name = cat,
                Filtered = filtered.Contains(cat),
                Designs = filtered.Contains(cat)
                    ? null
                    : designs.Where(d => (categories.Contains(d.Category) ? d.Category : "Misc") == cat)
                        .Select(d =>
                        {
                            var upTo = Buildable(uid, comp, d, maxUpTo);
                            return new { Id = d.ID, Text = $"{d.Name} ({CostText(comp, d)})", UpTo = upTo };
                        })
                        .ToList(),
            })
            .ToList();

        var materials = _proto.EnumeratePrototypes<VgResearchMaterialPrototype>()
            .Where(m => m.Stack != null && (comp.Allowed.Count == 0 || comp.Allowed.Contains(m.ID)))
            .Select(m =>
            {
                var amount = comp.Materials.GetValueOrDefault(m.ID);
                return new { Id = m.ID, m.Name, Amount = amount, Sheets = amount / m.CcPerSheet };
            })
            .ToList();

        var required = new Dictionary<string, int>();
        var queue = new List<object>();
        for (var i = 0; i < comp.Queue.Count; i++)
        {
            if (!_proto.TryIndex<VgDesignPrototype>(comp.Queue[i], out var queued))
                continue;
            queue.Add(new { Index = i, queued.Name });
            foreach (var (mat, amount) in queued.Materials)
            {
                required[mat] = required.GetValueOrDefault(mat) + (int) (amount * comp.ResourceCoeff);
            }
            foreach (var (reagent, amount) in queued.Reagents)
            {
                required[reagent] = required.GetValueOrDefault(reagent) + (int) (amount * comp.ResourceCoeff);
            }
        }

        var requiredList = required.Select(r =>
            {
                var isMaterial = _proto.TryIndex<VgResearchMaterialPrototype>(r.Key, out var mat);
                var have = isMaterial ? comp.Materials.GetValueOrDefault(r.Key) : (int) ReagentAmount(uid, r.Key);
                var name = isMaterial ? mat!.Name
                    : _proto.TryIndex<Content.Shared.Chemistry.Reagent.ReagentPrototype>(r.Key, out var reagent) ? reagent.LocalizedName : r.Key;
                return new { Name = name, Amount = r.Value, Have = have, Enough = have >= r.Value };
            })
            .ToList();

        object? chemicals = null;
        if (Solution(uid) is { } solution)
        {
            chemicals = solution.Comp.Solution.Contents
                .Select(r => new
                {
                    Id = (string) r.Reagent.Prototype,
                    Name = _proto.TryIndex<Content.Shared.Chemistry.Reagent.ReagentPrototype>(r.Reagent.Prototype, out var reagent)
                        ? reagent.LocalizedName
                        : (string) r.Reagent.Prototype,
                    Volume = r.Quantity.Float(),
                })
                .ToList();
        }

        return new
        {
            Sets = sets,
            AllFiltered = filtered.Count == categories.Length,
            Materials = materials,
            Total = TotalMaterials(comp),
            Volume = Solution(uid) is { } s ? s.Comp.Solution.Volume.Float() : 0,
            Chemicals = chemicals,
            Queue = queue,
            Required = requiredList,
            comp.Stopped,
            Building = comp.Building is { } b && _proto.TryIndex<VgDesignPrototype>(b, out var bd) ? bd.Name : null,
        };
    }
}

/// <summary>Something a console shows changed (a fabricator's queue or materials).</summary>
public sealed class VgRdConsoleRefreshEvent : EntityEventArgs;
