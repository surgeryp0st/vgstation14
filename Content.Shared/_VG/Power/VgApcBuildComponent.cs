// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Power;

/// <summary>
///     vg13's APC as it's built and opened (apc.dm): its cover, its power control board, its removable cell and the
///     terminal that wires it to the cable under it. The APC's own battery is the cell's charge while a cell is in.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgApcBuildComponent : Component
{
    /// <summary>vg13 opened: 0 closed, 1 open, 2 cover knocked off.</summary>
    [DataField, AutoNetworkedField]
    public int Cover;

    /// <summary>vg13 has_electronics: 0 none, 1 plugged in, 2 screwed in.</summary>
    [DataField, AutoNetworkedField]
    public int Electronics = 2;

    /// <summary>vg13 coverlocked: the cover can't be pried open while it works.</summary>
    [DataField, AutoNetworkedField]
    public bool CoverLocked = true;

    /// <summary>vg13 locked: the interface takes orders only from silicons until an ID with access unlocks it.</summary>
    [DataField, AutoNetworkedField]
    public bool Locked = true;

    /// <summary>vg13 stat BROKEN: it doesn't work until a new frame replaces the damaged one.</summary>
    [DataField, AutoNetworkedField]
    public bool Broken;

    /// <summary>Whether it starts with a terminal (vg13 init(): a mapped APC makes its own).</summary>
    [DataField]
    public bool StartTerminal = true;

    /// <summary>vg13 cell_type: the capacity of the cell it starts with, in vg13 units; 0 for none.</summary>
    [DataField]
    public float StartCell = 2500;

    [ViewVariables]
    public EntityUid? Terminal;
}

/// <summary>vg13 Topic(): who the APC's interface obeys.</summary>
public static class VgApcInterface
{
    /// <summary>
    ///     vg13 <c>if(!(issilicon(usr) || isAdminGhost(usr)) && locked) return</c>: a locked vg APC obeys silicons only,
    ///     an unlocked one anyone. Null for an APC that isn't vg13's, which goes by its access reader.
    /// </summary>
    public static bool? Allowed(IEntityManager entMan, EntityUid user, EntityUid apc)
    {
        if (!entMan.TryGetComponent(apc, out VgApcBuildComponent? build))
            return null;
        return !build.Locked || entMan.HasComponent<Content.Shared.Silicons.Laws.Components.SiliconLawBoundComponent>(user);
    }
}

/// <summary>vg13 /obj/item/mounted/frame/apc_frame: only one APC to an area.</summary>
[RegisterComponent]
public sealed partial class VgApcFrameComponent : Component;

/// <summary>vg13 /obj/machinery/power/terminal under an APC.</summary>
[RegisterComponent]
public sealed partial class VgApcTerminalComponent : Component;

[Serializable, NetSerializable]
public enum VgApcVisuals : byte
{
    /// <summary>The open APC's icon (apc1, apc2, apcmaint), or empty while closed.</summary>
    Cover,
}

/// <summary>vg13 Topic() "lock": the interface toggles the cover lock.</summary>
[Serializable, NetSerializable]
public sealed class VgApcCoverLockMessage : BoundUserInterfaceMessage;
