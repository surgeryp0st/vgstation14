using Robust.Shared.GameStates;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13 general record medical fields (datacore.dm p_stat, m_stat), kept on the person since SS14 has no medical
///     records. Crew get one when they spawn with a job; medical HUD wearers see and set it on examine.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(VgMedicalRecordSystem))]
public sealed partial class VgMedicalRecordComponent : Component
{
    /// <summary>
    ///     vg13 p_stat: one of <see cref="VgMedicalRecordSystem.PhysicalStatuses"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Physical = "Active";

    /// <summary>
    ///     vg13 m_stat: one of <see cref="VgMedicalRecordSystem.MentalStatuses"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Mental = "Stable";

    /// <summary>
    ///     vg13 med_record: the notes written in character setup.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Notes = string.Empty;
}
