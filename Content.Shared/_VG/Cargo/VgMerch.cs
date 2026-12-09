// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Cargo;

/// <summary>One thing Central Command's store sells (vg13's <c>/datum/storeitem</c>, code/modules/store/items.dm).</summary>
[Prototype("vgStoreItem")]
public sealed partial class VgStoreItemPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    [DataField(required: true)]
    public EntProtoId Entity;

    [DataField]
    public int Cost;

    [DataField]
    public string Category = "Misc";

    /// <summary>How many the store has for the round; -1 is unlimited.</summary>
    [DataField]
    public int Stock = -1;

    /// <summary>Only sold on this holiday.</summary>
    [DataField]
    public string? Holiday;

    /// <summary>The order the categories come in, vg13's.</summary>
    public static readonly string[] Categories = { "Food", "Tools", "Electronics", "Toys", "Clothing", "Luxury", "ZAM!", "Holiday Special", "Misc" };
}

/// <summary>vg13's <c>/obj/machinery/computer/merch</c>: buys from Central Command's store with an ID card.</summary>
[RegisterComponent]
public sealed partial class VgMerchComputerComponent : Component
{
    /// <summary>vg13's do_after(20) while checking out.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    [DataField]
    public SoundSpecifier Typing = new SoundCollectionSpecifier("VgTyping");

    [DataField]
    public SoundSpecifier Beam = new SoundPathSpecifier("/Audio/_VG/weapons/emitter2.ogg");

    [DataField]
    public SoundSpecifier Alert = new SoundPathSpecifier("/Audio/_VG/Machines/alert.ogg");

    /// <summary>vg13's machine_id.</summary>
    public string MachineId = string.Empty;

    public bool Dispensing;
}

[Serializable, NetSerializable]
public sealed partial class VgMerchBuyDoAfterEvent : DoAfterEvent
{
    public string Item = string.Empty;
    public int? Pin;

    public VgMerchBuyDoAfterEvent(string item, int? pin)
    {
        Item = item;
        Pin = pin;
    }

    public override DoAfterEvent Clone() => this;
}
