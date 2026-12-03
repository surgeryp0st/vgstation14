using Content.Server.Popups;
using Content.Shared._VG.Machines;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Interaction;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 urinal (watercloset.dm, /obj/structure/wc/urinal): attack_hand flushes it (the flush overlay for up to ten
///     seconds, "The urinal flushes."); clicking it while it flushes touches your hands with its water.
/// </summary>
public sealed partial class VgUrinalSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ReactiveSystem _reactive = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgUrinalComponent, InteractHandEvent>(OnInteractHand);
    }

    private void OnInteractHand(Entity<VgUrinalComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (ent.Comp.FlushEnd != null)
        {
            _popup.PopupEntity(Loc.GetString("vg-urinal-hands", ("urinal", ent.Owner)), ent, args.User);
            _reactive.ReactionEntity(args.User, ReactionMethod.Touch, new ReagentQuantity("Water", ent.Comp.HandWater));
            return;
        }

        Flush(ent);
    }

    public void Flush(Entity<VgUrinalComponent> ent)
    {
        ent.Comp.FlushEnd = _timing.CurTime + ent.Comp.FlushTime;
        _appearance.SetData(ent, VgUrinalVisuals.Flushing, true);
        _popup.PopupEntity(Loc.GetString("vg-urinal-flushes", ("urinal", ent.Owner)), ent, Filter.Pvs(ent), true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgUrinalComponent>();
        while (query.MoveNext(out var uid, out var urinal))
        {
            if (urinal.FlushEnd is not { } end || now < end)
                continue;
            urinal.FlushEnd = null;
            _appearance.SetData(uid, VgUrinalVisuals.Flushing, false);
        }
    }
}
