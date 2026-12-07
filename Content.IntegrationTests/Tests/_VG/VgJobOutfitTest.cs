// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Shared._VG.Jobs;
using Content.Shared.Access.Components;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgJobOutfitTest
{
    /// <summary>
    ///     Every vg13 job, under each of its titles, spawns wearing its outfit, with the ID worn and the PDA
    ///     where vg13 puts it.
    /// </summary>
    [Test]
    public async Task JobsSpawnInTheirOutfits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var spawning = server.System<StationSpawningSystem>();
            var inventory = server.System<InventorySystem>();
            var jobs = server.ProtoMan.EnumeratePrototypes<VgJobPrototype>().ToList();
            Assert.That(jobs, Has.Count.GreaterThan(30));

            Assert.Multiple(() =>
            {
                foreach (var job in jobs)
                {
                    foreach (var title in job.AltTitles.Select(t => (string?) t).Prepend(null))
                    {
                        var profile = new HumanoidCharacterProfile();
                        var settings = profile.Vg.Clone();
                        if (title != null)
                            settings.JobTitles[job.ID] = title;
                        profile = profile.WithVg(settings);

                        var mob = spawning.SpawnPlayerMob(map.GridCoords, job.ID, profile, null);
                        var outfit = job.OutfitOf(title);
                        var what = $"{job.ID} ({title ?? "default"})";

                        foreach (var (slot, item) in outfit.Equipment)
                        {
                            Assert.That(inventory.TryGetSlotEntity(mob, slot, out var worn), Is.True, $"{what}: nothing in {slot}");
                            // The backpack follows the character's backpack preference.
                            if (worn != null && slot != "back")
                                Assert.That(entMan.GetComponent<MetaDataComponent>(worn.Value).EntityPrototype?.ID, Is.EqualTo(item.Id), $"{what}: {slot}");
                        }

                        if (title != null)
                        {
                            Assert.That(entMan.TryGetComponent<Content.Server._VG.Jobs.VgJobTitleComponent>(mob, out var spawned) ? spawned.Title : null,
                                Is.EqualTo(VgJobPrototype.TitleName(title)), $"{what}: title for the greeting");
                        }

                        if (outfit.Pda != null)
                        {
                            Assert.That(inventory.TryGetSlotEntity(mob, "id", out var id) && entMan.HasComponent<IdCardComponent>(id),
                                Is.True, $"{what}: no ID worn");
                            Assert.That(inventory.TryGetSlotEntity(mob, outfit.PdaSlot, out var pda) && entMan.HasComponent<PdaComponent>(pda),
                                Is.True, $"{what}: no PDA in {outfit.PdaSlot}");
                        }

                        entMan.DeleteEntity(mob);
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
