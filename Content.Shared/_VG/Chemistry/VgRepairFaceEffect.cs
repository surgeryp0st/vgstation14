using Content.Shared._VG.Body;
using Content.Shared._VG.Popups;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 rezadone on_mob_life(), ticks 16 to 35: a disfigured face knits itself back into shape.
/// </summary>
public sealed partial class VgRepairFace : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body) ||
            !body.Limbs.TryGetValue(VgLimbs.Head, out var head) || !head.Disfigured)
        {
            return;
        }

        args.System<SharedVgBodySystem>().RepairFace((args.Target, body));
        args.System<VgPopupSystem>().Visible(args.Target,
            Loc.GetString("vg-rezadone-face-others", ("target", args.Target)),
            Loc.GetString("vg-rezadone-face-self"), null);
    }
}
