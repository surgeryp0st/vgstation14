// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Atmos;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13's air alarm (alarm.dm): watches its tile's air against its thresholds, heats or cools the room towards its
///     target, and runs every vent and scrubber of its area in its mode. Alarms of one area share their settings.
/// </summary>
[RegisterComponent, Access(typeof(VgAirAlarmSystem))]
public sealed partial class VgAirAlarmComponent : Component
{
    /// <summary>vg13 preset_key (the /server and /vox subtypes start on theirs).</summary>
    [DataField]
    public ProtoId<VgAirAlarmPresetPrototype> Preset = "VgAirAlarmHuman";

    /// <summary>vg13 AALARM_MODE_*: 1 filtering, 2 replace air, 3 panic, 4 cycle, 5 fill, 6 fire, 7 off.</summary>
    [DataField]
    public int Mode = VgAirAlarmSystem.ModeScrubbing;

    [DataField]
    public bool Locked = true;

    [DataField]
    public bool CycleAfterPreset = true;

    /// <summary>vg13 auto_suppress: the fire suppression preset when a quarter of the area burns.</summary>
    [DataField]
    public bool AutoSuppress;

    /// <summary>vg13 rcon_setting: 1 off, 2 on (the atmospherics control console isn't ported yet).</summary>
    [DataField]
    public int Rcon = 2;

    /// <summary>vg13 screen: 1 main, 2 vents, 3 scrubbers, 4 mode, 5 thresholds.</summary>
    public int Screen = 1;

    public VgAirAlarmConfig Config = new();

    public int DangerLevel;
    public int DangerAvertedConfidence;
    public bool AlarmActivated;

    /// <summary>vg13 AALARM_WIRE_AALARM cut: it reads a danger whatever the air.</summary>
    public bool AlarmWireCut;

    /// <summary>vg13 regulating_temperature: null, "heating" or "cooling".</summary>
    public string? Regulating;

    public TimeSpan NextProcess;
    public bool Started;

    /// <summary>The danger level whose warning sound is playing, and the sound.</summary>
    public int SoundLevel;
    public EntityUid? Sound;
}

/// <summary>vg13 /datum/airalarm_configuration: an alarm's own copy of its preset, which the window can change.</summary>
public sealed class VgAirAlarmConfig
{
    public Dictionary<string, float[]> Gases = new();
    public float[] Other = [-1, -1, -1, -1];
    public float[] Pressure = [-1, -1, -1, -1];
    public float[] Temperature = [-1, -1, -1, -1];
    public float TargetTemperature = 293.15f;
    public HashSet<string> Scrubbed = new();

    public static VgAirAlarmConfig Of(VgAirAlarmPresetPrototype preset)
    {
        var config = new VgAirAlarmConfig
        {
            Other = (float[]) preset.Other.Clone(),
            Pressure = (float[]) preset.Pressure.Clone(),
            Temperature = (float[]) preset.Temperature.Clone(),
            TargetTemperature = preset.TargetTemperature,
            Scrubbed = new HashSet<string>(preset.Scrubbed),
        };
        foreach (var (gas, values) in preset.Gases)
            config.Gases[gas] = (float[]) values.Clone();
        return config;
    }

    /// <summary>vg13 airalarm_threshold assess_danger(): 0 safe, 1 caution, 2 danger.</summary>
    public static int Danger(float[] t, float value)
    {
        if (t[0] == -1 && t[1] == -1 && t[2] == -1 && t[3] == -1)
            return 0;
        if (t[3] != -1 && value >= t[3] || t[0] != -1 && value <= t[0])
            return 2;
        if (t[2] != -1 && value >= t[2] || t[1] != -1 && value <= t[1])
            return 1;
        return 0;
    }

    /// <summary>vg13 adjust_threshold(): sets one of the four (0 to 3) and pushes the others out of its way.</summary>
    public static void Adjust(float[] t, int index, float value)
    {
        t[index] = value;
        if (value == -1)
            return;
        for (var i = 0; i < 4; i++)
        {
            if (t[i] != -1 && (i < index && t[i] > value || i > index && t[i] < value))
                t[i] = value;
        }
    }
}
