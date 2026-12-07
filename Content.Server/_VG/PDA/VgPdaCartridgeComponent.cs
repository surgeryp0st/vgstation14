namespace Content.Server._VG.PDA;

/// <summary>
///     vg13 /obj/item/weapon/cartridge (PDA/cart/): a ROM cartridge. In a PDA it adds its applications to the menu,
///     and Eject on the main menu takes them away again. What vg13 keeps on a cartridge's application datums (the
///     chosen monitor, the status display's lines, the signaler's frequency) is kept here, so it stays with the
///     cartridge.
/// </summary>
[RegisterComponent]
public sealed partial class VgPdaCartridgeComponent : Component
{
    /// <summary>
    ///     vg13 starting_apps, by <see cref="VgPdaSystem.AppInfo"/> id. Ids of applications that are not ported yet are
    ///     listed too and skipped when the cartridge goes in.
    /// </summary>
    [DataField]
    public List<string> Apps = new();

    /// <summary>vg13 /datum/pda_app/cart/virus charges.</summary>
    [DataField]
    public int Charges = 5;

    /// <summary>vg13 /obj/item/radio/integrated/signal frequency and code.</summary>
    [DataField]
    public int Frequency = 1457;

    [DataField]
    public int Code = 30;

    public TimeSpan LastSignal;

    /// <summary>vg13 power_monitor.powmonitor: the power monitoring computer it reads through.</summary>
    public EntityUid? PowerMonitor;

    /// <summary>vg13 alert_monitor.alertmonitor.</summary>
    public EntityUid? AlertMonitor;

    /// <summary>vg13 status_display.message1 and message2.</summary>
    public string Message1 = string.Empty;
    public string Message2 = string.Empty;

    /// <summary>vg13 honk.last_honk.</summary>
    public TimeSpan LastHonk;

    /// <summary>vg13 medical_records.active1 and security_records.active1: the open record's number.</summary>
    public uint? MedRecord;
    public uint? SecRecord;

    /// <summary>vg13 /obj/item/weapon/cartridge/camera stored_photos and photo_number.</summary>
    public List<VgStoredPhoto> StoredPhotos = new();
    public int PhotoNumber;

    /// <summary>The stored photo that goes with the next messages (vg13 asks at each message).</summary>
    public int? AttachPhoto;
}
