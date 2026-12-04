using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     vg13 /obj/item/floral_somatoray (floral_somatoray.dm): set to a gene group (use in hand to cycle), it charges for a
///     second while you stand still and fires radiation at a tray (50% to mutate that group) or a mob within 7 tiles.
///     Emagged, it picks groups at random, mutates every group at 50% and hurts plant people. The mode is networked for
///     the sprite; the rest is the server's.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgFloralSomatorayComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgPlantGene Mode = VgPlantGene.Phytochemistry;

    [DataField, AutoNetworkedField]
    public bool Emagged;

    /// <summary>vg13 world.view.</summary>
    [DataField]
    public float Range = 7;

    /// <summary>vg13 charge_speed: 10 ticks.</summary>
    [DataField]
    public TimeSpan ChargeTime = TimeSpan.FromSeconds(1);

    [DataField]
    public SoundSpecifier ModeSound = new SoundPathSpecifier("/Audio/_VG/weapons/egun_toggle_noammo.ogg");

    [DataField]
    public SoundSpecifier ChargeSound = new SoundPathSpecifier("/Audio/_VG/weapons/wave_reversed_and_longer.ogg");

    [DataField]
    public SoundSpecifier FireSound = new SoundPathSpecifier("/Audio/_VG/weapons/wave.ogg");

    /// <summary>vg13 genes: each group's colour, drawn on the somatoray.</summary>
    public static readonly Dictionary<VgPlantGene, Color> Colors = new()
    {
        [VgPlantGene.Phytochemistry] = Color.FromHex("#81FFEB"),
        [VgPlantGene.Morphology] = Color.FromHex("#FF81AA"),
        [VgPlantGene.Bioluminescence] = Color.FromHex("#81B4FF"),
        [VgPlantGene.Ecology] = Color.FromHex("#FFB781"),
        [VgPlantGene.Ecophysiology] = Color.FromHex("#9781FF"),
        [VgPlantGene.Metabolism] = Color.FromHex("#E9FF81"),
        [VgPlantGene.Development] = Color.FromHex("#F681FF"),
        [VgPlantGene.Xenophysiology] = Color.FromHex("#8AFF81"),
    };
}

[Serializable, NetSerializable]
public enum VgFloralSomatorayLayers : byte
{
    Color,
    Glint,
    Emagged,
}

[Serializable, NetSerializable]
public sealed partial class VgSomatorayDoAfterEvent : SimpleDoAfterEvent;
