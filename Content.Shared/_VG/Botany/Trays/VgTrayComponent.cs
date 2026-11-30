using Content.Shared.Atmos;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Botany.Trays;

/// <summary>
/// /vg/station13 hydroponics tray features (code/modules/hydroponics/hydro_tray.dm): a lid that seals the plant
/// in its own air (topped up from an inserted gas tank), an internal grow light, labels, and plant bag harvesting.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedVgTraySystem))]
public sealed partial class VgTrayComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool LidClosed;

    [DataField, AutoNetworkedField]
    public bool LightOn;

    /// <summary>
    /// Item slot holding the gas tank that feeds the sealed tray.
    /// </summary>
    [DataField]
    public string TankSlotId = "vg_tray_tank";

    /// <summary>
    /// Volume of the air sealed inside the tray when the lid is closed, in litres. Small enough that a standard
    /// oxygen tank (about 2 mol) can fill it a couple of times over.
    /// </summary>
    [DataField]
    public float Volume = 20f;

    /// <summary>
    /// Pressure the gas tank keeps the sealed tray at, in kPa.
    /// </summary>
    [DataField]
    public float TargetPressure = Atmospherics.OneAtmosphere;

    /// <summary>
    /// The sealed air. Only exists (server-side) while the lid is closed.
    /// </summary>
    [ViewVariables]
    [Access(typeof(SharedVgTraySystem), Other = AccessPermissions.ReadWriteExecute)] // admins and tests may edit it
    public GasMixture? Air;

    [DataField]
    public SoundSpecifier LidCloseSound = new SoundPathSpecifier("/Audio/Effects/spray2.ogg");

    [DataField]
    public SoundSpecifier LidOpenSound = new SoundPathSpecifier("/Audio/Machines/door_lock_off.ogg");

    [DataField]
    public SoundSpecifier LightSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");
}

/// <summary>
/// Put on the plant growing in a tray while the tray's lid is closed, so atmos reads the tray's sealed air.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgInClosedTrayComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Tray;
}

/// <summary>
/// Raised on a tray when someone picks "Set label"; the server asks them for the text.
/// </summary>
[ByRefEvent]
public readonly record struct VgTrayLabelRequestEvent(EntityUid User);
