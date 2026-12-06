using Content.Shared._VG.Kitchen;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/bunsen_burner (xenoarchaeology/tools/bunsen_burner.dm): burns plasma, glycerol, welding fuel
///     or ethanol from its 250 unit tank to heat the container on it, and is a cooktop while lit. See
///     <see cref="VgBunsenBurnerSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgBunsenBurnerComponent : Component
{
    [DataField]
    public VgBunsenState State = VgBunsenState.Off;

    [DataField]
    public string Solution = "fuel";

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan NextTick;
}
