using Content.Shared._VG.Genetics;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Shared._VG.Body;
using Content.Shared._VG.Medical;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Events;
using Content.Shared._VG.Preferences;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Preferences;

/// <summary>
///     Applies vg13's character setup choices to whoever spawns from a profile (vg13 preferences copy_to()).
/// </summary>
public sealed partial class VgSpawnPreferencesSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgHandicapSystem _handicaps = default!;
    [Dependency] private Content.Server._VG.Genetics.VgGeneticsSystem _genetics = default!;
    [Dependency] private VgMedicalRecordSystem _medicalRecords = default!;

    private static readonly EntProtoId Inhaler = "VgInhaler";

    private static readonly Regex BagId = new(
        "^ClothingBackpack(?:Satchel(?!Leather|Smuggler)|Duffel(?!Holding|Syndicate|Smuggler|Bundle|CBURN))?" +
        "(?<colour>|Clown|Security|Brigmedic|Engineering|Atmospherics|Medical|Captain|Mime|Chemistry|Hydroponics|" +
        "Science|Virology|Genetics|Cargo|Salvage)(?<filled>(?:Filled[A-Za-z]*)?)$");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<GeneralRecordCreatedEvent>(OnRecordCreated);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        // vg13 ready_dna() from the character's looks and name.
        if (TryComp<VgDnaComponent>(ev.Mob, out var dna))
            _genetics.ReadyDna((ev.Mob, dna), ev.Profile);

        Apply(ev.Mob, ev.Profile.Vg);

        if (dna != null)
            _genetics.DormantGenes((ev.Mob, dna));
        ApplyUnderwear(ev.Mob, ev.Profile);
        ApplyMedicalNotes(ev.Mob, ev.Profile.Vg.MedicalRecord);
    }

    private void OnRecordCreated(ref GeneralRecordCreatedEvent ev)
    {
        ApplyRecords(ev.Record, ev.Profile.Vg);
    }

    public void ApplyRecords(GeneralStationRecord record, VgCharacterSettings vg)
    {
        record.VgEmploymentNotes = vg.EmploymentRecord;
        record.VgSecurityNotes = vg.SecurityRecord;
    }

    public void ApplyMedicalNotes(EntityUid mob, string notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
            return;

        _medicalRecords.SetNotes((mob, EnsureComp<VgMedicalRecordComponent>(mob)), notes);
    }

    private void ApplyUnderwear(EntityUid mob, HumanoidCharacterProfile profile)
    {
        if (profile.Vg.Underwear == 0 || !VgUnderwearComponent.Species.Contains(profile.Species.Id))
            return;

        var underwear = EnsureComp<VgUnderwearComponent>(mob);
        underwear.Underwear = profile.Vg.Underwear;
        underwear.Female = profile.Sex == Sex.Female;
        Dirty(mob, underwear);
    }

    public void Apply(EntityUid mob, VgCharacterSettings settings)
    {
        if (!TryComp<VgBodyComponent>(mob, out var body))
            return;

        // Before the limbs go, so nothing is left in a hand that's about to be lost.
        SetBackpack(mob, settings.Backpack);

        _body.ApplyPreferences((mob, body), settings);
        _handicaps.Apply(mob, settings.Disabilities);

        // vg13 new_player.dm: the other handicaps are their genes' blocks turned on and a forced mutation check.
        if (TryComp<VgDnaComponent>(mob, out var dna))
            _genetics.ApplyHandicaps((mob, dna), settings.Disabilities);

        if ((settings.Disabilities & VgDisability.Asthma) != 0)
            Give(mob, Inhaler);
    }

    /// <summary>
    ///     vg13 equip_backbag(): the job's bag, in the chosen style. SS14's loadout has already put one of its bags on
    ///     their back, which carries the job's colour; it's swapped for the same colour in the chosen style.
    /// </summary>
    public void SetBackpack(EntityUid mob, VgBackpackChoice choice)
    {
        if (!_inventory.TryGetSlotEntity(mob, "back", out var old) ||
            MetaData(old.Value).EntityPrototype?.ID is not { } id ||
            !TryComp<StorageComponent>(old, out var storage))
        {
            return;
        }

        // Special bags (holding, tanks and the like) stay as they are.
        var match = BagId.Match(id);
        if (!match.Success)
            return;

        var colour = match.Groups["colour"].Value;
        string? wanted = choice switch
        {
            VgBackpackChoice.Nothing => null,
            VgBackpackChoice.Backpack => $"ClothingBackpack{colour}",
            VgBackpackChoice.Satchel => $"ClothingBackpackSatchel{colour}",
            VgBackpackChoice.SatchelAlt => "ClothingBackpackSatchelLeather",
            VgBackpackChoice.MessengerBag => $"VgClothingBackpackMessenger{colour}",
            _ => id,
        };

        // Not every job colour comes in every style: fall back to the plain one.
        if (wanted != null && !_prototypes.HasIndex<EntityPrototype>(wanted))
            wanted = wanted[..^colour.Length];

        if (wanted == id || wanted == id[..^match.Groups["filled"].Length])
            return;

        var contents = new List<EntityUid>(storage.Container.ContainedEntities);
        foreach (var item in contents)
        {
            _containers.Remove(item, storage.Container, force: true);
        }

        _inventory.TryUnequip(mob, "back", silent: true, force: true);
        QueueDel(old);

        if (wanted == null)
        {
            // vg13 without a bag: the survival box goes in a hand, the rest wherever there's room.
            foreach (var item in contents)
            {
                _hands.TryPickupAnyHand(mob, item, checkActionBlocker: false);
            }

            return;
        }

        var bag = Spawn(wanted, Transform(mob).Coordinates);
        // A "Filled" bag fills itself again; what was in the old one is what counts.
        if (TryComp<StorageComponent>(bag, out var newStorage))
        {
            _inventory.TryEquip(mob, bag, "back", silent: true, force: true);
            foreach (var item in contents)
            {
                if (!_storage.Insert(bag, item, out _, storageComp: newStorage, playSound: false))
                    _hands.TryPickupAnyHand(mob, item, checkActionBlocker: false);
            }
        }
    }

    /// <summary>
    ///     Into the bag on their back, or else a free hand.
    /// </summary>
    private void Give(EntityUid mob, EntProtoId prototype)
    {
        var item = Spawn(prototype, Transform(mob).Coordinates);
        if (_inventory.TryGetSlotEntity(mob, "back", out var bag) &&
            TryComp<StorageComponent>(bag, out var storage) &&
            _storage.Insert(bag.Value, item, out _, storageComp: storage, playSound: false))
        {
            return;
        }

        _hands.TryPickupAnyHand(mob, item, checkActionBlocker: false);
    }
}
