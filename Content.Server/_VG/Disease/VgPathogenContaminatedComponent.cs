namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 item and decal virus2: pathogens on a thing (an item someone touched, a puddle of vomit, mucus or blood),
///     passed on to whoever touches it or stands over it.
/// </summary>
[RegisterComponent, Access(typeof(VgDiseaseSystem))]
public sealed partial class VgPathogenContaminatedComponent : Component
{
    [ViewVariables]
    public Dictionary<string, VgDisease> Diseases = new();

    /// <summary>
    ///     When each pathogen dies off an item (vg13: infection chance / 10 minutes). Puddles keep theirs.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, TimeSpan> Expires = new();
}

/// <summary>
///     vg13 /obj/effect/pathogen_cloud: an invisible cloud of pathogens breathed out by a carrier. A core cloud drifts
///     towards a nearby tile for a while, leaving still clouds behind it; whoever breathes next to one may catch what's
///     in it.
/// </summary>
[RegisterComponent, Access(typeof(VgDiseaseSystem))]
public sealed partial class VgPathogenCloudComponent : Component
{
    [ViewVariables]
    public Dictionary<string, VgDisease> Diseases = new();

    [ViewVariables]
    public EntityUid? Source;

    /// <summary>
    ///     Breathed out by its source (which won't catch it back), rather than from a dish.
    /// </summary>
    [ViewVariables]
    public bool SourceIsCarrier = true;

    /// <summary>
    ///     It picked up pathogens from other clouds; its source can catch those.
    /// </summary>
    [ViewVariables]
    public bool Modified;

    [ViewVariables]
    public bool Core = true;

    [ViewVariables]
    public bool Moving = true;

    [ViewVariables]
    public Vector2i Target;

    [ViewVariables]
    public TimeSpan Expires;

    [ViewVariables]
    public TimeSpan NextMove;
}

/// <summary>
///     vg13 /obj/item/clothing/shoes/clown_shoes/slippy: worn, each step lubes the floor with this percent chance.
/// </summary>
[RegisterComponent]
public sealed partial class VgLubeShoesComponent : Component
{
    [DataField]
    public float Chance;
}
