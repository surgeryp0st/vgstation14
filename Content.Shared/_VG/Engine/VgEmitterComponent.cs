// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/power/emitter (emitter.dm): welded down on a wire and switched on, it draws 300 W from the
///     wire under it and keeps a constant beam going the way it faces (<c>VgEmitterSystem</c>, server-side).
/// </summary>
[RegisterComponent]
public sealed partial class VgEmitterComponent : Component
{
    [ViewVariables]
    public bool Active;

    /// <summary>vg13 powered: the wire gave it enough power on its last check.</summary>
    [ViewVariables]
    public bool Powered;

    /// <summary>vg13 locked: the controls take an ID with access to unlock.</summary>
    [DataField]
    public bool Locked;

    /// <summary>vg13 beam_power: the beam's strength at full power.</summary>
    [DataField]
    public float BeamPower = 1f;

    /// <summary>vg13 min_satisfaction: below this share of its draw it shuts the beam off.</summary>
    [DataField]
    public float MinSatisfaction = 0.3f;

    /// <summary>vg13 active_power_usage, in W.</summary>
    [DataField]
    public float ActiveLoad = 300f;

    /// <summary>The beam's strength now: <see cref="BeamPower"/> times the share of its draw it got.</summary>
    [ViewVariables]
    public float Power;

    /// <summary>The beam's pieces, one a tile after the emitter's own.</summary>
    [ViewVariables]
    public List<EntityUid> Beam = new();

    /// <summary>vg13 beam target: what the beam ends on.</summary>
    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public TimeSpan NextLayout;

    [ViewVariables]
    public TimeSpan NextProcess;

    /// <summary>vg13 last_shot, fire_delay and shot_number: the bursts of sparks while it fires.</summary>
    [ViewVariables]
    public TimeSpan NextShot;

    [ViewVariables]
    public int ShotNumber;
}

/// <summary>vg13 /obj/effect/beam/emitter: one tile of an emitter's beam.</summary>
[RegisterComponent]
public sealed partial class VgEmitterBeamComponent : Component;

[Serializable, NetSerializable]
public enum VgEmitterVisuals : byte
{
    /// <summary>vg13 state: 0 loose, 1 bolted, 2 welded (emitter0..2).</summary>
    State,
    /// <summary>The emitter-beam overlay: switched on with enough power.</summary>
    Firing,
    /// <summary>The emitter-lock overlay.</summary>
    Locked,
}
