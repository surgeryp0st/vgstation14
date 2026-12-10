// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/power/supermatter (modules/supermatter/supermatter.dm): a crystal that takes power from
///     emitter beams, lasers and what it eats, turns the air it breathes into heat, plasma and oxygen, irradiates
///     everyone near it and feeds the radiation collectors; hot air damages it, and it explodes at its explosion point.
///     The numbers are the crystal's; the shard sets its own.
/// </summary>
[RegisterComponent]
public sealed partial class VgSupermatterComponent : Component
{
    /// <summary>vg13 short_name: what the radio warnings call it.</summary>
    [DataField]
    public string ShortName = "Crystal";

    /// <summary>vg13 gasefficency: the share of its tile's air it breathes each tick.</summary>
    [DataField]
    public float GasEfficiency = 0.25f;

    [DataField]
    public float WarningPoint = 100, AudioWarningPoint = 500, EmergencyPoint = 700, ExplosionPoint = 1000;

    /// <summary>vg13 explosion_power: the explosion is this, twice and three times it.</summary>
    [DataField]
    public int ExplosionPower = 8;

    /// <summary>vg13 power_loss_modifier: higher, less power lost each tick.</summary>
    [DataField]
    public float PowerLossModifier = 2500;

    /// <summary>vg13 max_luminosity and max_power: its light at full power.</summary>
    [DataField]
    public float MaxLuminosity = 8, MaxPower = 2000;

    /// <summary>What a singularity gains eating it (vg13 singularity_act()).</summary>
    [DataField]
    public float SingularityEnergy = 20000;

    /// <summary>vg13 base_icon_state; _glow is added with a perfect oxygen mix.</summary>
    [DataField]
    public string BaseState = "darkmatter";

    [ViewVariables]
    public float Damage, DamageArchived, Power;

    /// <summary>vg13 last_data: the temperature and oxygen share of the air it last breathed.</summary>
    [ViewVariables]
    public float LastTemperature = 293, LastOxygen = 0.2f;

    /// <summary>vg13 thermal_power_output: watts of heat it put into the air last tick.</summary>
    [ViewVariables]
    public float ThermalPower;

    [ViewVariables]
    public bool Exploded;

    [ViewVariables]
    public TimeSpan? LastWarning;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

/// <summary>vg13 /obj/machinery/computer/supermatter: shows the supermatter with its id_tag.</summary>
[RegisterComponent]
public sealed partial class VgSupermatterMonitorComponent : Component
{
    /// <summary>vg13 screen: 0 the readings, 1 the list of supermatter.</summary>
    [ViewVariables]
    public bool ListScreen;
}

[Serializable, NetSerializable]
public enum VgSupermatterVisuals : byte
{
    Glow,
}
