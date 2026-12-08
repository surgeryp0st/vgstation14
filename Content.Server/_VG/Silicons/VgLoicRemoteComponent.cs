// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Paper;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._VG.Silicons;

/// <summary>vg13 /obj/item/device/loic_remote: the Low Orbit Ion Cannon remote (traitor uplink).</summary>
[RegisterComponent, Access(typeof(VgLoicRemoteSystem))]
[AutoGenerateComponentPause]
public sealed partial class VgLoicRemoteComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(15);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyAt;

    /// <summary>Stands in for vg13's Yes/No alert: use it again within this long to fire.</summary>
    [DataField]
    public TimeSpan ConfirmWindow = TimeSpan.FromSeconds(5);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ConfirmUntil;

    /// <summary>vg13 ion_storm_malicious's sound/AI/ionstorm.ogg (SS14 ships the same sound).</summary>
    [DataField, Content.Shared.Audio.AllowStereo] // an announcement, heard everywhere
    public SoundSpecifier AlertSound = new SoundPathSpecifier("/Audio/Announcements/ion_storm.ogg");

    /// <summary>The report printed at every powered communications console.</summary>
    [DataField]
    public EntProtoId<PaperComponent> ReportPaper = "Paper";
}
