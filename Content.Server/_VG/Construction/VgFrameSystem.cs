// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.DoAfter;
using Content.Server._VG.Machines;
using Content.Server._VG.Tools;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server.Stack;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Construction;

/// <summary>
///     vg13's machine and computer frames (constructable_frame.dm, computer/buildandrepair.dm) and taking machines and
///     computers back to them (machinery.dm crowbarDestroy(), computer.dm togglePanelOpen()). The boards are SS14's
///     <see cref="MachineBoardComponent"/> and <see cref="ComputerBoardComponent"/>: what they build and, for machines,
///     the parts they need. A built machine keeps its board and parts in SS14's machine containers, where
///     <see cref="VgMachinePartsSystem"/> reads them.
/// </summary>
public sealed class VgFrameSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgDoAfterSystem _vgDoAfter = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    private static readonly EntProtoId MachineFrame = "VgMachineFrame";
    private static readonly EntProtoId ComputerFrame = "VgComputerFrame";
    private static readonly EntProtoId Shard = "VgShard";
    private const string Cable = "Cable";
    private const string Glass = "Glass";
    private const string PlasmaGlass = "PlasmaGlass";
    private const string ComputerBoardContainer = "board";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMachineFrameComponent, ComponentInit>(OnMachineFrameInit);
        SubscribeLocalEvent<VgMachineFrameComponent, InteractUsingEvent>(OnMachineFrameInteract, before: [typeof(ConstructionSystem)]);
        SubscribeLocalEvent<VgMachineFrameComponent, ExaminedEvent>(OnMachineFrameExamined);
        SubscribeLocalEvent<VgComputerFrameComponent, ComponentInit>(OnComputerFrameInit);
        SubscribeLocalEvent<VgComputerFrameComponent, InteractUsingEvent>(OnComputerFrameInteract, before: [typeof(ConstructionSystem)]);
        // Before SS14's construction graphs, which would take machines and computers apart their own way.
        SubscribeLocalEvent<MachineComponent, InteractUsingEvent>(OnMachineInteract, before: [typeof(ConstructionSystem)]);
        SubscribeLocalEvent<ComputerComponent, InteractUsingEvent>(OnComputerInteract, before: [typeof(ConstructionSystem)]);
    }

    #region Machine frame

    private void OnMachineFrameInit(Entity<VgMachineFrameComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, MachineFrameComponent.BoardContainerName);
        _container.EnsureContainer<Container>(ent, MachineFrameComponent.PartContainerName);
        UpdateMachineFrame(ent);
    }

    private void UpdateMachineFrame(Entity<VgMachineFrameComponent> ent)
    {
        _appearance.SetData(ent, VgStructureVisuals.State, $"box_{ent.Comp.State - 1}");
    }

    private Container Boards(EntityUid uid) => _container.EnsureContainer<Container>(uid, MachineFrameComponent.BoardContainerName);
    private Container Parts(EntityUid uid) => _container.EnsureContainer<Container>(uid, MachineFrameComponent.PartContainerName);

    private Entity<MachineBoardComponent>? Board(EntityUid frame)
    {
        foreach (var board in Boards(frame).ContainedEntities)
        {
            if (TryComp<MachineBoardComponent>(board, out var comp))
                return (board, comp);
        }

        return null;
    }

    private void OnMachineFrameInteract(Entity<VgMachineFrameComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = TryMachineFrame(ent, args.User, args.Used);
    }

    private bool TryMachineFrame(Entity<VgMachineFrameComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        switch (ent.Comp.State)
        {
            case 1:
                if (TryComp<StackComponent>(used, out var cable) && cable.StackTypeId == Cable)
                {
                    if (cable.Count < ent.Comp.Cables)
                        return true;
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    _vgPopup.Self(user, Loc.GetString("vg-machine-frame-cables-start"), null);
                    _vgDoAfter.Start(user, 2f, uid, () =>
                    {
                        if (!TryComp<VgMachineFrameComponent>(uid, out var frame) || frame.State != 1 ||
                            !TryComp<StackComponent>(used, out var coil) || !_stacks.TryUse((used, coil), frame.Cables))
                            return;
                        _vgPopup.Self(user, Loc.GetString("vg-machine-frame-cables"), null);
                        frame.State = 2;
                        UpdateMachineFrame((uid, frame));
                    }, used: used);
                    return true;
                }

                if (_tool.Is(used, VgToolUseSystem.Wrench))
                {
                    _tool.Sound(used, user);
                    _vgPopup.Self(user, Loc.GetString("vg-machine-frame-dismantle"), null);
                    _stacks.SpawnAtPosition(ent.Comp.SheetAmount, ent.Comp.Sheet, Transform(uid).Coordinates);
                    QueueDel(uid);
                    return true;
                }

                return false;

            case 2:
                if (HasComp<CircuitboardComponent>(used) || HasComp<MachineBoardComponent>(used) || HasComp<ComputerBoardComponent>(used))
                {
                    if (!HasComp<MachineBoardComponent>(used))
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-machine-frame-wrong-board"), null);
                        return true;
                    }

                    if (!_container.Insert(used, Boards(uid)))
                        return true;
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    _vgPopup.Self(user, Loc.GetString("vg-machine-frame-board"), null);
                    ent.Comp.State = 3;
                    UpdateMachineFrame(ent);
                    _vgPopup.Self(user, Description(uid), null);
                    return true;
                }

                if (_tool.Is(used, VgToolUseSystem.Wirecutter))
                {
                    _tool.Sound(used, user);
                    _vgPopup.Self(user, Loc.GetString("vg-machine-frame-uncable"), null);
                    ent.Comp.State = 1;
                    UpdateMachineFrame(ent);
                    _stacks.SpawnAtPosition(ent.Comp.Cables, Cable, Transform(uid).Coordinates);
                    return true;
                }

                return false;

            case 3:
                if (_tool.Is(used, VgToolUseSystem.Crowbar))
                {
                    _tool.Sound(used, user);
                    var hadParts = Parts(uid).ContainedEntities.Count > 0;
                    var coords = Transform(uid).Coordinates;
                    _container.EmptyContainer(Boards(uid), destination: coords);
                    _container.EmptyContainer(Parts(uid), destination: coords);
                    _vgPopup.Self(user, Loc.GetString(hadParts ? "vg-machine-frame-unboard-parts" : "vg-machine-frame-unboard"), null);
                    ent.Comp.State = 2;
                    UpdateMachineFrame(ent);
                    return true;
                }

                if (_tool.Is(used, VgToolUseSystem.Screwdriver))
                {
                    if (Missing(uid).Any(m => m.Amount > 0))
                        return true;
                    _tool.Sound(used, user);
                    FinishMachine(ent);
                    return true;
                }

                if (TryComp<VgPartReplacerComponent>(used, out _) && TryComp<StorageComponent>(used, out var storage))
                {
                    FillFromReplacer(uid, user, used, storage);
                    return true;
                }

                return AddPart(uid, user, used);
        }

        return false;
    }

    /// <summary>One thing the board still needs: what it is, how many more, and which items count.</summary>
    private readonly record struct Need(string Name, int Amount, Func<EntityUid, bool> Fits, string? Stack);

    /// <summary>vg13 req_components less what is in the frame.</summary>
    private List<Need> Missing(EntityUid frame)
    {
        var needs = new List<Need>();
        if (Board(frame) is not { } board)
            return needs;

        var parts = Parts(frame).ContainedEntities.ToList();
        var used = new HashSet<EntityUid>();

        foreach (var (stackType, amount) in board.Comp.StackRequirements)
        {
            var have = parts.Where(p => CompOrNull<StackComponent>(p)?.StackTypeId == stackType)
                .Sum(p => Comp<StackComponent>(p).Count);
            var name = _proto.TryIndex(stackType, out var proto) ? Loc.GetString(proto.Name) : stackType.Id;
            needs.Add(new Need(name, Math.Max(0, amount - have),
                e => CompOrNull<StackComponent>(e)?.StackTypeId == stackType, stackType));
        }

        void Generic(string key, GenericPartInfo info, Func<EntityUid, bool> fits)
        {
            var have = 0;
            foreach (var part in parts)
            {
                if (have >= info.Amount || used.Contains(part) || !fits(part))
                    continue;
                used.Add(part);
                have++;
            }

            var name = info.ExamineName is { } loc ? Loc.GetString(loc)
                : _proto.TryIndex(info.DefaultPrototype, out var proto) ? proto.Name : key;
            needs.Add(new Need(name, info.Amount - have, fits, null));
        }

        foreach (var (tag, info) in board.Comp.TagRequirements)
            Generic(tag.Id, info, e => _tags.HasTag(e, tag));

        foreach (var (compName, info) in board.Comp.ComponentRequirements)
        {
            if (!EntityManager.ComponentFactory.TryGetRegistration(compName, out var reg))
            {
                Log.Error($"{ToPrettyString(board)} needs a {compName}, which is no component.");
                continue;
            }

            Generic(compName, info, e => HasComp(e, reg.Type));
        }

        return needs;
    }

    /// <summary>vg13 update_desc(): "A metal frame mounting the board. Requires 2 matter bin, 1 console screen."</summary>
    private string Description(EntityUid frame)
    {
        if (Board(frame) is not { } board)
            return Loc.GetString("vg-machine-frame-desc");
        var missing = Missing(frame).Where(m => m.Amount > 0).Select(m => $"{m.Amount} {m.Name}").ToList();
        return Loc.GetString("vg-machine-frame-mounting", ("board", board.Owner),
            ("needs", missing.Count == 0 ? Loc.GetString("vg-machine-frame-nothing") : string.Join(", ", missing)));
    }

    private void OnMachineFrameExamined(Entity<VgMachineFrameComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.State == 3)
            args.PushMarkup(Description(ent));
    }

    /// <summary>vg13: a part the board still needs goes in (from a stack, only as many as are needed).</summary>
    private bool AddPart(EntityUid frame, EntityUid user, EntityUid used)
    {
        foreach (var need in Missing(frame))
        {
            if (need.Amount <= 0 || !need.Fits(used))
                continue;

            _tool.Sound(VgToolUseSystem.DeconstructSound, frame);
            if (TryComp<StackComponent>(used, out var stack))
            {
                var take = Math.Min(stack.Count, need.Amount);
                var part = take >= stack.Count ? used : _stacks.Split((used, stack), take, Transform(frame).Coordinates, user);
                if (part is not { } piece)
                    return true;
                _container.Insert(piece, Parts(frame));
            }
            else if (!_container.Insert(used, Parts(frame)))
            {
                return true;
            }

            _vgPopup.Self(user, Description(frame), null);
            return true;
        }

        // vg13 says so for any part or stack that doesn't fit; tools and the rest do what they otherwise do.
        if (!HasComp<VgStockPartComponent>(used) && !HasComp<StackComponent>(used))
            return false;
        _vgPopup.Self(user, Loc.GetString("vg-machine-frame-wrong-part"), null);
        return true;
    }

    /// <summary>vg13: an RPED puts in the parts the board needs, best ones first.</summary>
    private void FillFromReplacer(EntityUid frame, EntityUid user, EntityUid rped, StorageComponent storage)
    {
        var sorted = storage.Container.ContainedEntities
            .OrderByDescending(e => CompOrNull<VgStockPartComponent>(e)?.Rating ?? 0).ToList();
        var applied = false;
        foreach (var part in sorted)
        {
            var need = Missing(frame).FirstOrDefault(n => n.Amount > 0 && n.Stack == null && n.Fits(part));
            if (need.Name == null)
                continue;
            if (!_container.Remove(part, storage.Container) || !_container.Insert(part, Parts(frame)))
                continue;
            _vgPopup.Self(user, Loc.GetString("vg-machine-frame-applied", ("part", part)), null);
            applied = true;
        }

        if (applied && TryComp<VgPartReplacerComponent>(rped, out var replacer))
            _tool.Sound(replacer.Sound, rped);
        _vgPopup.Self(user, Description(frame), null);
    }

    /// <summary>vg13: the board's machine, with this frame's board and parts in place of its own.</summary>
    private void FinishMachine(Entity<VgMachineFrameComponent> ent)
    {
        var uid = ent.Owner;
        if (Board(uid) is not { } board)
        {
            Log.Error($"{ToPrettyString(uid)} finished with no board.");
            return;
        }

        var xform = Transform(uid);
        var machine = Spawn(board.Comp.Prototype, xform.Coordinates);
        _transform.SetLocalRotation(machine, xform.LocalRotation);
        if (!Transform(machine).Anchored)
            _transform.AnchorEntity(machine);
        Swap(machine, MachineFrameComponent.BoardContainerName, Boards(uid));
        Swap(machine, MachineFrameComponent.PartContainerName, Parts(uid));
        QueueDel(uid);
    }

    /// <summary>Empties the new machine's container of what it was made with and moves the frame's things in.</summary>
    private void Swap(EntityUid machine, string id, Container from)
    {
        if (!_container.TryGetContainer(machine, id, out var into))
        {
            // vg13 contain_parts = 0: the machine doesn't keep them.
            foreach (var item in from.ContainedEntities.ToList())
                QueueDel(item);
            return;
        }

        foreach (var old in into.ContainedEntities.ToList())
        {
            _container.Remove(old, into);
            QueueDel(old);
        }

        foreach (var item in from.ContainedEntities.ToList())
        {
            _container.Remove(item, from);
            _container.Insert(item, into);
        }
    }

    #endregion

    #region Computer frame

    private void OnComputerFrameInit(Entity<VgComputerFrameComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, ComputerBoardContainer);
        UpdateComputerFrame(ent);
    }

    private Container ComputerBoards(EntityUid uid) => _container.EnsureContainer<Container>(uid, ComputerBoardContainer);

    private EntityUid? ComputerBoard(EntityUid frame) => ComputerBoards(frame).ContainedEntities.FirstOrDefault() is { Valid: true } b ? b : null;

    private void UpdateComputerFrame(Entity<VgComputerFrameComponent> ent)
    {
        // vg13: an anchored frame shows its board ("1") only once there is one.
        var state = ent.Comp.State == 1 && ComputerBoard(ent) == null ? 0 : ent.Comp.State;
        _appearance.SetData(ent, VgStructureVisuals.State, state.ToString());
    }

    private void SetComputerState(Entity<VgComputerFrameComponent> ent, int state)
    {
        ent.Comp.State = state;
        UpdateComputerFrame(ent);
    }

    private void OnComputerFrameInteract(Entity<VgComputerFrameComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = TryComputerFrame(ent, args.User, args.Used);
    }

    private bool TryComputerFrame(Entity<VgComputerFrameComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        switch (ent.Comp.State)
        {
            case 0:
                if (_tool.Is(used, VgToolUseSystem.Wrench))
                {
                    Wrench(ent, user, used, true);
                    return true;
                }

                if (_tool.Is(used, VgToolUseSystem.Welder))
                {
                    if (!_tool.Lit(used))
                        return true;
                    _vgPopup.Self(user, Loc.GetString("vg-computer-frame-weld-start"), null);
                    _tool.Use(user, used, uid, 1f,
                        () => CompOrNull<VgComputerFrameComponent>(uid)?.State == 0,
                        () =>
                        {
                            _tool.Sound(used, user);
                            _tool.Say(user, uid, "vg-computer-frame-weld");
                            _stacks.SpawnAtPosition(ent.Comp.SheetAmount, ent.Comp.Sheet, Transform(uid).Coordinates);
                            QueueDel(uid);
                        });
                    return true;
                }

                return false;

            case 1:
                if (_tool.Is(used, VgToolUseSystem.Wrench))
                {
                    Wrench(ent, user, used, false);
                    return true;
                }

                if (ComputerBoard(uid) == null &&
                    (HasComp<CircuitboardComponent>(used) || HasComp<MachineBoardComponent>(used) || HasComp<ComputerBoardComponent>(used)))
                {
                    if (!HasComp<ComputerBoardComponent>(used))
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-computer-frame-wrong-board"), null);
                        return true;
                    }

                    if (!_container.Insert(used, ComputerBoards(uid)))
                        return true;
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    _tool.Say(user, uid, "vg-computer-frame-board", ("board", used));
                    UpdateComputerFrame(ent);
                    return true;
                }

                if (ComputerBoard(uid) is { } board)
                {
                    if (_tool.Is(used, VgToolUseSystem.Screwdriver))
                    {
                        _tool.Sound(used, user);
                        _tool.Say(user, uid, "vg-computer-frame-screw");
                        SetComputerState(ent, 2);
                        return true;
                    }

                    if (_tool.Is(used, VgToolUseSystem.Crowbar))
                    {
                        _tool.Sound(used, user);
                        _tool.Say(user, uid, "vg-computer-frame-unboard");
                        _container.Remove(board, ComputerBoards(uid), destination: Transform(uid).Coordinates);
                        SetComputerState(ent, 1);
                        return true;
                    }
                }

                return false;

            case 2:
                if (_tool.Is(used, VgToolUseSystem.Screwdriver))
                {
                    _tool.Sound(used, user);
                    _tool.Say(user, uid, "vg-computer-frame-unscrew");
                    SetComputerState(ent, 1);
                    return true;
                }

                if (TryComp<StackComponent>(used, out var cable) && cable.StackTypeId == Cable)
                {
                    if (cable.Count < 5)
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-computer-frame-need-cable"), null);
                        return true;
                    }

                    _vgPopup.Self(user, Loc.GetString("vg-computer-frame-cable-start"), null);
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    _vgDoAfter.Start(user, 2f, uid, () =>
                    {
                        if (!TryComp<VgComputerFrameComponent>(uid, out var frame) || frame.State != 2 ||
                            !TryComp<StackComponent>(used, out var coil) || !_stacks.TryUse((used, coil), 5))
                            return;
                        _tool.Say(user, uid, "vg-computer-frame-cable");
                        SetComputerState((uid, frame), 3);
                    }, used: used);
                    return true;
                }

                return false;

            case 3:
                if (_tool.Is(used, VgToolUseSystem.Wirecutter))
                {
                    _tool.Sound(used, user);
                    _tool.Say(user, uid, "vg-computer-frame-uncable");
                    _stacks.SpawnAtPosition(5, Cable, Transform(uid).Coordinates);
                    SetComputerState(ent, 2);
                    return true;
                }

                if (TryComp<StackComponent>(used, out var glass) && glass.StackTypeId.Id is Glass or PlasmaGlass)
                {
                    if (glass.Count < 2)
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-computer-frame-need-glass"), null);
                        return true;
                    }

                    _vgPopup.Self(user, Loc.GetString("vg-computer-frame-glass-start"), null);
                    _vgDoAfter.Start(user, 2f, uid, () =>
                    {
                        if (!TryComp<VgComputerFrameComponent>(uid, out var frame) || frame.State != 3 ||
                            !TryComp<StackComponent>(used, out var sheets) || !_stacks.TryUse((used, sheets), 2))
                            return;
                        _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                        frame.PlasmaGlass = sheets.StackTypeId == PlasmaGlass;
                        _tool.Say(user, uid, frame.PlasmaGlass ? "vg-computer-frame-plasma-glass" : "vg-computer-frame-glass");
                        SetComputerState((uid, frame), 4);
                    }, used: used);
                    return true;
                }

                if (HasComp<StackComponent>(used) && CompOrNull<StackComponent>(used)?.StackTypeId.Id is "ReinforcedGlass" or "ReinforcedPlasmaGlass")
                {
                    _vgPopup.Self(user, Loc.GetString("vg-computer-frame-no-rods"), null);
                    return true;
                }

                return false;

            case 4:
                if (_tool.Is(used, VgToolUseSystem.Crowbar))
                {
                    _tool.Sound(used, user);
                    _tool.Say(user, uid, "vg-computer-frame-unglass");
                    _stacks.SpawnAtPosition(2, ent.Comp.PlasmaGlass ? PlasmaGlass : Glass, Transform(uid).Coordinates);
                    ent.Comp.PlasmaGlass = false;
                    SetComputerState(ent, 3);
                    return true;
                }

                if (_tool.Is(used, VgToolUseSystem.Screwdriver))
                {
                    _tool.Sound(used, user);
                    FinishComputer(ent, user);
                    return true;
                }

                return false;
        }

        return false;
    }

    /// <summary>vg13 wrenchAnchor(): 3 s, onto a floor.</summary>
    private void Wrench(Entity<VgComputerFrameComponent> ent, EntityUid user, EntityUid used, bool anchor)
    {
        var uid = ent.Owner;
        if (anchor && !OnFloor(uid))
            return;
        _tool.Sound(used, user);
        _tool.Say(user, uid, anchor ? "vg-computer-frame-anchor-start" : "vg-computer-frame-unanchor-start");
        _tool.Use(user, used, uid, 3f,
            () => CompOrNull<VgComputerFrameComponent>(uid)?.State == (anchor ? 0 : 1),
            () =>
            {
                if (anchor)
                    _transform.AnchorEntity(uid);
                else
                    _transform.Unanchor(uid);
                _tool.Say(user, uid, anchor ? "vg-computer-frame-anchor" : "vg-computer-frame-unanchor");
                SetComputerState((uid, Comp<VgComputerFrameComponent>(uid)), anchor ? 1 : 0);
            });
    }

    private bool OnFloor(EntityUid uid)
    {
        return _turf.GetTileRef(Transform(uid).Coordinates) is { } tile && !tile.Tile.IsEmpty && !_turf.IsSpace(tile);
    }

    private void FinishComputer(Entity<VgComputerFrameComponent> ent, EntityUid user)
    {
        var uid = ent.Owner;
        if (ComputerBoard(uid) is not { } board || !TryComp<ComputerBoardComponent>(board, out var comp))
        {
            Log.Error($"{ToPrettyString(uid)} finished with no computer board.");
            return;
        }

        if (comp.Prototype is not { } prototype)
        {
            // vg13: the board has been soldered away.
            _vgPopup.Self(user, Loc.GetString("vg-computer-frame-nothing"), null);
            return;
        }

        _vgPopup.Self(user, Loc.GetString("vg-computer-frame-connect"), null);
        var xform = Transform(uid);
        var computer = Spawn(prototype, xform.Coordinates);
        _transform.SetLocalRotation(computer, xform.LocalRotation);
        if (!Transform(computer).Anchored)
            _transform.AnchorEntity(computer);
        Swap(computer, ComputerBoardContainer, ComputerBoards(uid));
        QueueDel(uid);
    }

    #endregion

    #region Taking machines and computers apart

    /// <summary>vg13 panel_open: SS14's wires panel where the machine has one, otherwise our own hatch.</summary>
    public bool PanelOpen(EntityUid machine)
    {
        if (TryComp<WiresPanelComponent>(machine, out var wires))
            return wires.Open;
        return CompOrNull<VgMachinePanelComponent>(machine)?.Open ?? false;
    }

    private void OnMachineInteract(Entity<MachineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var uid = ent.Owner;
        var user = args.User;
        var used = args.Used;

        // vg13 togglePanelOpen(); SS14's wires panel opens with its own screwdriver handling.
        if (_tool.Is(used, VgToolUseSystem.Screwdriver) && !HasComp<WiresPanelComponent>(uid))
        {
            var panel = EnsureComp<VgMachinePanelComponent>(uid);
            panel.Open = !panel.Open;
            _tool.Sound(used, user);
            _vgPopup.Self(user, Loc.GetString(panel.Open ? "vg-machine-panel-open" : "vg-machine-panel-close", ("target", uid)), null);
            args.Handled = true;
            return;
        }

        if (!_tool.Is(used, VgToolUseSystem.Crowbar))
            return;

        // vg13: a crowbar does nothing with the hatch shut (and never SS14's graph step).
        args.Handled = true;
        if (!PanelOpen(uid))
            return;

        // vg13 crowbarDestroy(): 4 s, then a wired frame and the board and parts on the floor.
        _tool.Say(user, uid, "vg-machine-pry-start");
        _tool.Use(user, used, uid, 4f, () => PanelOpen(uid), () =>
        {
            _tool.Sound(used, user);
            _tool.Say(user, uid, "vg-machine-pry");
            MachineToFrame(uid);
        });
    }

    /// <summary>vg13 dropFrame() and spillContents(): a wired frame, with everything in the machine on the floor.</summary>
    public EntityUid MachineToFrame(EntityUid machine)
    {
        var xform = Transform(machine);
        var frame = Spawn(MachineFrame, xform.Coordinates);
        _transform.SetLocalRotation(frame, xform.LocalRotation);
        if (!Transform(frame).Anchored)
            _transform.AnchorEntity(frame);
        var comp = Comp<VgMachineFrameComponent>(frame);
        comp.State = 2;
        UpdateMachineFrame((frame, comp));
        Spill(machine, xform);
        QueueDel(machine);
        return frame;
    }

    /// <summary>
    ///     vg13 computer togglePanelOpen(): the frame with the computer's board, its glass in (4), or broken out (3)
    ///     with a shard left on the floor.
    /// </summary>
    public EntityUid ComputerToFrame(EntityUid computer, bool broken)
    {
        var xform = Transform(computer);
        var frame = Spawn(ComputerFrame, xform.Coordinates);
        _transform.SetLocalRotation(frame, xform.LocalRotation);
        _transform.AnchorEntity(frame);
        var comp = Comp<VgComputerFrameComponent>(frame);
        if (_container.TryGetContainer(computer, ComputerBoardContainer, out var held))
        {
            foreach (var board in held.ContainedEntities.ToList())
            {
                _container.Remove(board, held);
                _container.Insert(board, ComputerBoards(frame));
            }
        }

        if (broken)
            Spawn(Shard, xform.Coordinates);
        SetComputerState((frame, comp), broken ? 3 : 4);
        Spill(computer, xform);
        QueueDel(computer);
        return frame;
    }

    /// <summary>vg13 spillContents(): everything in the machine falls out.</summary>
    private void Spill(EntityUid uid, TransformComponent xform)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return;
        foreach (var container in _container.GetAllContainers(uid, manager).ToList())
            _container.EmptyContainer(container, destination: xform.Coordinates);
    }

    private void OnComputerInteract(Entity<ComputerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.Is(args.Used, VgToolUseSystem.Screwdriver))
            return;
        var uid = ent.Owner;
        var user = args.User;
        var used = args.Used;
        if (!_container.TryGetContainer(uid, ComputerBoardContainer, out var boards) || boards.ContainedEntities.Count == 0)
            return; // vg13: no circuit, no disassembly.

        args.Handled = true;
        _tool.Sound(used, user);
        _tool.Say(user, uid, "vg-computer-unscrew-start");
        _vgDoAfter.Start(user, 2f, uid, () =>
        {
            if (!Exists(uid) || !_container.TryGetContainer(uid, ComputerBoardContainer, out var held) ||
                held.ContainedEntities.Count == 0)
                return;
            ComputerToFrame(uid, false);
            _vgPopup.Self(user, Loc.GetString("vg-computer-unscrew"), null);
        }, used: used);
    }

    #endregion
}
