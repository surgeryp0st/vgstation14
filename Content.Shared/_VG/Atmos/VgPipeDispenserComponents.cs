using Content.Shared.DragDrop;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13's pipe fittings by category: what a pipe dispenser (pipe_dispenser.dm) or an RPD (RCD/schematics/pipe.dm)
///     makes, each an SS14 pipe or device left unanchored, or a vg13 fitting item. See VgPipeDispenserSystem.
/// </summary>
[Prototype("vgPipeSchematics")]
public sealed partial class VgPipeSchematicsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<VgPipeCategory> Categories = new();
}

[DataDefinition]
public sealed partial class VgPipeCategory
{
    [DataField(required: true)]
    public string Name = "";

    [DataField(required: true)]
    public List<VgPipeSchematic> Schematics = new();
}

[DataDefinition]
public sealed partial class VgPipeSchematic
{
    [DataField(required: true)]
    public string Name = "";

    [DataField(required: true)]
    public EntProtoId Proto;

    /// <summary>Which ways it can be laid, and how a vg13 dir turns the SS14 prototype.</summary>
    [DataField]
    public VgPipeShape Shape = VgPipeShape.Dir;

    /// <summary>The vg13 dir a dispenser makes it with.</summary>
    [DataField]
    public int Dir = 1;

    /// <summary>The dispenser's wait after making it, if not the dispenser's own.</summary>
    [DataField]
    public float? Wait;
}

public enum VgPipeShape : byte
{
    /// <summary>No direction (meters, sensors).</summary>
    None,
    /// <summary>A straight pipe: north-south or east-west.</summary>
    Straight,
    /// <summary>A bent pipe: its dir is the two sides it joins (NE, SE, SW, NW).</summary>
    Bent,
    /// <summary>A manifold: its dir is the side it lacks.</summary>
    Manifold,
    /// <summary>A device or disposal pipe facing its dir.</summary>
    Dir,
}

/// <summary>vg13 /obj/machinery/pipedispenser: hand on it lists its schematics; each makes one at its feet.</summary>
[RegisterComponent]
public sealed partial class VgPipeDispenserComponent : Component
{
    [DataField(required: true)]
    public ProtoId<VgPipeSchematicsPrototype> Schematics;

    /// <summary>vg13 wait: seconds before it makes another.</summary>
    [DataField]
    public float Wait = 1f;

    [ViewVariables]
    public TimeSpan NextMake;
}

/// <summary>vg13 /obj/item/device/rcd/rpd: lays the selected schematic on a tile next to its user.</summary>
[RegisterComponent]
public sealed partial class VgRpdComponent : Component
{
    [DataField(required: true)]
    public ProtoId<VgPipeSchematicsPrototype> Schematics;

    /// <summary>"eat", "paint" or a schematic as category:index.</summary>
    [DataField]
    public string Selected = "0:0";

    /// <summary>The vg13 dir the selected schematic is laid with.</summary>
    [DataField]
    public int Dir = 1;

    /// <summary>vg13 paint_pipes selected_color.</summary>
    [DataField]
    public string Color = "grey";

    /// <summary>vg13 paint_pipes available_colors.</summary>
    [DataField(required: true)]
    public Dictionary<string, Color> Colors = new();
}

/// <summary>vg13 /obj/item/pipe_meter and pipe_gsensor: a wrench fastens it into <see cref="Result"/>.</summary>
[RegisterComponent]
public sealed partial class VgPipeFittingComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Result;

    /// <summary>vg13 pipe_meter: it must go on a pipe.</summary>
    [DataField]
    public bool NeedsPipe;
}

/// <summary>vg13 meter and air sensor wrench handling: unfastened back into <see cref="Item"/>.</summary>
[RegisterComponent]
public sealed partial class VgPipeUnfastenComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Item;

    [DataField]
    public float Seconds = 4f;
}

/// <summary>vg13 disposal pipe dispenser MouseDropTo: loose fittings dragged onto a dispenser go back into it.</summary>
public sealed class VgPipeDispenserDropSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>Whether <paramref name="uid"/> is one of the fittings <paramref name="list"/> makes.</summary>
    public bool IsFitting(EntityUid uid, ProtoId<VgPipeSchematicsPrototype> list)
    {
        if (MetaData(uid).EntityPrototype is not { } proto || !_proto.TryIndex(list, out var schematics))
            return false;
        // vg13: any pipe fitting goes back in a dispenser of pipes, whatever its colour.
        var pipe = TryComp<Pipes.VgAtmosComponent>(uid, out var atmos) && !atmos.Machine;
        foreach (var cat in schematics.Categories)
        {
            foreach (var s in cat.Schematics)
            {
                if (s.Proto == proto.ID)
                    return true;
                if (pipe && _proto.TryIndex<EntityPrototype>(s.Proto, out var made) && made.TryGetComponent<Pipes.VgAtmosComponent>(out _))
                    return true;
            }
        }
        return false;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPipeDispenserComponent, CanDropTargetEvent>(OnCanDrop);
    }

    private void OnCanDrop(Entity<VgPipeDispenserComponent> ent, ref CanDropTargetEvent args)
    {
        if (Transform(args.Dragged).Anchored || !IsFitting(args.Dragged, ent.Comp.Schematics))
            return;
        args.CanDrop = true;
        args.Handled = true;
    }
}
