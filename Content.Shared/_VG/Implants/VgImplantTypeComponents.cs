using Robust.Shared.Audio;

namespace Content.Shared._VG.Implants;

/// <summary>
///     vg13 explosive implant: blows its host up on a code phrase anyone says nearby, or on <c>*deathgasp</c>.
///     The nuclear operative one only has the deathgasp and shrugs off EMPs.
/// </summary>
[RegisterComponent]
public sealed partial class VgExplosiveImplantComponent : Component
{
    [DataField]
    public string Phrase = "supercalifragilisticexpialidocious";

    /// <summary>
    ///     vg13 explosive/nuclear: no phrase, EMP-proof.
    /// </summary>
    [DataField]
    public bool Nuclear;

    /// <summary>
    ///     vg13 explosion(T, 1, 3, 4, 6).
    /// </summary>
    [DataField]
    public int Devastation = 1;

    [DataField]
    public int Heavy = 3;

    [DataField]
    public int Light = 4;
}

/// <summary>
///     vg13 chem implant: 50 units, loaded by syringe while in its case, all injected on <c>*deathgasp</c>.
/// </summary>
[RegisterComponent]
public sealed partial class VgChemImplantComponent : Component
{
    [DataField]
    public string Solution = "chem";
}

/// <summary>
///     vg13 death alarm implant: says on the common channel where its host died.
/// </summary>
[RegisterComponent]
public sealed partial class VgDeathAlarmComponent : Component
{
    [DataField]
    public string MobName = "Will Robinson";

    [DataField]
    public bool Done;
}

/// <summary>
///     vg13 pax implant: its host can't bring themselves to hurt anyone, while it's fed (it eats the host's nutrition)
///     and not held back by 15 units of methylin. Dies when taken out.
/// </summary>
[RegisterComponent]
public sealed partial class VgPaxImplantComponent : Component
{
    [DataField]
    public bool Alive;

    [DataField]
    public bool Debounce;

    [DataField]
    public TimeSpan NextProcess;
}

/// <summary>
///     vg13 holy implant: the chants of a thousand chaplains.
/// </summary>
[RegisterComponent]
public sealed partial class VgHolyImplantComponent : Component
{
    [DataField, Content.Shared.Audio.AllowStereo] // played globally to the host
    public List<SoundSpecifier> Chants = new();
}

/// <summary>
///     vg13 adrenalin implant: on <c>*pale</c>, clears stuns, knockdowns and paralysis.
/// </summary>
[RegisterComponent]
public sealed partial class VgAdrenalinImplantComponent : Component;

/// <summary>
///     vg13 compressed matter implant: holds one item, scanned in by its implanter, and puts it in its host's hands on
///     the chosen emote.
/// </summary>
[RegisterComponent]
public sealed partial class VgCompressedImplantComponent : Component
{
    public const string ContainerId = "vg-compressed";
}

/// <summary>
///     vg13 implanter/compressed: scans an item into its compressed matter implant, and won't implant until it has.
/// </summary>
[RegisterComponent]
public sealed partial class VgCompressedImplanterComponent : Component;

/// <summary>
///     vg13 uplink implant activate(): opens its uplink for the host.
/// </summary>
[RegisterComponent]
public sealed partial class VgOpenUplinkOnTriggerComponent : Component;
