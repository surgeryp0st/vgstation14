using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;

namespace Content.Shared._VG.Body;

/// <summary>
///     Washes blood stains off (vg13 clean_blood()): scrubbing something with soap, which SS14 already uses to clean
///     off forensic evidence, also takes off its <see cref="VgBloodStainedComponent"/>.
/// </summary>
public sealed partial class VgBloodStainSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CleansForensicsComponent, CleanForensicsDoAfterEvent>(OnCleaned);
    }

    private void OnCleaned(Entity<CleansForensicsComponent> ent, ref CleanForensicsDoAfterEvent args)
    {
        if (args.Cancelled || args.Args.Target is not { } target)
            return;

        RemComp<VgBloodStainedComponent>(target);
        RemComp<Content.Shared._VG.Cleaning.VgTrackBloodComponent>(target);
    }
}
