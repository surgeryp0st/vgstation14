namespace Content.Shared._VG.Chemistry;

/// <summary>The vg13 reagents that act on genes, handled by the server's VgGeneticReagentsSystem.</summary>
public enum VgGeneticReagentKind : byte
{
    /// <summary>vg13 ryetalyn: turns off every gene that isn't natural to the species.</summary>
    Ryetalyn,
    /// <summary>vg13 combat nanobots: 4.6 to 15 units hulk you for 45 s, 15 or more tear you apart.</summary>
    CombatNanobots,
    /// <summary>vg13 squash: hurts a non-dwarf's bones for 15 ticks, then turns on the dwarf gene while it lasts.</summary>
    Squash,
}

/// <summary>Raised on the mob each Life() tick a gene-acting reagent is in its body.</summary>
[ByRefEvent]
public readonly record struct VgGeneticReagentEvent(VgGeneticReagentKind Kind, float Volume, int Tick);

/// <summary>Raised on a mob when a reagent has left its body (vg13 reagent_deleted()).</summary>
[ByRefEvent]
public readonly record struct VgReagentLeftBodyEvent(string Reagent);

public sealed partial class VgGeneticReagent : VgReagentEffect
{
    [DataField(required: true)]
    public VgGeneticReagentKind Kind;

    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgGeneticReagentEvent(Kind, args.Volume.Float(), args.Tick);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}
