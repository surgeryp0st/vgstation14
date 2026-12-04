using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Humanoid;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/gibber (gibber.dm): a stripped mob goes in (held in a grab, or climbing in), and turning it on
///     makes it into slabs of its meat and gibs, thrown out the west side. Server-side; the client draws
///     <see cref="Overlay"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class VgGibberComponent : Component
{
    [DataField]
    public string Container = "vg_gibber";

    /// <summary>vg13 gibtime, in seconds.</summary>
    [DataField]
    public float GibTime = 4;

    /// <summary>vg13 autogibber: whatever bumps into it is sucked in and gibbed.</summary>
    [DataField]
    public bool Auto;

    [DataField]
    public bool Operating;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Done;

    /// <summary>vg13 update_icon()'s overlay: grjam, gridle, gruse, or none without power.</summary>
    [DataField, AutoNetworkedField]
    public string? Overlay = "grjam";
}

[Serializable, NetSerializable]
public sealed partial class VgGibberInsertDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum VgGibberVisualLayers : byte
{
    Overlay,
}

/// <summary>vg13 gibber MouseDropTo(): a humanoid can drag themself onto it to climb in.</summary>
public sealed class VgGibberDragSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGibberComponent, CanDropTargetEvent>(OnCanDropTarget);
    }

    private void OnCanDropTarget(Entity<VgGibberComponent> ent, ref CanDropTargetEvent args)
    {
        if (ent.Comp.Auto)
            return;
        args.CanDrop = args.Dragged == args.User && HasComp<HumanoidProfileComponent>(args.User);
        args.Handled = true;
    }
}
