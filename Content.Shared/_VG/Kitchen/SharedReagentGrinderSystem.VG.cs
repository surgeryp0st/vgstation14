using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Robust.Shared.Network;

namespace Content.Shared.Kitchen.EntitySystems;

/// <summary>
///     vg13's All-In-One grinder rules in SS14's grinder, for grinders with <see cref="VgGrinderComponent"/>.
/// </summary>
public abstract partial class SharedReagentGrinderSystem
{
    private VgGrinderSystem VgGrinder => EntityManager.System<VgGrinderSystem>();

    /// <summary>
    ///     True when the grinder is vg13's: beakers are left to the beaker slot, anything vg13 can refine goes in while the
    ///     load allows, anything else is refused with vg13's message (and left to other interactions, like tools).
    /// </summary>
    private bool VgInteractUsing(Entity<ReagentGrinderComponent> ent, ref InteractUsingEvent args)
    {
        if (!HasComp<VgGrinderComponent>(ent))
            return false;

        if (args.Handled || HasComp<FitsInDispenserComponent>(args.Used))
            return true;

        if (VgGrinder.TryInsert(ent, args.Used, args.User))
            args.Handled = true;

        return true;
    }

    private bool VgCanStart(EntityUid beaker)
    {
        return EntityManager.System<SharedSolutionContainerSystem>().TryGetFitsInDispenser(beaker, out _, out var solution)
               && solution.AvailableVolume > 0;
    }

    private TimeSpan VgWorkTime(Entity<ReagentGrinderComponent> ent, GrinderProgram program)
    {
        return TryComp<VgGrinderComponent>(ent, out var vg) ? VgGrinder.WorkTime((ent, vg), program) : ent.Comp.WorkTime;
    }

    /// <summary>The grind or juice itself is the server's: it deletes and changes stacks.</summary>
    private bool VgFinish(Entity<ReagentGrinderComponent> ent, GrinderProgram program, Entity<SolutionComponent> beaker)
    {
        if (!HasComp<VgGrinderComponent>(ent))
            return false;

        if (!IoCManager.Resolve<INetManager>().IsServer)
            return true;

        if (program == GrinderProgram.Juice)
            VgGrinder.Juice(ent, beaker);
        else
            VgGrinder.Grind(ent, beaker);
        return true;
    }
}
