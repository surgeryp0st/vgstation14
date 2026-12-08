// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Lighting;

/// <summary>
///     vg13's light replacer (code/game/objects/items/devices/lightreplacer.dm): a supply and a waste light box, glass
///     and cardboard. Clicking a fixture's tile puts in the best light from the supply box when it's better than the
///     fixture's, and the old one goes to waste; clicking a tile without a fixture picks up the lights on it. The window
///     builds lights from glass, recycles a box's lights into glass and folds new boxes from cardboard. Server-side.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgLightReplacerComponent : Component
{
    public const string SupplySlot = "vg_light_supply";
    public const string WasteSlot = "vg_light_waste";

    /// <summary>vg13 CC_PER_SHEET_GLASS.</summary>
    public const int GlassPerSheet = 3750;

    /// <summary>vg13 device_mode LIGHTREPLACER_ADVANCED: smart lights with a colour, brightness and frequency.</summary>
    [DataField]
    public bool Advanced;

    [DataField]
    public int Glass;

    [DataField]
    public int GlassMax = 5 * GlassPerSheet;

    [DataField]
    public int Cardboard;

    [DataField]
    public int CardboardMax = 5;

    /// <summary>vg13 /loaded: full of glass and cardboard when spawned.</summary>
    [DataField]
    public bool StartFull;

    /// <summary>The supply box it spawns with.</summary>
    [DataField]
    public EntProtoId? StartSupply;

    /// <summary>The waste box it spawns with.</summary>
    [DataField]
    public EntProtoId? StartWaste;

    /// <summary>vg13 /obj/item/weapon/storage/box/lights/empty, folded from cardboard.</summary>
    [DataField]
    public EntProtoId EmptyBox = "VgBoxLightsEmpty";

    /// <summary>vg13 current_shape: Tube or Bulb.</summary>
    [DataField]
    public string Shape = "Tube";

    /// <summary>vg13 current_type: Standard, High Efficiency or Smart.</summary>
    [DataField]
    public string Type = "Standard";

    /// <summary>What it builds: "shape/type" -> light. vg13 light_types.</summary>
    [DataField]
    public Dictionary<string, EntProtoId> Builds = new()
    {
        ["Tube/Standard"] = "VgLightTube",
        ["Tube/High Efficiency"] = "VgLightTubeHighEfficiency",
        ["Tube/Smart"] = "VgLightTubeSmart",
        ["Bulb/Standard"] = "VgLightBulb",
        ["Bulb/High Efficiency"] = "VgLightBulbHighEfficiency",
        ["Bulb/Smart"] = "VgLightBulbSmart",
    };

    /// <summary>vg13 prod_quality: the switch count built lights start with.</summary>
    [DataField]
    public int ProdQuality = 30;

    /// <summary>vg13 prod_eff: glass spent is the light's glass times this.</summary>
    [DataField]
    public float ProdEff = 1.5f;

    [DataField]
    public string Color = "#FFFFFF";

    [DataField]
    public int Brightness = 6;

    [DataField]
    public int Frequency = 1500;

    /// <summary>vg13 emagged: every light it puts in is rigged.</summary>
    [DataField]
    public bool Emagged;

    [DataField]
    public SoundSpecifier ReplaceSound = new SoundPathSpecifier("/Audio/_VG/Machines/click.ogg");

    [DataField]
    public SoundSpecifier EmagSound = new SoundCollectionSpecifier("sparks");
}

[Serializable, NetSerializable]
public enum VgLightReplacerVisuals : byte
{
    Emagged,
}
