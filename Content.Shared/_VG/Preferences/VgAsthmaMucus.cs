using Content.Shared._VG.Chemistry;

namespace Content.Shared._VG.Preferences;

/// <summary>
///     Asks the server to choke an asthmatic who has mucus in them.
/// </summary>
[ByRefEvent]
public readonly record struct VgAsthmaMucusEvent;

/// <summary>
///     vg13 mucus on_mob_life(): only asthmatics suffer from it.
/// </summary>
public sealed partial class VgAsthmaMucus : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgAsthmaMucusEvent();
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}
