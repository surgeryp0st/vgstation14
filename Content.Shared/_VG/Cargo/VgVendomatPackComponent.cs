// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Cargo;

/// <summary>
///     vg13's <c>/obj/structure/vendomatpack</c> (code/game/machinery/vending_packs.dm): dragged onto its vending
///     machine, it refills it in three seconds and leaves four sheets of cardboard.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgVendomatPackComponent : Component
{
    /// <summary>vg13's targetvendomat: the vending machine it fits (that prototype, its parents or its children).</summary>
    [DataField(required: true)]
    public EntProtoId Target;

    [DataField]
    public EntProtoId Leftover = "MaterialCardboard1";

    [DataField]
    public int LeftoverAmount = 4;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);
}

/// <summary>Refilling a vending machine from the <see cref="DoAfterArgs.Used"/> recharge pack.</summary>
[Serializable, NetSerializable]
public sealed partial class VgVendomatRefillDoAfterEvent : SimpleDoAfterEvent;
