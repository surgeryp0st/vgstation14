using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/microwave (microwave.dm): ingredients and up to 100 units of reagents cook into whatever
///     vg13 recipe they make exactly, or a burned mess, dirtying the microwave. Server-side; the client draws
///     <see cref="IconState"/> and the window.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class VgMicrowaveComponent : Component
{
    [DataField]
    public string Container = "vg_microwave";

    [DataField]
    public string Solution = "microwave";

    /// <summary>vg13 limit: items it holds.</summary>
    [DataField]
    public int Limit = 100;

    [DataField]
    public bool Operating;

    /// <summary>0 to 100; at 100 it's covered in muck and must be cleaned.</summary>
    [DataField]
    public int Dirty;

    /// <summary>0 working, 1 needs a wrench, 2 needs a screwdriver then a wrench.</summary>
    [DataField]
    public int Broken;

    /// <summary>vg13 reagent_disposal: ejecting also pours out the reagents.</summary>
    [DataField]
    public bool ReagentDisposal = true;

    /// <summary>vg13 auto_make_on_detect (needs scanning power 2).</summary>
    [DataField]
    public bool AutoMake;

    /// <summary>vg13 speed_multiplier, from its micro-laser.</summary>
    [DataField]
    public float SpeedMultiplier = 1;

    /// <summary>vg13 scanning_power, from its scanning module: 2 shows the expected result and allows auto-cooking.</summary>
    [DataField]
    public int ScanningPower;

    [DataField]
    public bool Emagged;

    /// <summary>What it's cooking, and when it's done.</summary>
    [ViewVariables]
    public VgMicrowaveRun Run;

    [ViewVariables]
    public string? Recipe;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Half;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan End;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan IconReset;

    /// <summary>vg13 icon_state: mw, mw0, mw1, mwb, mwo, mwbloody...</summary>
    [DataField, AutoNetworkedField]
    public string IconState = "mw";

    [DataField]
    public SoundSpecifier DingSound = new SoundPathSpecifier("/Audio/_VG/Machines/ding.ogg");

    [DataField]
    public SoundSpecifier SplatSound = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");
}

public enum VgMicrowaveRun : byte
{
    None,
    DryRun,
    WarmUp,
    Recipe,
    Fail,
    Muck,
    BreakFail,
    Electronics,
    Cell,
}

[Serializable, NetSerializable]
public sealed partial class VgMicrowaveRepairDoAfterEvent : SimpleDoAfterEvent;
