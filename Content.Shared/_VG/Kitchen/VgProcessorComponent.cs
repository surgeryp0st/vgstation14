using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/processor (processor.dm): turns what's put in, one at a time, into its processed form.
///     Server-side.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class VgProcessorComponent : Component
{
    [DataField]
    public string Container = "vg_processor";

    /// <summary>vg13 content_limit: 3 per scanning module rating.</summary>
    [DataField]
    public int ContentLimit = 3;

    /// <summary>vg13 time_coeff: 2 / manipulator ratings.</summary>
    [DataField]
    public float TimeCoeff = 1;

    /// <summary>vg13 food_processor_process time, in seconds.</summary>
    [DataField]
    public float Time = 4;

    [DataField]
    public bool Processing;

    /// <summary>When the item being processed is done.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextDone;
}
