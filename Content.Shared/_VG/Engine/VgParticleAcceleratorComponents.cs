// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>vg13's particle accelerator parts (particle_accelerator/*.dm), the control box among them.</summary>
public enum VgParticleAcceleratorPart : byte
{
    EndCap,
    FuelChamber,
    PowerBox,
    EmitterCenter,
    EmitterLeft,
    EmitterRight,
    ControlBox,
}

/// <summary>
///     vg13 /obj/structure/particle_accelerator and /obj/machinery/particle_accelerator: a part built in place (bolted,
///     wired, panel closed) and joined to the control box that faces its way.
/// </summary>
[RegisterComponent]
public sealed partial class VgParticleAcceleratorPartComponent : Component
{
    [DataField(required: true)]
    public VgParticleAcceleratorPart Part;

    /// <summary>vg13 reference: the start of its icon states.</summary>
    [DataField(required: true)]
    public string Reference = string.Empty;

    /// <summary>vg13 construction_state: 0 loose, 1 bolted, 2 wired (panel open), 3 assembled.</summary>
    [DataField]
    public int Construction;

    /// <summary>vg13 powered and strength, set by the control box while it runs.</summary>
    [ViewVariables]
    public bool Powered;

    [ViewVariables]
    public int? Strength;

    /// <summary>vg13 master: the control box it last joined.</summary>
    [ViewVariables]
    public EntityUid? Master;

    /// <summary>vg13 particle_emitter last_shot + fire_delay.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextShot;
}

/// <summary>vg13 /obj/machinery/particle_accelerator/control_box.</summary>
[RegisterComponent]
public sealed partial class VgParticleAcceleratorControlComponent : Component
{
    [ViewVariables]
    public bool Active;

    /// <summary>vg13 assembled: the last scan found all six parts.</summary>
    [ViewVariables]
    public bool Assembled;

    [ViewVariables]
    public int Strength;

    /// <summary>vg13 strength_upper_limit (3 with the power limit wire cut, not ported).</summary>
    [DataField]
    public int StrengthLimit = 2;

    [ViewVariables]
    public List<EntityUid> Connected = new();

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

/// <summary>
///     vg13 /obj/effect/accelerated_particle/wide: three tiles wide, a tile every tenth of a second for its range,
///     irradiating whoever it passes and charging the singularity generator; the singularity eats it for its energy.
/// </summary>
[RegisterComponent]
public sealed partial class VgAcceleratedParticleComponent : Component
{
    [DataField]
    public float Energy = 20;

    /// <summary>vg13 movement_range: tiles left to go.</summary>
    [DataField]
    public int Range = 16;

    [ViewVariables]
    public Direction Dir = Direction.South;

    [ViewVariables]
    public HashSet<EntityUid> Hit = new();

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextMove;
}

[Serializable, NetSerializable]
public enum VgParticleAcceleratorVisuals : byte
{
    /// <summary>The icon state: reference, then w, c or p and the strength.</summary>
    State,
    Light,
}

[Serializable, NetSerializable]
public enum VgParticleAcceleratorUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgParticleAcceleratorState(bool assembled, bool active, int strength) : BoundUserInterfaceState
{
    public readonly bool Assembled = assembled;
    public readonly bool Active = active;
    public readonly int Strength = strength;
}

[Serializable, NetSerializable]
public enum VgParticleAcceleratorAction : byte
{
    Scan,
    TogglePower,
    StrengthUp,
    StrengthDown,
}

[Serializable, NetSerializable]
public sealed class VgParticleAcceleratorMessage(VgParticleAcceleratorAction action) : BoundUserInterfaceMessage
{
    public readonly VgParticleAcceleratorAction Action = action;
}
