// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Jobs;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgAccessTest
{
    /// <summary>
    ///     A vg13 job's ID has vg13's minimal access, or its wide list with vg.jobs_minimal_access off; the new
    ///     levels can be granted at the ID computer and are part of all access.
    /// </summary>
    [Test]
    public async Task JobsHaveVg13Access()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var access = server.System<SharedAccessSystem>();
            var doctor = proto.Index<JobPrototype>("MedicalDoctor");
            var id = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            var comp = entMan.GetComponent<AccessComponent>(id);

            access.SetAccessToJob(id, doctor, false);
            Assert.That(comp.Tags.Select(t => t.Id), Is.EquivalentTo(new[] { "Medical", "VgMorgue", "VgSurgery", "VgVirology" }));

            server.CfgMan.SetCVar(VgCCVars.JobsMinimalAccess, false);
            access.SetAccessToJob(id, doctor, false);
            Assert.That(comp.Tags.Select(t => t.Id), Does.Contain("Chemistry").And.Contain("VgEva"));
            server.CfgMan.SetCVar(VgCCVars.JobsMinimalAccess, true);

            access.SetAccessToJob(id, proto.Index<JobPrototype>("Passenger"), false);
            Assert.That(comp.Tags, Is.Empty, "assistants have no access");

            access.SetAccessToJob(id, proto.Index<JobPrototype>("Captain"), false);
            var station = proto.Index<AccessGroupPrototype>("VgStation").Tags;
            Assert.That(comp.Tags, Is.EquivalentTo(station));

            var all = proto.Index<AccessGroupPrototype>("AllAccess").Tags;
            var console = entMan.SpawnEntity("ComputerId", map.GridCoords);
            var grantable = entMan.GetComponent<IdCardConsoleComponent>(console).AccessLevels;
            Assert.Multiple(() =>
            {
                foreach (var level in station)
                {
                    Assert.That(all, Does.Contain(level), $"{level} is not in AllAccess");
                    Assert.That(grantable, Does.Contain(level), $"{level} can't be granted at the ID computer");
                }

                // Every level a job has exists.
                foreach (var job in proto.EnumeratePrototypes<VgJobPrototype>())
                {
                    foreach (var level in job.Access.Concat(job.MinimalAccess))
                    {
                        Assert.That(proto.HasIndex(level), $"{job.ID}: no access level {level}");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
