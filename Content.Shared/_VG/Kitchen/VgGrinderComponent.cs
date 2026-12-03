namespace Content.Shared._VG.Kitchen;

/// <summary>
///     Makes an SS14 reagent grinder vg13's All-In-One Grinder: it holds items up to a combined w_class of 20, grinds in
///     6 s and juices in 5 s, and makes what <see cref="VgGrindPrototype"/> says.
/// </summary>
[RegisterComponent]
public sealed partial class VgGrinderComponent : Component
{
    /// <summary>vg13 <c>max_combined_w_class</c>.</summary>
    [DataField]
    public int MaxCombinedWClass = 20;

    /// <summary>vg13 grind(): spawn(60).</summary>
    [DataField]
    public TimeSpan GrindTime = TimeSpan.FromSeconds(6);

    /// <summary>vg13 juice(): spawn(50).</summary>
    [DataField]
    public TimeSpan JuiceTime = TimeSpan.FromSeconds(5);
}
