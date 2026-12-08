namespace Content.Shared._VG.Life;

/// <summary>
///     vg13 /mob/living/carbon/human Life(): the odds and ends of a human's tick that belong to no system of their own
///     (dreams and snoring, a brain-damaged mob's gibberish, hairballs, spaghetti in the pockets...). The server's
///     VgHumanLifeSystem runs them.
/// </summary>
[RegisterComponent]
public sealed partial class VgHumanLifeComponent : Component
{
    /// <summary>
    ///     vg13 dreaming: a dream is being shown.
    /// </summary>
    [ViewVariables]
    public bool Dreaming;

    /// <summary>
    ///     How many more images this dream has.
    /// </summary>
    [ViewVariables]
    public int DreamsLeft;

    /// <summary>
    ///     When the dream goes on (vg13 sleeps 4 to 7 seconds after each image).
    /// </summary>
    [ViewVariables]
    public TimeSpan NextDream;

    /// <summary>
    ///     The images this dream has shown already (vg13 takes each out of the list).
    /// </summary>
    [ViewVariables]
    public HashSet<int> DreamsSeen = new();

    /// <summary>
    ///     Whether the mob was druggy on its last Life() tick, to tell when it wears off.
    /// </summary>
    [ViewVariables]
    public bool Druggy;
}
