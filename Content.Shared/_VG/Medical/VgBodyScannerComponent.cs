using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13 /obj/machinery/bodyscanner (adv_med.dm): lie someone down in it and it shows their full scan.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class VgBodyScannerComponent : Component
{
    public const string ContainerId = "vg-body-scanner";

    /// <summary>
    ///     vg13 scanning: round(total scanning module rating / 3). From 3 up the scan lists every chemical, and saying
    ///     "print" near the machine prints it.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Scanning = 1;

    /// <summary>
    ///     vg13 emagged: the X-ray dosage limiter is off, and whoever's inside takes radiation.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Emagged;

    /// <summary>
    ///     vg13 <c>occupant.apply_radiation(12, RAD_EXTERNAL)</c> each process() while emagged.
    /// </summary>
    [DataField]
    public float EmagRadiation = 12;

    /// <summary>
    ///     vg13 machinery process() rate.
    /// </summary>
    [DataField]
    public TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProcess;

    [DataField]
    public SoundSpecifier PrintSound = new SoundPathSpecifier("/Audio/_VG/Effects/fax.ogg",
        AudioParams.Default.WithVolume(-6).WithVariation(0.125f));
}

[Serializable, NetSerializable]
public enum VgBodyScannerUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgBodyScannerVisuals : byte
{
    Occupied,
}

/// <summary>
///     vg13 format_occupant_data(), in three parts: the HTML before the organ table, its rows, and the HTML after it.
///     The client draws the table, as vg13's browser did.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgBodyScannerState(string header, List<VgBodyScannerRow> rows, string footer) : BoundUserInterfaceState
{
    public readonly string Header = header;
    public readonly List<VgBodyScannerRow> Rows = rows;
    public readonly string Footer = footer;
}

/// <summary>
///     A row of vg13's organ table, each cell vg13 HTML.
/// </summary>
[Serializable, NetSerializable]
public sealed record VgBodyScannerRow(string Organ, string Burn, string Brute, string Other);

/// <summary>
///     vg13's Print link.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgBodyScannerPrintMessage : BoundUserInterfaceMessage;
