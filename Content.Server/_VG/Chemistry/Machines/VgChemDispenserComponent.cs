using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._VG.Chemistry.Machines;

/// <summary>
///     vg13 /obj/machinery/chem_dispenser (and its soda, booze, brewer and condiment kinds): makes reagents out of
///     energy, 10 units a point, into the container in its beaker slot. Energy refills while powered. Replaces SS14's
///     jug-based dispensing on the entities that have it. See <see cref="VgChemDispenserSystem"/>.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class VgChemDispenserComponent : Component
{
    /// <summary>
    ///     vg13 dispensable_reagents.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    /// <summary>
    ///     vg13 upgrade_chems: added to <see cref="Reagents"/> while every scanning module, manipulator and micro-laser
    ///     is tier 4 (their ratings add up to 28).
    /// </summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> UpgradeReagents = new();

    /// <summary>
    ///     vg13 energy: each point makes 10 units.
    /// </summary>
    [DataField]
    public float Energy;

    /// <summary>
    ///     vg13 max_energy (50 built, 100 for the mapped dispensers; vg13's better manipulators would add to it, but
    ///     SS14 machines have no part tiers).
    /// </summary>
    [DataField]
    public float MaxEnergy = 50;

    /// <summary>
    ///     vg13 rechargerate: energy added each recharge.
    /// </summary>
    [DataField]
    public float RechargeRate = 2;

    /// <summary>
    ///     vg13 process(): a recharge every 17 machine ticks of 2 s (recharged counts down from 15 past 0).
    /// </summary>
    [DataField]
    public TimeSpan RechargeDelay = TimeSpan.FromSeconds(34);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRecharge;

    /// <summary>
    ///     vg13 amount: units dispensed a click.
    /// </summary>
    [DataField]
    public int Amount = 30;

    /// <summary>
    ///     vg13 custom: the amount was typed in rather than picked.
    /// </summary>
    [DataField]
    public bool Custom;

    /// <summary>vg13's condiment dispenser: its own window (condi_dispenser.tmpl), with presets up to 30.</summary>
    [DataField]
    public bool Condiment;

    /// <summary>
    ///     vg13 dispensable_reagents' temperatures: reagents dispensed hotter or colder than T0C+20 (the brewer's coffee
    ///     and tea), K.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float> Temperatures = new();
}
