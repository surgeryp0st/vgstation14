// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._VG.Silicons;

/// <summary>
/// vg13's ion storm event (/datum/event/ionstorm): one ion law for the AIs, bots emagged while it lasts,
/// and maybe an alert to command well after it's over. The rule ends itself after that alert.
/// </summary>
[RegisterComponent, Access(typeof(VgIonStormRuleSystem))]
[AutoGenerateComponentPause]
public sealed partial class VgIonStormRuleComponent : Component
{
    /// <summary>vg13 endWhen = rand(500, 1500) event ticks of 2 s.</summary>
    [DataField]
    public TimeSpan MinDuration = TimeSpan.FromSeconds(1000);

    [DataField]
    public TimeSpan MaxDuration = TimeSpan.FromSeconds(3000);

    /// <summary>vg13 botEmagChance (prob(0.5), so 0.5%) per bot per event tick.</summary>
    [DataField]
    public float BotEmagChance = 0.005f;

    /// <summary>vg13's event tick.</summary>
    [DataField]
    public TimeSpan TickInterval = TimeSpan.FromSeconds(2);

    /// <summary>vg13 end(): spawn(rand(5000, 8000)) deciseconds, then prob(50) the "Ion Storm - All Affected" alert.</summary>
    [DataField]
    public TimeSpan MinAlertDelay = TimeSpan.FromSeconds(500);

    [DataField]
    public TimeSpan MaxAlertDelay = TimeSpan.FromSeconds(800);

    [DataField]
    public float AlertChance = 0.5f;

    /// <summary>vg13's ion_storm_large has no sound of its own, so it plays the default announcement.</summary>
    [DataField]
    public SoundSpecifier? AlertSound;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan StormEnd;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan AlertTime;

    [DataField]
    public bool Alert;

    [DataField]
    public EntityUid? Station;
}
