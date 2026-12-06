using Content.Shared._VG.Combat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/structure/reagent_dispensers/cauldron (reagent_dispenser.dm): a 1000 unit open container. Help intent
///     pours into it (SS14's transfer); any other intent draws out of it. Heated by a lit campfire under it. Taken apart
///     with a tool for its material, dumping what's inside on the floor (VgCauldronSystem on the server).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgCauldronComponent : Component
{
    [DataField]
    public string Solution = "cauldron";

    /// <summary>vg13: a welder (do_weld 5 s) for metal ones, a crowbar for wooden barrels.</summary>
    [DataField]
    public ProtoId<ToolQualityPrototype> Tool = "Welding";

    [DataField]
    public TimeSpan DismantleTime = TimeSpan.FromSeconds(5);

    [DataField]
    public EntProtoId Material = "SheetSteel1";

    [DataField]
    public int MaterialAmount = 20;
}

/// <summary>
///     vg13 /cauldron/barrel: something people climb into (or are dragged into) and climb out of, a metal one burning
///     fuel poured into it as a cooktop. See VgBarrelSystem.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgBarrelComponent : Component
{
    [DataField]
    public string Container = "vg_barrel";

    /// <summary>vg13 is_cooktop: wooden barrels don't burn.</summary>
    [DataField]
    public bool CanBurn = true;

    [DataField, AutoNetworkedField]
    public bool Burning;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan NextTick;

    /// <summary>vg13 do_after(..., 10): climbing or dragging someone in.</summary>
    [DataField]
    public TimeSpan EnterTime = TimeSpan.FromSeconds(1);

    /// <summary>vg13 container_resist(): spawn(3 SECONDS).</summary>
    [DataField]
    public TimeSpan ExitTime = TimeSpan.FromSeconds(3);
}

[Serializable, NetSerializable]
public enum VgBarrelVisuals : byte
{
    Burning,
}

[Serializable, NetSerializable]
public sealed partial class VgBarrelEnterDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VgBarrelExitDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VgCauldronDismantleDoAfterEvent : SimpleDoAfterEvent;

/// <summary>The predicted half of cauldrons and barrels: drawing out by intent, examine, what can be dropped in.</summary>
public sealed class SharedVgCauldronSystem : EntitySystem
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SolutionTransferSystem _transfer = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private Content.Shared._VG.Popups.VgPopupSystem _vgPopup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCauldronComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCauldronComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgBarrelComponent, CanDropTargetEvent>(OnCanDropTarget);
    }

    /// <summary>vg13 can_transfer(): with any intent but help, a container draws from it instead of pouring in.</summary>
    private void OnInteractUsing(Entity<VgCauldronComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // Taking it apart (VgBarrelSystem finishes it on the server). vg13: a metal barrel checks for a hot item first,
        // so a lit welder lights it rather than taking it apart.
        var lights = false;
        if (TryComp<VgBarrelComponent>(ent, out var barrel) && barrel.CanBurn)
        {
            var hot = new Content.Shared.Temperature.IsHotEvent();
            RaiseLocalEvent(args.Used, hot);
            lights = hot.IsHot;
        }

        if (!lights && _tool.HasQuality(args.Used, ent.Comp.Tool))
        {
            args.Handled = true;
            _vgPopup.Self(args.User, Loc.GetString("vg-cauldron-dismantle-start", ("cauldron", ent.Owner)), args.User);
            _tool.UseTool(args.Used, args.User, ent, (float) ent.Comp.DismantleTime.TotalSeconds, ent.Comp.Tool,
                new VgCauldronDismantleDoAfterEvent(), fuel: ent.Comp.Tool == "Welding" ? 1 : 0);
            return;
        }

        if (HasComp<VgPanComponent>(args.Used) ||
            !TryComp<VgIntentComponent>(args.User, out var intent) || intent.Intent == VgIntent.Help ||
            !TryComp<SolutionTransferComponent>(args.Used, out var transfer) || !transfer.CanReceive ||
            !_solutions.TryGetRefillableSolution(args.Used, out var heldSoln, out _) ||
            !_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _))
        {
            return;
        }

        args.Handled = true;
        _transfer.Transfer(new SolutionTransferData(args.User, ent.Owner, soln.Value, args.Used, heldSoln.Value, transfer.TransferAmount));
    }

    private void OnExamined(Entity<VgCauldronComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;
        args.PushMarkup(Loc.GetString("vg-cauldron-examine", ("cauldron", ent.Owner)));
        if (TryComp<VgBarrelComponent>(ent, out var barrel) && barrel.Burning)
            args.PushMarkup(Loc.GetString("vg-barrel-examine-burning", ("barrel", ent.Owner)));
    }

    /// <summary>vg13 MouseDropTo(): a living thing (not a borg) can be dropped in while it isn't burning.</summary>
    private void OnCanDropTarget(Entity<VgBarrelComponent> ent, ref CanDropTargetEvent args)
    {
        args.CanDrop = !ent.Comp.Burning && HasComp<MobStateComponent>(args.Dragged) &&
                       !HasComp<Content.Shared.Silicons.Borgs.Components.BorgChassisComponent>(args.Dragged);
        args.Handled = true;
    }
}
