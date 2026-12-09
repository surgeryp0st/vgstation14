// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.PDA;
using Content.Shared._VG.Jobs;
using Content.Shared._VG.Storage;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Implants;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Events;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Jobs;

/// <summary>
///     Dresses a player in vg13's outfit for their job and title (<see cref="VgJobPrototype"/>, vg13
///     <c>/datum/outfit/proc/equip</c>), and puts the alternative title they picked on the ID, the PDA and the records.
/// </summary>
public sealed partial class VgJobSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private VgStorageSystem _vgStorage = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedSubdermalImplantSystem _implants = default!;
    [Dependency] private VgPdaSystem _pda = default!;

    // SS14's survival boxes come with a nitrogen tank for these (Loadouts/Miscellaneous/survival.yml).
    private static readonly HashSet<string> NitrogenBreathers = new() { "Vox", "SlimePerson" };

    // vg13's plasmamen get their own box with the rest of their gear (VgSpeciesGearSystem).
    private static readonly HashSet<string> OwnSurvivalBox = new() { "Plasmaman" };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InventoryComponent, VgJobGearEvent>(OnGear);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<GeneralRecordCreatedEvent>(OnRecordCreated);
    }

    private void OnGear(Entity<InventoryComponent> ent, ref VgJobGearEvent args)
    {
        if (!_prototypes.TryIndex<VgJobPrototype>(args.Job.Id, out var job))
            return;

        var title = job.TitleOf(args.Profile);
        if (title != null)
            EnsureComp<VgJobTitleComponent>(ent).Title = VgJobPrototype.TitleName(title);

        Equip(ent, job.OutfitOf(title), args.Profile?.Species);
    }

    /// <summary>
    ///     vg13 equip_items(), equip_backbag(), give_implants() and the ID and PDA of spawn_id().
    /// </summary>
    public void Equip(EntityUid mob, VgJobOutfit outfit, string? species = null)
    {
        var coordinates = Transform(mob).Coordinates;

        foreach (var (slot, prototype) in outfit.Equipment)
        {
            var item = Spawn(prototype, coordinates);
            if (!_inventory.TryEquip(mob, item, slot, silent: true, force: true))
                Collect(mob, item);
        }

        if (outfit.Pda is { } pdaPrototype)
        {
            var pda = Spawn(pdaPrototype, coordinates);

            // SS14's PDAs come with the job's ID inside; vg13 wears the ID and carries the PDA.
            if (TryComp<PdaComponent>(pda, out var pdaComp) &&
                _itemSlots.TryEject(pda, pdaComp.IdSlot, null, out var id))
            {
                // vg13 id_type: the department's card in place of SS14's.
                if (outfit.Id is { } card)
                {
                    Del(id.Value);
                    id = Spawn(card, coordinates);
                }

                if (!_inventory.TryEquip(mob, id.Value, "id", silent: true, force: true))
                    Collect(mob, id.Value);
            }

            if (!_inventory.TryEquip(mob, pda, outfit.PdaSlot, silent: true, force: true))
                Collect(mob, pda);
        }

        foreach (var prototype in outfit.Bag)
        {
            if (Survival(prototype, species) is { } wanted)
                Collect(mob, Spawn(wanted, coordinates));
        }

        foreach (var prototype in outfit.Hands)
        {
            var item = Spawn(prototype, coordinates);
            if (!_hands.TryPickupAnyHand(mob, item, checkActionBlocker: false))
                Collect(mob, item);
        }

        _implants.AddImplants(mob, outfit.Implants);
    }

    /// <summary>
    ///     A survival box in the kind the species breathes; null when the species brings its own.
    /// </summary>
    private EntProtoId? Survival(EntProtoId prototype, string? species)
    {
        if (species == null || !prototype.Id.StartsWith("BoxSurvival"))
            return prototype;

        if (OwnSurvivalBox.Contains(species))
            return null;

        if (NitrogenBreathers.Contains(species) && _prototypes.HasIndex<EntityPrototype>(prototype.Id + "Nitrogen"))
            return prototype.Id + "Nitrogen";

        return prototype;
    }

    /// <summary>
    ///     vg13 equip_or_collect(): into the bag on their back, or else a free hand, or else the floor.
    /// </summary>
    private void Collect(EntityUid mob, EntityUid item)
    {
        if (_inventory.TryGetSlotEntity(mob, "back", out var bag) && TryComp<StorageComponent>(bag, out var storage))
        {
            using var spawning = _vgStorage.SpawningContents();
            if (_storage.Insert(bag.Value, item, out _, storageComp: storage, playSound: false))
                return;
        }

        _hands.TryPickupAnyHand(mob, item, checkActionBlocker: false);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (ev.JobId == null || !_prototypes.TryIndex<VgJobPrototype>(ev.JobId, out var job))
            return;

        if (!_inventory.TryGetSlotEntity(ev.Mob, "id", out var idUid) || !TryComp<IdCardComponent>(idUid, out var card))
            return;

        // vg13 spawn_id(): the card's assignment is the alternative title.
        if (job.TitleOf(ev.Profile) is { } title)
            _idCard.TryChangeJobTitle(idUid.Value, VgJobPrototype.TitleName(title), card);

        // The PDA no longer holds the ID it would take its owner from.
        var slots = _inventory.GetSlotEnumerator(ev.Mob);
        while (slots.NextItem(out var item))
        {
            if (TryComp<VgPdaComponent>(item, out var pda))
                _pda.SetOwner((item, pda), card);
        }
    }

    private void OnRecordCreated(ref GeneralRecordCreatedEvent ev)
    {
        if (_prototypes.TryIndex<VgJobPrototype>(ev.Record.JobPrototype, out var job) && job.TitleOf(ev.Profile) is { } title)
            ev.Record.JobTitle = VgJobPrototype.TitleName(title);
    }
}
