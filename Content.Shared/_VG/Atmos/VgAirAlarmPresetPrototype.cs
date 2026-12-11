// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13's air alarm presets (alarm.dm /datum/airalarm_configuration/preset): what an alarm calls safe and what its
///     scrubbers take out. Each threshold is vg13's four numbers, min2, min1, max1, max2 (-1 is off): outside min1 to
///     max1 is a caution, at or past min2 or max2 a danger.
/// </summary>
[Prototype("vgAirAlarmPreset")]
public sealed partial class VgAirAlarmPresetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>vg13 airalarm_presets order: the window lists them by this.</summary>
    [DataField]
    public int Order;

    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public string Desc = string.Empty;

    /// <summary>Partial pressure thresholds (kPa) by vg13 gas id.</summary>
    [DataField]
    public Dictionary<string, float[]> Gases = new();

    /// <summary>The partial pressure of every gas that isn't one of vg13's noteworthy ones, added up.</summary>
    [DataField]
    public float[] Other = [-1, -1, -1, -1];

    [DataField]
    public float[] Pressure = [-1, -1, -1, -1];

    [DataField]
    public float[] Temperature = [-1, -1, -1, -1];

    [DataField]
    public float TargetTemperature = 293.15f;

    /// <summary>vg13 gas ids the area's scrubbers take out.</summary>
    [DataField]
    public List<string> Scrubbed = new();
}
