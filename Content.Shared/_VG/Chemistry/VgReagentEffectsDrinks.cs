using Content.Shared._VG.Body;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 chifir and tonio: <c>holder.remove_reagent(id, x * REM)</c> for every other reagent in the body but those in
///     <see cref="Keep"/>. Amount is a multiple of REM.
/// </summary>
public sealed partial class VgPurgeOthers : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    [DataField]
    public List<string> Keep = new() { "Blood" };

    public override void Apply(VgReagentArgs args)
    {
        foreach (var reagent in args.Contents)
        {
            if (reagent == args.Reagent || Keep.Contains(reagent))
                continue;

            args.RemoveReagent(reagent, Amount * VgChemistry.Rem);
        }
    }
}

/// <summary>
///     vg13 <c>M.reagents.add_reagent(id, x)</c> from a reagent (the Lifeline coffee's iron). Amount is flat.
/// </summary>
public sealed partial class VgAddReagent : VgReagentEffect
{
    [DataField(required: true)]
    public string Reagent = string.Empty;

    [DataField(required: true)]
    public float Amount;

    /// <summary>
    ///     Only while the body holds less than this much of it (hyperactivity incense: <c>if (amount &lt; 2)</c>).
    /// </summary>
    [DataField]
    public float? Below;

    public override void Apply(VgReagentArgs args)
    {
        if (Below is { } below && (args.Quantity?.Invoke(Reagent) ?? 0) >= below)
            return;

        args.AddReagent?.Invoke(Reagent, Amount);
    }
}

/// <summary>
///     vg13 <c>H.HealDamage(zone, rand(min, max), rand(min, max))</c> on each of <see cref="Limbs"/> (gyro's legs and
///     feet). Amounts are flat.
/// </summary>
public sealed partial class VgHealLimbs : VgReagentEffect
{
    [DataField(required: true)]
    public List<string> Limbs = new();

    [DataField(required: true)]
    public int Min;

    [DataField(required: true)]
    public int Max;

    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body))
            return;

        var random = IoCManager.Resolve<IRobustRandom>();
        var system = args.System<SharedVgBodySystem>();
        foreach (var id in Limbs)
        {
            if (body.Limbs.TryGetValue(id, out var limb))
                system.HealLimb((args.Target, body), limb, random.Next(Min, Max + 1), random.Next(Min, Max + 1));
        }
    }
}
