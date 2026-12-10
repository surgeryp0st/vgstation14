// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.WallMount;

/// <summary>
///     vg13's buildstage on wall machines built from a frame (alarm.dm air and fire alarms): 0 the bare frame (a board
///     goes in, a wrench takes it off the wall), 1 the board in (cable wires it, a crowbar pries the board out), 2 built
///     (with the wires exposed, wirecutters take the wiring out). Below 2 the wires stay exposed and it doesn't work.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgWallBuildComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Stage = 2;

    [DataField(required: true)]
    public EntProtoId Board;

    [DataField(required: true)]
    public EntProtoId Frame;

    /// <summary>Lengths of cable it's wired with, and gives back.</summary>
    [DataField]
    public int Cable = 5;

    /// <summary>
    ///     Seconds the wirecutters take to cut the wiring out; 0: they do it at once, but only once every wire is
    ///     cut (the air alarm).
    /// </summary>
    [DataField]
    public float CutSeconds;
}

[Serializable, NetSerializable]
public enum VgWallBuildVisuals : byte
{
    Stage,
}
