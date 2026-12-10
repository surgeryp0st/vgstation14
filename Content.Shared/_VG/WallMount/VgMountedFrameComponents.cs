// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.WallMount;

/// <summary>
///     vg13 /obj/item/mounted/frame (mountables.dm, frames.dm): used on a wall next to you, it becomes
///     <see cref="Result"/> on your tile, drawn onto that wall; a wrench takes it back to sheets.
/// </summary>
[RegisterComponent]
public sealed partial class VgMountedFrameComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Result;

    /// <summary>vg13 sheets_refunded: what a wrench gives back (none: it can't be).</summary>
    [DataField]
    public int Refund = 2;

    /// <summary>vg13 frame_material.</summary>
    [DataField]
    public string Material = "Steel";

    /// <summary>vg13 mount_reqs "simfloor" and "nospace": you stand on a floor, not in space.</summary>
    [DataField]
    public bool Floor;

    /// <summary>vg13 pixel_x/pixel_y the result gets: this many pixels toward the wall.</summary>
    [DataField]
    public int Offset;
}

/// <summary>
///     A wall object a tool takes back down to its frame item (vg13: a crowbar prying a wreath off, a welder cutting a
///     cabinet off). Things it holds must be out first, and a cabinet open.
/// </summary>
[RegisterComponent]
public sealed partial class VgWallTakedownComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Frame;

    /// <summary>The tool quality (VgToolUseSystem's names: Prying, Welding, ...).</summary>
    [DataField]
    public string Tool = "Prying";

    [DataField]
    public float Seconds;

    [DataField]
    public string Start = "";

    [DataField]
    public string Done = "";
}
