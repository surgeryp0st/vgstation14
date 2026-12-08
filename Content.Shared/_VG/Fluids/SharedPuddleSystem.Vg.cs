using Content.Shared._VG.Buckle;
using Content.Shared.Item;

namespace Content.Shared.Fluids;

public abstract partial class SharedPuddleSystem
{
    /// <summary>
    ///     vg13 splashes any object (reaction_obj()); SS14 only what has a Reactive component. Items and beds are what
    ///     vg13's reagents do something to here (glue, and the water and cleaners that take it off).
    /// </summary>
    private bool VgSplashable(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid) || HasComp<VgBedComponent>(uid);
    }
}
