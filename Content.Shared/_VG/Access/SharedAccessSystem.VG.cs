// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Jobs;
using Content.Shared.Access.Components;
using Content.Shared.Roles;
using Robust.Shared.Configuration;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Access.Systems;

public abstract partial class SharedAccessSystem
{
    [Dependency] private IConfigurationManager _vgConfig = default!;

    /// <summary>
    ///     vg13 <c>/datum/job/proc/get_access()</c>: the job's minimal access list, or its wide one when
    ///     <c>vg.jobs_minimal_access</c> is off. False for a job vg13 doesn't have.
    /// </summary>
    private bool VgSetAccessToJob(EntityUid uid, JobPrototype job, AccessComponent access)
    {
        if (!ProtoMan.TryIndex<VgJobPrototype>(job.ID, out var vg))
            return false;

        access.Tags.Clear();
        access.Tags.UnionWith(_vgConfig.GetCVar(VgCCVars.JobsMinimalAccess) ? vg.MinimalAccess : vg.Access);
        Dirty(uid, access);
        return true;
    }
}
