// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Tools;
using Content.Server.Construction;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Doors;
using Content.Shared._VG.Popups;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Content.Shared.Prying.Systems;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Doors;

/// <summary>
///     vg13's airlock assemblies (door_assembly.dm) and taking an airlock back to one (airlock.dm revert()): a crowbar
///     on a welded, unpowered, unbolted airlock with its panel open. The access electronics are SS14's door
///     electronics, whose access reader the airlock reads through its "board" container.
/// </summary>
public sealed class VgAirlockAssemblySystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PowerReceiverSystem _receiver = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;
    [Dependency] private WeldableSystem _weld = default!;

    private const string Board = "board";
    private const string Cable = "Cable";
    private const string Steel = "Steel";
    private const string ReinforcedGlass = "ReinforcedGlass";
    private const string GlassPlating = "glass";
    private const float Time = 4f;
    private static readonly ProtoId<TagPrototype> Electronics = "DoorElectronics";
    private static readonly EntProtoId PlainAssembly = "VgAirlockAssembly";
    private static readonly SoundSpecifier CrowbarSound = new SoundPathSpecifier("/Audio/_VG/Items/crowbar.ogg");
    private static readonly SoundSpecifier Welder2Sound = new SoundPathSpecifier("/Audio/_VG/Items/welder2.ogg");

    /// <summary>Each airlock's assembly and plating, from the assembly prototypes (vg13 assembly_type).</summary>
    private readonly Dictionary<string, (EntProtoId Assembly, string? Plating)> _reverts = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAirlockAssemblyComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgAirlockAssemblyComponent, InteractUsingEvent>(OnInteract,
            before: [typeof(PryingSystem), typeof(ConstructionSystem)]);
        // Before SS14's prying and construction graph, which would take the airlock apart their own way.
        SubscribeLocalEvent<VgAirlockComponent, InteractUsingEvent>(OnAirlockInteract,
            before: [typeof(PryingSystem), typeof(ConstructionSystem)]);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _reverts.Clear());
    }

    private void OnInit(Entity<VgAirlockAssemblyComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, Board);
        Update(ent);
    }

    private EntityUid? ElectronicsIn(EntityUid uid)
    {
        return _container.TryGetContainer(uid, Board, out var board) ? board.ContainedEntities.FirstOrDefault() is { Valid: true } e ? e : null : null;
    }

    /// <summary>vg13 update_state(): door_as_[g][base][state], and "Secured/Wired/Near Finished [Window] X Assembly".</summary>
    private void Update(Entity<VgAirlockAssemblyComponent> ent)
    {
        var comp = ent.Comp;
        var mineral = comp.Plating is { } p && p != GlassPlating && comp.Minerals.TryGetValue(p, out var m) ? m : null;
        var glass = comp.Plating == GlassPlating;
        _appearance.SetData(ent, VgStructureVisuals.State,
            $"door_as_{(glass ? "g" : "")}{(mineral != null ? mineral.Icon : comp.Icon)}{comp.State}");

        var stage = comp.State switch
        {
            0 when Transform(ent).Anchored => "secured",
            1 => "wired",
            2 => "near-finished",
            _ => "none",
        };
        var baseName = mineral != null ? Loc.GetString("vg-airlock-assembly-mineral", ("mineral", mineral.Icon)) : comp.BaseName;
        _meta.SetEntityName(ent, Loc.GetString("vg-airlock-assembly-name", ("stage", stage), ("glass", glass ? "true" : "false"), ("base", baseName)));
    }

    private void OnInteract(Entity<VgAirlockAssemblyComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = TryAssembly(ent, args.User, args.Used);
        if (args.Handled && !TerminatingOrDeleted(ent))
            Update(ent);
    }

    private bool TryAssembly(Entity<VgAirlockAssemblyComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        var comp = ent.Comp;
        var anchored = Transform(uid).Anchored;

        // vg13: a welder takes the plating off first, then takes a loose assembly to metal.
        if (_tool.Is(used, VgToolUseSystem.Welder) && (comp.Plating != null || !anchored))
        {
            if (!_tool.Lit(used))
                return true;
            var plating = comp.Plating;
            var mineral = plating != null && plating != GlassPlating && comp.Minerals.TryGetValue(plating, out var m) ? m.Icon : null;
            _tool.Sound(Welder2Sound, uid);
            if (plating == null)
                _tool.Say(user, uid, "vg-airlock-assembly-weld-start");
            else if (plating == GlassPlating)
                _tool.Say(user, uid, "vg-airlock-assembly-unglass-start");
            else
                _tool.Say(user, uid, "vg-airlock-assembly-unplate-start", ("mineral", mineral ?? plating));

            _tool.Use(user, used, uid, Time,
                () => CompOrNull<VgAirlockAssemblyComponent>(uid)?.Plating == plating && (plating != null || !Transform(uid).Anchored),
                () =>
                {
                    var coords = Transform(uid).Coordinates;
                    var assembly = Comp<VgAirlockAssemblyComponent>(uid);
                    if (plating == null)
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-airlock-assembly-weld"), null);
                        _stacks.SpawnAtPosition(4, Steel, coords);
                        QueueDel(uid);
                        return;
                    }

                    if (plating == GlassPlating)
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-airlock-assembly-unglass"), null);
                        _stacks.SpawnAtPosition(1, ReinforcedGlass, coords);
                    }
                    else
                    {
                        _vgPopup.Self(user, Loc.GetString("vg-airlock-assembly-unplate", ("mineral", mineral ?? plating)), null);
                        _stacks.SpawnAtPosition(2, plating, coords);
                    }

                    assembly.Plating = null;
                    Update((uid, assembly));
                }, fuel: 1);
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Wrench) && comp.State == 0)
        {
            _tool.Sound(used, user);
            _tool.Say(user, uid, anchored ? "vg-airlock-assembly-unanchor-start" : "vg-airlock-assembly-anchor-start");
            _tool.Use(user, used, uid, Time,
                () => CompOrNull<VgAirlockAssemblyComponent>(uid)?.State == 0 && Transform(uid).Anchored == anchored,
                () =>
                {
                    if (anchored)
                        _transform.Unanchor(uid);
                    else
                        _transform.AnchorEntity(uid);
                    _vgPopup.Self(user, Loc.GetString(anchored ? "vg-airlock-assembly-unanchor" : "vg-airlock-assembly-anchor"), null);
                    Update((uid, Comp<VgAirlockAssemblyComponent>(uid)));
                });
            return true;
        }

        if (CompOrNull<StackComponent>(used)?.StackTypeId.Id == Cable && comp.State == 0 && anchored)
        {
            _tool.Say(user, uid, "vg-airlock-assembly-wire-start");
            _tool.Use(user, used, uid, Time,
                () => CompOrNull<VgAirlockAssemblyComponent>(uid)?.State == 0 && Transform(uid).Anchored,
                () =>
                {
                    if (!_stacks.TryUse((used, Comp<StackComponent>(used)), 1))
                        return;
                    var assembly = Comp<VgAirlockAssemblyComponent>(uid);
                    assembly.State = 1;
                    _vgPopup.Self(user, Loc.GetString("vg-airlock-assembly-wire"), null);
                    Update((uid, assembly));
                });
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Wirecutter) && comp.State == 1)
        {
            _tool.Sound(used, user);
            _tool.Say(user, uid, "vg-airlock-assembly-unwire-start");
            _tool.Use(user, used, uid, Time,
                () => CompOrNull<VgAirlockAssemblyComponent>(uid)?.State == 1,
                () =>
                {
                    var assembly = Comp<VgAirlockAssemblyComponent>(uid);
                    assembly.State = 0;
                    _stacks.SpawnAtPosition(1, Cable, Transform(uid).Coordinates);
                    _vgPopup.Self(user, Loc.GetString("vg-airlock-assembly-unwire"), null);
                    Update((uid, assembly));
                });
            return true;
        }

        if (_tags.HasTag(used, Electronics) && comp.State == 1)
        {
            if (!_container.Insert(used, _container.EnsureContainer<Container>(uid, Board)))
                return true;
            _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
            _tool.Say(user, uid, "vg-airlock-assembly-electronics", ("electronics", used));
            comp.State = 2;
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Crowbar) && comp.State == 2)
        {
            _tool.Sound(used, user);
            _tool.Say(user, uid, "vg-airlock-assembly-unelectronics-start");
            _tool.Use(user, used, uid, Time,
                () => CompOrNull<VgAirlockAssemblyComponent>(uid)?.State == 2,
                () =>
                {
                    var assembly = Comp<VgAirlockAssemblyComponent>(uid);
                    var coords = Transform(uid).Coordinates;
                    if (_container.TryGetContainer(uid, Board, out var board))
                        _container.EmptyContainer(board, destination: coords);
                    assembly.State = 1;
                    _vgPopup.Self(user, Loc.GetString("vg-airlock-assembly-unelectronics"), null);
                    Update((uid, assembly));
                });
            return true;
        }

        if (TryComp<StackComponent>(used, out var sheet) && comp.Plating == null && comp.GlassAirlock != null)
        {
            var type = sheet.StackTypeId.Id;
            if (type == ReinforcedGlass)
                return Plate(ent, user, used, 1, GlassPlating, "vg-airlock-assembly-glass");
            if (comp.Minerals.ContainsKey(type) && sheet.Count >= 2)
                return Plate(ent, user, used, 2, type, "vg-airlock-assembly-plate");
            return false;
        }

        if (_tool.Is(used, VgToolUseSystem.Screwdriver) && comp.State == 2)
        {
            _tool.Sound(used, user);
            Finish(ent, user);
            return true;
        }

        return false;
    }

    /// <summary>vg13: reinforced glass (one sheet) or mineral plating (two) into an assembly that takes glass.</summary>
    private bool Plate(Entity<VgAirlockAssemblyComponent> ent, EntityUid user, EntityUid used, int amount, string plating, string done)
    {
        var uid = ent.Owner;
        _tool.Sound(CrowbarSound, uid);
        _tool.Say(user, uid, "vg-airlock-assembly-sheet-start", ("sheet", used));
        var mineral = ent.Comp.Minerals.TryGetValue(plating, out var m) ? m.Icon : plating;
        _tool.Use(user, used, uid, Time,
            () => CompOrNull<VgAirlockAssemblyComponent>(uid)?.Plating == null,
            () =>
            {
                if (!_stacks.TryUse((used, Comp<StackComponent>(used)), amount))
                    return;
                var assembly = Comp<VgAirlockAssemblyComponent>(uid);
                assembly.Plating = plating;
                _vgPopup.Self(user, Loc.GetString(done, ("mineral", mineral)), null);
                Update((uid, assembly));
            });
        return true;
    }

    /// <summary>vg13: a screwdriver finishes the airlock, with the electronics' access.</summary>
    private void Finish(Entity<VgAirlockAssemblyComponent> ent, EntityUid user)
    {
        var uid = ent.Owner;
        var comp = ent.Comp;
        if (ElectronicsIn(uid) is not { } electronics)
        {
            Log.Error($"{ToPrettyString(uid)} finished with no electronics.");
            return;
        }

        EntProtoId? airlock = comp.Plating switch
        {
            null => comp.Airlock,
            GlassPlating => comp.GlassAirlock,
            { } mineral when comp.Minerals.TryGetValue(mineral, out var m) => m.Airlock,
            _ => null,
        };
        if (airlock is not { } proto)
        {
            Log.Error($"{ToPrettyString(uid)} has plating {comp.Plating} and no airlock for it.");
            return;
        }

        var xform = Transform(uid);
        var door = Spawn(proto, xform.Coordinates);
        _transform.SetLocalRotation(door, xform.LocalRotation);
        if (!Transform(door).Anchored)
            _transform.AnchorEntity(door);

        // The airlock's own electronics out, the assembly's in.
        var board = _container.EnsureContainer<Container>(door, Board);
        foreach (var old in board.ContainedEntities.ToList())
            QueueDel(old);
        _container.CleanContainer(board);
        _container.Remove(electronics, _container.GetContainer(uid, Board));
        _container.Insert(electronics, board);

        if (comp.CreatedName != null)
            _meta.SetEntityName(door, comp.CreatedName);
        _vgPopup.Self(user, Loc.GetString("vg-airlock-assembly-finish"), null);
        QueueDel(uid);
    }

    #region Taking airlocks apart

    private void OnAirlockInteract(Entity<VgAirlockComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.Is(args.Used, VgToolUseSystem.Crowbar) || !CanRevert(ent))
            return;

        // vg13: at once, no do_after.
        args.Handled = true;
        _tool.Sound(args.Used, args.User);
        _tool.Say(args.User, ent, "vg-airlock-revert");
        Revert(ent);
    }

    /// <summary>vg13: closed, welded, panel open, no power and not bolted.</summary>
    public bool CanRevert(Entity<VgAirlockComponent> ent)
    {
        var uid = ent.Owner;
        return TryComp<DoorComponent>(uid, out var door) && door.State == DoorState.Closed
            && _weld.IsWelded(uid)
            && TryComp<WiresPanelComponent>(uid, out var panel) && panel.Open
            && (!VgAirlockSystem.PowerSystemsOn(ent.Comp) || !_receiver.IsPowered(uid))
            && !_door.IsBolted(uid);
    }

    /// <summary>
    ///     vg13 revert(): an anchored, wired assembly with the airlock's plating and name, and its electronics on the
    ///     floor.
    /// </summary>
    public EntityUid Revert(EntityUid airlock)
    {
        var xform = Transform(airlock);
        var (assemblyProto, plating) = AssemblyFor(airlock);
        var assembly = Spawn(assemblyProto, xform.Coordinates);
        _transform.SetLocalRotation(assembly, xform.LocalRotation);
        if (!Transform(assembly).Anchored)
            _transform.AnchorEntity(assembly);

        var comp = Comp<VgAirlockAssemblyComponent>(assembly);
        comp.State = 1;
        comp.Plating = plating;
        comp.CreatedName = Name(airlock);
        Update((assembly, comp));

        if (_container.TryGetContainer(airlock, Board, out var board))
            _container.EmptyContainer(board, destination: xform.Coordinates);
        QueueDel(airlock);
        return assembly;
    }

    /// <summary>vg13 assembly_type: the assembly prototype that makes this airlock, and with which plating.</summary>
    private (EntProtoId, string?) AssemblyFor(EntityUid airlock)
    {
        if (_reverts.Count == 0)
        {
            foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.TryGetComponent<VgAirlockAssemblyComponent>(out var comp, EntityManager.ComponentFactory))
                    continue;
                // An alias (SS14's ids) only inherits the assembly it stands for.
                if (_proto.EnumerateParents<EntityPrototype>(proto.ID).Any(p => !p.Abstract &&
                        p.TryGetComponent<VgAirlockAssemblyComponent>(out _, EntityManager.ComponentFactory)))
                    continue;
                _reverts.TryAdd(comp.Airlock, (proto.ID, null));
                if (comp.GlassAirlock is { } glass)
                    _reverts.TryAdd(glass, (proto.ID, GlassPlating));
                foreach (var (stack, mineral) in comp.Minerals)
                    _reverts.TryAdd(mineral.Airlock, (PlainAssembly, stack));
            }
        }

        // The airlock's prototype or the nearest parent an assembly makes (SS14's ids are children of vg13's).
        if (MetaData(airlock).EntityPrototype is { } own)
        {
            if (_reverts.TryGetValue(own.ID, out var found))
                return found;
            foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(own.ID))
            {
                if (_reverts.TryGetValue(parent.id, out found))
                    return found;
            }
        }

        return (PlainAssembly, null);
    }

    #endregion
}
