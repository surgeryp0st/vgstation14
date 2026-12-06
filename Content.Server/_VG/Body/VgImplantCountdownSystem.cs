using Content.Server._VG.Implants;
using Content.Shared._VG.Body;
using Content.Shared._VG.Implants;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Implants.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Body;

/// <summary>
///     vg13 imp.activate() after a botched implant removal: the implant's action goes off on whoever has it.
/// </summary>
public sealed class VgImplantCountdownSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private VgImplantSystem _implants = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgImplantCountdownComponent, SubdermalImplantComponent>();
        while (query.MoveNext(out var uid, out var countdown, out var implant))
        {
            if (now < countdown.At)
                continue;

            RemCompDeferred<VgImplantCountdownComponent>(uid);
            if (countdown.SmallBoom)
            {
                _implants.SmallBoomGoesOff(uid);
                continue;
            }

            // vg13 implants go off their own way; SS14's through their action.
            var ev = new VgImplantActivateEvent();
            RaiseLocalEvent(uid, ref ev);
            if (HasComp<VgImplantComponent>(uid))
                continue;

            if (implant.ImplantedEntity is not { } owner ||
                implant.Action is not { } action ||
                !TryComp<ActionComponent>(action, out var actionComp))
            {
                continue;
            }

            _actions.PerformAction(owner, (action, actionComp), predicted: false);
        }
    }
}
