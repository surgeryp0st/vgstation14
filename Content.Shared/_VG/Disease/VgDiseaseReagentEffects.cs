using Content.Shared._VG.Chemistry;

namespace Content.Shared._VG.Disease;

/// <summary>
///     vg13 /datum/reagent/antipathogenic: raises antibodies against what the mob carries up to
///     <see cref="Threshold"/>; see the server's VgDiseaseSystem.ApplyAntipathogenics.
/// </summary>
public sealed partial class VgAntipathogenic : VgReagentEffect
{
    [DataField(required: true)]
    public float Threshold;

    /// <summary>
    ///     Only these antigens (holy water against the cult's curse); all when empty.
    /// </summary>
    [DataField]
    public List<string> Antigens = new();

    [DataField]
    public float Multiplier = 1;

    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgAntipathogenicEvent(Threshold, Antigens, Multiplier);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

/// <summary>
///     vg13 radium: with pathogens in the body, a chance (half their strength) to overload the immune system.
/// </summary>
public sealed partial class VgImmuneOverload : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgImmuneOverloadEvent();
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

[ByRefEvent]
public readonly record struct VgAntipathogenicEvent(float Threshold, List<string> Antigens, float Multiplier);

[ByRefEvent]
public readonly record struct VgImmuneOverloadEvent;
