// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Disease;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 /datum/event/viral_infection and viral_outbreak: a fresh random strain in one in ten of the crew (at
///     least one), and a biohazard alert some time later whose level tells how bad it is.
/// </summary>
[RegisterComponent, Access(typeof(VgViralEventRuleSystem))]
[AutoGenerateComponentPause]
public sealed partial class VgViralEventRuleComponent : Component
{
    /// <summary>vg13 WINFECTION or WOUTBREAK: which form weights pick the pathogen.</summary>
    [DataField]
    public VgDiseaseSource Source = VgDiseaseSource.Infection;

    /// <summary>vg13 origin, also the note in the infection log.</summary>
    [DataField]
    public string Origin = "Minor Outbreak";

    [DataField]
    public Vector2i Strength = new(50, 90);

    [DataField]
    public Vector2i Robustness = new(50, 90);

    [DataField]
    public Dictionary<VgAntigenFamily, float> Antigens = new();

    [DataField]
    public Dictionary<VgEffectDanger, float> Badness = new();

    /// <summary>vg13 announceWhen = rand(0, n) event ticks of 2 s.</summary>
    [DataField]
    public TimeSpan MaxAnnounceDelay = TimeSpan.FromSeconds(600);

    /// <summary>vg13 can_start(): active medical staff needed for the event to be picked.</summary>
    [DataField]
    public int MinMedical = 2;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan AnnounceTime;

    /// <summary>vg13 level: half the strain's total badness, 1 to 8.</summary>
    [DataField]
    public int Level = 1;

    [DataField]
    public EntityUid? Station;
}
