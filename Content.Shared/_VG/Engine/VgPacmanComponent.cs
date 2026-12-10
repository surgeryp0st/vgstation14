// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/power/port_gen/pacman (modules/power/port_gen.dm): a portable generator burning sheets.
///     Bolted down and switched on, every 2 s it puts power_gen × output on the wire under it and burns output /
///     time_per_sheet of a sheet; it heats up with the output and blows up past 300.
/// </summary>
[RegisterComponent]
public sealed partial class VgPacmanComponent : Component
{
    /// <summary>vg13 sheet_path: the fuel.</summary>
    [DataField(required: true)]
    public ProtoId<StackPrototype> Fuel;

    /// <summary>vg13 initial power_gen: watts per output level with basic parts.</summary>
    [DataField]
    public float BasePower = 5000;

    /// <summary>vg13 time_per_sheet: machine ticks a sheet lasts at output 1.</summary>
    [DataField]
    public float TimePerSheet = 40;

    /// <summary>vg13 overheat(): the explosion's devastation, heavy and light ranges.</summary>
    [DataField]
    public int[] Explosion = { 2, 5, 2 };

    /// <summary>vg13 icon_state while running (portgen0 when off).</summary>
    [DataField]
    public string ActiveState = "portgen1";

    [ViewVariables]
    public bool Active;

    /// <summary>vg13 power_gen, after RefreshParts().</summary>
    [ViewVariables]
    public float PowerGen = 5000;

    /// <summary>vg13 power_output: 1 to 4 (more when emagged).</summary>
    [DataField]
    public int Output = 1;

    [DataField]
    public int Sheets;

    /// <summary>vg13 max_sheets: matter bin rating² × 50.</summary>
    [ViewVariables]
    public int MaxSheets = 100;

    /// <summary>vg13 sheet_left: what's left of the sheet burning.</summary>
    [ViewVariables]
    public float SheetLeft;

    [ViewVariables]
    public float Heat;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

[Serializable, NetSerializable]
public enum VgPacmanVisuals : byte
{
    State,
}
