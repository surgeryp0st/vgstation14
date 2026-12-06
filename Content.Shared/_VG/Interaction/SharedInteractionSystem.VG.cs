using Content.Shared._VG.NanoUI;

namespace Content.Shared.Interaction;

public abstract partial class SharedInteractionSystem
{
    /// <summary>
    ///     A NanoUI window keeps vg13's rules (VgNanoUiSystem's status: four tiles, and what's on the machine's own tile
    ///     never blocks the view of it). SS14's range check only measures the distance for it, not what's in the way:
    ///     a windoor sharing a counter-gap fridge's tile shut the window as soon as it opened.
    /// </summary>
    private bool VgUiRangeCheck(ref BoundUserInterfaceCheckRangeEvent ev)
    {
        if (ev.UiKey is not VgNanoUiKey || !HasComp<VgNanoUiComponent>(ev.Target))
            return false;

        ev.Result = _transform.InRange((ev.Actor.Owner, ev.Actor.Comp), ev.Target, ev.Data.InteractionRange)
            ? BoundUserInterfaceRangeResult.Pass
            : BoundUserInterfaceRangeResult.Fail;
        return true;
    }
}
