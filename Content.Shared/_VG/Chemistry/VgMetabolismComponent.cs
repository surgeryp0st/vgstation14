namespace Content.Shared._VG.Chemistry;

/// <summary>
///     Metabolises the reagents in the mob's bloodstream the vg13 way, once per Life() tick (vg13
///     <c>reagents.metabolize()</c>), instead of through SS14 metabolizer organs.
/// </summary>
[RegisterComponent]
public sealed partial class VgMetabolismComponent : Component
{
    /// <summary>
    ///     vg13 reagent <c>tick</c>: Life() ticks each reagent has been in the body. Forgotten once it's gone.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, int> Ticks = new();

    /// <summary>
    ///     vg13 adj_temp a reagent picked up from how hot or cold it was when eaten or drunk (vg13
    ///     adjust_consumed_reagents_temp()), for reagents without one of their own; averaged by volume as more goes in.
    ///     Forgotten once the reagent is gone.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, float> ConsumedTemperature = new();
}
