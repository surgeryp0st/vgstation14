using System.Linq;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.Botany.Traits.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Random.Helpers;
using Content.Shared.Storage.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Botany.SeedStorage;

/// <summary>
/// Seed extractor with storage, ported from /vg/station13. Produce, seed packets and plant bags put into the
/// extractor end up as seed packets inside it, grouped into piles of identical seeds that the UI lists and
/// dispenses. Every stored packet keeps its own genetics snapshot.
/// </summary>
public abstract partial class SharedVgSeedStorageSystem : EntitySystem
{
    [Dependency] private BotanySystem _botany = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgSeedStorageComponent, ComponentInit>(OnInit);
        // Must run before upstream's SeedExtractorSystem, which would otherwise spit the seeds onto the floor.
        SubscribeLocalEvent<VgSeedStorageComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(SeedExtractorSystem)]);
        SubscribeLocalEvent<VgSeedStorageComponent, EntInsertedIntoContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<VgSeedStorageComponent, EntRemovedFromContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<VgSeedStorageComponent, AfterAutoHandleStateEvent>((ent, ref _) => UpdateUI(ent));
        // Plant bags (and other dumpable storage): left click or the dump verb empties them into the machine.
        SubscribeLocalEvent<VgSeedStorageComponent, GetDumpableVerbEvent>(OnGetDumpableVerb);
        SubscribeLocalEvent<VgSeedStorageComponent, DumpEvent>(OnDump);

        Subs.BuiEvents<VgSeedStorageComponent>(VgSeedStorageUiKey.Key,
            sub => sub.Event<VgSeedStorageDispenseMessage>(OnDispense));
    }

    /// <summary>
    /// Called when the pile list changes, so the client can refresh an open window.
    /// </summary>
    protected virtual void UpdateUI(Entity<VgSeedStorageComponent> ent)
    {
    }

    private void OnInit(Entity<VgSeedStorageComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, ent.Comp.Container);
    }

    // ------------------------------------------------------------------ inserting

    private void OnInteractUsing(Entity<VgSeedStorageComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!HasComp<SeedComponent>(args.Used) && !HasComp<ProduceComponent>(args.Used))
            return;

        args.Handled = true;
        if (!CheckPower(ent, args.User) || !_hands.CanDrop(args.User, args.Used))
            return;

        if (Store(ent, args.Used, args.User) > 0)
            _audio.PlayPredicted(ent.Comp.InsertSound, ent, args.User);
    }

    private void OnGetDumpableVerb(Entity<VgSeedStorageComponent> ent, ref GetDumpableVerbEvent args)
    {
        args.Verb = Loc.GetString("vg-seed-storage-dump-verb", ("machine", ent.Owner));
    }

    private void OnDump(Entity<VgSeedStorageComponent> ent, ref DumpEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!CheckPower(ent, args.User))
            return;

        // Produce is extracted into seeds and seed packets are stored; anything else stays in the bag.
        var stored = 0;
        foreach (var item in args.DumpQueue)
        {
            if (HasComp<SeedComponent>(item) || HasComp<ProduceComponent>(item))
                stored += Store(ent, item, args.User);
        }

        if (stored > 0)
        {
            args.PlaySound = true;
            _popup.PopupEntity(Loc.GetString("vg-seed-storage-bag-emptied", ("count", stored), ("machine", ent.Owner)), ent, args.User);
        }
    }

    private bool CheckPower(Entity<VgSeedStorageComponent> ent, EntityUid user)
    {
        if (_power.IsPowered(ent.Owner))
            return true;

        _popup.PopupEntity(Loc.GetString("vg-seed-storage-unpowered", ("machine", ent.Owner)), ent, user);
        return false;
    }

    /// <summary>
    /// Stores a seed packet, or extracts seeds from produce into storage. Returns how many packets were stored.
    /// </summary>
    public int Store(Entity<VgSeedStorageComponent> ent, EntityUid item, EntityUid user)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            return 0;

        if (HasComp<SeedComponent>(item))
            return _container.Insert(item, container, force: true) ? 1 : 0;

        if (!TryComp<ProduceComponent>(item, out var produce) || produce.PlantProtoId == null)
            return 0;

        var snapshot = produce.PlantData;
        if (_botany.TryGetPlantComponent<PlantTraitSeedlessComponent>(snapshot, produce.PlantProtoId, out _))
        {
            _popup.PopupEntity(Loc.GetString("seed-extractor-component-no-seeds", ("name", item)), ent, user, PopupType.SmallCaution);
            return 0;
        }

        if (!_botany.TryGetPlantComponent<PlantDataComponent>(snapshot, produce.PlantProtoId, out var plantData))
            return 0;

        // Same seed count as upstream's extractor.
        var amount = 1;
        if (TryComp<SeedExtractorComponent>(ent, out var extractor))
        {
            var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(item));
            var range = extractor.BaseSeeds;
            amount = random.Next((int) range.Min, (int) range.Max + 1);
        }

        var coords = Transform(ent).Coordinates;
        var stored = 0;
        for (var i = 0; i < amount; i++)
        {
            var packet = _botany.SpawnSeedPacket(plantData, produce.PlantProtoId.Value, snapshot, coords, user);
            if (_container.Insert(packet, container, force: true))
                stored++;
        }

        QueueDel(item);
        return stored;
    }

    // ------------------------------------------------------------------ piles

    private void OnContentsChanged<T>(Entity<VgSeedStorageComponent> ent, ref T args) where T : ContainerModifiedMessage
    {
        if (args.Container.ID != ent.Comp.Container || _timing.ApplyingState)
            return;

        RebuildPiles(ent);
    }

    public void RebuildPiles(Entity<VgSeedStorageComponent> ent)
    {
        ent.Comp.Piles.Clear();
        if (!_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            return;

        var byKey = new Dictionary<string, VgSeedPile>();
        foreach (var seed in container.ContainedEntities)
        {
            if (!TryGetPileInfo(seed, out var info))
                continue;

            if (!byKey.TryGetValue(info.Key, out var pile))
            {
                pile = info;
                byKey[info.Key] = pile;
                ent.Comp.Piles.Add(pile);
            }

            pile.Count++;
            pile.Seeds.Add(GetNetEntity(seed));
        }

        Dirty(ent);
        UpdateUI(ent);
    }

    /// <summary>
    /// Reads the stats shown in the table for a seed packet. Seeds with an equal <see cref="VgSeedPile.Key"/> stack.
    /// </summary>
    public bool TryGetPileInfo(EntityUid seed, out VgSeedPile info)
    {
        info = new VgSeedPile();
        if (!TryComp<SeedComponent>(seed, out var seedComp))
            return false;

        if (!_botany.TryGetPlantComponent<PlantComponent>(seedComp.PlantData, seedComp.PlantProtoId, out var plant)
            || !_botany.TryGetPlantComponent<PlantDataComponent>(seedComp.PlantData, seedComp.PlantProtoId, out var data))
            return false;

        var traits = GetTraits(seedComp)
            .Select(t => t.TraitName is { } name ? Loc.GetString(name) : t.GetType().Name)
            .OrderBy(t => t)
            .ToList();

        info.Name = Loc.GetString(data.Name);
        info.Lifespan = plant.Lifespan;
        info.Endurance = plant.Endurance;
        info.Maturation = plant.Maturation;
        info.Production = plant.Production;
        info.Yield = plant.Yield;
        info.Potency = plant.Potency;
        info.Traits = traits;
        // Built by hand: string.Join with many arguments compiles to an inline array, which the client sandbox rejects.
        var traitKey = string.Join(",", traits);
        info.Key = $"{seedComp.PlantProtoId}|{plant.Lifespan}|{plant.Endurance}|{plant.Maturation}|{plant.Production}|{plant.Yield}|{plant.Potency}|{traitKey}";
        return true;
    }

    private IEnumerable<PlantTraitsComponent> GetTraits(SeedComponent seed)
    {
        if (seed.PlantData is { } snapshot)
            return AllComps<PlantTraitsComponent>(snapshot);

        if (!ProtoMan.TryIndex(seed.PlantProtoId, out var proto))
            return [];

        return proto.Components.Values.Select(c => c.Component).OfType<PlantTraitsComponent>();
    }

    // ------------------------------------------------------------------ dispensing

    private void OnDispense(Entity<VgSeedStorageComponent> ent, ref VgSeedStorageDispenseMessage args)
    {
        var key = args.Key;
        var pile = ent.Comp.Piles.FirstOrDefault(p => p.Key == key);
        if (pile == null || pile.Seeds.Count == 0)
            return;

        var amount = args.Amount <= 0 ? pile.Seeds.Count : Math.Min(args.Amount, pile.Seeds.Count);
        var dispensed = 0;
        foreach (var net in pile.Seeds.ToList())
        {
            if (dispensed >= amount)
                break;

            if (!TryGetEntity(net, out var maybeSeed) || maybeSeed is not { } seed || !_container.TryRemoveFromContainer(seed))
                continue;

            dispensed++;
            if (dispensed == 1)
                _hands.TryPickupAnyHand(args.Actor, seed);
        }

        if (dispensed > 0)
            _audio.PlayPredicted(ent.Comp.DispenseSound, ent, args.Actor);
    }
}
