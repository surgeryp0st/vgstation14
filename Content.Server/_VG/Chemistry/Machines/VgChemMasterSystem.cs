using System.Linq;
using System.Numerics;
using Content.Server._VG.VGUI;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Server.Storage.EntitySystems;
using Content.Shared._VG.Chemistry.Machines;
using Content.Shared._VG.VGUI;
using Content.Shared.Administration.Logs;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Storage;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Chemistry.Machines;

/// <summary>
///     vg13 chem_master.dm. Reagents move between the container and a 1000 unit buffer, or come in from a tank, bucket
///     or mop bucket next to the machine; the buffer goes back to the beaker or to disposal, or into pills (up to 20 of
///     up to 50 units, split evenly, into the loaded pill bottle when it has room), bottles (up to 4 of up to 30) or, on
///     the CondiMaster, a 50 unit condiment bottle or up to 10 packets of 5. Taking the container out empties the
///     buffer. Shown in an SS14-style window.
/// </summary>
public sealed class VgChemMasterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private StorageSystem _storage = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgChemMasterComponent, BoundUIOpenedEvent>(OnChanged);
        SubscribeLocalEvent<VgChemMasterComponent, SolutionChangedEvent>(OnChanged);
        SubscribeLocalEvent<VgChemMasterComponent, EntInsertedIntoContainerMessage>(OnChanged);
        SubscribeLocalEvent<VgChemMasterComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<VgChemMasterComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgChemMasterComponent, VgUiActionEvent>(OnVgUiAction);
    }

    private void OnChanged<T>(Entity<VgChemMasterComponent> ent, ref T args)
    {
        UpdateUi(ent);
    }

    private void OnRemoved(Entity<VgChemMasterComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        // vg13 detach(): "Eject beaker and Clear Buffer".
        if (args.Container.ID == SharedChemMaster.InputSlotName && Buffer(ent) is { } buffer)
            _solutions.RemoveAllSolution(buffer);

        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 isgoodnumber(): a typed amount or count is rounded and kept to 300; a negative one becomes 1.
    /// </summary>
    public static float GoodNumber(float num)
    {
        if (float.IsNaN(num))
            return 0;
        if (num > 300)
            return 300;
        if (num < 0)
            return 1;
        return MathF.Round(num);
    }

    private static FixedPoint2 Amount(float amount, bool percent, FixedPoint2 of)
    {
        // Percentages are the 33%, 50% and All buttons; amounts are the 1u/5u/10u presets or a typed one.
        return percent
            ? of * Math.Clamp(amount, 0, 100) / 100
            : FixedPoint2.New(GoodNumber(amount));
    }

    /// <summary>
    ///     vg13 add/addall (container to buffer) and remove/removeall (buffer to the beaker or disposal): some of one
    ///     reagent (by prototype id), or a share of all of them when <paramref name="reagent"/> is null.
    /// </summary>
    public void Transfer(Entity<VgChemMasterComponent> ent, bool fromBuffer, string? reagent, float amount, bool percent)
    {
        if (Container(ent) is not { } container || Buffer(ent) is not { } buffer)
            return;

        var from = fromBuffer ? buffer : container;
        ReagentId? id = null;
        if (reagent != null)
        {
            foreach (var quantity in from.Comp.Solution.Contents)
            {
                if (quantity.Reagent.Prototype != reagent)
                    continue;
                id = quantity.Reagent;
                break;
            }
            if (id == null)
                return;
        }

        var of = id is { } r ? from.Comp.Solution.GetReagentQuantity(r) : from.Comp.Solution.Volume;
        // vg13 mode: the buffer goes back to the beaker, or to "disposal".
        Move(from, fromBuffer ? (ent.Comp.ToBeaker ? container : null) : buffer, id, Amount(amount, percent, of));
        Click(ent);
    }

    /// <summary>vg13 slurpall: draw from a tank or bucket beside the machine.</summary>
    public void Slurp(Entity<VgChemMasterComponent> ent, EntityUid user, EntityUid source, float amount, bool percent)
    {
        if (Container(ent) is not { } container || Buffer(ent) is not { } buffer)
            return;

        if (!Slurpables(ent).Contains(source) || !_solutions.TryGetDrainableSolution(source, out var soln, out var solution))
            return;

        Move(soln.Value, ent.Comp.SlurpToContainer ? container : buffer, null, Amount(amount, percent, solution.Volume));
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user):user} drew from {ToPrettyString(source):source} into {ToPrettyString(ent.Owner):machine}");
        Click(ent);
    }

    /// <summary>vg13 Topic(), with its href keys as the actions.</summary>
    private void OnVgUiAction(Entity<VgChemMasterComponent> ent, ref VgUiActionEvent args)
    {
        args.TryGetString("id", out var id);
        var percent = args.TryGetFloat("percent", out var amount);
        if (!percent)
            args.TryGetFloat("amount", out amount);
        args.TryGetInt("count", out var count);
        args.TryGetString("name", out var name);

        switch (args.Action)
        {
            case "add":
            case "addall":
                Transfer(ent, false, args.Action == "add" ? id : null, amount, percent);
                break;
            case "remove":
            case "removeall":
                Transfer(ent, true, args.Action == "remove" ? id : null, amount, percent);
                break;
            case "slurpall" when args.TryGetInt("disp", out var disp) && TryGetEntity(new NetEntity(disp), out var source):
                Slurp(ent, args.Actor, source.Value, amount, percent);
                break;
            case "toggle":
                ent.Comp.ToBeaker = !ent.Comp.ToBeaker;
                break;
            case "toggle_disp":
                ent.Comp.SlurpToContainer = !ent.Comp.SlurpToContainer;
                break;
            case "pill_sprite" when args.TryGetInt("value", out var sprite):
                ent.Comp.PillSprite = Math.Clamp(sprite, 1, VgChemMaster.PillSprites);
                break;
            case "eject":
            case "ejectp":
                if (_slots.TryGetSlot(ent.Owner, args.Action == "eject" ? SharedChemMaster.InputSlotName : SharedChemMaster.OutputSlotName, out var slot))
                    _slots.TryEjectToHands(ent.Owner, slot, args.Actor, true);
                break;
            case "createpill":
                Create(ent, args.Actor, VgChemMasterProduct.Pill, count, name ?? "");
                break;
            case "createbottle":
                Create(ent, args.Actor, VgChemMasterProduct.Bottle, count, name ?? "");
                break;
            case "createpacket":
                Create(ent, args.Actor, VgChemMasterProduct.Packet, count, name ?? "");
                break;
            default:
                return;
        }
        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 trans_id_to/trans_to/remove_reagent/remove_all: some of one reagent, or a share of all of them, to the
    ///     target (only what fits), or gone with no target.
    /// </summary>
    public FixedPoint2 Move(Entity<SolutionComponent> from, Entity<SolutionComponent>? to, ReagentId? reagent, FixedPoint2 amount)
    {
        var source = from.Comp.Solution;
        if (to is { } target)
            amount = FixedPoint2.Min(amount, target.Comp.Solution.AvailableVolume);

        Solution moved;
        if (reagent is { } id)
        {
            var removed = source.RemoveReagent(id, FixedPoint2.Min(amount, source.GetReagentQuantity(id)), preserveOrder: true);
            moved = new Solution { Temperature = source.Temperature };
            moved.AddReagent(id, removed);
        }
        else
        {
            moved = source.SplitSolution(FixedPoint2.Min(amount, source.Volume));
        }

        _solutions.UpdateChemicals(from);
        if (to is { } t && moved.Volume > 0)
            _solutions.TryAddSolution(t, moved);

        return moved.Volume;
    }

    private void Create(Entity<VgChemMasterComponent> ent, EntityUid user, VgChemMasterProduct product, int count, string typed)
    {
        if (Container(ent) == null)
            return;

        var name = typed.Trim();
        if (name.Length > VgChemMaster.NameMaxLength)
            name = name[..VgChemMaster.NameMaxLength];

        switch (product)
        {
            case VgChemMasterProduct.Pill when !ent.Comp.Condi:
                CreatePills(ent, count, name, user);
                break;
            case VgChemMasterProduct.Bottle:
                CreateBottles(ent, ent.Comp.Condi ? 1 : count, name, user);
                break;
            case VgChemMasterProduct.Packet when ent.Comp.Condi:
                CreatePackets(ent, count, name, user);
                break;
        }
    }

    private bool BufferEmpty(Entity<VgChemMasterComponent> ent, Entity<SolutionComponent>? buffer, EntityUid user, bool chime)
    {
        if (buffer is { } b && b.Comp.Solution.Volume > 0)
            return false;

        _popup.PopupEntity(Loc.GetString("vg-chem-master-buffer-empty"), ent, user);
        if (chime && _timing.CurTime > ent.Comp.LastEmptySound + TimeSpan.FromSeconds(1))
        {
            _audio.PlayPvs(ent.Comp.EmptySound, ent, AudioParams.Default.WithVolume(-6f));
            ent.Comp.LastEmptySound = _timing.CurTime;
        }

        return true;
    }

    private string DefaultName(Solution solution, FixedPoint2 amount)
    {
        return Loc.GetString("vg-chem-master-default-name", ("reagent", MasterReagentName(solution)), ("amount", amount));
    }

    private string MasterReagentName(Solution solution)
    {
        if (solution.GetPrimaryReagentId() is { } id && _proto.TryIndex<ReagentPrototype>(id.Prototype, out var proto))
            return proto.LocalizedName;
        return "";
    }

    /// <summary>
    ///     vg13 createpill: count (at most 20) pills of the buffer split evenly, each at most 50 units, brought to the
    ///     room's temperature first; into the loaded pill bottle while it has room.
    /// </summary>
    public List<EntityUid> CreatePills(Entity<VgChemMasterComponent> ent, int count, string name, EntityUid? user)
    {
        var made = new List<EntityUid>();
        var buffer = Buffer(ent);
        if (user is { } u ? BufferEmpty(ent, buffer, u, chime: true) : !HasReagents(buffer))
            return made;

        count = Math.Min(ent.Comp.MaxPillCount, (int) GoodNumber(count));
        if (count <= 0)
            return made;

        var solution = buffer!.Value.Comp.Solution;
        var perPill = FixedPoint2.Min(solution.Volume / count, FixedPoint2.New(ent.Comp.MaxPillSize));
        if (name.Length == 0)
            name = DefaultName(solution, perPill);

        // "Bring the pills to ambient temperature, due to contact with the pilling machinery."
        if (_atmos.GetContainingMixture(ent.Owner) is { } air && MathF.Abs(solution.Temperature - air.Temperature) >= 0.01f)
            _solutions.SetTemperature(buffer.Value, air.Temperature);

        var bottle = _slots.GetItemOrNull(ent.Owner, SharedChemMaster.OutputSlotName);
        var coords = Transform(ent).Coordinates;
        while (count-- > 0 && perPill > 0 && solution.Volume > 0)
        {
            var pill = Spawn(ent.Comp.Pill, coords);
            _meta.SetEntityName(pill, Loc.GetString("vg-chem-master-pill-name", ("name", name)));
            _solutions.EnsureSolution(pill, SharedChemMaster.PillSolutionName, out var pillSoln);
            _solutions.SetCapacity(pillSoln, perPill);
            _solutions.TryAddSolution(pillSoln, _solutions.SplitSolution(buffer.Value, perPill));

            var pillComp = EnsureComp<PillComponent>(pill);
            pillComp.PillType = (uint) (ent.Comp.PillSprite - 1);
            Dirty(pill, pillComp);

            if (bottle is { } b && TryComp<StorageComponent>(b, out var storage))
                _storage.Insert(b, pill, out _, user: null, storage, playSound: false);

            made.Add(pill);
        }

        if (user != null && made.Count > 0)
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user.Value):user} made {made.Count} pills named '{name}'");

        return made;
    }

    /// <summary>
    ///     vg13 createbottle: up to 4 bottles (the CondiMaster one condiment bottle) of the buffer split evenly, each at
    ///     most the bottle size.
    /// </summary>
    public List<EntityUid> CreateBottles(Entity<VgChemMasterComponent> ent, int count, string name, EntityUid? user)
    {
        var made = new List<EntityUid>();
        var buffer = Buffer(ent);
        if (user is { } u ? BufferEmpty(ent, buffer, u, chime: false) : !HasReagents(buffer))
            return made;

        count = Math.Clamp((int) GoodNumber(count), 0, ent.Comp.MaxBottleCount);
        if (count <= 0)
            return made;

        var solution = buffer!.Value.Comp.Solution;
        var perBottle = FixedPoint2.Min(solution.Volume / count, FixedPoint2.New(ent.Comp.MaxBottleSize));
        if (name.Length == 0)
            name = DefaultName(solution, perBottle);

        var proto = ent.Comp.Condi ? ent.Comp.CondimentBottle : ent.Comp.Bottle;
        var coords = Transform(ent).Coordinates;
        while (count-- > 0 && perBottle > 0 && solution.Volume > 0)
        {
            var bottle = Spawn(proto, coords);
            _meta.SetEntityName(bottle, Loc.GetString("vg-chem-master-bottle-name", ("name", name)));
            if (Fill(bottle, ent.Comp.MaxBottleSize) is { } soln)
                _solutions.TryAddSolution(soln, _solutions.SplitSolution(buffer.Value, perBottle));
            made.Add(bottle);
        }

        if (user != null && made.Count > 0)
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user.Value):user} made {made.Count} bottles named '{name}'");

        return made;
    }

    /// <summary>vg13 createpacket: up to 10 condiment packets of the buffer split evenly, at most 5 units each.</summary>
    public List<EntityUid> CreatePackets(Entity<VgChemMasterComponent> ent, int count, string name, EntityUid? user)
    {
        var made = new List<EntityUid>();
        var buffer = Buffer(ent);
        if (user is { } u ? BufferEmpty(ent, buffer, u, chime: false) : !HasReagents(buffer))
            return made;

        count = Math.Clamp((int) GoodNumber(count), 1, ent.Comp.MaxPacketCount);
        var solution = buffer!.Value.Comp.Solution;
        var perPacket = FixedPoint2.Min(solution.Volume / count, FixedPoint2.New(ent.Comp.PacketSize));
        if (name.Length == 0)
            name = DefaultName(solution, perPacket);

        var coords = Transform(ent).Coordinates;
        while (count-- > 0 && solution.Volume > 0)
        {
            var packet = Spawn(ent.Comp.Packet, coords);
            _meta.SetEntityName(packet, Loc.GetString("vg-chem-master-packet-name", ("name", name)));
            if (Fill(packet, ent.Comp.PacketSize) is { } soln)
                _solutions.TryAddSolution(soln, _solutions.SplitSolution(buffer.Value, FixedPoint2.Min(perPacket, solution.Volume)));
            made.Add(packet);
        }

        return made;
    }

    /// <summary>The made container's own solution, sized to vg13's.</summary>
    private Entity<SolutionComponent>? Fill(EntityUid item, float size)
    {
        foreach (var (_, soln) in _solutions.EnumerateSolutions((item, null)))
        {
            _solutions.SetCapacity(soln, FixedPoint2.New(size));
            return soln;
        }

        return null;
    }

    private static bool HasReagents(Entity<SolutionComponent>? soln)
    {
        return soln is { } s && s.Comp.Solution.Volume > 0;
    }

    private void Click(EntityUid uid)
    {
        if (TryComp<VgChemMasterComponent>(uid, out var comp))
            _audio.PlayPvs(comp.ClickSound, uid, AudioParams.Default.WithVolume(-2f));
    }

    public Entity<SolutionComponent>? Buffer(EntityUid uid)
    {
        return _solutions.TryGetSolution(uid, SharedChemMaster.BufferSolutionName, out var soln, out _) ? soln : null;
    }

    public Entity<SolutionComponent>? Container(EntityUid uid)
    {
        if (_slots.GetItemOrNull(uid, SharedChemMaster.InputSlotName) is not { } container)
            return null;

        return _solutions.TryGetFitsInDispenser(container, out var soln, out _) ? soln : null;
    }

    /// <summary>
    ///     vg13 slurp_types in orange(1): reagent tanks, buckets and mop buckets on the machine's tile or the eight
    ///     around it that hold something.
    /// </summary>
    public List<EntityUid> Slurpables(Entity<VgChemMasterComponent> ent)
    {
        var found = new List<EntityUid>();
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return found;

        var mapSystem = EntityManager.System<SharedMapSystem>();
        var center = mapSystem.TileIndicesFor(grid, gridComp, xform.Coordinates);
        foreach (var other in _lookup.GetEntitiesInRange(xform.Coordinates, 1.5f, LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries))
        {
            if (other == ent.Owner || Transform(other).ParentUid != grid || !IsSlurpable(ent, other))
                continue;

            var tile = mapSystem.TileIndicesFor(grid, gridComp, Transform(other).Coordinates);
            var delta = tile - center;
            if (Math.Abs(delta.X) > 1 || Math.Abs(delta.Y) > 1)
                continue;

            if (_solutions.TryGetDrainableSolution(other, out _, out var solution) && solution.Volume > 0)
                found.Add(other);
        }

        found.Sort((a, b) => a.Id.CompareTo(b.Id));
        return found;
    }

    private bool IsSlurpable(Entity<VgChemMasterComponent> ent, EntityUid uid)
    {
        if (HasComp<ReagentTankComponent>(uid))
            return true;

        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;

        if (ent.Comp.Slurpable.Contains(proto.ID))
            return true;

        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID))
        {
            if (ent.Comp.Slurpable.Contains(id))
                return true;
        }

        return false;
    }

    public void UpdateUi(Entity<VgChemMasterComponent> ent)
    {
        _vgui.Update(ent);
    }

    private List<object> Reagents(Solution? solution)
    {
        var list = new List<object>();
        if (solution == null)
            return list;
        foreach (var r in solution.Contents)
        {
            _proto.TryIndex<ReagentPrototype>(r.Reagent.Prototype, out var proto);
            list.Add(new
            {
                Id = (string) r.Reagent.Prototype,
                Name = proto?.LocalizedName ?? (string) r.Reagent.Prototype,
                Volume = r.Quantity.Float(),
                Desc = proto?.LocalizedDescription ?? "",
                Heat = proto?.SpecificHeat ?? 0,
            });
        }
        return list;
    }

    /// <summary>What vg13 attack_hand() puts on the page.</summary>
    private void OnVgUiData(Entity<VgChemMasterComponent> ent, ref VgUiDataEvent args)
    {
        var containerEnt = _slots.GetItemOrNull(ent.Owner, SharedChemMaster.InputSlotName);
        var container = containerEnt != null ? Container(ent)?.Comp.Solution : null;
        var buffer = Buffer(ent)?.Comp.Solution;

        var world = _transform.GetWorldPosition(Transform(ent));
        var slurpables = new List<object>();
        if (containerEnt != null)
        {
            foreach (var other in Slurpables(ent))
            {
                _solutions.TryGetDrainableSolution(other, out _, out var solution);
                var dir = (_transform.GetWorldPosition(other) - world).GetDir();
                slurpables.Add(new
                {
                    Id = GetNetEntity(other).Id,
                    Name = Name(other),
                    Volume = (solution?.Volume ?? 0).Float(),
                    Arrow = Arrow(dir),
                });
            }
        }

        string? bottleName = null;
        int count = 0, slots = 0;
        if (_slots.GetItemOrNull(ent.Owner, SharedChemMaster.OutputSlotName) is { } bottle && TryComp<StorageComponent>(bottle, out var storage))
        {
            bottleName = Name(bottle);
            count = storage.Container.ContainedEntities.Count;
            slots = storage.Grid.GetArea();
        }

        args.Data = new
        {
            HasContainer = containerEnt != null,
            Container = Reagents(container),
            Buffer = Reagents(buffer),
            ent.Comp.ToBeaker,
            ent.Comp.SlurpToContainer,
            Slurpables = slurpables,
            ent.Comp.PillSprite,
            ent.Comp.Condi,
            PillBottle = bottleName,
            PillBottleCount = count,
            PillBottleSlots = slots,
            ent.Comp.MaxPillCount,
            ent.Comp.MaxPillSize,
            ent.Comp.MaxBottleSize,
            DefaultName = buffer != null ? MasterReagentName(buffer) : "",
        };
    }

    /// <summary>vg13 dir2arrow().</summary>
    private static string Arrow(Direction dir)
    {
        return dir switch
        {
            Direction.North => "↑",
            Direction.NorthEast => "↗",
            Direction.East => "→",
            Direction.SouthEast => "↘",
            Direction.South => "↓",
            Direction.SouthWest => "↙",
            Direction.West => "←",
            Direction.NorthWest => "↖",
            _ => "",
        };
    }
}
