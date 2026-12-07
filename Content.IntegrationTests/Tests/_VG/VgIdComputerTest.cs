// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Access;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.NanoUI;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgIdComputerTest
{
    /// <summary>
    ///     vg13's Identification Computer: nothing changes without an authorizing card; with one, the target card
    ///     can be assigned a job (with its access), given single access levels and renamed, and a report prints.
    /// </summary>
    [Test]
    public async Task AssignsJobsAndAccess()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid computer = default, target = default, user = default;
        await server.WaitAssertion(() =>
        {
            var slots = server.System<ItemSlotsSystem>();
            computer = entMan.SpawnEntity("ComputerId", map.GridCoords);
            Assert.That(entMan.HasComponent<VgIdComputerComponent>(computer), "SS14's console is vg13's");
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var console = entMan.GetComponent<IdCardConsoleComponent>(computer);
            var hop = entMan.SpawnEntity("HoPIDCard", map.GridCoords);
            target = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            var tags = entMan.GetComponent<AccessComponent>(target).Tags;
            var card = entMan.GetComponent<IdCardComponent>(target);

            void Act(string action, params (string, string)[] args)
            {
                var ev = new VgNanoActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(computer, ref ev);
            }

            Assert.That(slots.TryInsert(computer, console.TargetIdSlot, target, null));
            Act("assign", ("assign_target", "MedicalDoctor"));
            Assert.That(tags, Is.Empty, "no authorizing card");

            // A card without ID Computer access doesn't authorize.
            var plain = entMan.SpawnEntity("PassengerIDCard", map.GridCoords);
            Assert.That(slots.TryInsert(computer, console.PrivilegedIdSlot, plain, null));
            Assert.That(server.System<VgIdComputerSystem>().Authenticated(computer), Is.False);
            Assert.That(slots.TryEject(computer, console.PrivilegedIdSlot, null, out _));

            Assert.That(slots.TryInsert(computer, console.PrivilegedIdSlot, hop, null));
            Assert.That(server.System<VgIdComputerSystem>().Authenticated(computer), "the HoP's card authorizes");

            Act("assign", ("assign_target", "MedicalDoctor"));
            Assert.That(tags.Select(t => t.Id), Is.EquivalentTo(new[] { "Medical", "VgMorgue", "VgSurgery", "VgVirology" }));
            Assert.That(card.LocalizedJobTitle, Is.EqualTo("Medical Doctor"));

            Act("access", ("access_target", "VgEva"), ("allowed", "0"));
            Assert.That(tags.Select(t => t.Id), Does.Contain("VgEva"));
            Act("access", ("access_target", "VgEva"), ("allowed", "1"));
            Assert.That(tags.Select(t => t.Id), Does.Not.Contain("VgEva"));
            Act("access", ("access_target", "CentralCommand"), ("allowed", "0"));
            Assert.That(tags.Select(t => t.Id), Does.Not.Contain("CentralCommand"), "only the station's levels");

            Act("assign", ("assign_target", "Custom"), ("value", "Space Lawyer"));
            Assert.That(card.LocalizedJobTitle, Is.EqualTo("Space Lawyer"));
            Assert.That(tags, Has.Count.EqualTo(4), "a custom title keeps the access");

            Act("reg", ("value", "Urist McTest"));
            Assert.That(card.FullName, Is.EqualTo("Urist McTest"));

            Assert.DoesNotThrow(() => server.System<VgNanoUiSystem>().GetData(computer, user), "the window has data");
            Act("print");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 6));

        await server.WaitAssertion(() =>
        {
            var papers = new List<string>();
            var query = entMan.EntityQueryEnumerator<PaperComponent, MetaDataComponent>();
            while (query.MoveNext(out var paper, out var meta))
            {
                if (meta.EntityName == "access report")
                    papers.Add(paper.Content);
            }

            Assert.That(papers, Has.Count.EqualTo(1));
            Assert.That(papers[0], Does.Contain("Urist McTest").And.Contain("Morgue"));
        });

        await pair.CleanReturnAsync();
    }
}
