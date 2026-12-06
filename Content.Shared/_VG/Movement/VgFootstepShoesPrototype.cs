using Robust.Shared.Audio;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 shoes' own footsteps (clothing.dm step_sound, footsteps_range, modulo_steps and the SILENT_SHOES flag), keyed
///     by the shoes' entity prototype id; children inherit through their parents. Shoes without one sound like the floor.
/// </summary>
[Prototype("vgFootstepShoes")]
public sealed partial class VgFootstepShoesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     vg13 step_sound: played instead of the floor's.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    ///     vg13 footsteps_range: playsound()'s extrarange, added to the 7-tile view (-4 by default: heard 3 tiles away).
    /// </summary>
    [DataField]
    public int Range = -4;

    /// <summary>
    ///     vg13 modulo_steps: a sound every this many running steps, if fewer than the wearer's own (2).
    /// </summary>
    [DataField]
    public int Every = 2;

    /// <summary>
    ///     vg13 SILENT_SHOES: no footsteps at all.
    /// </summary>
    [DataField]
    public bool Silent;
}

/// <summary>
///     Raised on a vg tile mover after each tile it steps (or is moved) onto, on the server.
/// </summary>
[ByRefEvent]
public readonly record struct VgSteppedEvent(Direction Dir);
