using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Smoking;

/// <summary>A vg13 lighter or match: unlit, lit, or (matches only) burnt.</summary>
[Serializable, NetSerializable]
public enum VgFlameState : byte
{
    Unlit,
    Lit,
    Burnt,
}

[Serializable, NetSerializable]
public enum VgFlameVisuals : byte
{
    State,
}

/// <summary>vg13 /matchbox/update_icon(): how full it looks.</summary>
[Serializable, NetSerializable]
public enum VgMatchboxFill : byte
{
    Empty,
    AlmostEmpty,
    AlmostFull,
    Full,
}

[Serializable, NetSerializable]
public enum VgMatchboxVisuals : byte
{
    Fill,
}

/// <summary>
///     vg13 /obj/item/weapon/lighter (cigs_lighters.dm): a lighter with vg13's fuel (one used each lighting and every
///     10 s lit), its chance of failing to light as it runs low, oxygen needed (but for the shoal lighter), and the
///     Zippo's flourish. Run by the server's VgLighterSystem.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgLighterComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Lit;

    /// <summary>
    ///     Which lighter it looks like: the states <c>[variant]</c> and <c>[variant]-on</c> (and their in-hands) in its
    ///     RSI. vg13's random lighter picks its colour from <see cref="Variants"/> when it spawns.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Variant = "g";

    [DataField]
    public List<string> Variants = new();

    /// <summary>vg13 light_icon: the additive glow drawn over it while lit.</summary>
    [DataField]
    public string LightState = "light";

    /// <summary>vg13 fuel: 20 for a cheap lighter, 100 for a Zippo.</summary>
    [DataField]
    public int Fuel = 20;

    /// <summary>vg13 initial(fuel); refuelling fills to it.</summary>
    [DataField]
    public int MaxFuel = 20;

    /// <summary>vg13 requires_oxygen: false for the shoal lighter, which works in nitrogen.</summary>
    [DataField]
    public bool RequiresOxygen = true;

    /// <summary>vg13 /lighter/zippo: always lights, with its own messages and sounds, and lights cigarettes in style.</summary>
    [DataField]
    public bool Zippo;

    [DataField]
    public SoundSpecifier LightSound = new SoundCollectionSpecifier("VgLighter");

    [DataField]
    public SoundSpecifier OpenSound = new SoundPathSpecifier("/Audio/_VG/Items/zippo_open.ogg");

    [DataField]
    public SoundSpecifier CloseSound = new SoundPathSpecifier("/Audio/_VG/Items/zippo_close.ogg");

    /// <summary>vg13 fueltime: when the next unit of fuel burns.</summary>
    [ViewVariables]
    public TimeSpan NextFuel;

    /// <summary>The name without vg13's "lit " in front.</summary>
    [ViewVariables]
    public string? BaseName;
}

/// <summary>
///     vg13 /obj/item/weapon/match: burns for 10 ticks of 2 s, then is a burnt match; goes out where there's too little
///     oxygen. Struck on a matchbox, lit by anything hot, or (strike-anywhere) struck on anything.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgMatchComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgFlameState State = VgFlameState.Unlit;

    /// <summary>vg13 smoketime: ticks left to burn.</summary>
    [DataField]
    public int Time = 10;

    /// <summary>vg13 /match/strike_anywhere: lights against any object or floor.</summary>
    [DataField]
    public bool StrikeAnywhere;

    [DataField]
    public SoundSpecifier StrikeSound = new SoundPathSpecifier("/Audio/_VG/Items/lighter1.ogg");

    [ViewVariables]
    public string? BaseName;
}

/// <summary>vg13 /obj/item/weapon/storage/fancy/matchbox: matches strike on it; something hot put in lights them all.</summary>
[RegisterComponent]
public sealed partial class VgMatchboxComponent : Component
{
    [DataField]
    public SoundSpecifier StrikeSound = new SoundPathSpecifier("/Audio/_VG/Items/lighter1.ogg");

    /// <summary>vg13 storage_slots: 21 (three rows of seven), what "full" means for its picture.</summary>
    [DataField]
    public int Slots = 21;
}

[Serializable, NetSerializable]
public enum VgLighterLayers : byte
{
    Base,
    Light,
}
