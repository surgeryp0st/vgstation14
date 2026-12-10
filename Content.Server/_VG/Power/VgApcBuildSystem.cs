// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Areas;
using Content.Server._VG.Tools;
using Content.Server._VG.WallMount;
using Content.Server.Construction;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Power.Nodes;
using Content.Server.Stack;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Power;
using Content.Server._VG.DoAfter;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Machines;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.PDA;
using Content.Shared.Storage;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Random;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.NodeContainer;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell.Components;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Power;

/// <summary>
///     vg13's APC built, opened and taken apart (apc.dm attackby(), attack_hand(), terminal.dm make_terminal()): the
///     cover, the power control board, the removable cell and the terminal. SS14's APC does the power: its battery is
///     the cell's charge while a cell is in (a cell's 0.72 J unit is 500 J on the APC), and its input reaches the cable
///     under it only through a terminal.
/// </summary>
public sealed class VgApcBuildSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ApcSystem _apc = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private VgDoAfterSystem _doAfter = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private VgCableCoilSystem _cables = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private NodeGroupSystem _nodes = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private Content.Shared.Storage.EntitySystems.SharedStorageSystem _storage = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    private const string CellContainer = "cell";
    private const string Cable = "Cable";
    /// <summary>J of APC battery to J of cell: 500 J for the APC's unit, 0.72 J for a handheld cell's.</summary>
    private const float CellToApc = 500f / 0.72f;
    private const float CellUnit = 0.72f;
    private static readonly EntProtoId StartCellProto = "VgCell";
    private static readonly EntProtoId Board = "VgCircuitboardPowerControl";
    private static readonly EntProtoId Frame = "VgApcFrame";
    private static readonly EntProtoId TerminalProto = "VgApcTerminal";
    /// <summary>Damage that breaks it (vg13 set_broken() from explosions and the blob); SS14's 50 still wrecks it.</summary>
    private const float BreakDamage = 25f;
    private static readonly SoundSpecifier HitSound = new SoundPathSpecifier("/Audio/_VG/Items/metal_impact.ogg");
    private static readonly SoundSpecifier ZipSound = new SoundPathSpecifier("/Audio/_VG/Items/zip.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgApcBuildComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgApcBuildComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgApcBuildComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<VgApcBuildComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(ConstructionSystem)]);
        SubscribeLocalEvent<VgApcBuildComponent, ActivateInWorldEvent>(OnActivate, before: [typeof(ActivatableUISystem)]);
        SubscribeLocalEvent<VgApcBuildComponent, VgApcCoverLockMessage>(OnCoverLock);
        SubscribeLocalEvent<VgApcBuildComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<VgApcBuildComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgApcFrameComponent, VgMountAttemptEvent>(OnFrameMount);
    }

    private void OnInit(Entity<VgApcBuildComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, CellContainer);
    }

    /// <summary>vg13 init(): a mapped APC has its cell (cell_type units, start_charge of them) and its terminal.</summary>
    private void OnMapInit(Entity<VgApcBuildComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.StartCell > 0 && Cell(ent) == null && TryComp<BatteryComponent>(ent, out var apcBattery))
        {
            var cell = Spawn(StartCellProto, Transform(ent).Coordinates);
            var fraction = apcBattery.MaxCharge > 0 ? _battery.GetCharge((ent.Owner, apcBattery)) / apcBattery.MaxCharge : 0f;
            _battery.SetMaxCharge(cell, ent.Comp.StartCell * CellUnit);
            _battery.SetCharge(cell, ent.Comp.StartCell * CellUnit * fraction);
            _container.Insert(cell, _container.GetContainer(ent, CellContainer));
        }

        if (ent.Comp.StartTerminal && ent.Comp.Terminal == null)
            MakeTerminal(ent);
        Refresh(ent);
    }

    private void OnShutdown(Entity<VgApcBuildComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Terminal is { } terminal && !TerminatingOrDeleted(terminal))
            QueueDel(terminal);
    }

    private EntityUid? Cell(EntityUid apc)
    {
        return _container.TryGetContainer(apc, CellContainer, out var slot) ? slot.ContainedEntities.FirstOrDefault() is { Valid: true } c ? c : null : null;
    }

    /// <summary>
    ///     The APC's battery is its cell's (none: next to nothing, so the area goes dark), its input reaches the cable
    ///     through the terminal only, and the icon shows the open cover.
    /// </summary>
    private void Refresh(Entity<VgApcBuildComponent> ent)
    {
        var uid = ent.Owner;
        if (TryComp<BatteryComponent>(uid, out var battery))
        {
            if (Cell(uid) is { } cell && TryComp<BatteryComponent>(cell, out var cellBattery))
            {
                _battery.SetMaxCharge((uid, battery), cellBattery.MaxCharge * CellToApc);
                _battery.SetCharge((uid, battery), _battery.GetCharge((cell, cellBattery)) * CellToApc);
            }
            else
            {
                _battery.SetMaxCharge((uid, battery), 1f);
                _battery.SetCharge((uid, battery), 0f);
            }
        }

        if (TryComp<NodeContainerComponent>(uid, out var nodes) && nodes.Nodes.TryGetValue("input", out var input)
            && input is CableDeviceNode device && device.Enabled != (ent.Comp.Terminal != null))
        {
            device.Enabled = ent.Comp.Terminal != null;
            _nodes.QueueReflood(input);
        }

        // vg13 update_icon(): open shows apc1/apc2 (apcmaint with the board loose or broken), "-nocover" with the cover
        // knocked off; shut and broken, apc-b.
        var open = Cell(uid) != null ? "apc2" : "apc1";
        var cover = ent.Comp.Cover == 0 ? ent.Comp.Broken ? "apc-b" : ""
            : ent.Comp.Cover == 2 ? open + "-nocover"
            : ent.Comp.Electronics != 2 || ent.Comp.Broken ? "apcmaint"
            : open;
        _appearance.SetData(uid, VgApcVisuals.Cover, cover);
        Dirty(ent);
    }

    /// <summary>The cell leaving the APC takes the APC's charge with it.</summary>
    private void TakeCellCharge(EntityUid apc, EntityUid cell)
    {
        if (TryComp<BatteryComponent>(apc, out var battery) && TryComp<BatteryComponent>(cell, out var cellBattery))
            _battery.SetCharge((cell, cellBattery), Math.Min(cellBattery.MaxCharge, _battery.GetCharge((apc, battery)) / CellToApc));
    }

    private void MakeTerminal(Entity<VgApcBuildComponent> ent)
    {
        var xform = Transform(ent);
        var terminal = Spawn(TerminalProto, xform.Coordinates);
        _transform.SetLocalRotation(terminal, xform.LocalRotation);
        if (!Transform(terminal).Anchored)
            _transform.AnchorEntity(terminal);
        ent.Comp.Terminal = terminal;
    }

    /// <summary>vg13 T.intact: the floor tile is still over the cables.</summary>
    private bool FloorIntact(EntityUid uid)
    {
        return _turf.GetTileRef(Transform(uid).Coordinates) is { } tile && !_turf.GetContentTileDefinition(tile).IsSubFloor;
    }

    private void OnInteractUsing(Entity<VgApcBuildComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = TryUse(ent, args.User, args.Used);
        if (args.Handled && !TerminatingOrDeleted(ent))
            Refresh(ent);
    }

    private bool TryUse(Entity<VgApcBuildComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        var comp = ent.Comp;
        var opened = comp.Cover != 0;

        if (_tool.Is(used, VgToolUseSystem.Crowbar))
        {
            if (opened)
            {
                if (comp.Electronics == 1)
                {
                    if (comp.Terminal != null)
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-apc-disconnect-first"), null);
                        return true;
                    }

                    _tool.Sound(used, user);
                    _vgPopup.Self(user, Loc.GetString("vg-apc-unboard-start"), null);
                    _tool.Use(user, used, uid, 5f,
                        () => Comp<VgApcBuildComponent>(uid) is { Cover: not 0, Electronics: 1, Terminal: null },
                        () =>
                        {
                            var apc = Comp<VgApcBuildComponent>(uid);
                            apc.Electronics = 0;
                            if (apc.Broken)
                            {
                                _tool.Say(user, uid, "vg-apc-unboard-broken");
                            }
                            else
                            {
                                _tool.Say(user, uid, "vg-apc-unboard");
                                Spawn(Board, Transform(uid).Coordinates);
                            }
                            Refresh((uid, apc));
                        });
                    return true;
                }

                if (comp.Cover != 2)
                    comp.Cover = 0;
                return true;
            }

            if (comp.Broken)
                return HitBroken(ent, user, used);
            if (comp.CoverLocked && comp.Electronics == 2)
                _vgPopup.Self(user, Loc.GetString("vg-apc-cover-locked"), null);
            else if (TryComp<WiresPanelComponent>(uid, out var panel) && panel.Open)
                _vgPopup.Self(user, Loc.GetString("vg-apc-unexpose-first"), null);
            else
                comp.Cover = 1;
            return true;
        }

        if (opened && HasComp<PowerCellComponent>(used))
        {
            if (Cell(uid) is { } old)
            {
                TakeCellCharge(uid, old);
                _container.Remove(old, _container.GetContainer(uid, CellContainer));
                _container.Insert(used, _container.GetContainer(uid, CellContainer));
                _hands.PickupOrDrop(user, old);
                _vgPopup.Self(user, Loc.GetString("vg-apc-cell-swap"), null);
                return true;
            }

            if (comp.Electronics != 2)
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-no-connector"), null);
                return true;
            }

            _container.Insert(used, _container.GetContainer(uid, CellContainer));
            _tool.Say(user, uid, "vg-apc-cell-insert");
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Screwdriver))
        {
            if (!opened)
            {
                // SS14's panel exposes the wires when the board is in (VgApcPanelSystem); otherwise there's nothing.
                if (comp.Electronics == 2)
                    return false;
                _vgPopup.Self(user, Loc.GetString("vg-apc-nothing-inside"), null);
                return true;
            }

            if (Cell(uid) != null)
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-close-first"), null);
                return true;
            }

            if (comp.Electronics == 1 && comp.Terminal != null)
            {
                comp.Electronics = 2;
                _tool.Sound(used, user);
                _vgPopup.Self(user, Loc.GetString("vg-apc-screw"), null);
            }
            else if (comp.Electronics == 2)
            {
                comp.Electronics = 1;
                _tool.Sound(used, user);
                _vgPopup.Self(user, Loc.GetString("vg-apc-unscrew"), null);
            }
            else
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-nothing-secure"), null);
            }

            return true;
        }

        // vg13 make_terminal(): ten lengths, standing under it, on bare plating, 10 s.
        if (CompOrNull<StackComponent>(used)?.StackTypeId.Id == Cable && opened && comp.Terminal == null && comp.Electronics != 2)
        {
            if (Comp<StackComponent>(used).Count < 10)
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-more-wires"), null);
                return true;
            }

            if (!SameTile(user, uid))
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-cant-wire", ("target", uid)), null);
                return true;
            }

            if (FloorIntact(uid))
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-plating-first"), null);
                return true;
            }

            _vgPopup.Self(user, Loc.GetString("vg-apc-wire-start", ("target", uid)), null);
            _tool.Sound(ZipSound, uid);
            _tool.Use(user, used, uid, 10f,
                () => Comp<VgApcBuildComponent>(uid) is { Terminal: null, Electronics: not 2 } && !FloorIntact(uid) && SameTile(user, uid),
                () =>
                {
                    if (CableUnder(uid) is { } cable && _cables.Shock(cable, user, 0.5f))
                        return;
                    if (!_stacks.TryUse((used, Comp<StackComponent>(used)), 10))
                        return;
                    var apc = Comp<VgApcBuildComponent>(uid);
                    MakeTerminal((uid, apc));
                    Refresh((uid, apc));
                });
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Wirecutter) && opened && comp.Terminal != null && comp.Electronics != 2)
        {
            if (FloorIntact(uid))
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-floor-first"), null);
                return true;
            }

            _vgPopup.Self(user, Loc.GetString("vg-apc-cut-start"), null);
            _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
            _tool.Use(user, used, uid, 5f,
                () => Comp<VgApcBuildComponent>(uid) is { Cover: not 0, Terminal: not null, Electronics: not 2 } && !FloorIntact(uid),
                () =>
                {
                    if (CableUnder(uid) is { } cable && _cables.Shock(cable, user, 0.5f))
                        return;
                    var apc = Comp<VgApcBuildComponent>(uid);
                    _cables.SpawnCoil(Transform(user).Coordinates, 10, Color.Red);
                    if (apc.Terminal is { } terminal)
                        QueueDel(terminal);
                    apc.Terminal = null;
                    _tool.Say(user, uid, "vg-apc-cut");
                    Refresh((uid, apc));
                });
            return true;
        }

        if (MetaData(used).EntityPrototype?.ID == Board.Id && opened && comp.Electronics == 0)
        {
            if (comp.Broken)
            {
                _vgPopup.Self(user, Loc.GetString("vg-apc-board-damaged"), null);
                return true;
            }

            _vgPopup.Self(user, Loc.GetString("vg-apc-board-start"), null);
            _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
            _tool.Use(user, used, uid, 1f,
                () => Comp<VgApcBuildComponent>(uid) is { Cover: not 0, Electronics: 0, Broken: false },
                () =>
                {
                    var apc = Comp<VgApcBuildComponent>(uid);
                    apc.Electronics = 1;
                    _vgPopup.Self(user, Loc.GetString("vg-apc-board"), null);
                    QueueDel(used);
                    Refresh((uid, apc));
                });
            return true;
        }

        // vg13: the empty frame is cut off the wall, back into its frame item.
        if (_tool.Is(used, VgToolUseSystem.Welder) && opened && comp.Electronics == 0 && comp.Terminal == null)
        {
            if (!_tool.Lit(used, 3))
                return true;
            _vgPopup.Self(user, Loc.GetString("vg-apc-weld-start"), null);
            _tool.Sound(used, user);
            _tool.Use(user, used, uid, 5f,
                () => Comp<VgApcBuildComponent>(uid) is { Cover: not 0, Electronics: 0, Terminal: null },
                () =>
                {
                    var coords = Transform(uid).Coordinates;
                    var apc = Comp<VgApcBuildComponent>(uid);
                    if (apc.Cover == 2 || apc.Broken || _emag.CheckFlag(uid, EmagType.Interaction))
                    {
                        _stacks.SpawnAtPosition(1, "Steel", coords);
                        _tool.Say(user, uid, "vg-apc-weld-broken");
                    }
                    else
                    {
                        Spawn(Frame, coords);
                        _tool.Say(user, uid, "vg-apc-weld");
                    }

                    if (Cell(uid) is { } cell)
                    {
                        TakeCellCharge(uid, cell);
                        _container.Remove(cell, _container.GetContainer(uid, CellContainer), destination: coords);
                    }

                    QueueDel(uid);
                }, fuel: 3);
            return true;
        }

        if (HasComp<IdCardComponent>(used) || HasComp<PdaComponent>(used))
        {
            SwipeId(ent, user);
            return true;
        }

        if (HasComp<EmagComponent>(used) && !_emag.CheckFlag(uid, EmagType.Interaction))
        {
            Emag(ent, user, used);
            return true;
        }

        if (HasComp<VgApcFrameComponent>(used) && opened)
            return Repair(ent, user, used);

        if (TryComp<VgPartReplacerComponent>(used, out var rped))
        {
            ExchangeCell(ent, user, (used, rped));
            return true;
        }

        // vg13: a broken APC's cover comes off to a heavy hit (or a crowbar, above).
        if (comp.Broken && !opened && TryComp<MeleeWeaponComponent>(used, out var melee) && melee.Damage.GetTotal() >= 5
            && TryComp<ItemComponent>(used, out var item) && _item.GetSizePrototype(item.Size).Weight >= _item.GetSizePrototype("Normal").Weight)
            return HitBroken(ent, user, used);

        return false;
    }

    /// <summary>vg13 attackby() on a broken, shut APC: one hit in five knocks the cover off.</summary>
    private bool HitBroken(Entity<VgApcBuildComponent> ent, EntityUid user, EntityUid used)
    {
        _audio.PlayPvs(HitSound, ent);
        if (_random.Prob(0.2f))
        {
            ent.Comp.Cover = 2;
            _vgPopup.Visible(user, Loc.GetString("vg-apc-knock-cover", ("user", user), ("item", used)),
                Loc.GetString("vg-apc-knock-cover-self", ("item", used)), null);
        }
        else
        {
            _vgPopup.Visible(user, Loc.GetString("vg-apc-hit-cover", ("user", user), ("item", used)),
                Loc.GetString("vg-apc-hit-cover-self", ("item", used)), null);
        }

        return true;
    }

    /// <summary>vg13 attackby() with an ID or PDA: an ID with access locks or unlocks the interface.</summary>
    private void SwipeId(Entity<VgApcBuildComponent> ent, EntityUid user)
    {
        var msg = _emag.CheckFlag(ent, EmagType.Interaction) ? "vg-apc-lock-broken"
            : ent.Comp.Cover != 0 ? "vg-apc-close-cover-id"
            : WiresOpen(ent) ? "vg-apc-close-panel"
            : ent.Comp.Broken ? "vg-apc-nothing-happens"
            : null;
        if (msg != null)
        {
            _vgPopup.Self(user, Loc.GetString(msg), null);
            return;
        }

        if (!_access.IsAllowed(user, ent))
        {
            _vgPopup.Self(user, Loc.GetString("vg-apc-access-denied"), null);
            return;
        }

        ent.Comp.Locked = !ent.Comp.Locked;
        _vgPopup.Self(user, Loc.GetString(ent.Comp.Locked ? "vg-apc-locked" : "vg-apc-unlocked"), null);
        _apc.UpdateUIState(ent);
    }

    /// <summary>vg13 attackby() with an emag: 0.6 s, and half the time the lock breaks open for good.</summary>
    private void Emag(Entity<VgApcBuildComponent> ent, EntityUid user, EntityUid emag)
    {
        var msg = ent.Comp.Cover != 0 ? "vg-apc-close-cover-id"
            : WiresOpen(ent) ? "vg-apc-close-panel"
            : ent.Comp.Broken ? "vg-apc-nothing-happens"
            : null;
        if (msg != null)
        {
            _vgPopup.Self(user, Loc.GetString(msg), null);
            return;
        }

        var uid = ent.Owner;
        _doAfter.Start(user, 0.6f, uid, () =>
        {
            if (Comp<VgApcBuildComponent>(uid) is not { Cover: 0, Broken: false } apc || WiresOpen(uid)
                || _emag.CheckFlag(uid, EmagType.Interaction))
                return;
            if (!_random.Prob(0.5f))
            {
                _vgPopup.Self(user, Loc.GetString(apc.Locked ? "vg-apc-emag-fail-unlock" : "vg-apc-emag-fail-lock"), null);
                return;
            }

            if (!_emag.TryEmagEffect(emag, user, uid))
                return;
            apc.Locked = false;
            Refresh((uid, apc));
            _apc.UpdateUIState(uid);
        }, used: emag);
    }

    /// <summary>
    ///     vg13 attackby() with an APC frame on an open APC: an emagged one gets a new front panel at once; a broken one,
    ///     emptied of its board, a new frame in 5 s.
    /// </summary>
    private bool Repair(Entity<VgApcBuildComponent> ent, EntityUid user, EntityUid frame)
    {
        var uid = ent.Owner;
        if (_emag.CheckFlag(uid, EmagType.Interaction))
        {
            RemComp<EmaggedComponent>(uid);
            if (ent.Comp.Cover == 2)
                ent.Comp.Cover = 1;
            _vgPopup.Visible(user, Loc.GetString("vg-apc-replace-panel", ("user", user)), Loc.GetString("vg-apc-replace-panel-self"), null);
            QueueDel(frame);
            return true;
        }

        if (!ent.Comp.Broken)
            return false;
        if (ent.Comp.Electronics != 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-apc-repair-electronics"), null);
            return true;
        }

        _vgPopup.Self(user, Loc.GetString("vg-apc-repair-start"), null);
        _doAfter.Start(user, 5f, uid, () =>
        {
            if (Comp<VgApcBuildComponent>(uid) is not { Broken: true, Electronics: 0, Cover: not 0 } apc || TerminatingOrDeleted(frame))
                return;
            apc.Broken = false;
            if (apc.Cover == 2)
                apc.Cover = 1;
            _damageable.ClearAllDamage(uid);
            _vgPopup.Visible(user, Loc.GetString("vg-apc-repair", ("user", user)), Loc.GetString("vg-apc-repair-self"), null);
            QueueDel(frame);
            Refresh((uid, apc));
        }, used: frame);
        return true;
    }

    /// <summary>
    ///     vg13 exchange_parts(): with the cover open or the wires exposed (or a bluespace RPED), the best better cell in
    ///     the RPED replaces the APC's.
    /// </summary>
    private void ExchangeCell(Entity<VgApcBuildComponent> ent, EntityUid user, Entity<VgPartReplacerComponent> rped)
    {
        var uid = ent.Owner;
        if (!(rped.Comp.Bluespace || WiresOpen(uid) || ent.Comp.Cover != 0) || !TryComp<StorageComponent>(rped, out var storage))
            return;

        var old = Cell(uid);
        var oldMax = old != null && TryComp<BatteryComponent>(old, out var oldBattery) ? oldBattery.MaxCharge : 0f;
        EntityUid? best = null;
        var bestMax = oldMax;
        foreach (var contained in storage.Container.ContainedEntities)
        {
            if (HasComp<PowerCellComponent>(contained) && TryComp<BatteryComponent>(contained, out var battery) && battery.MaxCharge > bestMax)
            {
                best = contained;
                bestMax = battery.MaxCharge;
            }
        }

        if (old == null || best is not { } better)
        {
            _vgPopup.Self(user, Loc.GetString("vg-apc-rped-none"), null);
            return;
        }

        TakeCellCharge(uid, old.Value);
        var slot = _container.GetContainer(uid, CellContainer);
        _container.Remove(old.Value, slot);
        _container.Remove(better, storage.Container);
        _container.Insert(better, slot);
        if (!_storage.Insert(rped, old.Value, out _, user: user, storageComp: storage, playSound: false))
            _transform.SetCoordinates(old.Value, Transform(uid).Coordinates);
        _vgPopup.Self(user, Loc.GetString("vg-apc-rped-replaced", ("old", old.Value), ("new", better)), null);
        _audio.PlayPvs(rped.Comp.Sound, rped);
    }

    private bool WiresOpen(EntityUid uid)
    {
        return TryComp<WiresPanelComponent>(uid, out var panel) && panel.Open;
    }

    /// <summary>vg13 set_broken(): enough damage breaks it, shutting it and its wires and switching it off.</summary>
    private void OnDamaged(Entity<VgApcBuildComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.Broken || _damageable.GetTotalDamage((ent.Owner, args.Damageable)) < BreakDamage || TerminatingOrDeleted(ent))
            return;
        ent.Comp.Broken = true;
        ent.Comp.Cover = 0;
        if (TryComp<WiresPanelComponent>(ent, out var panel) && panel.Open)
            _wires.TogglePanel(ent, panel, false);
        if (TryComp<ApcComponent>(ent, out var apc) && apc.MainBreakerEnabled)
            _apc.ApcToggleBreaker(ent, apc);
        Refresh(ent);
    }

    /// <summary>vg13 examine().</summary>
    private void OnExamined(Entity<VgApcBuildComponent> ent, ref ExaminedEvent args)
    {
        var comp = ent.Comp;
        if (comp.Broken)
        {
            args.PushMarkup(Loc.GetString("vg-apc-examine-broken"));
            return;
        }

        if (comp.Cover == 0)
        {
            args.PushMarkup(Loc.GetString("vg-apc-examine-closed"));
            return;
        }

        var key = comp.Electronics != 0 && comp.Terminal != null ? "vg-apc-examine-open"
            : comp.Terminal != null ? "vg-apc-examine-wires"
            : comp.Electronics != 0 ? "vg-apc-examine-unwired"
            : "vg-apc-examine-empty";
        args.PushMarkup(Loc.GetString(key, ("removed", comp.Cover == 2 ? "removed" : "open"), ("cell", Cell(ent) != null ? "installed" : "missing")));
    }

    private bool SameTile(EntityUid a, EntityUid b)
    {
        var xa = Transform(a);
        var xb = Transform(b);
        return xa.GridUid != null && xa.GridUid == xb.GridUid
            && _turf.GetTileRef(xa.Coordinates)?.GridIndices == _turf.GetTileRef(xb.Coordinates)?.GridIndices;
    }

    private EntityUid? CableUnder(EntityUid uid)
    {
        foreach (var cable in _lookup.GetEntitiesIntersecting(Transform(uid).Coordinates, LookupFlags.Static))
        {
            if (HasComp<VgCableComponent>(cable))
                return cable;
        }

        return null;
    }

    /// <summary>vg13 attack_hand(): with the cover open, a hand takes the cell out (and opens nothing).</summary>
    private void OnActivate(Entity<VgApcBuildComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;
        if (ent.Comp.Cover != 0)
        {
            args.Handled = true;
            if (Cell(ent) is not { } cell)
                return;
            TakeCellCharge(ent, cell);
            _container.Remove(cell, _container.GetContainer(ent, CellContainer));
            _hands.PickupOrDrop(args.User, cell);
            _tool.Say(args.User, ent, "vg-apc-cell-remove");
            Refresh(ent);
            return;
        }

        // vg13: an APC with its board loose does nothing (VgApcPanelSystem keeps its interface shut).
    }

    /// <summary>vg13 Topic() "lock", with the interface unlocked (access).</summary>
    private void OnCoverLock(Entity<VgApcBuildComponent> ent, ref VgApcCoverLockMessage args)
    {
        if (VgApcInterface.Allowed(EntityManager, args.Actor, ent) == false)
        {
            _vgPopup.Self(args.Actor, Loc.GetString("vg-apc-access-denied"), null);
            return;
        }

        ent.Comp.CoverLocked = !ent.Comp.CoverLocked;
        Dirty(ent);
    }

    /// <summary>vg13 apc_frame try_build(): one APC to an area.</summary>
    private void OnFrameMount(Entity<VgApcFrameComponent> ent, ref VgMountAttemptEvent args)
    {
        var area = _areas.GetArea(args.User);
        if (area == null)
            return;
        var query = EntityQueryEnumerator<VgApcBuildComponent>();
        while (query.MoveNext(out var apc, out _))
        {
            if (_areas.GetArea(apc) == area)
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-apc-frame-one-per-area"), null);
                args.Cancelled = true;
                return;
            }
        }
    }
}
